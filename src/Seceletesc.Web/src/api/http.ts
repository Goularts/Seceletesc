/** Resultado de uma chamada à API: a interface nunca autoriza, só exibe o que o backend devolveu. */
export type Resultado<T> =
  | { ok: true; status: number; dados: T }
  | { ok: false; status: number; mensagem: string; indisponivel: boolean; versaoAtual?: number };

export interface OpcoesChamada {
  metodo?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  corpo?: unknown;
  /** Rota que pode ainda não existir no servidor (backend em construção): 404 vira "indisponível neste servidor". */
  podeNaoExistir?: boolean;
  sinal?: AbortSignal;
}

export const MENSAGEM_INDISPONIVEL = 'indisponível neste servidor';

const DESCRICAO_STATUS: Record<number, string> = {
  400: 'pedido recusado pelo backend (400)',
  401: 'credencial recusada pelo backend (401)',
  403: 'recusado pelo backend: sem permissão (403)',
  404: 'recusado pelo backend: não encontrado ou fora do seu alcance (404)',
  409: 'recusado pelo backend: conflito de estado (409)',
  413: 'recusado pelo backend: corpo grande demais (413)',
  422: 'recusado pelo backend: regra não atendida (422)',
  429: 'recusado pelo backend: limite atingido (429)',
  502: 'falha no caminho interno do laboratório (502)',
};

/** Texto da recusa: o detalhe que o backend mandou (problem+json) junto com o código. */
export async function lerRecusa(resp: Response, podeNaoExistir: boolean): Promise<Extract<Resultado<never>, { ok: false }>> {
  let detalhe: string | undefined;
  let versaoAtual: number | undefined;
  try {
    const texto = await resp.text();
    if (texto) {
      const j = JSON.parse(texto) as { detail?: unknown; title?: unknown; versaoAtual?: unknown };
      if (typeof j.detail === 'string' && j.detail) detalhe = j.detail;
      else if (typeof j.title === 'string' && j.title) detalhe = j.title;
      if (typeof j.versaoAtual === 'number') versaoAtual = j.versaoAtual;
    }
  } catch {
    /* corpo vazio ou não JSON: fica só o código */
  }
  const indisponivel = podeNaoExistir && resp.status === 404 && !detalhe;
  const base = indisponivel ? `${MENSAGEM_INDISPONIVEL} (404)` : (DESCRICAO_STATUS[resp.status] ?? `recusado pelo backend (${resp.status})`);
  return { ok: false, status: resp.status, mensagem: detalhe ? `${base}: ${detalhe}` : base, indisponivel, versaoAtual };
}

export async function chamar<T>(url: string, cabecalhos: Record<string, string>, op: OpcoesChamada = {}): Promise<Resultado<T>> {
  const h: Record<string, string> = { Accept: 'application/json', ...cabecalhos };
  if (op.corpo !== undefined) h['Content-Type'] = 'application/json';
  let resp: Response;
  try {
    resp = await fetch(url, {
      method: op.metodo ?? 'GET',
      headers: h,
      body: op.corpo === undefined ? undefined : JSON.stringify(op.corpo),
      credentials: 'omit',
      cache: 'no-store',
      redirect: 'error',
      referrerPolicy: 'no-referrer',
      signal: op.sinal,
    });
  } catch (e) {
    if (e instanceof DOMException && e.name === 'AbortError') throw e;
    return { ok: false, status: 0, mensagem: 'servidor do laboratório inacessível', indisponivel: true };
  }
  if (!resp.ok) return lerRecusa(resp, op.podeNaoExistir ?? false);
  if (resp.status === 204) return { ok: true, status: 204, dados: undefined as T };
  const texto = await resp.text();
  try {
    return { ok: true, status: resp.status, dados: (texto ? JSON.parse(texto) : undefined) as T };
  } catch {
    return { ok: false, status: resp.status, mensagem: 'resposta do servidor fora do formato esperado', indisponivel: false };
  }
}
