-- M2: webhook e filas (decisões 32, 34e e 43 a 53). Executado por seceletesc_dono.
-- Plano: docs/desenvolvimento/marcos/m2-webhook-filas.md. Classificação dos erros da Meta:
-- docs/desenvolvimento/classificacao-erros-meta.md.

-- ---------------------------------------------------------------- ordem de chegada (decisão 49)
-- now() é o início da transação; clock_timestamp() é o instante da inserção. Mensagens e envios são inseridos com a
-- conversa travada, então o instante da inserção segue a ordem real: uma mensagem do cliente inserida depois da
-- resposta tem criada_em maior, mesmo que a transação dela tenha começado antes.
alter table mensagens alter column criada_em set default clock_timestamp();
alter table outbox alter column criada_em set default clock_timestamp();

-- Motivo enumerado do fim de um envio (o texto livre continua em "motivo"). O painel sinaliza pelo código.
alter table outbox add column motivo_codigo text check (motivo_codigo is null or motivo_codigo ~ '^[a-z_]{1,40}$');

-- ---------------------------------------------------------------- fila de envio: conversa, número e ordem
alter table fila_envio
  add column conversa_id uuid,
  add column phone_number_id text,
  add column criada_em timestamptz not null default clock_timestamp();

-- O preenchimento lê outbox e conversas de todas as empresas: o RLS forçado é suspenso só durante o update.
alter table outbox no force row level security;
alter table conversas no force row level security;
update fila_envio f set conversa_id = o.conversa_id, phone_number_id = cv.numero_empresa, criada_em = o.criada_em
  from outbox o join conversas cv on cv.id = o.conversa_id
 where o.id = f.outbox_id;
alter table outbox force row level security;
alter table conversas force row level security;
alter table fila_envio alter column conversa_id set not null;
create index ix_fila_envio_tenant on fila_envio (tenant_id, criada_em, outbox_id);
create index ix_fila_envio_conversa on fila_envio (conversa_id, criada_em, outbox_id);
create index ix_fila_envio_disponivel on fila_envio (disponivel_em);

create or replace function enfileirar_envio() returns trigger
language plpgsql security definer set search_path = public, pg_temp as $$
declare
  numero text;
begin
  -- Mesma transação da inserção no outbox: a empresa da transação é a da conversa (RLS).
  select cv.numero_empresa into numero from conversas cv where cv.id = new.conversa_id;
  insert into fila_envio (outbox_id, tenant_id, conversa_id, phone_number_id, criada_em)
  values (new.id, new.tenant_id, new.conversa_id, numero, new.criada_em);
  return new;
end $$;

-- ---------------------------------------------------------------- controle preventivo (decisão 48)
-- Pausa por escopo depois de um limite de taxa ou erro de configuração da Meta. Enquanto durar, nada do escopo é
-- submetido: as mensagens esperam na fila sem virar incertas. Escopo "app" vale para todas as empresas porque o limite
-- do código 4 é do app da plataforma. Escopo "conversa" é o par número e cliente (131056) sem guardar o telefone.
-- Sem RLS e sem acesso direto: só pelas funções abaixo.
create table pausas_envio (
  escopo         text not null check (escopo in ('app', 'waba', 'numero', 'conversa')),
  chave          text not null check (chave ~ '^[A-Za-z0-9_-]{0,64}$'),
  ate            timestamptz not null,
  nivel          int not null default 0 check (nivel between 0 and 20),
  codigo         int,
  atualizada_em  timestamptz not null default clock_timestamp(),
  primary key (escopo, chave)
);

-- Fim da pausa mais longa que vale para a conversa e o número, ou nulo.
create function envio_pausado_ate(p_conversa uuid, p_numero text) returns timestamptz
language sql stable security definer set search_path = public, pg_temp as $$
  select max(p.ate) from pausas_envio p
   where p.ate > clock_timestamp()
     and (p.escopo = 'app'
          or (p.escopo = 'conversa' and p.chave = p_conversa::text)
          or (p.escopo = 'numero' and p.chave = p_numero)
          or (p.escopo = 'waba' and p.chave = (select n.waba_id from tenant_numeros_whatsapp n where n.phone_number_id = p_numero)))
$$;

