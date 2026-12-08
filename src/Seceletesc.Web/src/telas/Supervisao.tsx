import { useCallback } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { Resultado } from '../api/http';
import type { ResumoConversa } from '../api/tipos';
import { Carregado, Estado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { hrefRota } from '../util/rotas';
import { curto, hora } from '../util/texto';

/** Filas da supervisão. O que cada papel vê é decidido pela API; recusas aparecem como recusas. */
export function Supervisao() {
  const { api } = useApp();
  const pendentes = useRecurso(useCallback(() => api.conversas({ estado: 'TransferenciaPendente' }), [api]));
  const humano = useRecurso(useCallback(() => api.conversas({ estado: 'Humano' }), [api]));
  const sinais = useRecurso(useCallback(() => api.conversas({ sinalPendente: true }), [api]));
  const fora = useRecurso(useCallback(() => api.conversas({ foraDeOperacao: true }), [api]));
  const naoEnviadas = useRecurso(useCallback(() => api.minhasNaoEnviadas(), [api]));
  const ocorrencias = useRecurso(useCallback(() => api.ocorrencias(), [api]));

  const reler = () => { pendentes.reler(); humano.reler(); sinais.reler(); fora.reler(); };

  return (
    <div className="grade-supervisao">
      <Fila titulo="Transferência pendente" cor="atencao" res={pendentes.res} aoMudar={reler} />
      <Fila titulo="Sob controle humano" cor="humano" res={humano.res} aoMudar={reler} />
      <Fila titulo="Sinais pendentes" cor="sinal" res={sinais.res} aoMudar={reler} />
      <Fila titulo="Mensagens fora de operação" cor="sinal" res={fora.res} aoMudar={reler} />
      <Painel titulo="Minhas mensagens não enviadas">
        <Carregado res={naoEnviadas.res}>
          {(ms) => ms.length === 0 ? <Vazio>Nenhuma.</Vazio> : (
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
      </Painel>
      <Painel titulo="Ocorrências da conta do WhatsApp">
        <Carregado res={ocorrencias.res}>
          {(os) => os.length === 0 ? <Vazio>Nenhuma ocorrência.</Vazio> : (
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
      </Painel>
    </div>
  );
}

function Fila({ titulo, cor, res, aoMudar }: { titulo: string; cor: 'atencao' | 'humano' | 'sinal'; res: Resultado<ResumoConversa[]> | null; aoMudar: () => void }) {
  return (
    <Painel titulo={<>{titulo} {res?.ok && <Selo cor={cor}>{res.dados.length}</Selo>}</>}>
      <Carregado res={res}>
        {(cs) => cs.length === 0 ? <Vazio>Fila vazia.</Vazio> : (
          <table className="tabela compacta">
            <thead><tr><th>estado</th><th>Cliente</th><th>Número</th><th>ID controle</th><th>atribuída</th><th></th></tr></thead>
            <tbody>{cs.map((c) => <LinhaFila key={c.id} c={c} aoMudar={aoMudar} />)}</tbody>
          </table>
        )}
      </Carregado>
    </Painel>
  );
}

function LinhaFila({ c, aoMudar }: { c: ResumoConversa; aoMudar: () => void }) {
  const { api } = useApp();
  const assumir = useAcao(useCallback(() => api.assumir(c.id), [api, c.id]), aoMudar);
  return (
    <tr>
      <td><Estado estado={c.estado} />{c.naFila && <Selo cor="atencao">fila</Selo>}</td>
      <td><a href={hrefRota('atendimentos', c.id)}>{c.apelidoCliente ? <TextoExterno texto={c.apelidoCliente} /> : <span className="nota">sem apelido</span>}</a></td>
      <td className="mono"><TextoExterno texto={c.waIdCliente} /></td>
      <td className="mono"><TextoExterno texto={c.numeroEmpresa ?? '—'} /></td>
      <td><Mono>{c.atribuidaA ? curto(c.atribuidaA) : '—'}</Mono></td>
      <td>
        <button type="button" className="secundario" disabled={assumir.ocupado} onClick={() => void assumir.rodar()}>assumir</button>
        <ResultadoAcao res={assumir.res} />
      </td>
    </tr>
  );
}
