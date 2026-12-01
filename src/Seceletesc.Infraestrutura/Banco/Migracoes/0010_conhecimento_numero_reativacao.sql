-- Decisões 39 a 41 (2026-11-29). Executado por seceletesc_dono. Avaliação de impacto: plano técnico, seção 4.13.
--   39. Conhecimento específico do cliente vale para a empresa, o contato e o número; não passa de um número a outro.
--   40. Mensagens recebidas com o número inativo ficam no histórico e na auditoria, mas não entram no contexto da IA
--       depois da reativação; há um marco de reativação e nada anterior a ele é processado.
--   41. O painel sinaliza as mensagens recebidas em número inativo, sem transferência, resposta nem IA.

-- ---------------------------------------------------------------- conhecimento do cliente por número (decisão 39)
-- O escopo de cliente passa a levar o número da empresa. A chave composta impede apontar para número de outra
-- empresa. Versões antigas de escopo de cliente ficam sem número (versões são imutáveis): continuam no histórico,
-- mas nunca mais são usadas (a elegibilidade exige o número da conversa). Não há dados reais.
-- A validação da chave varre a tabela sob o RLS forçado, que exige uma empresa na transação (ver 0007).
select set_config('app.tenant_id', '00000000-0000-0000-0000-000000000000', true);
alter table versoes_conhecimento
  add column escopo_numero text,
  add constraint fk_versao_escopo_numero foreign key (tenant_id, escopo_numero)
    references tenant_numeros_whatsapp (tenant_id, phone_number_id);
select set_config('app.tenant_id', '', true);

-- Número só no escopo de cliente, e sempre nele (inclusive em sugestões). Trocar o número de um conhecimento que
-- nasceu de um cliente é trocar o escopo: só o administrador (mesma regra de 0004 para cliente e atendimento).
create function proteger_escopo_numero_conhecimento() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  origem_tipo text;
  origem_numero text;
begin
  if new.escopo_tipo <> 'Cliente' and new.escopo_numero is not null then
    raise exception 'Só o escopo de cliente leva número' using errcode = 'P0001';
  end if;
  if new.escopo_tipo = 'Cliente' and new.escopo_numero is null then
    raise exception 'Conhecimento do cliente exige o número da empresa (decisão 39)' using errcode = 'P0001';
  end if;
  if new.aprovada_por is not null and papel_supervisor(new.tenant_id, new.aprovada_por) is distinct from 'Administrador' then
    select v.escopo_tipo, v.escopo_numero into origem_tipo, origem_numero
      from versoes_conhecimento v where v.item_id = new.item_id and v.versao = 1;
    if origem_tipo = 'Cliente' and new.escopo_numero is distinct from origem_numero then
      raise exception 'Ampliar ou trocar o escopo de conhecimento vindo de um cliente ou atendimento exige administrador' using errcode = 'P0001';
    end if;
  end if;
  return new;
end $$;
create trigger tg_versoes_escopo_numero before insert on versoes_conhecimento
  for each row execute function proteger_escopo_numero_conhecimento();

-- ---------------------------------------------------------------- marco de reativação (decisão 40)
-- Todo número que deixa de operar perde o envio (desligar, revogar a autorização e desconectar a conta desligam o
-- envio; decisão 37). Logo, voltar a operar é sempre ligar o envio: esse momento é o marco. Mensagem recebida antes
-- do marco não é processada pela IA, mesmo que chegue depois (webhook atrasado).
alter table tenant_numeros_whatsapp add column operacional_desde timestamptz;

create function marcar_reativacao_numero() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.envio_habilitado and not old.envio_habilitado then
    new.operacional_desde := now();
    insert into eventos_historico (tenant_id, conversa_id, tipo, dados)
    values (new.tenant_id, null, 'numero_whatsapp_reativado',
            jsonb_build_object('phone_number_id', new.phone_number_id, 'operacional_desde', new.operacional_desde));
  elsif new.operacional_desde is distinct from old.operacional_desde then
    raise exception 'O marco de reativação é definido só ao ligar o envio' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_numero_reativacao before update on tenant_numeros_whatsapp
  for each row execute function marcar_reativacao_numero();

-- A mensagem pode ser processada pela IA: número operacional (mesmas condições de numero_operacional, decisão 36)
-- e mensagem recebida a partir do marco de reativação (decisão 40).
create function numero_operacional_para(p_phone_number_id text, p_recebida_em timestamptz) returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select exists (
    select 1
      from tenant_numeros_whatsapp n
      join contas_whatsapp a on a.waba_id = n.waba_id and a.tenant_id = n.tenant_id
     where n.phone_number_id = p_phone_number_id
       and n.tenant_id = tenant_atual()
       and n.operacao_autorizada_em is not null
       and n.envio_habilitado
       and a.situacao = 'conectada'
       and (n.operacional_desde is null or p_recebida_em >= n.operacional_desde))
$$;

-- ---------------------------------------------------------------- mensagens fora de operação (decisões 40 e 41)
-- Marca, sem alterar a mensagem (mensagens são imutáveis), cada mensagem que não foi processada porque o número não
-- estava operacional ou porque é anterior ao marco de reativação. A marca tira a mensagem do contexto da IA e é o
-- que o painel sinaliza. Append-only, como o histórico.
create table mensagens_fora_de_operacao (
  tenant_id      uuid not null references tenants(id),
  mensagem_id    uuid not null,
  conversa_id    uuid not null,
  registrada_em  timestamptz not null default now(),
  primary key (tenant_id, mensagem_id),
  foreign key (tenant_id, mensagem_id) references mensagens (tenant_id, id),
  foreign key (tenant_id, conversa_id) references conversas (tenant_id, id)
);
create index ix_mensagens_fora_de_operacao_conversa on mensagens_fora_de_operacao (tenant_id, conversa_id);
alter table mensagens_fora_de_operacao enable row level security;
alter table mensagens_fora_de_operacao force row level security;
create policy mensagens_fora_de_operacao_isolamento on mensagens_fora_de_operacao
  using (tenant_id = tenant_atual()) with check (tenant_id = tenant_atual());
create trigger tg_mensagens_fora_de_operacao_imutaveis before update or delete on mensagens_fora_de_operacao
  for each row execute function bloquear_alteracao_imutavel();

-- A marca é da mesma conversa da mensagem.
create function conferir_marca_fora_de_operacao() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if not exists (select 1 from mensagens m where m.id = new.mensagem_id and m.tenant_id = new.tenant_id
                   and m.conversa_id = new.conversa_id and m.direcao = 'entrada') then
    raise exception 'A marca deve apontar para uma mensagem recebida desta conversa' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_marca_fora_de_operacao before insert on mensagens_fora_de_operacao
  for each row execute function conferir_marca_fora_de_operacao();

-- ---------------------------------------------------------------- permissões
revoke all on mensagens_fora_de_operacao from public;
revoke all on function proteger_escopo_numero_conhecimento(), marcar_reativacao_numero(), numero_operacional_para(text, timestamptz),
                       conferir_marca_fora_de_operacao()
  from public;
grant execute on function numero_operacional_para(text, timestamptz) to seceletesc_app;
grant select, insert on mensagens_fora_de_operacao to seceletesc_app;
grant select on mensagens_fora_de_operacao to seceletesc_supervisao;
-- A supervisão confere que o número do escopo de cliente é da empresa (mensagem clara antes da chave estrangeira).
grant execute on function numero_do_tenant(uuid, text) to seceletesc_supervisao;