-- O trabalhador informa o escopo e o tipo (classificação no código, com a fundamentação documentada); a chave sai do
-- próprio envio, na empresa da transação: o trabalhador não escolhe o que pausa.
--   limite: espera crescente por escopo (níveis seguidos dentro de 15 minutos), com teto;
--   configuracao: 5 minutos fixos (token, permissão, conta restrita, número não registrado).
create function pausar_envio(p_outbox uuid, p_escopo text, p_tipo text, p_codigo int) returns timestamptz
language plpgsql security definer set search_path = public, pg_temp as $$
declare
  v_conversa uuid;
  v_numero text;
  v_chave text;
  v_nivel int := 0;
  v_segundos double precision;
  v_ate timestamptz;
  anterior pausas_envio;
begin
  if p_escopo not in ('app', 'waba', 'numero', 'conversa') or p_tipo not in ('limite', 'configuracao') then
    raise exception 'Escopo ou tipo de pausa inválido' using errcode = 'P0001';
  end if;
  select o.conversa_id, cv.numero_empresa into v_conversa, v_numero
    from outbox o join conversas cv on cv.id = o.conversa_id where o.id = p_outbox;
  if v_conversa is null then
    return null;
  end if;
  v_chave := case p_escopo
    when 'app' then ''
    when 'conversa' then v_conversa::text
    when 'numero' then v_numero
    else (select n.waba_id from tenant_numeros_whatsapp n where n.phone_number_id = v_numero) end;
  if v_chave is null then
    return null;
  end if;
  select * into anterior from pausas_envio where escopo = p_escopo and chave = v_chave for update;
  if anterior.escopo is not null and anterior.atualizada_em > clock_timestamp() - interval '15 minutes' then
    v_nivel := least(anterior.nivel + 1, 20);
  end if;
  v_segundos := case
    when p_tipo = 'configuracao' then 300
    when p_escopo = 'conversa' then least(power(4, v_nivel), 300)       -- 131056: a documentação sugere 4^X segundos
    when p_escopo = 'numero' then least(2 * power(2, v_nivel), 120)
    else least(60 * power(2, v_nivel), 900) end;                        -- waba (80007) e app (4)
  v_ate := clock_timestamp() + make_interval(secs => v_segundos);
  insert into pausas_envio (escopo, chave, ate, nivel, codigo, atualizada_em)
  values (p_escopo, v_chave, v_ate, v_nivel, p_codigo, clock_timestamp())
  on conflict (escopo, chave) do update
    set ate = greatest(pausas_envio.ate, excluded.ate), nivel = excluded.nivel, codigo = excluded.codigo, atualizada_em = excluded.atualizada_em;
  return v_ate;
end $$;

-- ---------------------------------------------------------------- rodízio entre empresas e ordem por conversa
create table rodizio_envio (
  tenant_id   uuid primary key,
  servida_em  timestamptz not null
);

-- Empresa servida há mais tempo primeiro (empresa nova antes de todas). Dentro dela, a mensagem mais antiga disponível,
-- sem mensagem mais antiga ainda não terminada na mesma conversa e sem pausa. Empresa sem item reservável passa a vez à
-- seguinte: nunca devolve "vazio" se houver item reservável em alguma empresa. Devolve só ids.
create or replace function reservar_envio(p_lease_segundos int) returns table (outbox_id uuid, tenant_id uuid)
language plpgsql security definer set search_path = public, pg_temp as $$
#variable_conflict use_column
declare
  empresa record;
  escolhido uuid;
begin
  if p_lease_segundos is null or p_lease_segundos not between 10 and 600 then
    return;
  end if;
  for empresa in
    select e.tenant_id as id
      from (select distinct f.tenant_id from fila_envio f where f.disponivel_em <= clock_timestamp()) e
      left join rodizio_envio r on r.tenant_id = e.tenant_id
     order by r.servida_em nulls first, e.tenant_id
  loop
    select f.outbox_id into escolhido
      from fila_envio f
     where f.tenant_id = empresa.id
       and f.disponivel_em <= clock_timestamp()
       and not exists (select 1 from fila_envio a
                        where a.conversa_id = f.conversa_id and (a.criada_em, a.outbox_id) < (f.criada_em, f.outbox_id))
       and envio_pausado_ate(f.conversa_id, f.phone_number_id) is null
     order by f.criada_em, f.outbox_id
     for update of f skip locked
     limit 1;
    if escolhido is not null then
      update fila_envio set disponivel_em = clock_timestamp() + make_interval(secs => p_lease_segundos) where fila_envio.outbox_id = escolhido;
      insert into rodizio_envio as r (tenant_id, servida_em) values (empresa.id, clock_timestamp())
        on conflict (tenant_id) do update set servida_em = excluded.servida_em;
      outbox_id := escolhido;
      tenant_id := empresa.id;
      return next;
      return;
    end if;
  end loop;
