-- QA Lote 01 (P-LOTE01, 2026-12-16): catálogo de assuntos (MEL-012), vínculo do conhecimento e das decisões,
-- cadastro da empresa (MEL-035). Só acréscimos: nenhum dado existente é apagado; o texto dos assuntos continua onde
-- estava (política e conhecimento) e o validador continua comparando por ele.
--
-- Revisão preventiva (plano qa-lote01, seção 4): o catálogo só recebe assuntos de humanos autorizados (aprovação de
-- conhecimento e publicação da política), pela função garantir_assunto; a chave é calculada pelo C# com a mesma
-- normalização do validador. A chave em SQL abaixo serve só ao backfill desta migração.

-- ---------------------------------------------------------------- catálogo de assuntos
create table assuntos (
  id            uuid not null default gen_random_uuid(),
  tenant_id     uuid not null references tenants(id),
  nome          text not null check (length(btrim(nome)) between 1 and 100 and nome !~ '[,[:cntrl:]]'),
  chave         text not null check (length(chave) between 1 and 100),
  origem        text not null check (origem in ('aprovacao', 'politica', 'migracao')),
  cadastrado_por uuid,
  criado_em     timestamptz not null default now(),
  primary key (id),
  unique (tenant_id, id),
  unique (tenant_id, chave),
  foreign key (tenant_id, cadastrado_por) references usuarios_supervisao (tenant_id, id),
  check ((origem = 'migracao') = (cadastrado_por is null))
);

alter table assuntos enable row level security;
alter table assuntos force row level security;
create policy assuntos_isolamento on assuntos using (tenant_id = tenant_atual()) with check (tenant_id = tenant_atual());
create trigger tg_assuntos_imutaveis before update or delete on assuntos
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_assuntos_sem_truncate before truncate on assuntos
  for each statement execute function bloquear_alteracao_imutavel();

revoke all on assuntos from public;
grant select on assuntos to seceletesc_app, seceletesc_worker, seceletesc_supervisao;

-- Cadastra (se ainda não existe) e devolve o id do assunto na empresa da sessão. Só para supervisor ou administrador
-- comprovado na transação; a chave vem do C# (Normalizacao.ParaComparacao, a mesma do validador).
create function garantir_assunto(p_tenant uuid, p_nome text, p_chave text, p_origem text) returns uuid
language plpgsql volatile security definer set search_path = public, pg_temp as $$
declare
  v_usuario uuid := usuario_autenticado();
  v_id uuid;
begin
  if p_tenant is null or p_tenant <> tenant_atual() then
    raise exception 'Assunto de outra empresa' using errcode = '42501';
  end if;
  if v_usuario is null or coalesce(papel_supervisor(p_tenant, v_usuario), '') not in ('Supervisor', 'Administrador') then
    raise exception 'Cadastro de assunto exige supervisor ou administrador comprovado' using errcode = '42501';
  end if;
  if p_origem not in ('aprovacao', 'politica') then
    raise exception 'Origem de assunto inválida' using errcode = '22023';
  end if;
  if p_origem = 'politica' and papel_supervisor(p_tenant, v_usuario) <> 'Administrador' then
    raise exception 'Somente administrador cadastra assunto pela política' using errcode = '42501';
  end if;
  insert into assuntos (tenant_id, nome, chave, origem, cadastrado_por)
    values (p_tenant, btrim(p_nome), p_chave, p_origem, v_usuario)
    on conflict (tenant_id, chave) do nothing;
  select a.id into v_id from assuntos a where a.tenant_id = p_tenant and a.chave = p_chave;
  return v_id;
end $$;
revoke all on function garantir_assunto(uuid, text, text, text) from public;
grant execute on function garantir_assunto(uuid, text, text, text) to seceletesc_supervisao;

-- ---------------------------------------------------------------- vínculos
-- Como na 0007: a validação das chaves estrangeiras e o backfill rodam como o dono sob o RLS forçado, que exige uma
-- empresa na transação. A empresa inexistente só serve a isso e é desfeita depois do backfill.
select set_config('app.tenant_id', '00000000-0000-0000-0000-000000000000', true);
alter table itens_conhecimento add column assunto_id uuid;
alter table itens_conhecimento add constraint fk_item_assunto foreign key (tenant_id, assunto_id) references assuntos (tenant_id, id);
create index ix_itens_conhecimento_assunto on itens_conhecimento (tenant_id, assunto_id);
grant update (assunto_id) on itens_conhecimento to seceletesc_supervisao;

-- O vínculo nasce na aprovação e não muda mais (nulo -> valor, uma vez, junto com o status Aprovado).
create function proteger_assunto_do_item() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.assunto_id is distinct from old.assunto_id then
    if old.assunto_id is not null or new.assunto_id is null or new.status <> 'Aprovado' then
      raise exception 'O assunto do conhecimento só é vinculado uma vez, na aprovação' using errcode = 'P0001';
    end if;
  end if;
  return new;
end $$;
create trigger tg_itens_zassunto before update on itens_conhecimento
  for each row execute function proteger_assunto_do_item();

create function proteger_assunto_na_criacao() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.assunto_id is not null then
    raise exception 'O assunto do conhecimento só é vinculado na aprovação' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_itens_zassunto_criacao before insert on itens_conhecimento
  for each row execute function proteger_assunto_na_criacao();

-- Assunto classificado na decisão (MEL-015): o do catálogo correspondente ao declarado, quando está na política.
alter table decisoes_envio add column assunto_id uuid;
alter table decisoes_envio add constraint fk_decisao_assunto foreign key (tenant_id, assunto_id) references assuntos (tenant_id, id);

