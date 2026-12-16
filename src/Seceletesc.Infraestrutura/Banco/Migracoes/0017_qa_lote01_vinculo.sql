-- QA Lote 01, revisão final (seguranca 3): o vínculo do item ao catálogo só é gravado na transição da aprovação
-- (mudança da versão vigente com status Aprovado), nunca num UPDATE solto de um item já aprovado. A 0016 já foi
-- aplicada no laboratório; por isso a correção vem nesta migração. A correspondência entre o nome do item e a chave do
-- catálogo continua conferida no C# (NomeAssunto.Chave), que é a mesma função do validador.
create or replace function proteger_assunto_do_item() returns trigger
language plpgsql set search_path = public, pg_temp as $$
begin
  if new.assunto_id is distinct from old.assunto_id then
    if old.assunto_id is not null or new.assunto_id is null or new.status <> 'Aprovado'
       or new.versao_vigente is not distinct from old.versao_vigente then
      raise exception 'O assunto do conhecimento só é vinculado uma vez, na aprovação' using errcode = 'P0001';
    end if;
  end if;
  return new;
end $$;
