import type { Aviso } from '../api/tipos';
import { ehGuid } from '../util/texto';

export interface AvisoRecebido extends Aviso {
  seq: number;
  recebidoEm: number;
}

/**
 * O aviso só diz que algo mudou (contrato): a interface não confia nele. Aqui ele é só validado na forma; o que se
 * mostra depois vem de uma releitura pela API autorizada. Id que não é GUID é descartado (nunca vira link).
 */
export function validarAviso(x: unknown): Aviso | null {
  if (!x || typeof x !== 'object') return null;
  const o = x as Record<string, unknown>;
  if (typeof o.tipo !== 'string' || !/^[a-z_-]{1,40}$/.test(o.tipo)) return null;
  if (typeof o.evento !== 'string' || !/^[\w.:-]{1,80}$/.test(o.evento)) return null;
  const conversaId = ehGuid(o.conversaId) ? o.conversaId.toLowerCase() : null;
  const em = typeof o.em === 'string' && !Number.isNaN(new Date(o.em).getTime()) ? o.em : new Date().toISOString();
  return { tipo: o.tipo, evento: o.evento, conversaId, em };
}

export interface GrupoAvisos {
  chave: string;
  tipo: string;
  conversaId: string | null;
  eventos: string[];
  total: number;
  primeiroEm: number;
}

/** Agrupa avisos por conversa e tipo numa janela (3 s por padrão) e emite um grupo por chave ao fim dela. */
export class AgrupadorAvisos {
  readonly #grupos = new Map<string, GrupoAvisos>();
  readonly #timers = new Map<string, ReturnType<typeof setTimeout>>();
  readonly #janelaMs: number;
  readonly #emitir: (g: GrupoAvisos) => void;
  readonly #agora: () => number;

  constructor(emitir: (g: GrupoAvisos) => void, janelaMs = 3000, agora: () => number = Date.now) {
    this.#emitir = emitir;
    this.#janelaMs = janelaMs;
    this.#agora = agora;
  }

  adicionar(a: Aviso): void {
    const chave = `${a.conversaId ?? '-'}|${a.tipo}`;
    const g = this.#grupos.get(chave);
    if (g) {
      g.total++;
      if (!g.eventos.includes(a.evento)) g.eventos.push(a.evento);
      return;
    }
    this.#grupos.set(chave, { chave, tipo: a.tipo, conversaId: a.conversaId, eventos: [a.evento], total: 1, primeiroEm: this.#agora() });
    this.#timers.set(chave, setTimeout(() => this.#fechar(chave), this.#janelaMs));
  }

  #fechar(chave: string): void {
    const g = this.#grupos.get(chave);
    this.#grupos.delete(chave);
    this.#timers.delete(chave);
    if (g) this.#emitir(g);
  }

  descartar(): void {
    for (const t of this.#timers.values()) clearTimeout(t);
    this.#timers.clear();
    this.#grupos.clear();
  }
}

/** Para onde o toast leva: a API autoriza de novo ao abrir. */
export function destinoDoGrupo(g: Pick<GrupoAvisos, 'tipo' | 'conversaId'>): { tela: 'atendimentos' | 'supervisao' | 'conhecimento' | 'disparador' | 'eventos'; id: string | null } {
  if (g.conversaId && ehGuid(g.conversaId)) return { tela: 'atendimentos', id: g.conversaId };
  switch (g.tipo) {
    case 'fila':
    case 'conta':
    case 'empresa':
      return { tela: 'supervisao', id: null };
    case 'conhecimento':
      return { tela: 'conhecimento', id: null };
    case 'execucao':
      return { tela: 'disparador', id: null };
    default:
      return { tela: 'eventos', id: null };
  }
}

const EVENTOS: Record<string, string> = {
  resposta_aprovada: 'resposta aprovada pelo validador',
  resposta_bloqueada: 'resposta bloqueada pelo validador',
  transferencia_iniciada: 'transferência para humano',
  mensagem_recebida: 'mensagem recebida',
  mensagem_enviada: 'mensagem enviada',
  fila: 'a fila mudou',
};

export function descreverEvento(e: string): string {
  return EVENTOS[e] ?? e.replace(/_/g, ' ');
}
