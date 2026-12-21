/**
 * Janelas de cliente simulado abertas nesta aba. Ficam no sessionStorage (por perfil): fechar e reabrir não perde o
 * histórico, porque a caixa vem do servidor pelo token da sessão de cliente.
 */
export interface JanelaSalva {
  local: string;
  token: string;
  numero: string;
  waId: string;
  expiraEm: string;
  x: number;
  y: number;
  z: number;
  minimizada: boolean;
  fechada: boolean;
}

const prefixo = 'seceletesc.lab.janelas.';

function validar(j: unknown): j is JanelaSalva {
  if (!j || typeof j !== 'object') return false;
  const o = j as Record<string, unknown>;
  return typeof o.local === 'string' && typeof o.token === 'string' && typeof o.numero === 'string' && typeof o.waId === 'string'
    && typeof o.x === 'number' && typeof o.y === 'number';
}

export function lerJanelas(usuario: string): JanelaSalva[] {
  try {
    const v = JSON.parse(sessionStorage.getItem(prefixo + usuario) ?? '[]') as unknown;
    return Array.isArray(v) ? v.filter(validar) : [];
  } catch {
    return [];
  }
}

export function gravarJanelas(usuario: string, js: JanelaSalva[]): void {
  sessionStorage.setItem(prefixo + usuario, JSON.stringify(js));
}

export function novoIdLocal(): string {
  const b = new Uint8Array(8);
  crypto.getRandomValues(b);
  return Array.from(b, (x) => x.toString(16).padStart(2, '0')).join('');
}
