import type { ResumoConversa } from '../api/tipos';

/**
 * Kanban (QA Lote 02, MEL-026): as colunas são só os estados reais do backend (CF-6). O agrupamento é apenas
 * visual, sobre a listagem da API e na ordem que ela devolve (pendentes primeiro, da espera mais antiga). Nenhum
 * estado novo é criado aqui, e sinais, retomada e janela continuam como selos no card.
 */
export const COLUNAS_ATENDIMENTO = [
  { estado: 'Automatico', titulo: 'Secretária virtual', cor: 'ok' },
  { estado: 'TransferenciaPendente', titulo: 'Aguardando atendimento humano', cor: 'atencao' },
  { estado: 'Humano', titulo: 'Atendimento humano', cor: 'humano' },
] as const;

export type EstadoColuna = (typeof COLUNAS_ATENDIMENTO)[number]['estado'];

/** Conversas por coluna, preservando a ordem da API. Estado desconhecido não ganha coluna nem some: vai para "outros". */
export function agruparPorEstado(conversas: ResumoConversa[]): { colunas: Record<EstadoColuna, ResumoConversa[]>; outros: ResumoConversa[] } {
  const colunas = { Automatico: [], TransferenciaPendente: [], Humano: [] } as Record<EstadoColuna, ResumoConversa[]>;
  const outros: ResumoConversa[] = [];
  for (const c of conversas) {
    if (Object.hasOwn(colunas, c.estado)) colunas[c.estado as EstadoColuna].push(c);
    else outros.push(c);
  }
  return { colunas, outros };
}

/** Tempo desde o instante (espera da primeira mensagem pendente). Sem instante válido, nulo: nunca "0 min". */
export function tempoDesde(desde: string | null | undefined, agora: Date = new Date()): string | null {
  if (!desde) return null;
  const d = new Date(desde);
  if (Number.isNaN(d.getTime())) return null;
  const min = Math.max(0, Math.floor((agora.getTime() - d.getTime()) / 60_000));
  if (min < 1) return 'menos de 1 min';
  if (min < 60) return `${min} min`;
  const h = Math.floor(min / 60);
  if (h < 24) return min % 60 ? `${h} h ${min % 60} min` : `${h} h`;
  const dias = Math.floor(h / 24);
  return h % 24 ? `${dias} d ${h % 24} h` : `${dias} d`;
}
