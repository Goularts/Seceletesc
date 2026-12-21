import { useCallback, useState } from 'react';
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { useApp, useRecurso } from '../contexto';
import type { Indicador } from '../api/tipos';
import { Carregado, Dica, Painel, TextoExterno, Vazio } from '../componentes/base';
import { FeedAvisos } from '../componentes/FeedAvisos';
import { useTempoReal } from '../tempo-real/TempoReal';
import { hora, neutralizarTexto } from '../util/texto';

export const ROTULO_SIMULADO = 'medido sobre tráfego simulado';

/** Indicador: valor só quando disponível; indisponível aparece como indisponível (com o motivo), nunca como zero. */
export function CartaoIndicador({ ind }: { ind: Indicador }) {
  const disponivel = ind.disponivel && typeof ind.valor === 'number' && Number.isFinite(ind.valor);
  return (
    <div className={`indicador ${disponivel ? '' : 'indicador-indisponivel'}`} data-testid={`indicador-${neutralizarTexto(ind.id)}`}>
      <Dica texto={ind.definicao}>
        <span className="indicador-nome"><TextoExterno texto={ind.nome} /> <span className="dica-marca">?</span></span>
      </Dica>
      {disponivel ? (
        <span className="indicador-valor mono">
          {(ind.valor as number).toLocaleString('pt-BR', { maximumFractionDigits: 2 })}
          {ind.unidade ? <span className="indicador-unidade"> <TextoExterno texto={ind.unidade} /></span> : null}
        </span>
      ) : (
        <span className="indicador-valor indisponivel">
          indisponível
          {ind.motivo ? <span className="indicador-motivo"><TextoExterno texto={ind.motivo} /></span> : null}
        </span>
      )}
    </div>
  );
}

const CORES = { entrada: '#4da3ff', saida: '#3ddc84', bloqueio: '#ff5c5c', estado: '#f5b041' };

export function VisaoGeral() {
  const { api } = useApp();
  const { avisos } = useTempoReal();
  const [horas, setHoras] = useState(1);
  const carregar = useCallback(() => api.indicadores(horas), [api, horas]);
  const { res } = useRecurso(carregar);

  return (
    <div className="grade-visao">
      <Painel
        titulo={<>Indicadores <span className="rotulo-simulado">{ROTULO_SIMULADO}</span></>}
        acoes={
          <label className="inline">
            janela
            <select value={horas} onChange={(e) => setHoras(Number(e.target.value))}>
              {[1, 2, 4, 8, 12, 24].map((h) => <option key={h} value={h}>{h} h</option>)}
            </select>
          </label>
        }
        className="largo"
      >
        <Carregado res={res}>
          {(d) => (
            <>
              <p className="nota">
                <TextoExterno texto={d.rotulo} /> · de <span className="mono">{hora(d.de)}</span> a <span className="mono">{hora(d.ate)}</span>
              </p>
              <div className="indicadores">
                {d.indicadores.map((i) => <CartaoIndicador key={i.id} ind={i} />)}
              </div>
              <div className="graficos">
                <div className="grafico">
                  <h3>Mensagens por minuto</h3>
                  {d.serie.length === 0 ? <Vazio>Sem tráfego na janela.</Vazio> : (
                    <ResponsiveContainer width="100%" height={220}>
                      <LineChart data={d.serie.map((s) => ({ ...s, rotulo: hora(s.minuto) }))}>
                        <CartesianGrid stroke="#1d2a3a" />
                        <XAxis dataKey="rotulo" stroke="#7d8da1" fontSize={11} />
                        <YAxis stroke="#7d8da1" fontSize={11} allowDecimals={false} />
                        <Tooltip contentStyle={{ background: '#0d1520', border: '1px solid #1f2d3f' }} />
                        <Legend />
                        <Line type="monotone" dataKey="entrada" name="entrada" stroke={CORES.entrada} dot={false} isAnimationActive={false} />
                        <Line type="monotone" dataKey="saida" name="saída" stroke={CORES.saida} dot={false} isAnimationActive={false} />
                      </LineChart>
                    </ResponsiveContainer>
                  )}
                </div>
                <div className="grafico">
                  <h3>Bloqueios por motivo (validador)</h3>
                  {d.bloqueiosPorMotivo.length === 0 ? <Vazio>Nenhum bloqueio na janela.</Vazio> : (
                    <ResponsiveContainer width="100%" height={220}>
                      <BarChart data={d.bloqueiosPorMotivo.map((b) => ({ ...b, motivo: neutralizarTexto(b.motivo) }))} layout="vertical">
                        <CartesianGrid stroke="#1d2a3a" />
                        <XAxis type="number" stroke="#7d8da1" fontSize={11} allowDecimals={false} />
                        <YAxis type="category" dataKey="motivo" stroke="#7d8da1" fontSize={11} width={160} />
                        <Tooltip contentStyle={{ background: '#0d1520', border: '1px solid #1f2d3f' }} />
                        <Bar dataKey="total" fill={CORES.bloqueio} isAnimationActive={false} />
                      </BarChart>
                    </ResponsiveContainer>
                  )}
                </div>
                <div className="grafico">
                  <h3>Conversas por estado</h3>
                  {d.conversasPorEstado.length === 0 ? <Vazio>Nenhuma conversa.</Vazio> : (
                    <ResponsiveContainer width="100%" height={220}>
                      <BarChart data={d.conversasPorEstado.map((b) => ({ ...b, estado: neutralizarTexto(b.estado) }))}>
                        <CartesianGrid stroke="#1d2a3a" />
                        <XAxis dataKey="estado" stroke="#7d8da1" fontSize={11} />
                        <YAxis stroke="#7d8da1" fontSize={11} allowDecimals={false} />
                        <Tooltip contentStyle={{ background: '#0d1520', border: '1px solid #1f2d3f' }} />
                        <Bar dataKey="total" fill={CORES.estado} isAnimationActive={false} />
                      </BarChart>
                    </ResponsiveContainer>
                  )}
                </div>
              </div>
            </>
          )}
        </Carregado>
      </Painel>
      <Painel titulo="Ao vivo (avisos do hub)">
        <p className="nota">Cada aviso só indica que algo mudou; a tela relê pela API.</p>
        <FeedAvisos avisos={avisos} limite={20} />
      </Painel>
    </div>
  );
}
