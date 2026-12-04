/**
 * Exibição segura de texto vindo do cliente (ou de qualquer resposta da API).
 * O React já escapa HTML; aqui neutralizamos o que engana sem ser HTML:
 * - caracteres de controle bidirecional (U+202A a U+202E, U+2066 a U+2069, U+200E, U+200F, U+061C), que invertem a
 *   leitura de um trecho ("Trojan Source");
 * - controles C0 (exceto a quebra de linha) e DEL.
 * Cada um vira um marcador visível, para o supervisor perceber a tentativa.
 */
// eslint-disable-next-line no-control-regex
const PERIGOSOS = /[\u0000-\u0009\u000B-\u001F\u007F؜‎‏‪-‮⁦-⁩]/g;

export function neutralizarTexto(texto: unknown): string {
  if (typeof texto !== 'string') return '';
  return texto
    .replace(/\r\n/g, '\n')
    .replace(PERIGOSOS, (c) => `[U+${c.charCodeAt(0).toString(16).toUpperCase().padStart(4, '0')}]`);
}

export function contemPerigoso(texto: string): boolean {
  PERIGOSOS.lastIndex = 0;
  const r = PERIGOSOS.test(texto);
  PERIGOSOS.lastIndex = 0;
  return r;
}

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Ids vão para a URL só depois de validados como GUID. */
export function ehGuid(v: unknown): v is string {
  return typeof v === 'string' && GUID.test(v);
}

export function exigirGuid(v: unknown): string {
  if (!ehGuid(v)) throw new ErroIdInvalido();
  return v;
}

export class ErroIdInvalido extends Error {
  constructor() {
    super('identificador inválido (esperado GUID)');
    this.name = 'ErroIdInvalido';
  }
}

/** Id de execução do disparador: não é GUID no servidor (ex.: 20261204-013109-c20cc2); só letras, dígitos e hífen. */
const ID_EXECUCAO = /^[A-Za-z0-9][A-Za-z0-9-]{0,63}$/;

export function ehIdExecucao(v: unknown): v is string {
  return typeof v === 'string' && ID_EXECUCAO.test(v);
}

/** waId fictício do laboratório: 55000 seguido de 6 a 8 dígitos (contrato). */
export const WAID_FICTICIO = /^55000\d{6,8}$/;

export function gerarWaIdFicticio(aleatorio: () => number = Math.random): string {
  let d = '';
  for (let i = 0; i < 7; i++) d += Math.floor(aleatorio() * 10).toString();
  return `55000${d}`;
}

export function dataHora(v: string | null | undefined): string {
  if (!v) return '—';
  const d = new Date(v);
  return Number.isNaN(d.getTime()) ? '—' : d.toLocaleString('pt-BR');
}

export function hora(v: string | null | undefined): string {
  if (!v) return '—';
  const d = new Date(v);
  return Number.isNaN(d.getTime()) ? '—' : d.toLocaleTimeString('pt-BR');
}

/** Telefone parcialmente oculto para listas (o detalhe autorizado mostra o que a API devolver). */
export function curto(id: string | null | undefined): string {
  return id ? id.slice(0, 8) : '—';
}
