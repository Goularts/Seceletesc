import { ehGuid } from './texto';

export const TELAS = [
  { id: 'visao-geral', nome: 'Visão geral' },
  { id: 'atendimentos', nome: 'Atendimentos' },
  { id: 'simulador', nome: 'Simulador' },
  { id: 'disparador', nome: 'Disparador' },
  { id: 'supervisao', nome: 'Supervisão' },
  { id: 'conhecimento', nome: 'Conhecimento' },
  { id: 'agrupamento', nome: 'Solicitações agrupadas', soGestao: true },
  { id: 'politicas', nome: 'Políticas', soAdministrador: true },
  { id: 'eventos', nome: 'Eventos e logs' },
  { id: 'configuracoes', nome: 'Configurações' },
  { id: 'empresa', nome: 'Cadastro da empresa' },
] as const;

export type IdTela = (typeof TELAS)[number]['id'];

/** Abas do menu para o papel (vindo do backend). A rota continua acessível; a tela e o backend conferem o papel. */
export function telasDoPapel(papel: string) {
  return TELAS.filter((t) => (!('soAdministrador' in t) || papel === 'Administrador')
    && (!('soGestao' in t) || papel === 'Supervisor' || papel === 'Administrador'));
}

export interface Rota {
  tela: IdTela;
  /** Só GUID validado; qualquer outra coisa é descartada. */
  id: string | null;
}

/** Rota em hash (`#/atendimentos/<guid>`). A chave nunca entra aqui. */
export function lerRota(hash: string): Rota {
  const [, tela, id] = hash.replace(/^#/, '').split('/');
  const t = TELAS.find((x) => x.id === tela)?.id ?? 'visao-geral';
  return { tela: t, id: ehGuid(id) ? id : null };
}

export function hrefRota(tela: IdTela, id?: string | null): string {
  return ehGuid(id) ? `#/${tela}/${id}` : `#/${tela}`;
}

export function navegar(tela: IdTela, id?: string | null): void {
  window.location.hash = hrefRota(tela, id);
}
