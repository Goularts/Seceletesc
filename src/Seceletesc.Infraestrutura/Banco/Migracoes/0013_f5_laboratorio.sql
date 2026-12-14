-- F5 (Laboratório de Atendimento): mudanças mínimas e neutras para produção.
--
-- 1. Índice para o vigia de mudanças do tempo real: varre eventos_historico por empresa a partir do último id visto.
--    Leitura sob RLS, como qualquer consulta da empresa.
create index if not exists ix_eventos_historico_tenant_id on eventos_historico (tenant_id, id);

-- 2. Identificadores fictícios do laboratório (decisão 55): "lab-" ao lado do "demo-" já aceito. Formato fechado
--    (hexadecimal), que nunca colide com um identificador numérico da Meta. Nada exclusivo do laboratório (marcador,
--    funções de conferência) entra aqui: fica no esquema "laboratorio", criado só no banco do laboratório pela ferramenta.
alter table contas_whatsapp drop constraint if exists contas_whatsapp_waba_id_check;
alter table contas_whatsapp add constraint contas_whatsapp_waba_id_check
  check (waba_id ~ '^(\d{5,30}|demo-[a-f0-9]{4,32}|lab-[a-f0-9]{4,32})$');
