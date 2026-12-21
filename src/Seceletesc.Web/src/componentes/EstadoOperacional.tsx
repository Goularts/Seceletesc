import type { EstadoOperacional } from '../api/tipos';
import { Selo } from './base';

/**
 * Estado operacional (QA Lote 05, QA-22, MEL-083): uma fonte só para Políticas, Conhecimento e Agrupamento. O backend
 * calcula as três dimensões (EstadoOperacional no domínio); aqui só há texto e cor, sempre com rótulo escrito:
 * verde = vale (com a condição dita), amarelo = pendente, vermelho = bloqueado (com o motivo), cinza = neutro.
 * "Aprovado" é o estado do conhecimento; "Em uso pela IA" é outra dimensão e nunca se confunde com ele.
 */

type Cor = 'ok' | 'atencao' | 'falha' | 'neutro';

export const TEXTO_CONHECIMENTO: Record<string, { texto: string; cor: Cor }> = {
  em_revisao: { texto: 'em revisão', cor: 'atencao' },
  aprovado: { texto: 'aprovado', cor: 'ok' },
  rejeitado: { texto: 'rejeitado', cor: 'falha' },
  revogado: { texto: 'revogado', cor: 'falha' },
  expirado: { texto: 'expirado', cor: 'falha' },
  sem_conhecimento: { texto: 'sem conhecimento aprovado', cor: 'neutro' },
  misto: { texto: 'situações diferentes', cor: 'neutro' },
};

export const TEXTO_AUTONOMIA: Record<string, { texto: string; cor: Cor; ajuda?: string }> = {
  ia_autorizada: { texto: 'IA autorizada pela política', cor: 'ok' },
  aguardando_autorizacao: {
    texto: 'Aguardando autorização da IA', cor: 'atencao',
    ajuda: 'O conhecimento está aprovado, mas o assunto não está entre os que a IA responde sozinha. A autorização é do administrador, na política.',
  },
  exige_humano: { texto: 'exige atendimento humano', cor: 'neutro' },
  fora_dos_autorizados: { texto: 'fora dos assuntos autorizados', cor: 'neutro' },
  misto: { texto: 'autorizações diferentes', cor: 'neutro' },
};

/** "Em uso" diz a condição (revisão preventiva do lote 05, segurança M5): não promete mais do que o backend garante. */
export const TEXTO_USO: Record<string, { texto: string; cor: Cor; condicao?: string }> = {
  em_uso: { texto: 'Em uso pela IA', cor: 'ok', condicao: 'nas conversas do escopo, com o número ativo; o backend confere a cada resposta' },
  nao_usado: { texto: 'Não usado pela IA', cor: 'falha' },
  so_consulta_humana: { texto: 'Só consulta humana', cor: 'neutro', condicao: 'não vai ao cliente pela IA (INT e RES, ou assunto que exige humano)' },
  misto: { texto: 'Uso varia por registro', cor: 'neutro' },
};

/** Motivos calculados pelo backend. */
export const TEXTO_MOTIVO: Record<string, string> = {
  aguarda_aprovacao: 'ainda não aprovado',
  fora_de_uso: 'arquivado (rejeitado ou revogado)',
  assunto_nao_autonomo: 'o assunto não está entre os que a IA responde sozinha',
  assunto_exige_humano: 'o assunto exige atendimento humano',
  classificacao_nao_permitida: 'a classificação não é liberada para resposta automática',
  conhecimento_de_cliente_minimizado: 'conhecimento de cliente não é enviado à IA',
  expirado: 'a validade venceu',
  sem_validade: 'falta validade (obrigatória fora de Público)',
  validade_acima_da_politica: 'a validade passa do prazo máximo da política',
  precisa_reavaliacao: 'precisa reavaliação',
  escopo_proposta: 'escopo de proposta não é usado (decisão 18)',
  cliente_sem_numero: 'escopo de cliente sem o número de atendimento (decisão 39)',
  situacoes_diferentes: 'os registros deste grupo têm situações diferentes; veja cada um abaixo',
  sem_conhecimento_aprovado: 'não há conhecimento aprovado visível para você neste assunto',
};

export function textoMotivos(motivos: readonly string[]): string {
  return motivos.map((m) => TEXTO_MOTIVO[m] ?? m).join('; ');
}

/** As três dimensões, cada uma com o nome da dimensão escrito. `compacto`: sem os motivos por extenso. */
export function SelosEstado({ estado, compacto }: { estado: EstadoOperacional | null | undefined; compacto?: boolean }) {
  if (!estado) return <span className="nota">estado indisponível</span>;
  const c = TEXTO_CONHECIMENTO[estado.conhecimento] ?? { texto: estado.conhecimento, cor: 'neutro' as Cor };
  const a = TEXTO_AUTONOMIA[estado.autonomia] ?? { texto: estado.autonomia, cor: 'neutro' as Cor };
  const u = TEXTO_USO[estado.uso] ?? { texto: estado.uso, cor: 'neutro' as Cor };
  return (
    <span className="selos-estado" data-testid="selos-estado">
      <Selo cor={c.cor}>Conhecimento: {c.texto}</Selo>{' '}
      <span title={a.ajuda}><Selo cor={a.cor}>{a.texto}</Selo></span>{' '}
      <Selo cor={u.cor}>{u.texto}</Selo>
      {!compacto && u.condicao && <span className="nota"> {u.condicao}</span>}
      {!compacto && estado.motivos.length > 0 && <span className="nota"> Motivo: {textoMotivos(estado.motivos)}.</span>}
      {!compacto && estado.autonomia === 'aguardando_autorizacao' && <span className="nota"> {a.ajuda}</span>}
    </span>
  );
}

/** Um selo só, para listas densas (etiquetas): o uso e, se pendente, a autorização. */
export function SeloUso({ estado }: { estado: EstadoOperacional | null | undefined }) {
  if (!estado) return null;
  if (estado.autonomia === 'aguardando_autorizacao') {
    return <span title={TEXTO_AUTONOMIA.aguardando_autorizacao.ajuda}><Selo cor="atencao">Aguardando autorização da IA</Selo></span>;
  }
  // Sem conhecimento aprovado não há o que usar: é ausência (cinza), não bloqueio (vermelho).
  if (estado.conhecimento === 'sem_conhecimento' && estado.uso === 'nao_usado') {
    return <span title={textoMotivos(estado.motivos)}><Selo cor="neutro">Sem conhecimento aprovado</Selo></span>;
  }
  const u = TEXTO_USO[estado.uso] ?? { texto: estado.uso, cor: 'neutro' as Cor };
  const motivo = estado.motivos.length > 0 ? textoMotivos(estado.motivos) : u.condicao;
  return <span title={motivo}><Selo cor={u.cor}>{u.texto}</Selo></span>;
}