-- ---------------------------------------------------------------- backfill (só nesta migração)
-- Chave aproximada em SQL (NFKC, sem acentos, minúsculas determinísticas, espaços colapsados). O teste de integração
-- confere, para os itens vinculados, que ela é igual à Normalizacao.ParaComparacao.
create function pg_temp.chave_assunto(p text) returns text
language sql immutable strict as $$
  select btrim(regexp_replace(
           lower(normalize(regexp_replace(normalize(normalize(p, NFKC), NFD), '[̀-ͯ]', '', 'g'), NFC) collate "pg_c_utf8"),
           '\s+', ' ', 'g'))
$$;

alter table assuntos no force row level security;
alter table itens_conhecimento no force row level security;
alter table politicas_tenant no force row level security;
alter table versoes_conhecimento no force row level security;

insert into assuntos (tenant_id, nome, chave, origem, criado_em)
select distinct on (x.tenant_id, pg_temp.chave_assunto(x.nome))
       x.tenant_id, btrim(x.nome), pg_temp.chave_assunto(x.nome), 'migracao', x.em
  from (
    -- Itens que já tiveram versão aprovada (sugestão nunca aprovada não entra no catálogo).
    select i.tenant_id, i.assunto as nome, i.criado_em as em, i.id::text as desempate
      from itens_conhecimento i
     where exists (select 1 from versoes_conhecimento v where v.item_id = i.id and v.aprovada_por is not null)
    union all
    select p.tenant_id, a.nome, p.criada_em, lpad(p.versao::text, 10, '0')
      from politicas_tenant p
     cross join lateral jsonb_array_elements_text(
        coalesce(case when jsonb_typeof(p.conteudo->'assuntosAutonomos') = 'array' then p.conteudo->'assuntosAutonomos' end, '[]'::jsonb)
        || coalesce(case when jsonb_typeof(p.conteudo->'assuntosExigemHumano') = 'array' then p.conteudo->'assuntosExigemHumano' end, '[]'::jsonb)
      ) as a(nome)
  ) x
 where pg_temp.chave_assunto(x.nome) <> '' and length(btrim(x.nome)) <= 100 and x.nome !~ '[,[:cntrl:]]'
 order by x.tenant_id, pg_temp.chave_assunto(x.nome), x.em, x.desempate;

-- Gatilhos de usuário desligados só neste UPDATE (status, identidade e vínculo), na mesma transação: a migração não
-- tem empresa nem identidade na sessão. Religados logo depois.
alter table itens_conhecimento disable trigger user;
update itens_conhecimento i set assunto_id = a.id
  from assuntos a
 where a.tenant_id = i.tenant_id and a.chave = pg_temp.chave_assunto(i.assunto)
   and exists (select 1 from versoes_conhecimento v where v.item_id = i.id and v.aprovada_por is not null);
alter table itens_conhecimento enable trigger user;

alter table assuntos force row level security;
alter table itens_conhecimento force row level security;
alter table politicas_tenant force row level security;
alter table versoes_conhecimento force row level security;
select set_config('app.tenant_id', '', true);

-- ---------------------------------------------------------------- cadastro da empresa (MEL-035, decisão 60)
-- Versões imutáveis: a vigente é a de maior versão. Só o administrador da empresa grava, com identidade comprovada.
create table perfis_empresa (
  tenant_id      uuid not null references tenants(id),
  versao         int not null check (versao >= 1),
  nome_fantasia  text not null check (length(btrim(nome_fantasia)) between 1 and 120 and nome_fantasia !~ '[[:cntrl:]]'),
  fuso_horario   text not null check (fuso_horario in (
                   'America/Sao_Paulo', 'America/Bahia', 'America/Fortaleza', 'America/Recife', 'America/Maceio',
                   'America/Belem', 'America/Araguaina', 'America/Santarem', 'America/Manaus', 'America/Cuiaba',
                   'America/Campo_Grande', 'America/Porto_Velho', 'America/Boa_Vista', 'America/Rio_Branco',
                   'America/Eirunepe', 'America/Noronha')),
  gravado_por    uuid not null,
  gravado_em     timestamptz not null default now(),
  primary key (tenant_id, versao),
  foreign key (tenant_id, gravado_por) references usuarios_supervisao (tenant_id, id)
);

alter table perfis_empresa enable row level security;
alter table perfis_empresa force row level security;
create policy perfis_empresa_isolamento on perfis_empresa using (tenant_id = tenant_atual()) with check (tenant_id = tenant_atual());
create trigger tg_perfis_empresa_imutaveis before update or delete on perfis_empresa
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_perfis_empresa_sem_truncate before truncate on perfis_empresa
  for each statement execute function bloquear_alteracao_imutavel();
create trigger tg_perfis_empresa_identidade before insert on perfis_empresa
  for each row execute function exigir_identidade_supervisao();

create function exigir_administrador_no_perfil() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if not exists (select 1 from pg_roles where rolname = current_user and rolsuper)
     and coalesce(papel_supervisor(new.tenant_id, new.gravado_por), '') <> 'Administrador' then
    raise exception 'Somente o administrador da empresa grava o cadastro da empresa' using errcode = 'P0001';
  end if;
  new.gravado_em := now();
  return new;
end $$;
create trigger tg_perfis_empresa_administrador before insert on perfis_empresa
  for each row execute function exigir_administrador_no_perfil();

revoke all on perfis_empresa from public;
grant select, insert on perfis_empresa to seceletesc_supervisao;
grant select on perfis_empresa to seceletesc_app, seceletesc_worker;