end $$;

-- Devolve à fila uma mensagem que não foi submetida à Meta:
--   nao_submetida: espera crescente pelas tentativas (5 s, 10 s, 20 s... até 5 minutos);
--   pausa: até o fim da pausa do escopo.
-- Nunca passa da validade da mensagem (o vencido é cancelado na próxima validação, com supervisão).
create function adiar_envio(p_outbox uuid, p_motivo text) returns timestamptz
language plpgsql security definer set search_path = public, pg_temp as $$
declare
  o record;
  v_ate timestamptz;
begin
  select x.id, x.tentativas, x.expira_em, x.conversa_id, cv.numero_empresa into o
    from outbox x join conversas cv on cv.id = x.conversa_id where x.id = p_outbox and x.status = 'pendente';
  if o.id is null then
    raise exception 'Só mensagem pendente desta empresa volta à fila' using errcode = 'P0001';
  end if;
  if p_motivo = 'nao_submetida' then
    v_ate := clock_timestamp() + make_interval(secs => least(5 * power(2, greatest(o.tentativas - 1, 0)), 300));
  elsif p_motivo = 'pausa' then
    v_ate := coalesce(envio_pausado_ate(o.conversa_id, o.numero_empresa), clock_timestamp());
  else
    raise exception 'Motivo de adiamento inválido' using errcode = 'P0001';
  end if;
  v_ate := least(v_ate, greatest(o.expira_em, clock_timestamp()));
  update fila_envio set disponivel_em = v_ate where outbox_id = p_outbox;
  return v_ate;
end $$;

-- ---------------------------------------------------------------- situação do número no envio (decisões 36, 45 a 47)
-- Na validação do envio, com a conversa travada: o número da conversa opera agora? A mensagem é anterior ao marco de
-- reativação? O escopo está pausado? Mesmas condições de credencial_envio.
create function situacao_envio_conversa(p_conversa uuid, p_criada_em timestamptz) returns text
language plpgsql stable security definer set search_path = public, pg_temp as $$
declare
  v_numero text;
  v_desde timestamptz;
begin
  select cv.numero_empresa into v_numero from conversas cv where cv.id = p_conversa;
  if v_numero is null then
    return 'sem_numero';
  end if;
  select n.operacional_desde into v_desde
    from tenant_numeros_whatsapp n
    join contas_whatsapp a on a.waba_id = n.waba_id and a.tenant_id = n.tenant_id
   where n.phone_number_id = v_numero and n.tenant_id = tenant_atual()
     and n.operacao_autorizada_em is not null and n.envio_habilitado and a.situacao = 'conectada';
  if not found then
    return 'numero_inativo';
  end if;
  if v_desde is not null and p_criada_em < v_desde then
    return 'anterior_a_reativacao';
  end if;
  if envio_pausado_ate(p_conversa, v_numero) is not null then
    return 'pausado';
  end if;
  return 'liberado';
end $$;

-- ---------------------------------------------------------------- credencial no envio, sem janela (decisão 47)
-- Reconfere as três etapas e o marco de reativação e trava número, conta e credencial em modo compartilhado. O gateway
-- faz a chamada HTTP dentro desta mesma transação: desligar o envio, revogar a autorização, desconectar a conta ou
-- trocar a credencial esperam o envio em curso terminar, e depois de confirmados nenhum envio começa com a situação
-- antiga. Volátil porque trava linhas.
drop function credencial_envio(text);
create function credencial_envio(p_phone_number_id text, p_criada_em timestamptz) returns table (waba_id text, token_cifrado bytea, chave_id text)
language sql volatile security definer set search_path = public, pg_temp as $$
  select k.waba_id, k.token_cifrado, k.chave_id
    from tenant_numeros_whatsapp n
    join contas_whatsapp a on a.waba_id = n.waba_id and a.tenant_id = n.tenant_id
    join credenciais_whatsapp k on k.waba_id = a.waba_id and k.tenant_id = a.tenant_id and k.revogada_em is null
   where n.phone_number_id = p_phone_number_id
     and n.tenant_id = tenant_atual()
     and n.operacao_autorizada_em is not null
     and n.envio_habilitado
     and a.situacao = 'conectada'
     and (n.operacional_desde is null or p_criada_em >= n.operacional_desde)
     -- Pausa criada por outro trabalhador depois da validação: não submete (revisão final da M2, S-B4).
     and envio_pausado_ate(null, n.phone_number_id) is null
     for share of n, a, k
