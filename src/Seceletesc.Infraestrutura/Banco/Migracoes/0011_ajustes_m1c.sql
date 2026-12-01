-- M1c, ajustes da revisão (docs/desenvolvimento/revisoes/2026-11-29-m1c.md). Executado por seceletesc_dono.

-- S1: a supervisão conferia o número do escopo de cliente com numero_do_tenant(p_tenant, ...), que aceita qualquer
-- empresa e lê tabela sem RLS (oráculo entre empresas, ainda que estreito). Substituída por uma função que só
-- responde pela empresa da transação autenticada. A chave estrangeira continua garantindo a integridade.
create function numero_da_empresa_atual(p_phone_number_id text) returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select exists (select 1 from tenant_numeros_whatsapp n
                  where n.phone_number_id = p_phone_number_id and n.tenant_id = tenant_atual())
$$;
revoke all on function numero_da_empresa_atual(text) from public;
grant execute on function numero_da_empresa_atual(text) to seceletesc_supervisao;
revoke execute on function numero_do_tenant(uuid, text) from seceletesc_supervisao;
