-- QA-01 e QA-02 da F5 (2026-12-08). Só acréscimos: nenhum dado existente muda.
--
-- 1. Apelido do cliente (decisão 58): rótulo editável por contato da empresa, sem alterar a identidade técnica
--    (clientes.wa_id), a empresa nem o vínculo com as conversas. Append-only: cada mudança ou remoção (apelido nulo)
--    é uma linha nova; o vigente é o de maior id. Só o papel da supervisão lê e grava: o app e o worker não têm acesso,
--    então o apelido nunca chega ao motor de IA nem às mensagens ao cliente.
create table apelidos_cliente (
  id            bigint generated always as identity primary key,
  tenant_id     uuid not null references tenants(id),
  cliente_id    uuid not null,
  apelido       text,
  definido_por  uuid not null,
  definido_em   timestamptz not null default now(),
  foreign key (tenant_id, cliente_id) references clientes (tenant_id, id),
  foreign key (tenant_id, definido_por) references usuarios_supervisao (tenant_id, id),
  -- 1 a 60 caracteres já normalizados, sem controle nem bidi (o backend também confere, inclusive dado protegido).
  check (apelido is null or (char_length(apelido) between 1 and 60
         and apelido = btrim(apelido)
         and apelido !~ '[\x00-\x1f\x7f-\x9f​-‏‪-‮⁦-⁩﻿]'
         -- telefone escrito de qualquer jeito: no máximo 6 dígitos no total (revisão final do QA)
         and char_length(regexp_replace(apelido, '[^0-9]', '', 'g')) < 7))
);
create index ix_apelidos_cliente_vigente on apelidos_cliente (tenant_id, cliente_id, id desc);

alter table apelidos_cliente enable row level security;
alter table apelidos_cliente force row level security;

-- Quem pode ver o apelido: supervisor e administrador, ou o atendente com conversa daquele cliente atribuída a ele
-- (menor privilégio, decisões 24, 27 e 58). Mesma regra no gatilho de gravação.
create function pode_ver_cliente(p_tenant uuid, p_cliente uuid, p_usuario uuid) returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select p_usuario is not null and p_tenant = tenant_atual()
     and (papel_supervisor(p_tenant, p_usuario) in ('Supervisor', 'Administrador')
          or (papel_supervisor(p_tenant, p_usuario) = 'Atendente'
              and exists (select 1 from conversas cv
                           where cv.tenant_id = p_tenant and cv.cliente_id = p_cliente and cv.atribuida_a = p_usuario)))
$$;
revoke all on function pode_ver_cliente(uuid, uuid, uuid) from public;
grant execute on function pode_ver_cliente(uuid, uuid, uuid) to seceletesc_supervisao;

create policy apelidos_cliente_isolamento on apelidos_cliente
  using (tenant_id = tenant_atual() and pode_ver_cliente(tenant_id, cliente_id, usuario_autenticado()))
  with check (tenant_id = tenant_atual());

create trigger tg_apelidos_cliente_imutaveis before update or delete on apelidos_cliente
  for each row execute function bloquear_alteracao_imutavel();
create trigger tg_apelidos_cliente_sem_truncate before truncate on apelidos_cliente
  for each statement execute function bloquear_alteracao_imutavel();

-- Autoria e horário do banco; atendente não sobrescreve apelido definido por outra pessoa.
create function conferir_apelido_cliente() returns trigger
language plpgsql security definer set search_path = public, pg_temp as $$
declare
  papel text;
  anterior uuid;
begin
  if usuario_autenticado() is null or new.definido_por is distinct from usuario_autenticado() then
    raise exception 'Apelido só pelo usuário autenticado na transação' using errcode = 'P0001';
  end if;
  new.definido_em := now();
  if not pode_ver_cliente(new.tenant_id, new.cliente_id, new.definido_por) then
    raise exception 'Só quem pode ver a conversa do cliente define o apelido' using errcode = 'P0001';
  end if;
  papel := papel_supervisor(new.tenant_id, new.definido_por);
  -- Serializa as gravações do mesmo contato (revisão final do QA, seguranca 3): sem isso, dois inserts simultâneos
  -- liam o mesmo "anterior" e um atendente podia sobrescrever o apelido de outra pessoa.
  perform pg_advisory_xact_lock(hashtextextended('apelido:' || new.tenant_id::text || ':' || new.cliente_id::text, 0));
  if papel = 'Atendente' then
    select a.definido_por into anterior from apelidos_cliente a
     where a.tenant_id = new.tenant_id and a.cliente_id = new.cliente_id
     order by a.id desc limit 1;
    if anterior is not null and anterior <> new.definido_por then
      raise exception 'Atendente não altera apelido definido por outra pessoa' using errcode = 'P0001';
    end if;
  end if;
  return new;
end $$;
create trigger tg_apelido_cliente before insert on apelidos_cliente
  for each row execute function conferir_apelido_cliente();

revoke all on apelidos_cliente from public;
grant select, insert on apelidos_cliente to seceletesc_supervisao;

-- 2. Nome de um usuário da supervisão da MESMA empresa (QA-02: autores e aprovadores do conhecimento). A empresa vem
--    da transação autenticada, nunca de parâmetro; sem usuário autenticado, nulo. Só o nome: nunca chave, papel ou estado.
create function nome_usuario_supervisao(p_usuario uuid) returns text
language sql stable security definer set search_path = public, pg_temp as $$
  select u.nome from usuarios_supervisao u
   where u.id = p_usuario and u.tenant_id = tenant_atual() and usuario_autenticado() is not null
$$;
revoke all on function nome_usuario_supervisao(uuid) from public;
grant execute on function nome_usuario_supervisao(uuid) to seceletesc_supervisao;