$$;

-- ---------------------------------------------------------------- margem do marco de reativação (decisão 44)
-- O horário da mensagem vem da Meta em segundos inteiros (truncado: só antecipa a mensagem, o que é conservador) e o
-- relógio da Meta pode estar adiantado em relação ao do banco. Só é processável a mensagem claramente posterior ao
-- marco: operacional_desde + 2 s. Antes disso, é ambígua: registrada e sinalizada, sem IA. A margem só aumenta o que
-- fica sinalizado. Limite residual: se o relógio da Meta estiver adiantado mais de 2 s em relação ao banco, uma
-- mensagem anterior ao marco poderia ser processada; não há garantia documentada desse limite.
create function margem_reativacao() returns interval
language sql immutable as $$ select interval '2 seconds' $$;

create or replace function numero_operacional_para(p_phone_number_id text, p_recebida_em timestamptz) returns boolean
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
       and (n.operacional_desde is null or p_recebida_em >= n.operacional_desde + margem_reativacao()))
$$;

-- Marco de reativação do número da conversa (decisões 40 e 47). A IA lê antes e depois da geração: se mudou, o número
-- foi pausado e religado durante a geração, e o rascunho é descartado (revisão final da M2, G-B1). O contexto da IA
-- também exclui os envios pendentes anteriores ao marco, que serão cancelados (S-B5).
create function marco_reativacao_conversa(p_conversa uuid) returns timestamptz
language sql stable security definer set search_path = public, pg_temp as $$
  select n.operacional_desde
    from conversas cv join tenant_numeros_whatsapp n on n.phone_number_id = cv.numero_empresa and n.tenant_id = cv.tenant_id
   where cv.id = p_conversa
$$;

-- Motivo da marca, para a auditoria: número inativo, anterior ao marco, ou dentro da margem (ambígua).
create function motivo_fora_de_operacao(p_conversa uuid, p_recebida_em timestamptz) returns text
language sql stable security definer set search_path = public, pg_temp as $$
  select case
    when n.phone_number_id is null or not (n.operacao_autorizada_em is not null and n.envio_habilitado and a.situacao = 'conectada') then 'numero_inativo'
    when n.operacional_desde is not null and p_recebida_em >= n.operacional_desde then 'ambigua_reativacao'
    else 'anterior_a_reativacao' end
    from conversas cv
    left join tenant_numeros_whatsapp n on n.phone_number_id = cv.numero_empresa and n.tenant_id = cv.tenant_id
    left join contas_whatsapp a on a.waba_id = n.waba_id and a.tenant_id = n.tenant_id
   where cv.id = p_conversa
$$;

-- ---------------------------------------------------------------- visto compartilhado (decisões 43 e 52)
-- Uma visualização por mensagem sinalizada, para todos. Autoria e horário do banco. Só quem pode ver o conteúdo da
-- conversa marca: supervisor ou administrador, ou o atendente a quem a conversa está atribuída. Não muda estado,
-- atribuição nem pendência de retomada. Append-only.
create table visualizacoes_sinal (
  tenant_id    uuid not null references tenants(id),
  mensagem_id  uuid not null,
  conversa_id  uuid not null,
  usuario_id   uuid not null,
  vista_em     timestamptz not null default now(),
  primary key (tenant_id, mensagem_id),
  foreign key (tenant_id, mensagem_id) references mensagens_fora_de_operacao (tenant_id, mensagem_id),
  foreign key (tenant_id, conversa_id) references conversas (tenant_id, id),
  foreign key (tenant_id, usuario_id) references usuarios_supervisao (tenant_id, id)
);
alter table visualizacoes_sinal enable row level security;
alter table visualizacoes_sinal force row level security;
-- Leitura na supervisão (decisão 24): supervisor e administrador, ou o atendente a quem a conversa está atribuída.
create policy visualizacoes_sinal_isolamento on visualizacoes_sinal
  using (tenant_id = tenant_atual()
         and (not pg_has_role(current_user, 'seceletesc_supervisao', 'member')
              or papel_supervisor(tenant_id, usuario_autenticado()) in ('Supervisor', 'Administrador')
              or exists (select 1 from conversas cv where cv.id = conversa_id and cv.atribuida_a = usuario_autenticado())))
  with check (tenant_id = tenant_atual());
