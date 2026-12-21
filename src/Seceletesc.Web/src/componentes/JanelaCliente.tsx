import { useEffect, useMemo, useRef, useState, type PointerEvent as PE } from 'react';
import { ApiClienteSimulado, TAMANHO_MAXIMO_TEXTO_CLIENTE } from '../api/clienteSimulado';
import type { Resultado } from '../api/http';
import type { CaixaCliente, ModoMotor, StatusSaida } from '../api/tipos';
import type { JanelaSalva } from '../util/janelas';
import { hora } from '../util/texto';
import { Recusa, TextoExterno } from './base';

export const INTERVALO_CAIXA_MS = 1000;

const STATUS: Record<string, { marca: string; nome: string; cor: string }> = {
  aceita: { marca: '◷', nome: 'aceita', cor: 'neutro' },
  enviada: { marca: '✓', nome: 'enviada', cor: 'neutro' },
  entregue: { marca: '✓✓', nome: 'entregue', cor: 'neutro' },
  lida: { marca: '✓✓', nome: 'lida', cor: 'humano' },
  falhou: { marca: '✕', nome: 'falhou', cor: 'falha' },
};

export function StatusMensagem({ status }: { status: StatusSaida }) {
  if (!status) return null;
  const s = STATUS[status];
  if (!s) return null;
  return <span className={`status-msg status-${s.cor}`} title={s.nome}>{s.marca} {s.nome}</span>;
}

/**
 * Janela flutuante de um cliente simulado. Usa um cliente HTTP próprio com SÓ o token da sessão de cliente (nunca a
 * chave do usuário) e consulta a própria caixa a cada 1 s. Mostra só o que o servidor diz que o cliente vê.
 */
