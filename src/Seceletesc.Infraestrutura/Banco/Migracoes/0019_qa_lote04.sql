-- QA Lote 04, QA-20 (MEL-082): agrupamento de solicitações semelhantes para a revisão humana. Uso interno: nada aqui
-- vai ao cliente, muda conversa, fila, decisão ou conhecimento. Só a supervisão tem privilégios, e a RLS (forçada)
-- restringe a supervisor e administrador da própria empresa (decisão 24). Nenhum privilégio para app ou worker.
-- Rótulos e grupos são dado derivado da conversa: retenção segue a pendência de LGPD (MEL-047).

create table grupos_solicitacao (
  id                    uuid not null default gen_random_uuid() primary key,
  tenant_id             uuid not null references tenants(id),
  -- ID controle: o número de atendimento da empresa. Grupo nunca mistura números (decisões 35 e 39).
  numero_empresa        text not null,
  -- Preenchido = grupo específico de uma conversa (a resposta depende de dados do próprio cliente): nunca juntado
  -- a outras conversas nem oferecido ao modelo.
  conversa_id           uuid,
  rotulo                text not null check (length(rotulo) between 1 and 80),
  chave                 text not null check (length(chave) between 1 and 80),
  descricao             text check (length(descricao) <= 200),
  assunto_sugerido      text check (length(assunto_sugerido) <= 120),
  origem                text not null check (origem in ('modelo', 'humano')),
  situacao              text not null check (situacao in ('provisorio', 'confirmado')),
  confirmado_por        uuid,
  confirmado_em         timestamptz,
  item_conhecimento_id  uuid,
  criado_em             timestamptz not null default now(),
  unique (tenant_id, id),
  unique (tenant_id, numero_empresa, id),
  foreign key (tenant_id, numero_empresa) references tenant_numeros_whatsapp (tenant_id, phone_number_id),
  foreign key (tenant_id, conversa_id) references conversas (tenant_id, id),
  foreign key (tenant_id, confirmado_por) references usuarios_supervisao (tenant_id, id),
  foreign key (tenant_id, item_conhecimento_id) references itens_conhecimento (tenant_id, id),
  check ((situacao = 'confirmado') = (confirmado_por is not null and confirmado_em is not null))
);
-- Um grupo geral por rótulo canônico em cada ID controle (a junção pelo rótulo é feita aqui, no backend).
create unique index uq_grupos_solicitacao_chave on grupos_solicitacao (tenant_id, numero_empresa, chave) where conversa_id is null;
create unique index uq_grupos_solicitacao_chave_conversa on grupos_solicitacao (tenant_id, conversa_id, chave) where conversa_id is not null;

create table classificacoes_solicitacao (
  tenant_id       uuid not null references tenants(id),
  mensagem_id     uuid not null,
  conversa_id     uuid not null,
  numero_empresa  text not null,
  situacao        text not null check (situacao in ('reservada', 'agrupada', 'nao_pedido', 'falhou', 'removida')),
  grupo_id        uuid,
  token           uuid,
  reservada_ate   timestamptz,
  tentativas      integer not null default 0 check (tentativas between 0 and 3),
  falha           text check (length(falha) <= 60),
  -- Metadados saneados do motor (provedor, modelo, digest, versão da instrução). Nunca texto, rótulo ou raciocínio.
  motor           jsonb,
  tentada_em      timestamptz,
  classificada_em timestamptz,
  removida_por    uuid,
  removida_em     timestamptz,
  primary key (tenant_id, mensagem_id),
  foreign key (tenant_id, mensagem_id) references mensagens (tenant_id, id),
  foreign key (tenant_id, conversa_id) references conversas (tenant_id, id),
  foreign key (tenant_id, numero_empresa) references tenant_numeros_whatsapp (tenant_id, phone_number_id),
  -- O membro só entra em grupo do mesmo ID controle.
  foreign key (tenant_id, numero_empresa, grupo_id) references grupos_solicitacao (tenant_id, numero_empresa, id),
  foreign key (tenant_id, removida_por) references usuarios_supervisao (tenant_id, id),
  check ((situacao = 'agrupada') = (grupo_id is not null)),
  check ((situacao = 'reservada') = (token is not null and reservada_ate is not null)),
  check ((situacao = 'removida') = (removida_por is not null and removida_em is not null))
);
create index ix_classificacoes_grupo on classificacoes_solicitacao (tenant_id, grupo_id) where grupo_id is not null;
create index ix_classificacoes_tentada on classificacoes_solicitacao (tenant_id, tentada_em);

