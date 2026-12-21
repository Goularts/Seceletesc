import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr';
import type { ApiSupervisao } from '../api/supervisao';
import { AgrupadorAvisos, validarAviso, type AvisoRecebido, type GrupoAvisos } from './avisos';

export const ROTA_HUB = '/laboratorio/tempo-real/hub';
export const RELEITURA_PERIODICA_MS = 30_000;
const MAX_AVISOS = 500;

export type EstadoConexao = 'desligado' | 'conectando' | 'conectado' | 'reconectando' | 'indisponivel';

export interface Toast extends GrupoAvisos {
  id: number;
}

interface ValorTempoReal {
  estado: EstadoConexao;
  motivo: string | null;
  avisos: AvisoRecebido[];
  /** Muda quando a tela aberta deve reler: aviso recebido, reconexão ou a cada 30 s. */
  tick: number;
  toasts: Toast[];
  fecharToast: (id: number) => void;
  reler: () => void;
}

const Contexto = createContext<ValorTempoReal>({
  estado: 'desligado', motivo: null, avisos: [], tick: 0, toasts: [], fecharToast: () => {}, reler: () => {},
});

export const useTempoReal = () => useContext(Contexto);
export const useTick = () => useContext(Contexto).tick;

/**
 * Conexão com o hub. Cada (re)conexão pede um ingresso novo (uso único, 30 s) pela rota autenticada por cabeçalho;
 * a chave do usuário nunca vai ao hub. O log do SignalR fica desligado (o ingresso aparece na URL do WebSocket).
 */
export function ProvedorTempoReal({ api, children, desligado = false }: { api: ApiSupervisao; children: ReactNode; desligado?: boolean }) {
  const [estado, setEstado] = useState<EstadoConexao>('desligado');
  const [motivo, setMotivo] = useState<string | null>(null);
  const [avisos, setAvisos] = useState<AvisoRecebido[]>([]);
  const [tick, setTick] = useState(0);
  const [toasts, setToasts] = useState<Toast[]>([]);
  const seq = useRef(0);
  const releituraPendente = useRef<ReturnType<typeof setTimeout> | null>(null);

  const reler = useCallback(() => setTick((t) => t + 1), []);

  // Vários avisos seguidos geram uma releitura só.
  const relerEmBreve = useCallback(() => {
    if (releituraPendente.current) return;
    releituraPendente.current = setTimeout(() => {
      releituraPendente.current = null;
      setTick((t) => t + 1);
    }, 400);
  }, []);

  const fecharToast = useCallback((id: number) => setToasts((ts) => ts.filter((t) => t.id !== id)), []);

  useEffect(() => {
    const i = setInterval(reler, RELEITURA_PERIODICA_MS);
    return () => clearInterval(i);
  }, [reler]);

  useEffect(() => {
    if (desligado) return;
    let parado = false;
    let espera: ReturnType<typeof setTimeout> | null = null;
    const agrupador = new AgrupadorAvisos((g) => {
      const id = ++seq.current;
      setToasts((ts) => [...ts.slice(-5), { ...g, id }]);
      setTimeout(() => setToasts((ts) => ts.filter((t) => t.id !== id)), 8000);
    });

    // Mesma origem; URL absoluta porque o SignalR não resolve caminho relativo fora do navegador (testes).
    const con: HubConnection = new HubConnectionBuilder()
      .withUrl(new URL(ROTA_HUB, window.location.origin).href, {
        accessTokenFactory: async () => {
          const r = await api.ingressoTempoReal();
          if (!r.ok) throw new Error(`ingresso: ${r.mensagem}`);
          return r.dados.ingresso;
        },
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.None)
      .build();

    con.on('aviso', (x: unknown) => {
      const a = validarAviso(x);
      if (!a) return;
      const recebido: AvisoRecebido = { ...a, seq: ++seq.current, recebidoEm: Date.now() };
      setAvisos((as) => [recebido, ...as].slice(0, MAX_AVISOS));
      agrupador.adicionar(a);
      relerEmBreve();
    });
    con.onreconnecting(() => setEstado('reconectando'));
    con.onreconnected(() => {
      setEstado('conectado');
      setMotivo(null);
      setTick((t) => t + 1); // relê a tela aberta: avisos perdidos durante a queda não deixam estado errado
    });
    con.onclose(() => {
      if (parado) return;
      setEstado('desligado');
      espera = setTimeout(iniciar, 15_000);
    });

    async function iniciar() {
      if (parado) return;
      setEstado('conectando');
      try {
        await con.start();
        if (parado) return;
        setEstado('conectado');
        setMotivo(null);
        setTick((t) => t + 1);
      } catch (e) {
        if (parado) return;
        setEstado('indisponivel');
        setMotivo(e instanceof Error && e.message.startsWith('ingresso: ') ? e.message.slice(10) : 'hub inacessível');
        espera = setTimeout(iniciar, 15_000);
      }
    }
    void iniciar();

    return () => {
      parado = true;
      if (espera) clearTimeout(espera);
      agrupador.descartar();
      void con.stop();
    };
  }, [api, desligado, relerEmBreve]);

  useEffect(() => () => {
    if (releituraPendente.current) clearTimeout(releituraPendente.current);
  }, []);

  const valor = useMemo(() => ({ estado, motivo, avisos, tick, toasts, fecharToast, reler }), [estado, motivo, avisos, tick, toasts, fecharToast, reler]);
  return <Contexto.Provider value={valor}>{children}</Contexto.Provider>;
}
