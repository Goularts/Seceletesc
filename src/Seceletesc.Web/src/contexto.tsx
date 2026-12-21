import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import type { ApiSupervisao } from './api/supervisao';
import type { Resultado } from './api/http';
import type { Ambiente, SessaoUsuario } from './api/tipos';
import type { Perfil } from './util/perfis';
import { useTick } from './tempo-real/TempoReal';

export interface ValorApp {
  perfil: Perfil;
  api: ApiSupervisao;
  sessao: SessaoUsuario;
  ambiente: Ambiente | null;
  sair: () => void;
}

export const ContextoApp = createContext<ValorApp | null>(null);

export function useApp(): ValorApp {
  const v = useContext(ContextoApp);
  if (!v) throw new Error('useApp fora do provedor');
  return v;
}

/**
 * Lê um recurso da API e relê quando o tempo real pede (aviso, reconexão, 30 s) ou quando a tela pede.
 * `carregar` deve vir de useCallback. O dado anterior continua na tela até a nova resposta chegar.
 */
export function useRecurso<T>(carregar: () => Promise<Resultado<T>>, periodoMs?: number) {
  const tick = useTick();
  const [res, setRes] = useState<Resultado<T> | null>(null);
  const [manual, setManual] = useState(0);
  const [periodico, setPeriodico] = useState(0);

  useEffect(() => {
    let vivo = true;
    carregar().then((r) => {
      if (vivo) setRes(r);
    }, () => {});
    return () => {
      vivo = false;
    };
  }, [carregar, tick, manual, periodico]);

  useEffect(() => {
    if (!periodoMs) return;
    const i = setInterval(() => setPeriodico((p) => p + 1), periodoMs);
    return () => clearInterval(i);
  }, [periodoMs]);

  const reler = useCallback(() => setManual((m) => m + 1), []);
  return { res, reler, dados: res?.ok ? res.dados : undefined };
}
