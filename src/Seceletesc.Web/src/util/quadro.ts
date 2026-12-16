import type { ResumoConversa } from '../api/tipos';

/**
 * Kanban de Atendimentos. QA Lote 02 (MEL-026) e QA Lote 03 (QA-12): a coluna é de **quem responde pela conversa**,
 * calculado pelo backend (`responsavel`, a partir do estado e da situação da pendência). Nenhum estado novo é criado
 * aqui: o estado real continua no card, e a interface só agrupa, na ordem que a API devolve (pendentes primeiro, da
 * espera mais antiga). Conversa que a IA não vai tratar não aparece como atendida pela secretária, mas não é
 * transferida (decisões 41 e 54) nem ganha permissão nova (o backend decide assumir e responder).
 */
export const COLUNAS_ATENDIMENTO = [
  { responsavel: 'secretaria', estado: 'Automatico', titulo: 'Secretária virtual', cor: 'ok' },
  { responsavel: 'aguardando_humano', estado: 'TransferenciaPendente', titulo: 'Aguardando atendimento humano', cor: 'atencao' },
  { responsavel: 'humano', estado: 'Humano', titulo: 'Atendimento humano', cor: 'humano' },
] as const;

export type ResponsavelColuna = (typeof COLUNAS_ATENDIMENTO)[number]['responsavel'];

/** Sem o campo (API anterior), vale a correspondência com o estado. */
function responsavelDe(c: ResumoConversa): string | undefined {
  return c.responsavel ?? COLUNAS_ATENDIMENTO.find((col) => col.estado === c.estado)?.responsavel;
}

/** Conversas por coluna, preservando a ordem da API. Valor desconhecido não ganha coluna nem some: vai para "outros". */
export function agruparPorResponsavel(conversas: ResumoConversa[]): { colunas: Record<ResponsavelColuna, ResumoConversa[]>; outros: ResumoConversa[] } {
  const colunas = { secretaria: [], aguardando_humano: [], humano: [] } as Record<ResponsavelColuna, ResumoConversa[]>;
  const outros: ResumoConversa[] = [];
  for (const c of conversas) {
    const r = responsavelDe(c);
    if (r && Object.hasOwn(colunas, r)) colunas[r as ResponsavelColuna].push(c);
    else outros.push(c);
  }
  return { colunas, outros };
}

type Cor = 'ok' | 'atencao' | 'humano' | 'sinal' | 'falha' | 'neutro';

/** Textos fixos para os códigos da situação (revisão preventiva, seguranca B1: só códigos vêm da API). */
const SITUACAO: Record<string, { texto: string; cor: Cor }> = {
  aguardando_ia: { texto: 'aguardando processamento da IA', cor: 'neutro' },
  envio_na_fila: { texto: 'resposta na fila de envio', cor: 'ok' },
  envio_incerto: { texto: 'envio incerto: conferir', cor: 'falha' },
  bloqueada: { texto: 'resposta bloqueada', cor: 'falha' },
  numero_inativo: { texto: 'número inativo: a IA não responde', cor: 'sinal' },
  anterior_liberacao: { texto: 'liberada sem resposta: a IA não responde mensagens anteriores à liberação', cor: 'atencao' },
  sem_tratamento: { texto: 'sem resposta e sem tratamento automático', cor: 'atencao' },
};

/** Situação real da pendência no card. Sem pendência, nada; código desconhecido, nada (nunca um texto inventado). */
export function situacaoDoCartao(c: ResumoConversa): { texto: string; cor: Cor } | null {
  const s = c.situacaoPendencia;
  if (!s || s === 'sem_pendencia') return null;
  if (c.estado === 'Humano' && s !== 'envio_na_fila' && s !== 'envio_incerto') return { texto: 'aguardando resposta humana', cor: 'humano' };
  if (c.estado === 'TransferenciaPendente' && s !== 'envio_na_fila' && s !== 'envio_incerto' && s !== 'numero_inativo') return null;
  return SITUACAO[s] ?? null;
}

/** Em `Automatico`, mas sem ninguém da IA cuidando: aguarda um humano sem ter sido transferida. */
export function aguardaSemTransferencia(c: ResumoConversa): boolean {
  return c.estado === 'Automatico' && c.responsavel === 'aguardando_humano';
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
