import { useCallback, useState } from 'react';
import type { OrientacaoResposta, ResumoConhecimento, VersaoConhecimento } from '../api/tipos';
import { useApp, useRecurso } from '../contexto';
import { Carregado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { dataHora } from '../util/texto';

/**
 * Orientações de resposta de um conhecimento (QA Lote 05, QA-25, MEL-086; decisão 81 a). Cada orientação é um registro
 * próprio, com versão, aprovação e histórico do fluxo canônico. A tela só ajuda: o backend confere o papel, o conteúdo
 * (sem números, links, datas, pedidos de dado protegido nem termos de compromisso), herda escopo e validade do
 * conhecimento e decide o que vai à IA. Orientação é instrução de forma, nunca fato, e não amplia autonomia.
 */

export const NOME_FINALIDADE: Record<string, string> = {
  perguntar: 'o que perguntar ao cliente',
  explicar: 'como explicar',
  encaminhar: 'quando encaminhar a um humano',
  outra: 'outra orientação de forma',
};

const SITUACAO: Record<string, { texto: string; cor: 'ok' | 'atencao' | 'falha' | 'neutro' }> = {
  em_uso: { texto: 'em uso pela IA junto com o conhecimento', cor: 'ok' },
  suspensa: { texto: 'aprovada, mas fora de uso', cor: 'falha' },
  em_revisao: { texto: 'em revisão', cor: 'atencao' },
  rejeitada: { texto: 'rejeitada', cor: 'falha' },
  revogada: { texto: 'revogada', cor: 'falha' },
};

const MOTIVO: Record<string, string> = {
  conhecimento_fora_de_uso: 'o conhecimento não está em uso pela IA',
  nao_acompanha_o_conhecimento: 'escopo, classificação ou validade não acompanham o conhecimento atual',
  expirada: 'a validade venceu',
  recusada_pela_politica: 'o texto passou a conflitar com a política (termos de compromisso)',
  sem_versao_aprovada: 'sem versão aprovada',
};

/** Classificações que só o administrador aprova (decisão 22 e 81 a): NEG, EXC, RES e CLI. */
const SO_ADMIN = new Set(['Negociacao', 'Excecao', 'Restrito', 'Cliente']);

/** Seleção com Ctrl/Command + clique (acumula) ou clique simples (só a clicada). */
export function proximaSelecaoIds(atual: readonly string[], id: string, acumular: boolean): string[] {
  const ja = atual.includes(id);
  if (acumular) return ja ? atual.filter((x) => x !== id) : [...atual, id];
  return ja && atual.length === 1 ? [] : [id];
}

export function Orientacoes({ item, vigente }: { item: ResumoConhecimento; vigente: VersaoConhecimento | undefined }) {
  const { api, sessao } = useApp();
  const lista = useRecurso(useCallback(() => api.orientacoes(item.id), [api, item.id]));
  const [selecionadas, setSelecionadas] = useState<string[]>([]);
  const [aberta, setAberta] = useState<string | null>(null);
  const gestor = sessao.papel === 'Supervisor' || sessao.papel === 'Administrador';
  const exigeAdmin = (vigente?.classificacoes ?? []).some((c) => SO_ADMIN.has(c));
  const podeDecidir = exigeAdmin ? sessao.papel === 'Administrador' : gestor;
  const aprovado = item.status === 'Aprovado';

  const depois = () => { lista.reler(); };

  return (
    <Painel titulo="Orientações de resposta">
      <p className="nota">
        Como a secretária deve conduzir a resposta deste assunto (perguntar, explicar, encaminhar). Orientação não é fato: não traz preço, prazo,
        data, link nem compromisso, e não libera assunto, dado protegido ou negociação. Vale só com o conhecimento em uso, no mesmo escopo, com
        validade até a dele. {exigeAdmin ? 'Pela classificação deste conhecimento, só o administrador aprova ou revoga.' : 'Supervisor e administrador aprovam e revogam; o atendente sugere.'}
      </p>
      <Carregado res={lista.res}>
        {(ors) => (
          <>
            {ors.length === 0 ? <Vazio>Nenhuma orientação ainda.</Vazio> : (
              <ul className="lista-orientacoes" aria-label="orientações de resposta" aria-multiselectable="true">
                {ors.map((o) => {
                  const s = SITUACAO[o.situacao] ?? { texto: o.situacao, cor: 'neutro' as const };
                  const sel = selecionadas.includes(o.id);
                  return (
                    <li key={o.id} className={`orientacao${sel ? ' selecionada' : ''}`} aria-selected={sel} data-testid="orientacao">
                      <label className="inline">
                        <input type="checkbox" checked={sel} aria-label="selecionar orientação" onChange={() => setSelecionadas(proximaSelecaoIds(selecionadas, o.id, true))} />
                      </label>
                      <button
                        type="button"
                        className="orientacao-corpo"
                        onClick={(e) => {
                          setSelecionadas(proximaSelecaoIds(selecionadas, o.id, e.ctrlKey || e.metaKey));
                          if (!(e.ctrlKey || e.metaKey)) setAberta(aberta === o.id ? null : o.id);
                        }}
                      >
                        <strong>{NOME_FINALIDADE[o.finalidade] ?? o.finalidade}</strong>{' '}
                        <Selo cor={s.cor}>{s.texto}</Selo>
                        {o.temEdicaoPendente && <> <Selo cor="atencao">edição pendente</Selo></>}
                        <span className="orientacao-texto"><TextoExterno texto={o.texto} /></span>
                        {o.motivos.length > 0 && <span className="nota">Motivo: {o.motivos.map((m) => MOTIVO[m] ?? m).join('; ')}.</span>}
                      </button>
                      {aberta === o.id && <DetalheOrientacao o={o} gestor={gestor} podeDecidir={podeDecidir} aoMudar={depois} />}
                    </li>
                  );
                })}
              </ul>
            )}
            {selecionadas.length > 0 && (
              <RevogarEmLote ids={selecionadas.filter((id) => ors.some((o) => o.id === id && o.status === 'Aprovado'))} podeDecidir={podeDecidir}
                total={selecionadas.length} aoLimpar={() => setSelecionadas([])} aoMudar={() => { setSelecionadas([]); depois(); }} />
            )}
          </>
        )}
      </Carregado>
      {aprovado
        ? <NovaOrientacao itemId={item.id} aoMudar={depois} />
        : <p className="nota">Orientações só podem ser criadas para conhecimento aprovado.</p>}
    </Painel>
  );
}

function NovaOrientacao({ itemId, aoMudar }: { itemId: string; aoMudar: () => void }) {
  const { api } = useApp();
  const [finalidade, setFinalidade] = useState('perguntar');
  const [texto, setTexto] = useState('');
  const acao = useAcao((f: string, t: string) => api.sugerirOrientacao(itemId, f, t), () => { setTexto(''); aoMudar(); });
  return (
    <form className="nova-orientacao" onSubmit={(e) => { e.preventDefault(); void acao.rodar(finalidade, texto); }}>
      <h4>Nova orientação</h4>
      <label>Finalidade{' '}
        <select value={finalidade} onChange={(e) => setFinalidade(e.target.value)}>
          {Object.entries(NOME_FINALIDADE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
      </label>
      <label>Texto (até 300 caracteres)
        <textarea value={texto} maxLength={300} rows={2} onChange={(e) => setTexto(e.target.value)}
          placeholder="Ex.: Pergunte qual exame o cliente fez antes de explicar o prazo." />
      </label>
      <p className="nota">A orientação nasce em revisão e só vai à IA depois de aprovada.</p>
      <button type="submit" disabled={acao.ocupado || !texto.trim()}>Sugerir orientação</button>
      <ResultadoAcao res={acao.res} okTexto="orientação registrada (em revisão)" />
    </form>
  );
}

function DetalheOrientacao({ o, gestor, podeDecidir, aoMudar }: { o: OrientacaoResposta; gestor: boolean; podeDecidir: boolean; aoMudar: () => void }) {
  const { api } = useApp();
  // Relê quando a versão ou a situação muda (aprovação, edição, rejeição), para o histórico não ficar defasado.
  const marca = `${o.id}|${o.ultimaVersao}|${o.status}|${o.temEdicaoPendente}`;
  const det = useRecurso(useCallback(() => api.conhecimento(marca.split('|')[0]!), [api, marca]));
  const [texto, setTexto] = useState(o.texto);
  const [motivo, setMotivo] = useState('');
  const editar = useAcao((t: string) => api.editarOrientacao(o.id, o.ultimaVersao, t), aoMudar);
  const aprovar = useAcao(() => api.aprovarOrientacao(o.id, o.ultimaVersao), aoMudar);
  const rejeitar = useAcao((m: string) => api.rejeitarOrientacao(o.id, m), aoMudar);
  const pendente = o.status === 'Rev' || o.temEdicaoPendente;
  return (
    <div className="orientacao-detalhe" data-testid="orientacao-detalhe">
      <dl className="propriedades">
        <dt>proposta por</dt><dd><TextoExterno texto={o.propostaPorNome ?? '—'} /> <Mono>{dataHora(o.criadaEm)}</Mono></dd>
        <dt>aprovada por</dt><dd>{o.aprovadaPorNome ? <><TextoExterno texto={o.aprovadaPorNome} /> <Mono>{dataHora(o.aprovadaEm)}</Mono></> : '—'}</dd>
        <dt>versão</dt><dd className="mono">v{o.versaoVigente}{o.ultimaVersao !== o.versaoVigente ? ` (última v${o.ultimaVersao})` : ''}</dd>
        <dt>identificação</dt><dd className="mono">#{o.id}</dd>
      </dl>
      {o.temEdicaoPendente && (
        <div data-testid="edicao-pendente">
          <strong>Edição pendente (v{o.ultimaVersao})</strong>
          <Carregado res={det.res}>
            {(d) => <p className="versao-conteudo"><TextoExterno texto={d.versoes.find((v) => v.versao === o.ultimaVersao)?.conteudo ?? '—'} /></p>}
          </Carregado>
        </div>
      )}
      {podeDecidir && pendente && (
        <div className="linha-botoes">
          <button type="button" disabled={aprovar.ocupado || (o.temEdicaoPendente && !det.res?.ok)} onClick={() => void aprovar.rodar()}>Aprovar v{o.ultimaVersao}</button>
          <input aria-label="motivo da rejeição" value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="motivo da rejeição" />
          <button type="button" className="secundario" disabled={rejeitar.ocupado || !motivo.trim()} onClick={() => void rejeitar.rodar(motivo)}>Rejeitar</button>
          <ResultadoAcao res={aprovar.res} okTexto="aprovada" />
          <ResultadoAcao res={rejeitar.res} okTexto="rejeitada" />
        </div>
      )}
      {podeDecidir && pendente && <p className="nota">A aprovação herda escopo, classificação e validade do conhecimento.</p>}
      {gestor && o.status === 'Aprovado' && !o.temEdicaoPendente && (
        <form onSubmit={(e) => { e.preventDefault(); void editar.rodar(texto); }}>
          <label>Editar (gera nova versão em revisão; a atual continua valendo até a aprovação)
            <textarea value={texto} maxLength={300} rows={2} onChange={(e) => setTexto(e.target.value)} />
          </label>
          <button type="submit" className="secundario" disabled={editar.ocupado || !texto.trim() || texto === o.texto}>Propor edição</button>
          {editar.res && !editar.res.ok && <ResultadoAcao res={editar.res} okTexto="" />}
        </form>
      )}
      <details>
        <summary>Histórico</summary>
        <Carregado res={det.res}>
          {(d) => (
            <ol className="versoes">
              {[...d.versoes].sort((a, b) => b.versao - a.versao).map((v) => (
                <li key={v.versao}>
                  <Mono>v{v.versao}</Mono> {v.aprovadaPor ? <Selo cor="ok">aprovada</Selo> : v.rejeitadaPorNome ? <Selo cor="falha">rejeitada</Selo> : <Selo cor="atencao">não aprovada</Selo>}
                  {' '}<Mono>{dataHora(v.criadaEm)}</Mono>
                  <div className="versao-conteudo"><TextoExterno texto={v.conteudo} /></div>
                </li>
              ))}
              {d.auditoria.map((a, i) => <li key={`a${i}`}><Mono>{dataHora(a.ocorridoEm)}</Mono> <TextoExterno texto={a.tipo} /></li>)}
            </ol>
          )}
        </Carregado>
      </details>
    </div>
  );
}

function RevogarEmLote({ ids, total, podeDecidir, aoLimpar, aoMudar }: {
  ids: string[]; total: number; podeDecidir: boolean; aoLimpar: () => void; aoMudar: () => void;
}) {
  const { api } = useApp();
  const [motivo, setMotivo] = useState('');
  const [confirmando, setConfirmando] = useState(false);
  const acao = useAcao((m: string) => api.revogarOrientacoes(ids, m), aoMudar);
  return (
    <div className="acoes-lote" role="region" aria-label="ações nas orientações selecionadas">
      <p>{total === 1 ? '1 orientação selecionada' : `${total} orientações selecionadas`}{ids.length !== total && ` (${ids.length} aprovada(s) podem ser revogadas)`}.</p>
      {podeDecidir && ids.length > 0 && (
        confirmando ? (
          <>
            <input aria-label="motivo da revogação" value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="motivo (obrigatório)" />
            <button type="button" className="perigo" disabled={acao.ocupado || !motivo.trim()} onClick={() => void acao.rodar(motivo)}>
              Confirmar revogação de {ids.length}
            </button>
            <button type="button" className="secundario" onClick={() => setConfirmando(false)}>Cancelar</button>
          </>
        ) : <button type="button" className="secundario" onClick={() => setConfirmando(true)}>Revogar selecionadas</button>
      )}
      <button type="button" className="secundario" onClick={aoLimpar}>Limpar seleção</button>
      <p className="nota">A revogação vale para todas ou nenhuma: se alguma não puder ser revogada por você, nada muda.</p>
      <ResultadoAcao res={acao.res} okTexto="revogadas" />
    </div>
  );
}
