-- QA Lote 03, QA-12: a listagem da supervisão mostra se a mensagem pendente ainda está na fila da IA. Leitura só das
-- colunas de identificação (sem tentativas, disponibilidade nem falha de detecção) e sem escrita. A RLS da fila_ia
-- (política por empresa, 0006) vale para este papel, que não é dono da tabela nem tem BYPASSRLS.
grant select (tenant_id, conversa_id, mensagem_id) on fila_ia to seceletesc_supervisao;

-- Consulta por conversa em cada linha da listagem (revisão preventiva, seguranca B6).
create index if not exists ix_fila_ia_tenant_conversa on fila_ia (tenant_id, conversa_id);
