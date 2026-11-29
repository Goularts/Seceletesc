-- Decisões 35 e 36 (2026-11-28): conversa por empresa, contato e número; mensagem em número inativo não vai à IA.
-- Executado por seceletesc_dono. Ver docs/desenvolvimento/plano-tecnico.md, seção 4.13 (avaliação de impacto).

-- ---------------------------------------------------------------- conversa por número (decisão 35)
-- Antes: uma conversa por contato na empresa, com o número de saída trocado pela última mensagem (M1).
-- Agora: cada número da empresa tem a sua conversa com o contato (histórico, estado, janela de 24h e supervisão
-- próprios). O contato (clientes) continua único na empresa. Conversas antigas ficam como estão: a chave antiga
-- garantia no máximo uma por contato, então não há conflito com a nova.
-- Número nulo: conversa sem número (anterior à M1 ou uso direto do núcleo); nunca envia (o gateway recusa) e
-- "nulls not distinct" mantém uma só por contato.
alter table conversas drop constraint conversas_tenant_id_cliente_id_key;
alter table conversas add constraint uq_conversa_contato_numero unique nulls not distinct (tenant_id, cliente_id, numero_empresa);

-- O número da conversa é definido na criação e nunca muda, por nenhum papel: misturar números numa conversa é
-- justamente o que a decisão 35 proíbe.
create or replace function proteger_numero_da_conversa() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.numero_empresa is distinct from old.numero_empresa then
    raise exception 'O número da conversa é definido na criação e não muda' using errcode = 'P0001';
  end if;
  return new;
end $$;

-- ---------------------------------------------------------------- número operacional (decisão 36)
-- Verdadeiro só quando o número é da empresa da transação, tem autorização operacional, envio habilitado e a conta
-- conectada. Mensagem em número que não está operacional é registrada, mas a IA não a processa.
-- Mesmas condições de credencial_envio, menos a credencial (a aplicação nunca a vê).
create function numero_operacional(p_phone_number_id text) returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select exists (
    select 1
      from tenant_numeros_whatsapp n
      join contas_whatsapp a on a.waba_id = n.waba_id and a.tenant_id = n.tenant_id
     where n.phone_number_id = p_phone_number_id
       and n.tenant_id = tenant_atual()
       and n.operacao_autorizada_em is not null
       and n.envio_habilitado
       and a.situacao = 'conectada')
$$;

revoke all on function numero_operacional(text) from public;
grant execute on function numero_operacional(text) to seceletesc_app;
