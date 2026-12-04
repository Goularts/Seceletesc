import { useCallback, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import { CLASSIFICACOES, ESCOPOS, type DetalheConhecimento, type PermissoesConhecimento, type VersaoConhecimento } from '../api/tipos';
import { Carregado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { hrefRota } from '../util/rotas';
import { dataHora, ehGuid } from '../util/texto';

const COR_STATUS: Record<string, 'ok' | 'atencao' | 'falha' | 'neutro'> = { Aprovado: 'ok', Rev: 'atencao', Rejeitado: 'falha', Revogado: 'falha' };

/**
 * Conhecimento: só pela API (invariantes 16, 17 e 20). A IA e o tráfego simulado não aprovam nada; aqui um humano
 * (usuário fictício) sugere, aprova, rejeita ou revoga, e o backend decide se o papel pode.
 */
export function Conhecimento({ id }: { id: string | null }) {
  const { api } = useApp();
  const [status, setStatus] = useState('');
  const [reavaliacao, setReavaliacao] = useState(false);
  const lista = useRecurso(useCallback(() => api.conhecimentos(status || undefined, reavaliacao), [api, status, reavaliacao]));

  return (
    <div className="grade-conhecimento">
      <Painel
        titulo="Itens de conhecimento"
        acoes={
          <div className="filtros">
            <select aria-label="status" value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">todos</option>
              <option value="Rev">em revisão (REV)</option>
              <option value="Aprovado">aprovados</option>
              <option value="Rejeitado">rejeitados</option>
              <option value="Revogado">revogados</option>
            </select>
            <label className="inline"><input type="checkbox" checked={reavaliacao} onChange={(e) => setReavaliacao(e.target.checked)} /> precisa reavaliação</label>
          </div>
        }
      >
        <Carregado res={lista.res}>
          {(cs) => cs.length === 0 ? <Vazio>Nenhum item visível para este perfil.</Vazio> : (
            <table className="tabela">
              <thead><tr><th>assunto</th><th>status</th><th>versões</th><th>criado</th></tr></thead>
              <tbody>
                {cs.map((c) => (
                  <tr key={c.id} className={c.id === id ? 'selecionada' : ''}>
                    <td><a href={hrefRota('conhecimento', c.id)}><TextoExterno texto={c.assunto} /></a></td>
                    <td>
                      <Selo cor={COR_STATUS[c.status] ?? 'neutro'}><TextoExterno texto={c.status} /></Selo>
                      {c.temEdicaoPendente && <Selo cor="atencao">edição pendente</Selo>}
                      {c.precisaReavaliacao && <Selo cor="sinal">reavaliar</Selo>}
                    </td>
                    <td className="mono">{c.versaoVigente}/{c.ultimaVersao}</td>
                    <td className="mono">{dataHora(c.criadoEm)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Carregado>
      </Painel>
      {id && ehGuid(id) ? <DetalheItem key={id} id={id} aoMudar={lista.reler} /> : <FormularioSugestao aoSugerir={lista.reler} />}
    </div>
  );
}

function FormularioPermissoes({ valor, aoMudar }: { valor: PermissoesConhecimento; aoMudar: (p: PermissoesConhecimento) => void }) {
  return (
    <fieldset className="permissoes">
      <legend>Permissões</legend>
      <div className="classificacoes">
        {CLASSIFICACOES.map((c) => (
          <label key={c} className="inline">
            <input
              type="checkbox"
              checked={valor.classificacoes.includes(c)}
              onChange={(e) => aoMudar({ ...valor, classificacoes: e.target.checked ? [...valor.classificacoes, c] : valor.classificacoes.filter((x) => x !== c) })}
            />
            {c}
          </label>
        ))}
      </div>
      <label>Escopo
        <select value={valor.escopoTipo ?? ''} onChange={(e) => aoMudar({ ...valor, escopoTipo: e.target.value || null })}>
          <option value="">(não informado)</option>
          {ESCOPOS.map((e) => <option key={e} value={e}>{e}</option>)}
        </select>
      </label>
      <label>Referência do escopo (GUID, se houver)
        <input className="mono" value={valor.escopoRef ?? ''} onChange={(e) => aoMudar({ ...valor, escopoRef: e.target.value.trim() || null })} />
      </label>
      <label>Número do escopo (cliente)
        <input className="mono" value={valor.escopoNumero ?? ''} onChange={(e) => aoMudar({ ...valor, escopoNumero: e.target.value.trim() || null })} />
      </label>
      <label>Válido até
        <input type="datetime-local" value={paraCampoData(valor.validoAte)} onChange={(e) => aoMudar({ ...valor, validoAte: e.target.value ? new Date(e.target.value).toISOString() : null })} />
      </label>
    </fieldset>
  );
}

function paraCampoData(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

function FormularioSugestao({ aoSugerir }: { aoSugerir: () => void }) {
  const { api } = useApp();
  const [assunto, setAssunto] = useState('');
  const [conteudo, setConteudo] = useState('');
  const [perm, setPerm] = useState<PermissoesConhecimento>({ classificacoes: ['Publico'], escopoTipo: 'Empresa', escopoRef: null, validoAte: null, escopoNumero: null });
  const sugerir = useAcao(useCallback(() => api.sugerir(assunto, conteudo, perm), [api, assunto, conteudo, perm]), aoSugerir);
  return (
    <Painel titulo="Sugerir conhecimento (entra como REV)">
      <form className="formulario" onSubmit={(e) => { e.preventDefault(); void sugerir.rodar(); }}>
        <label>Assunto<input value={assunto} maxLength={100} onChange={(e) => setAssunto(e.target.value)} /></label>
        <label>Conteúdo<textarea rows={4} value={conteudo} maxLength={4000} onChange={(e) => setConteudo(e.target.value)} /></label>
        <FormularioPermissoes valor={perm} aoMudar={setPerm} />
        <p className="nota">Nada é publicado sem aprovação humana; a sugestão fica em revisão.</p>
        <button type="submit" disabled={sugerir.ocupado}>Sugerir</button>
        <ResultadoAcao res={sugerir.res} okTexto="sugestão registrada pelo backend (REV)" />
      </form>
    </Painel>
  );
}

function permissoesDe(v: VersaoConhecimento | undefined): PermissoesConhecimento {
  return v
    ? { classificacoes: [...v.classificacoes], escopoTipo: v.escopoTipo, escopoRef: v.escopoRef, validoAte: v.validoAte, escopoNumero: v.escopoNumero }
    : { classificacoes: [], escopoTipo: null, escopoRef: null, validoAte: null, escopoNumero: null };
}

function DetalheItem({ id, aoMudar }: { id: string; aoMudar: () => void }) {
  const { api } = useApp();
  const det = useRecurso(useCallback(() => api.conhecimento(id), [api, id]));
  const reler = () => { det.reler(); aoMudar(); };
  return (
    <Carregado res={det.res}>
      {(d) => <DetalheCarregado d={d} aoMudar={reler} />}
    </Carregado>
  );
}

function DetalheCarregado({ d, aoMudar }: { d: DetalheConhecimento; aoMudar: () => void }) {
  const { api } = useApp();
  const ultima = [...d.versoes].sort((a, b) => b.versao - a.versao)[0];
  const [perm, setPerm] = useState<PermissoesConhecimento>(() => permissoesDe(ultima));
  const [motivo, setMotivo] = useState('');
  const id = d.item.id;
  const aprovar = useAcao(useCallback(() => api.aprovar(id, d.item.ultimaVersao, perm), [api, id, d.item.ultimaVersao, perm]), aoMudar);
  const rejeitar = useAcao(useCallback(() => api.rejeitar(id, motivo), [api, id, motivo]), aoMudar);
  const revogar = useAcao(useCallback(() => api.revogar(id, motivo), [api, id, motivo]), aoMudar);

  return (
    <div className="detalhe-conhecimento">
      <Painel titulo={<><TextoExterno texto={d.item.assunto} /> <Selo cor={COR_STATUS[d.item.status] ?? 'neutro'}><TextoExterno texto={d.item.status} /></Selo></>}
        acoes={<a href={hrefRota('conhecimento')} className="botao-link">nova sugestão</a>}>
        <p className="nota">id <Mono>{id}</Mono> · vigente <Mono>v{d.item.versaoVigente}</Mono> · última <Mono>v{d.item.ultimaVersao}</Mono></p>
        <ol className="versoes">
          {[...d.versoes].sort((a, b) => b.versao - a.versao).map((v) => (
            <li key={v.versao} className={v.versao === d.item.versaoVigente ? 'vigente' : ''}>
              <div className="versao-meta">
                <Mono>v{v.versao}</Mono>
                {v.classificacoes.map((c) => <Selo key={c} cor="neutro"><TextoExterno texto={c} /></Selo>)}
                <span>escopo <TextoExterno texto={v.escopoTipo} />{v.escopoNumero ? <> · <Mono><TextoExterno texto={v.escopoNumero} /></Mono></> : null}</span>
                <span>válido até <Mono>{dataHora(v.validoAte)}</Mono></span>
                <span>origem <TextoExterno texto={v.origem} /></span>
                {v.aprovadaPor ? <span>aprovada por <Mono>{v.aprovadaPor.slice(0, 8)}</Mono> em <Mono>{dataHora(v.aprovadaEm)}</Mono></span> : <Selo cor="atencao">não aprovada</Selo>}
              </div>
              <div className="versao-conteudo"><TextoExterno texto={v.conteudo} /></div>
            </li>
          ))}
        </ol>
      </Painel>
      <Painel titulo="Ações (o backend decide pelo papel)">
        <form className="formulario" onSubmit={(e) => { e.preventDefault(); void aprovar.rodar(); }}>
          <FormularioPermissoes valor={perm} aoMudar={setPerm} />
          <button type="submit" disabled={aprovar.ocupado}>Aprovar v{d.item.ultimaVersao}</button>
          <ResultadoAcao res={aprovar.res} />
        </form>
        <div className="formulario">
          <label>Motivo (rejeitar ou revogar)<input value={motivo} maxLength={500} onChange={(e) => setMotivo(e.target.value)} /></label>
          <div className="linha-botoes">
            <button type="button" className="secundario" disabled={rejeitar.ocupado} onClick={() => void rejeitar.rodar()}>Rejeitar</button>
            <button type="button" className="secundario" disabled={revogar.ocupado} onClick={() => void revogar.rodar()}>Revogar</button>
          </div>
          <ResultadoAcao res={rejeitar.res} />
          <ResultadoAcao res={revogar.res} />
        </div>
      </Painel>
      <Painel titulo="Auditoria">
        {d.auditoria.length === 0 ? <Vazio>Sem eventos.</Vazio> : (
          <ol className="lista-simples">
            {d.auditoria.map((a, i) => (
              <li key={i}><Mono>{dataHora(a.ocorridoEm)}</Mono> <TextoExterno texto={a.tipo} /></li>
            ))}
          </ol>
        )}
      </Painel>
    </div>
  );
}