create trigger tg_visualizacoes_sinal_imutaveis before update or delete on visualizacoes_sinal
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_visualizacoes_sinal_sem_truncate before truncate on visualizacoes_sinal
  for each statement execute function bloquear_alteracao_imutavel();

create function conferir_visualizacao_sinal() returns trigger
language plpgsql set search_path = public, pg_temp as $$
declare
  papel text;
begin
  if usuario_autenticado() is null or new.usuario_id is distinct from usuario_autenticado() then
    raise exception 'Visto só pelo usuário autenticado na transação' using errcode = 'P0001';
  end if;
  new.vista_em := now();
  if not exists (select 1 from mensagens_fora_de_operacao f
                  where f.tenant_id = new.tenant_id and f.mensagem_id = new.mensagem_id and f.conversa_id = new.conversa_id) then
    raise exception 'Só mensagem sinalizada desta conversa é marcada como vista' using errcode = 'P0001';
  end if;
  papel := papel_supervisor(new.tenant_id, new.usuario_id);
  if papel is null
     or (papel not in ('Supervisor', 'Administrador')
         and not exists (select 1 from conversas cv where cv.id = new.conversa_id and cv.atribuida_a = new.usuario_id)) then
    raise exception 'Só quem pode ver o conteúdo da conversa marca como visto' using errcode = 'P0001';
  end if;
  return new;
end $$;
create trigger tg_visualizacao_sinal before insert on visualizacoes_sinal
  for each row execute function conferir_visualizacao_sinal();

-- ---------------------------------------------------------------- ocorrências da conta, na empresa (decisões 50 e 51)
-- Eventos da conta (account_update, phone_number_quality_update, account_alerts) e eventos de cliente que não entraram
-- na conversa por erro de dado. Só valores enumerados da Meta (formato A-Z0-9_), sem texto livre, telefone de
-- cliente, wamid nem nome. Idempotente pela chave (HMAC do evento). Leitura na supervisão: só o administrador.
create table ocorrencias_whatsapp (
  id               uuid primary key default gen_random_uuid(),
  tenant_id        uuid not null references tenants(id),
  origem           text not null check (origem in ('conta', 'cliente_nao_registrado')),
  waba_id          text check (waba_id is null or waba_id ~ '^[A-Za-z0-9_-]{1,64}$'),
  phone_number_id  text check (phone_number_id is null or phone_number_id ~ '^[A-Za-z0-9_-]{1,64}$'),
  campo            text not null check (campo ~ '^[a-z_]{1,60}$'),
  evento           text not null check (evento ~ '^[A-Z0-9_]{1,60}$'),
  detalhe          text check (detalhe is null or detalhe ~ '^[A-Z0-9_]{1,60}$'),
  recebida_em      timestamptz not null default now(),
  chave            text not null check (chave ~ '^[a-f0-9]{64}$'),
  unique (tenant_id, chave)
);
create index ix_ocorrencias_whatsapp on ocorrencias_whatsapp (tenant_id, recebida_em desc);
alter table ocorrencias_whatsapp enable row level security;
alter table ocorrencias_whatsapp force row level security;
create policy ocorrencias_whatsapp_isolamento on ocorrencias_whatsapp
  using (tenant_id = tenant_atual()
         and (not pg_has_role(current_user, 'seceletesc_supervisao', 'member')
              or papel_supervisor(tenant_id, usuario_autenticado()) = 'Administrador'))
  with check (tenant_id = tenant_atual());
create trigger tg_ocorrencias_whatsapp_imutaveis before update or delete on ocorrencias_whatsapp
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_ocorrencias_whatsapp_sem_truncate before truncate on ocorrencias_whatsapp
  for each statement execute function bloquear_alteracao_imutavel();