-- Coerência que a chave estrangeira não cobre: a mensagem é de entrada e da conversa informada, a conversa é do
-- número informado, grupo de conversa só recebe a própria conversa, e removida por humano nunca volta.
create function conferir_classificacao_solicitacao() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  g_conversa uuid;
begin
  if tg_op = 'UPDATE' and old.situacao = 'removida' then
    raise exception 'Solicitação removida pela revisão humana não volta a ser agrupada' using errcode = 'P0001';
  end if;
  if tg_op = 'UPDATE' and (new.mensagem_id, new.conversa_id, new.numero_empresa) is distinct from (old.mensagem_id, old.conversa_id, old.numero_empresa) then
    raise exception 'Identificação da solicitação é imutável' using errcode = 'P0001';
  end if;
  if tg_op = 'INSERT' and not exists (
      select 1 from mensagens m join conversas cv on cv.tenant_id = m.tenant_id and cv.id = m.conversa_id
       where m.tenant_id = new.tenant_id and m.id = new.mensagem_id and m.conversa_id = new.conversa_id
         and m.direcao = 'entrada' and cv.numero_empresa = new.numero_empresa) then
    raise exception 'Solicitação incoerente com a mensagem, a conversa ou o número' using errcode = 'P0001';
  end if;
  if new.grupo_id is not null then
    select g.conversa_id into g_conversa from grupos_solicitacao g where g.tenant_id = new.tenant_id and g.id = new.grupo_id;
    if g_conversa is not null and g_conversa <> new.conversa_id then
      raise exception 'Grupo de uma conversa só recebe solicitações da própria conversa' using errcode = 'P0001';
    end if;
  end if;
  if new.situacao = 'removida' and pg_has_role(current_user, 'seceletesc_supervisao', 'member') then
    new.removida_por := usuario_autenticado();
  end if;
  return new;
end $$;
create trigger tg_classificacoes_coerencia before insert or update on classificacoes_solicitacao
  for each row execute function conferir_classificacao_solicitacao();

-- Grupo de conversa: a conversa é do mesmo número. Confirmação: autoria do usuário comprovado. Grupo não troca de
-- número nem de conversa depois de criado.
create function conferir_grupo_solicitacao() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if tg_op = 'UPDATE' and (new.tenant_id, new.numero_empresa, new.conversa_id, new.origem) is distinct from (old.tenant_id, old.numero_empresa, old.conversa_id, old.origem) then
    raise exception 'Número, conversa e origem do grupo são imutáveis' using errcode = 'P0001';
  end if;
  if tg_op = 'UPDATE' and old.situacao = 'confirmado' and new.situacao <> 'confirmado' then
    raise exception 'Grupo confirmado não volta a provisório' using errcode = 'P0001';
  end if;
  if new.conversa_id is not null and not exists (
      select 1 from conversas cv where cv.tenant_id = new.tenant_id and cv.id = new.conversa_id and cv.numero_empresa = new.numero_empresa) then
    raise exception 'Conversa do grupo é de outro número' using errcode = 'P0001';
  end if;
  if new.situacao = 'confirmado' and (tg_op = 'INSERT' or old.situacao <> 'confirmado')
     and pg_has_role(current_user, 'seceletesc_supervisao', 'member') then
    if usuario_autenticado() is null then
      raise exception 'Confirmação só pelo usuário autenticado na transação' using errcode = 'P0001';
    end if;
    new.confirmado_por := usuario_autenticado();
    new.confirmado_em := now();
  end if;
  return new;
end $$;
create trigger tg_grupos_coerencia before insert or update on grupos_solicitacao
  for each row execute function conferir_grupo_solicitacao();

alter table grupos_solicitacao enable row level security;
alter table grupos_solicitacao force row level security;
create policy grupos_solicitacao_supervisao on grupos_solicitacao
  using (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'))
  with check (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'));

alter table classificacoes_solicitacao enable row level security;
alter table classificacoes_solicitacao force row level security;
create policy classificacoes_solicitacao_supervisao on classificacoes_solicitacao
  using (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'))
  with check (tenant_id = tenant_atual() and papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador'));

-- Sem exclusão: remover é marcar (a solicitação nunca volta) e o histórico fica.
grant select, insert, update on grupos_solicitacao, classificacoes_solicitacao to seceletesc_supervisao;

-- O agrupamento cede ao atendimento: não começa uma chamada ao modelo se houver mensagem de qualquer empresa
-- esperando a IA. Só um booleano: nenhum dado de outra empresa sai daqui (revisão preventiva, arquiteto 8).
create function fila_ia_tem_pendente() returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select exists (select 1 from fila_ia where disponivel_em <= now())
$$;
revoke all on function fila_ia_tem_pendente(), conferir_classificacao_solicitacao(), conferir_grupo_solicitacao() from public;
grant execute on function fila_ia_tem_pendente() to seceletesc_supervisao;
