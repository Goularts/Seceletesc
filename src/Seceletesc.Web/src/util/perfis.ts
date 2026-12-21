import { ehGuid } from './texto';

/**
 * Perfis de usuários fictícios salvos na sessão do navegador (contrato: só memória ou sessionStorage, nunca
 * localStorage nem URL). Fechar a aba apaga tudo.
 */
export interface Perfil {
  usuario: string;
  empresa: string;
  papel: string;
  nome: string;
  chave: string;
}

const CHAVE_PERFIS = 'seceletesc.lab.perfis';
const CHAVE_ATIVO = 'seceletesc.lab.perfil-ativo';

function valido(p: unknown): p is Perfil {
  if (!p || typeof p !== 'object') return false;
  const o = p as Record<string, unknown>;
  return ehGuid(o.usuario) && ehGuid(o.empresa) && typeof o.papel === 'string' && typeof o.nome === 'string' && typeof o.chave === 'string' && o.chave.length > 0;
}

export function listarPerfis(): Perfil[] {
  try {
    const v = JSON.parse(sessionStorage.getItem(CHAVE_PERFIS) ?? '[]') as unknown;
    return Array.isArray(v) ? v.filter(valido) : [];
  } catch {
    return [];
  }
}

export function salvarPerfil(p: Perfil): void {
  const outros = listarPerfis().filter((x) => x.usuario !== p.usuario);
  sessionStorage.setItem(CHAVE_PERFIS, JSON.stringify([...outros, p]));
  sessionStorage.setItem(CHAVE_ATIVO, p.usuario);
}

export function removerPerfil(usuario: string): void {
  sessionStorage.setItem(CHAVE_PERFIS, JSON.stringify(listarPerfis().filter((x) => x.usuario !== usuario)));
  if (sessionStorage.getItem(CHAVE_ATIVO) === usuario) sessionStorage.removeItem(CHAVE_ATIVO);
}

export function perfilAtivo(): Perfil | null {
  const id = sessionStorage.getItem(CHAVE_ATIVO);
  return listarPerfis().find((p) => p.usuario === id) ?? null;
}

export function ativarPerfil(usuario: string | null): void {
  if (usuario === null) sessionStorage.removeItem(CHAVE_ATIVO);
  else sessionStorage.setItem(CHAVE_ATIVO, usuario);
}
