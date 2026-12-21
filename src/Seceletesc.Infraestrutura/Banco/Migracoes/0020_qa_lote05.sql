-- QA Lote 05 (P-LOTE05, 2026-12-17): orientações de resposta por conhecimento (QA-25, MEL-086, decisão 81 a) e ajustes
-- humanos do agrupamento determinístico (QA-23, MEL-084, decisões 81 b e c). Só acréscimos: os itens existentes viram
-- 'fato' pelo padrão da coluna, sem reescrita; nada é apagado (os grupos do lote 04 ficam sem uso).
--
-- Defesa em profundidade (revisão preventiva do lote 05: seguranca H1, H2, H5; arquiteto A2 a A5): a API confere tudo,
-- e o banco confere de novo a herança, a imutabilidade, o assunto e a revogação das orientações.

-- ---------------------------------------------------------------- orientações de resposta
select set_config('app.tenant_id', '00000000-0000-0000-0000-000000000000', true);
alter table itens_conhecimento
  add column natureza text not null default 'fato' check (natureza in ('fato', 'orientacao_resposta')),
  add column item_pai_id uuid,
  add column finalidade text check (finalidade in ('perguntar', 'explicar', 'encaminhar', 'outra')),
  add constraint fk_item_pai foreign key (tenant_id, item_pai_id) references itens_conhecimento (tenant_id, id),
  add constraint ck_item_natureza check (
    (natureza = 'fato' and item_pai_id is null and finalidade is null)
    or (natureza = 'orientacao_resposta' and item_pai_id is not null and finalidade is not null));
create index ix_itens_conhecimento_pai on itens_conhecimento (tenant_id, item_pai_id) where item_pai_id is not null;
select set_config('app.tenant_id', '', true);

-- Natureza, pai e finalidade são imutáveis. A orientação só nasce pela supervisão, com usuário comprovado, de um fato
-- aprovado da mesma empresa (nunca de outra orientação), e herda o assunto do pai (o texto recebido é ignorado: o
-- assunto da orientação nunca cadastra assunto novo no catálogo). Na aprovação, o vínculo de catálogo é o do pai.
create function proteger_orientacao_item() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  pai record;
begin
  if tg_op = 'UPDATE' then
    if (new.natureza, new.item_pai_id, new.finalidade) is distinct from (old.natureza, old.item_pai_id, old.finalidade) then
      raise exception 'Natureza, conhecimento e finalidade da orientação são imutáveis' using errcode = 'P0001';
    end if;
    if new.natureza = 'orientacao_resposta' and new.assunto_id is distinct from old.assunto_id then
      select i.assunto_id into pai from itens_conhecimento i where i.tenant_id = new.tenant_id and i.id = new.item_pai_id;
      if new.assunto_id is distinct from pai.assunto_id then
        raise exception 'O assunto da orientação é o do conhecimento a que ela pertence' using errcode = 'P0001';
      end if;
    end if;
    return new;
  end if;
  if new.natureza <> 'orientacao_resposta' then
    return new;
  end if;
  if not pg_has_role(current_user, 'seceletesc_supervisao', 'member') or usuario_autenticado() is null then
    raise exception 'Orientação de resposta só é criada por pessoa autenticada na supervisão' using errcode = 'P0001';
  end if;
  select i.natureza, i.status, i.assunto into pai from itens_conhecimento i where i.tenant_id = new.tenant_id and i.id = new.item_pai_id;
  if not found or pai.natureza <> 'fato' then
    raise exception 'Orientação precisa pertencer a um conhecimento factual da mesma empresa' using errcode = 'P0001';
  end if;
  if pai.status <> 'Aprovado' then
    raise exception 'Orientação só é criada para conhecimento aprovado' using errcode = 'P0001';
  end if;
  new.assunto := pai.assunto;
  return new;
end $$;
create trigger tg_itens_aorientacao before insert or update on itens_conhecimento
  for each row execute function proteger_orientacao_item();

-- Herança (decisão 81 a): versão aprovada de orientação só com o pai aprovado e com o mesmo escopo, as mesmas
-- classificações e validade menor ou igual à da vigente aprovada do pai. Assim, quem aprova a orientação precisa do
-- papel exigido pela classificação do pai (o gatilho de aprovação da 0004 confere o papel pela classificação).
create function proteger_orientacao_versao() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  item record;
  pai record;
