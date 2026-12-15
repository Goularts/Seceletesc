-- MVP da secretária com IA real (decisões 65 a 69, 2026-12-10). Só acréscimos: nenhum dado existente muda.
--
-- 1. Tipo de resposta e intenção declarados pela IA, gravados na decisão (auditoria e contagem dos esclarecimentos).
--    Decisões antigas ficam com nulo (equivalem a "informativa" do formato 1). Valores em lista fechada.
alter table decisoes_envio
  add column tipo_resposta text check (tipo_resposta in ('informativa', 'social', 'esclarecimento', 'encaminhamento')),
  add column intencao text check (intencao in ('cumprimento', 'agradecimento', 'despedida', 'pedido_informacao',
                                               'pedido_servico', 'reclamacao', 'outro'));

-- 2. Execuções do motor de IA: metadados técnicos de cada chamada, sem conteúdo (nem mensagem, nem rascunho, nem
--    raciocínio do modelo). Gravadas pelo processador na transação da decisão; append-only.
create table execucoes_motor (
  id                  uuid primary key,
  tenant_id           uuid not null references tenants(id),
  conversa_id         uuid not null,
  mensagem_id         uuid not null,
  decisao_id          uuid,
  provedor            text not null check (provedor ~ '^[a-z0-9][a-z0-9._:-]{0,63}$'),
  modelo              text not null check (modelo ~ '^[a-z0-9][a-z0-9._:-]{0,63}$'),
  digest              text check (digest is null or digest ~ '^[a-f0-9]{12,64}$'),
  versao_instrucao    text check (versao_instrucao is null or versao_instrucao ~ '^[a-z0-9][a-z0-9._:-]{0,63}$'),
  resultado           text not null check (resultado in ('sucesso', 'falha')),
  falha               text check (falha is null or falha ~ '^[A-Za-z]{1,40}$'),
  tokens_entrada      int check (tokens_entrada is null or tokens_entrada >= 0),
  tokens_saida        int check (tokens_saida is null or tokens_saida >= 0),
  duracao_total_ms    int not null check (duracao_total_ms >= 0),
  duracao_carga_ms    int check (duracao_carga_ms is null or duracao_carga_ms >= 0),
  duracao_geracao_ms  int check (duracao_geracao_ms is null or duracao_geracao_ms >= 0),
  criada_em           timestamptz not null default now(),
  check ((resultado = 'falha') = (falha is not null)),
  unique (tenant_id, id),
  foreign key (tenant_id, conversa_id) references conversas (tenant_id, id),
  foreign key (tenant_id, mensagem_id) references mensagens (tenant_id, id),
  foreign key (tenant_id, decisao_id) references decisoes_envio (tenant_id, id)
);
create index ix_execucoes_motor_tenant_data on execucoes_motor (tenant_id, criada_em desc);

alter table execucoes_motor enable row level security;
alter table execucoes_motor force row level security;
create policy execucoes_motor_isolamento on execucoes_motor
  using (tenant_id = tenant_atual()) with check (tenant_id = tenant_atual());

create trigger tg_execucoes_motor_imutaveis before update or delete on execucoes_motor
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_execucoes_motor_sem_truncate before truncate on execucoes_motor
  for each statement execute function bloquear_alteracao_imutavel();

revoke all on execucoes_motor from public;
grant select, insert on execucoes_motor to seceletesc_app;
grant select on execucoes_motor to seceletesc_supervisao;
-- Medições do painel do laboratório (por empresa, pelo RLS), lidas pelo serviço de análise.
grant select on execucoes_motor to seceletesc_worker;
