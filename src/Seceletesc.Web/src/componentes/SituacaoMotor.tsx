import { useCallback } from 'react';
import { useApp, useRecurso } from '../contexto';
import { Mono, Selo, TextoExterno } from './base';

/**
 * Situação do motor de IA (critério A8): disponível ou indisponível, com o motivo. Motor indisponível não troca de
 * motor: as mensagens vão para a supervisão (decisão 67).
 */
export function SituacaoMotor() {
  const { api } = useApp();
  const s = useRecurso(useCallback(() => api.situacaoMotor(), [api]), 30000).dados;
  if (!s) return <span className="nota">motor: verificando…</span>;
  return (
    <span className="situacao-motor">
      motor <TextoExterno texto={s.provedor} />{' '}
      {s.disponivel ? <Selo cor="ok">disponível</Selo> : <Selo cor="sinal">indisponível</Selo>}{' '}
      {!s.disponivel && <span className="nota"><TextoExterno texto={s.descricao} />; as mensagens vão para a supervisão</span>}
      {s.modelo && <> <Mono><TextoExterno texto={s.modelo} /></Mono></>}
    </span>
  );
}