begin
  select i.natureza, i.item_pai_id into item from itens_conhecimento i where i.tenant_id = new.tenant_id and i.id = new.item_id;
  if item.natureza is distinct from 'orientacao_resposta' then
    return new;
  end if;
  -- Vale também para a versão proposta: só pessoa autenticada escreve orientação (a IA não sugere).
  if not pg_has_role(current_user, 'seceletesc_supervisao', 'member') or usuario_autenticado() is null then
    raise exception 'Orientação de resposta só é escrita por pessoa autenticada na supervisão' using errcode = 'P0001';
  end if;
  if new.aprovada_por is null then
    return new;
  end if;
  select v.escopo_tipo, v.escopo_ref, v.escopo_numero, v.classificacoes, v.valido_ate, i.status into pai
    from itens_conhecimento i join versoes_conhecimento v on v.item_id = i.id and v.versao = i.versao_vigente
   where i.tenant_id = new.tenant_id and i.id = item.item_pai_id and v.aprovada_por is not null;
  if not found or pai.status <> 'Aprovado' then
    raise exception 'Orientação só é aprovada com o conhecimento aprovado' using errcode = 'P0001';
  end if;
  if (new.escopo_tipo, new.escopo_ref, new.escopo_numero) is distinct from (pai.escopo_tipo, pai.escopo_ref, pai.escopo_numero)
     or not (new.classificacoes @> pai.classificacoes and new.classificacoes <@ pai.classificacoes) then
    raise exception 'Orientação tem o mesmo escopo e as mesmas classificações do conhecimento' using errcode = 'P0001';
  end if;
  if pai.valido_ate is not null and (new.valido_ate is null or new.valido_ate > pai.valido_ate) then
    raise exception 'A validade da orientação não passa a do conhecimento' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_versoes_orientacao before insert on versoes_conhecimento
  for each row execute function proteger_orientacao_versao();

-- Ciclo de vida (substitui a versão da 0004, idêntica exceto pela revogação): o supervisor revoga orientação de
-- resposta cuja versão vigente não é NEG, EXC, RES nem CLI (decisão 81 a). Fato continua só pelo administrador.
create or replace function proteger_status_conhecimento() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  papel text;
begin
  if tg_op = 'INSERT' then
    if new.status <> 'Rev' then
      raise exception 'Somente a supervisão humana publica conhecimento: sugestões nascem com status Rev' using errcode = 'P0001';
    end if;
    return new;
  end if;
  if not pg_has_role(current_user, 'seceletesc_supervisao', 'member') then
    raise exception 'Somente a supervisão humana altera conhecimento' using errcode = 'P0001';
  end if;
  if new.id <> old.id or new.tenant_id <> old.tenant_id or new.assunto <> old.assunto then
    raise exception 'id, empresa e assunto do conhecimento são imutáveis' using errcode = 'P0001';
  end if;
  if old.status in ('Rejeitado', 'Revogado') then
    raise exception 'Conhecimento % não muda mais', old.status using errcode = 'P0001';
  end if;
  papel := papel_supervisor(new.tenant_id, new.alterado_por);
  if papel is null or papel not in ('Supervisor', 'Administrador') then
    raise exception 'Alteração de conhecimento exige supervisor ou administrador ativo desta empresa' using errcode = 'P0001';
  end if;
  if new.status = 'Aprovado' then
    if not exists (select 1 from versoes_conhecimento v
                    where v.item_id = new.id and v.versao = new.versao_vigente and v.aprovada_por is not null) then
      raise exception 'Conhecimento aprovado precisa apontar para uma versão aprovada' using errcode = 'P0001';
    end if;
    if exists (select 1 from versoes_conhecimento v
                where v.item_id = new.id and v.aprovada_por is not null and v.versao > new.versao_vigente) then
      raise exception 'A versão vigente só avança para a aprovação mais recente' using errcode = 'P0001';
    end if;
  elsif new.status = 'Rejeitado' then
    if old.status <> 'Rev' then
      raise exception 'Só sugestões pendentes são rejeitadas' using errcode = 'P0001';
    end if;
  elsif new.status = 'Revogado' then
    if old.status <> 'Aprovado' then
      raise exception 'Só conhecimento aprovado é revogado' using errcode = 'P0001';
    end if;
    if papel <> 'Administrador' then
      if old.natureza <> 'orientacao_resposta' or exists (
           select 1 from versoes_conhecimento v
            where v.item_id = old.id and v.versao = old.versao_vigente
              and v.classificacoes && array['Negociacao', 'Excecao', 'Restrito', 'Cliente']) then
        raise exception 'Revogação exige administrador (o supervisor revoga só orientação de conhecimento PUB, INT ou TMP)' using errcode = 'P0001';
      end if;
    end if;
  else
    raise exception 'Transição de conhecimento % -> % não permitida', old.status, new.status using errcode = 'P0001';
  end if;
  return new;
end $$;

-- O agrupamento do lote 04 nunca liga grupo a orientação (só fato é conhecimento do assunto).
create function conferir_vinculo_grupo_fato() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.item_conhecimento_id is not null and not exists (
      select 1 from itens_conhecimento i where i.tenant_id = new.tenant_id and i.id = new.item_conhecimento_id and i.natureza = 'fato') then
    raise exception 'Grupo só se liga a conhecimento factual' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_grupos_vinculo_fato before insert or update on grupos_solicitacao
  for each row execute function conferir_vinculo_grupo_fato();