export function JanelaCliente({ janela, modos, aoMudar, aoFechar, aoEncerrar, aoFrente }: {
  janela: JanelaSalva;
  modos: ModoMotor[];
  aoMudar: (patch: Partial<JanelaSalva>) => void;
  aoFechar: () => void;
  aoEncerrar: () => void;
  aoFrente: () => void;
}) {
  const api = useMemo(() => new ApiClienteSimulado(janela.token), [janela.token]);
  const [caixa, setCaixa] = useState<CaixaCliente | null>(null);
  const [erroCaixa, setErroCaixa] = useState<Resultado<unknown> | null>(null);
  const [envio, setEnvio] = useState<Resultado<unknown> | null>(null);
  const [texto, setTexto] = useState('');
  const [pos, setPos] = useState({ x: janela.x, y: janela.y });
  const arrasto = useRef<{ dx: number; dy: number } | null>(null);
  const fim = useRef<HTMLDivElement | null>(null);
  const ultimaVersao = useRef<number | null>(null);

  useEffect(() => {
    let vivo = true;
    let ctrl: AbortController | null = null;
    async function ler() {
      ctrl?.abort();
      ctrl = new AbortController();
      try {
        const r = await api.mensagens(ctrl.signal);
        if (!vivo) return;
        if (r.ok) {
          setErroCaixa(null);
          if (ultimaVersao.current !== r.dados.versao) {
            ultimaVersao.current = r.dados.versao;
            setCaixa(r.dados);
          }
        } else {
          setErroCaixa(r);
        }
      } catch {
        /* abortada */
      }
    }
    void ler();
    const i = setInterval(() => void ler(), INTERVALO_CAIXA_MS);
    return () => {
      vivo = false;
      clearInterval(i);
      ctrl?.abort();
    };
  }, [api]);

  const quantidade = caixa?.itens.length ?? 0;
  useEffect(() => {
    if (!janela.minimizada && typeof fim.current?.scrollIntoView === 'function') fim.current.scrollIntoView({ block: 'end' });
  }, [quantidade, janela.minimizada]);

  async function enviar() {
    const t = texto.trim();
    if (!t || t.length > TAMANHO_MAXIMO_TEXTO_CLIENTE) return;
    const r = await api.enviar(t);
    setEnvio(r.ok ? null : r);
    if (r.ok) setTexto('');
  }

  function iniciarArrasto(e: PE<HTMLDivElement>) {
    if ((e.target as HTMLElement).closest('button')) return;
    aoFrente();
    arrasto.current = { dx: e.clientX - pos.x, dy: e.clientY - pos.y };
    e.currentTarget.setPointerCapture?.(e.pointerId);
  }
  function mover(e: PE<HTMLDivElement>) {
    if (!arrasto.current) return;
    setPos({ x: Math.max(0, e.clientX - arrasto.current.dx), y: Math.max(0, e.clientY - arrasto.current.dy) });
  }
  function soltar(e: PE<HTMLDivElement>) {
    if (!arrasto.current) return;
    arrasto.current = null;
    e.currentTarget.releasePointerCapture?.(e.pointerId);
    aoMudar({ x: pos.x, y: pos.y });
  }

  const expirada = erroCaixa && !erroCaixa.ok && erroCaixa.status === 401;

  return (
    <div
      className={`janela-cliente ${janela.minimizada ? 'minimizada' : ''}`}
      style={{ left: pos.x, top: pos.y, zIndex: janela.z }}
      onPointerDown={aoFrente}
      data-testid="janela-cliente"
      role="dialog"
      aria-label={`cliente ${janela.waId}`}
    >
      <div className="janela-titulo" onPointerDown={iniciarArrasto} onPointerMove={mover} onPointerUp={soltar}>
        <span className="mono">{janela.waId}</span>
        <span className="janela-numero mono" title="ID controle (número de atendimento da empresa)">→ {janela.numero}</span>
        {janela.minimizada && <span className="selo selo-neutro">{quantidade}</span>}
        <span className="janela-botoes">
          <button type="button" aria-label={janela.minimizada ? 'restaurar' : 'minimizar'} onClick={() => aoMudar({ minimizada: !janela.minimizada })}>{janela.minimizada ? '▢' : '–'}</button>
          <button type="button" aria-label="fechar janela" onClick={aoFechar}>×</button>
        </span>
      </div>
      {!janela.minimizada && (
        <>
          <div className="janela-caixa">
            {expirada && (
              <div className="aviso-recusa">
                sessão de cliente expirada ou encerrada (401).{' '}
                <button type="button" className="link" onClick={aoEncerrar}>remover janela</button>
              </div>
            )}
            {!expirada && <Recusa res={erroCaixa} />}
            {caixa?.itens.length === 0 && <p className="vazio">Sem mensagens. Escreva como o cliente.</p>}
            {caixa?.itens.map((m) => (
              <div key={m.id} className={`bolha ${m.direcao === 'cliente' ? 'bolha-cliente' : 'bolha-empresa'}`}>
                <TextoExterno texto={m.texto} origem={m.direcao === 'cliente' ? 'cliente' : 'sistema'} />
                <span className="bolha-meta">
                  <span className="mono">{hora(m.em)}</span>
                  {m.direcao === 'empresa' && <StatusMensagem status={m.status} />}
                </span>
              </div>
            ))}
            <div ref={fim} />
          </div>
          <form className="janela-entrada" onSubmit={(e) => { e.preventDefault(); void enviar(); }}>
            <div className="marcadores">
              {modos.filter((m) => m.modo !== 'normal').map((m) => (
                <button
                  type="button"
                  key={m.modo}
                  className="marcador"
                  title={m.descricao}
                  onClick={() => setTexto((t) => (t.includes(m.marcador) ? t : `${t}${t && !t.endsWith(' ') ? ' ' : ''}${m.marcador}`).slice(0, TAMANHO_MAXIMO_TEXTO_CLIENTE))}
                >
                  {m.modo}
                </button>
              ))}
            </div>
            <div className="janela-escrever">
              <textarea
                value={texto}
                rows={2}
                maxLength={TAMANHO_MAXIMO_TEXTO_CLIENTE}
                placeholder="mensagem do cliente (só dados inventados)"
                aria-label="mensagem do cliente"
                onChange={(e) => setTexto(e.target.value)}
                onKeyDown={(e) => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); void enviar(); } }}
              />
              <button type="submit" disabled={!texto.trim()}>Enviar</button>
            </div>
            <span className="nota">{texto.length}/{TAMANHO_MAXIMO_TEXTO_CLIENTE}</span>
            <Recusa res={envio} />
          </form>
        </>
      )}
    </div>
  );
}