-- Empresa da WABA, pelos números cadastrados (tabela sem dado sensível, como resolver_tenant_por_phone_number_id).
-- WABA sem número cadastrado não tem associação comprovada: o evento fica na plataforma.
create function resolver_tenant_por_waba(p_waba_id text) returns uuid
language sql stable security definer set search_path = public, pg_temp as $$
  select case when count(distinct n.tenant_id) = 1 then min(n.tenant_id::text)::uuid end
    from tenant_numeros_whatsapp n where n.waba_id = p_waba_id
$$;

-- WABA do número cadastrado (para conferir a divergência com o entry.id; nada de outra empresa sai daqui).
create function waba_do_numero(p_phone_number_id text) returns text
language sql stable security definer set search_path = public, pg_temp as $$
  select n.waba_id from tenant_numeros_whatsapp n where n.phone_number_id = p_phone_number_id
$$;

-- ---------------------------------------------------------------- eventos recusados, na plataforma
-- Sem empresa e sem RLS. Nenhum papel da aplicação lê: só o dono (comando de operação). Só metadados: campo, tipo,
-- identificador da Meta (número ou WABA, nunca o telefone do cliente), motivo enumerado, horário e HMAC.
create table eventos_webhook_recusados (
  id             uuid primary key default gen_random_uuid(),
  campo          text check (campo is null or campo ~ '^[a-z_]{1,60}$'),
  tipo           text check (tipo is null or tipo ~ '^[a-z_]{1,30}$'),
  identificador  text check (identificador is null or identificador ~ '^[A-Za-z0-9_-]{1,64}$'),
  motivo         text not null check (motivo in ('numero_desconhecido', 'waba_desconhecida', 'carga_invalida', 'campo_nao_suportado', 'divergencia_waba')),
  recebido_em    timestamptz not null default now(),
  chave          text not null unique check (chave ~ '^[a-f0-9]{64}$')
);
create trigger tg_eventos_recusados_imutaveis before update or delete on eventos_webhook_recusados
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_eventos_recusados_sem_truncate before truncate on eventos_webhook_recusados
  for each statement execute function bloquear_alteracao_imutavel();

create function registrar_evento_recusado(p_campo text, p_tipo text, p_identificador text, p_motivo text, p_chave text) returns boolean
language plpgsql security definer set search_path = public, pg_temp as $$
begin
  insert into eventos_webhook_recusados (campo, tipo, identificador, motivo, chave)
  values (p_campo, p_tipo, p_identificador, p_motivo, p_chave)
  on conflict (chave) do nothing;
  return found;
end $$;

-- ---------------------------------------------------------------- permissões
revoke all on pausas_envio, rodizio_envio, visualizacoes_sinal, ocorrencias_whatsapp, eventos_webhook_recusados from public;
revoke all on function envio_pausado_ate(uuid, text), pausar_envio(uuid, text, text, int), adiar_envio(uuid, text),
                       situacao_envio_conversa(uuid, timestamptz), credencial_envio(text, timestamptz), margem_reativacao(),
                       motivo_fora_de_operacao(uuid, timestamptz), conferir_visualizacao_sinal(), resolver_tenant_por_waba(text),
                       waba_do_numero(text), registrar_evento_recusado(text, text, text, text, text), marco_reativacao_conversa(uuid)
  from public;

-- Trabalhador de envio.
grant execute on function pausar_envio(uuid, text, text, int), adiar_envio(uuid, text), situacao_envio_conversa(uuid, timestamptz),
                          credencial_envio(text, timestamptz) to seceletesc_worker;
grant update (motivo_codigo) on outbox to seceletesc_worker;
-- Resposta desatualizada (decisão 49): a validação do envio confere se há mensagem nova do cliente, sem as sinalizadas.
grant select on mensagens_fora_de_operacao to seceletesc_worker;

-- Aplicação (webhook e trabalhador da IA).
grant execute on function motivo_fora_de_operacao(uuid, timestamptz), margem_reativacao(), marco_reativacao_conversa(uuid), resolver_tenant_por_waba(text),
                          waba_do_numero(text), registrar_evento_recusado(text, text, text, text, text) to seceletesc_app;
grant insert on ocorrencias_whatsapp to seceletesc_app;

-- Supervisão.
grant select, insert on visualizacoes_sinal to seceletesc_supervisao;
grant select on ocorrencias_whatsapp to seceletesc_supervisao;