-- ---------------------------------------------------------------- ajustes do agrupamento determinístico
-- Só apresentação (decisão 81 c): nada aqui muda conhecimento, assunto, conversa, fila ou envio. Associação e separação
-- apontam para ids estáveis (mensagem ou item factual); equivalência guarda só chaves normalizadas do algoritmo e a
-- versão dele. Só acréscimo e revogação, com autor e data. O grupo é por conceito, mas cada registro continua com o
-- próprio número e escopo (a tela mostra a contagem por ID controle), e a RLS limita tudo à empresa: nenhum ajuste
-- junta empresas nem muda o escopo de um registro.
create table ajustes_agrupamento (
  id                uuid not null default gen_random_uuid() primary key,
  tenant_id         uuid not null references tenants(id),
  tipo              text not null check (tipo in ('equivalencia', 'associacao', 'separacao')),
  versao_algoritmo  text not null check (versao_algoritmo ~ '^[a-z0-9.-]{1,40}$'),
  chave_origem      text check (chave_origem ~ '^[a-z0-9:+_ -]{1,120}$'),
  chave_destino     text check (chave_destino ~ '^[a-z0-9:+_ -]{1,120}$'),
  alvo_tipo         text check (alvo_tipo in ('mensagem', 'item')),
  alvo_id           uuid,
  criado_por        uuid not null,
  criado_em         timestamptz not null default clock_timestamp(),
  revogado_por      uuid,
  revogado_em       timestamptz,
  unique (tenant_id, id),
  foreign key (tenant_id, criado_por) references usuarios_supervisao (tenant_id, id),
  foreign key (tenant_id, revogado_por) references usuarios_supervisao (tenant_id, id),
  check ((revogado_por is null) = (revogado_em is null)),
  check (
    (tipo = 'equivalencia' and chave_origem is not null and chave_destino is not null and chave_origem <> chave_destino and alvo_tipo is null and alvo_id is null)
    or (tipo = 'associacao' and chave_destino is not null and chave_origem is null and alvo_tipo is not null and alvo_id is not null)
    or (tipo = 'separacao' and chave_origem is null and chave_destino is null and alvo_tipo is not null and alvo_id is not null))
);
create index ix_ajustes_agrupamento on ajustes_agrupamento (tenant_id, criado_em, id);

create function conferir_ajuste_agrupamento() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if usuario_autenticado() is null then
    raise exception 'Ajuste do agrupamento só pelo usuário autenticado na transação' using errcode = 'P0001';
  end if;
  if tg_op = 'UPDATE' then
    if old.revogado_em is not null then
      raise exception 'Ajuste revogado não muda mais' using errcode = 'P0001';
    end if;
    if (new.tenant_id, new.tipo, new.versao_algoritmo, new.chave_origem, new.chave_destino, new.alvo_tipo, new.alvo_id, new.criado_por, new.criado_em)
       is distinct from (old.tenant_id, old.tipo, old.versao_algoritmo, old.chave_origem, old.chave_destino, old.alvo_tipo, old.alvo_id, old.criado_por, old.criado_em)
       or new.revogado_em is null then
      raise exception 'Ajuste do agrupamento só é revogado, nunca alterado' using errcode = 'P0001';
    end if;
    new.revogado_por := usuario_autenticado();
    new.revogado_em := now();
    return new;
  end if;
  new.criado_por := usuario_autenticado();
  new.criado_em := clock_timestamp();
  new.revogado_por := null;
  new.revogado_em := null;
  if new.alvo_tipo = 'mensagem' and not exists (
      select 1 from mensagens m where m.tenant_id = new.tenant_id and m.id = new.alvo_id and m.direcao = 'entrada') then
    raise exception 'Ajuste aponta para solicitação inexistente nesta empresa' using errcode = 'P0001';
  end if;
  if new.alvo_tipo = 'item' and not exists (
      select 1 from itens_conhecimento i where i.tenant_id = new.tenant_id and i.id = new.alvo_id and i.natureza = 'fato') then
    raise exception 'Ajuste aponta para conhecimento factual inexistente nesta empresa' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_ajustes_agrupamento before insert or update on ajustes_agrupamento
  for each row execute function conferir_ajuste_agrupamento();
create trigger tg_ajustes_agrupamento_sem_exclusao before delete or truncate on ajustes_agrupamento
  for each statement execute function bloquear_alteracao_imutavel();

alter table ajustes_agrupamento enable row level security;
alter table ajustes_agrupamento force row level security;
create policy ajustes_agrupamento_supervisao on ajustes_agrupamento
  using (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'))
  with check (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'));

revoke all on ajustes_agrupamento from public;
grant select, insert on ajustes_agrupamento to seceletesc_supervisao;
grant update (revogado_por, revogado_em) on ajustes_agrupamento to seceletesc_supervisao;

revoke all on function proteger_orientacao_item(), proteger_orientacao_versao(), conferir_vinculo_grupo_fato(), conferir_ajuste_agrupamento() from public;

-- ---------------------------------------------------------------- orientações entregues em cada decisão
-- Versões das orientações de resposta entregues ao motor (decisão 81 a; revisão preventiva do lote 05, segurança H3):
-- o envio as revalida, e a resposta não sai se alguma foi revogada, editada ou deixou de acompanhar o conhecimento.
alter table decisoes_envio add column orientacoes_entregues jsonb not null default '[]'::jsonb;
