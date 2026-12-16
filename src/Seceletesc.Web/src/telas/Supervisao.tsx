import { useCallback } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { Resultado } from '../api/http';
import type { ResumoConversa } from '../api/tipos';
import { Carregado, ResultadoAcao, Selo, TextoExterno, useAcao } from '../componentes/base';
import { CartaoConversa, ColunaQuadro, useAlturaUtil } from '../componentes/Quadro';
import { hrefRota } from '../util/rotas';
import { curto, hora } from '../util/texto';

/** Altura útil mínima para os seis quadros caberem juntos com leitura confortável (QA-11). */
const ALTURA_MINIMA_GRADE = 560;

/**
 * Filas da supervisão. O que cada papel vê é decidido pela API; recusas aparecem como recusas.
 * QA-11: no desktop, os seis quadros (3 × 2) ocupam a altura útil da janela, cada um com cabeçalho fixo e rolagem
 * própria. Em telas menores ou baixas, a grade passa a 2 ou 1 coluna, com altura máxima por quadro.
 */
export function Supervisao() {
  const { api } = useApp();
  const pendentes = useRecurso(useCallback(() => api.conversas({ estado: 'TransferenciaPendente' }), [api]));
  const humano = useRecurso(useCallback(() => api.conversas({ estado: 'Humano' }), [api]));
  const sinais = useRecurso(useCallback(() => api.conversas({ sinalPendente: true }), [api]));
  const fora = useRecurso(useCallback(() => api.conversas({ foraDeOperacao: true }), [api]));
  const naoEnviadas = useRecurso(useCallback(() => api.minhasNaoEnviadas(), [api]));
  const ocorrencias = useRecurso(useCallback(() => api.ocorrencias(), [api]));

  const reler = () => { pendentes.reler(); humano.reler(); sinais.reler(); fora.reler(); };
  const { ref, altura } = useAlturaUtil<HTMLDivElement>();
  const ajustada = altura !== null && altura >= ALTURA_MINIMA_GRADE;

  return (
    <div
      ref={ref}
      className={`grade-supervisao quadro-supervisao${ajustada ? ' ajustada' : ''}`}
      style={ajustada ? { height: `${altura}px` } : undefined}
      data-testid="quadro-supervisao"
    >
      <Fila titulo="Transferência pendente" cor="atencao" res={pendentes.res} aoMudar={reler} />
      <Fila titulo="Sob controle humano" cor="humano" res={humano.res} aoMudar={reler} />
      <Fila titulo="Sinais pendentes" cor="sinal" res={sinais.res} aoMudar={reler} />
      <Fila titulo="Mensagens fora de operação" cor="sinal" res={fora.res} aoMudar={reler} />
      <ColunaQuadro titulo="Minhas mensagens não enviadas" cor="falha" quantidade={naoEnviadas.res?.ok ? naoEnviadas.res.dados.length : null} vazio="Nenhuma.">
        <Carregado res={naoEnviadas.res}>
          {(ms) => (
            <table className="tabela compacta">
              <thead><tr><th>quando</th><th>conversa</th><th>status</th><th>motivo</th></tr></thead>
              <tbody>
                {ms.map((m) => (
                  <tr key={m.id}>
                    <td className="mono">{hora(m.atualizadaEm)}</td>
                    <td><a className="mono" href={hrefRota('atendimentos', m.conversaId)}>{curto(m.conversaId)}</a></td>
                    <td><Selo cor="falha"><TextoExterno texto={m.status} /></Selo></td>
                    <td><TextoExterno texto={[m.motivoCodigo, m.motivo].filter(Boolean).join(': ') || '—'} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Carregado>
      </ColunaQuadro>
      <ColunaQuadro titulo="Ocorrências da conta do WhatsApp" cor="sinal" quantidade={ocorrencias.res?.ok ? ocorrencias.res.dados.length : null} vazio="Nenhuma ocorrência.">
        <Carregado res={ocorrencias.res}>
          {(os) => (
            <table className="tabela compacta">
              <thead><tr><th>quando</th><th>origem</th><th>campo</th><th>evento</th><th>detalhe</th></tr></thead>
              <tbody>
                {os.map((o) => (
                  <tr key={o.id}>
                    <td className="mono">{hora(o.recebidaEm)}</td>
                    <td><TextoExterno texto={o.origem} /></td>
                    <td><TextoExterno texto={o.campo} /></td>
                    <td><Selo cor="sinal"><TextoExterno texto={o.evento} /></Selo></td>
                    <td><TextoExterno texto={o.detalhe ?? '—'} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Carregado>
      </ColunaQuadro>
    </div>
  );
}

function Fila({ titulo, cor, res, aoMudar }: { titulo: string; cor: 'atencao' | 'humano' | 'sinal'; res: Resultado<ResumoConversa[]> | null; aoMudar: () => void }) {
  return (
    <ColunaQuadro titulo={titulo} cor={cor} quantidade={res?.ok ? res.dados.length : null} vazio="Fila vazia." rotulo={titulo}>
      <Carregado res={res}>
        {(cs) => (
          <div className="cartoes">
            {cs.map((c) => <CartaoConversa key={c.id} c={c} mostrarEstado acao={<Assumir c={c} aoMudar={aoMudar} />} />)}
          </div>
        )}
      </Carregado>
    </ColunaQuadro>
  );
}

/** A mesma ação que a tabela tinha: só "assumir", decidido pela API (a recusa aparece). */
function Assumir({ c, aoMudar }: { c: ResumoConversa; aoMudar: () => void }) {
  const { api } = useApp();
  const assumir = useAcao(useCallback(() => api.assumir(c.id), [api, c.id]), aoMudar);
  return (
    <>
      <button type="button" className="secundario" disabled={assumir.ocupado} onClick={() => void assumir.rodar()}>assumir</button>
      <ResultadoAcao res={assumir.res} />
    </>
  );
}
