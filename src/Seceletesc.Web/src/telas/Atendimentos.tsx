import { useCallback, useEffect, useRef, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { DetalheConversa, MensagemConversa, ResultadoAcao as RespostaAcao, ResumoConversa } from '../api/tipos';
import { Carregado, Estado, Mono, NomeAssunto, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { CartaoConversa, ColunaQuadro } from '../componentes/Quadro';
import { COLUNAS_ATENDIMENTO, agruparPorEstado } from '../util/quadro';
import { hrefRota, navegar } from '../util/rotas';
import { curto, dataHora, ehGuid, hora } from '../util/texto';

export function ListaConversas({ conversas, selecionada }: { conversas: ResumoConversa[]; selecionada?: string | null }) {
  if (conversas.length === 0) return <Vazio>Nenhuma conversa visível para este perfil.</Vazio>;
  return (
    <table className="tabela">
      <thead>
        <tr><th>estado</th><th>Cliente</th><th>Número</th><th>ID controle</th><th>sinais</th><th>atribuída</th><th>última do cliente</th></tr>
      </thead>
      <tbody>
        {conversas.map((c) => (
          <tr key={c.id} className={c.id === selecionada ? 'selecionada' : ''} onClick={() => navegar('atendimentos', c.id)}>
            <td><Estado estado={c.estado} />{c.naFila && <Selo cor="atencao">fila</Selo>}</td>
            <td><a href={hrefRota('atendimentos', c.id)}>{c.apelidoCliente ? <TextoExterno texto={c.apelidoCliente} /> : <span className="nota">sem apelido</span>}</a></td>
            <td className="mono"><a href={hrefRota('atendimentos', c.id)}><TextoExterno texto={c.waIdCliente} /></a></td>
            <td className="mono"><TextoExterno texto={c.numeroEmpresa ?? '—'} /></td>
            <td>
              {c.temSinalPendente && <Selo cor="sinal">{c.sinaisPendentes} sinal</Selo>}
              {c.temMensagemForaDeOperacao && <Selo cor="sinal">fora de operação</Selo>}
              {c.temEnvioCanceladoNumeroInativo && <Selo cor="sinal">cancelada (inativo)</Selo>}
              {c.temEnvioCanceladoNaReativacao && <Selo cor="sinal">cancelada (reativação)</Selo>}
              {c.marcadaRetomadaHumana && !c.retomadaEncerradaEm && <Selo cor="humano">retomada pelo celular</Selo>}
            </td>
            <td className="mono">{c.atribuidaA ? curto(c.atribuidaA) : '—'}</td>
            <td className="mono">{hora(c.ultimaMensagemClienteEm)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

type Visualizacao = 'quadro' | 'lista';

/**
 * Atendimentos (QA-10, MEL-026): quadro com as colunas dos estados reais do backend, na ordem da API (pendentes
 * primeiro, da espera mais antiga). O card selecionado abre o detalhe abaixo do quadro. A lista continua como
 * alternativa. Nada se move entre colunas pela interface: assumir, atribuir e liberar são ações que a API decide.
 */
export function Atendimentos({ id }: { id: string | null }) {
  const { api } = useApp();
  const [estado, setEstado] = useState('');
  const [sinalPendente, setSinalPendente] = useState(false);
  const [foraDeOperacao, setForaDeOperacao] = useState(false);
  const [visualizacao, setVisualizacao] = useState<Visualizacao>('quadro');
  const carregar = useCallback(() => api.conversas({ estado: estado || undefined, sinalPendente, foraDeOperacao }), [api, estado, sinalPendente, foraDeOperacao]);
  const { res } = useRecurso(carregar);
  const selecionada = id && ehGuid(id) ? id : null;

  return (
    <div className={`pagina-atendimentos${selecionada ? ' com-detalhe' : ''}`}>
      <Painel
        titulo="Conversas"
        className="painel-conversas"
        acoes={
          <div className="filtros">
            <select aria-label="estado" value={estado} onChange={(e) => setEstado(e.target.value)}>
              <option value="">todos os estados</option>
              <option value="Automatico">automático</option>
              <option value="TransferenciaPendente">transferência pendente</option>
              <option value="Humano">controle humano</option>
            </select>
            <label className="inline"><input type="checkbox" checked={sinalPendente} onChange={(e) => setSinalPendente(e.target.checked)} /> sinal pendente</label>
            <label className="inline"><input type="checkbox" checked={foraDeOperacao} onChange={(e) => setForaDeOperacao(e.target.checked)} /> fora de operação</label>
            <div className="alternar" role="group" aria-label="visualização">
              <button type="button" className={visualizacao === 'quadro' ? '' : 'secundario'} aria-pressed={visualizacao === 'quadro'} onClick={() => setVisualizacao('quadro')}>Quadro</button>
              <button type="button" className={visualizacao === 'lista' ? '' : 'secundario'} aria-pressed={visualizacao === 'lista'} onClick={() => setVisualizacao('lista')}>Lista</button>
            </div>
          </div>
        }
      >
        <Carregado res={res}>
          {(cs) => visualizacao === 'quadro'
            ? <QuadroAtendimentos conversas={cs} estado={estado} selecionada={selecionada} />
            : <ListaConversas conversas={cs} selecionada={selecionada} />}
        </Carregado>
      </Painel>
      {selecionada
        ? <DetalheConversaTela key={selecionada} id={selecionada} />
        : <p className="nota">Selecione um card para abrir o atendimento abaixo do quadro.</p>}
      <p className="nota">
        Ordem: primeiro as conversas com mensagem pendente, da espera mais antiga para a mais nova; nova mensagem do cliente não reinicia a espera.
        A espera conta só respostas enviadas pelo sistema (IA ou painel): o aviso de encaminhamento e respostas dadas fora do sistema não encerram a pendência.
      </p>
    </div>
  );
}

function QuadroAtendimentos({ conversas, estado, selecionada }: { conversas: ResumoConversa[]; estado: string; selecionada: string | null }) {
  const { colunas, outros } = agruparPorEstado(conversas);
  const visiveis = COLUNAS_ATENDIMENTO.filter((col) => !estado || col.estado === estado);
  return (
    <>
      <div className="quadro-atendimentos" data-testid="quadro-atendimentos" style={{ gridTemplateColumns: `repeat(${visiveis.length}, minmax(0, 1fr))` }}>
        {visiveis.map((col) => (
          <ColunaQuadro key={col.estado} titulo={col.titulo} cor={col.cor} quantidade={colunas[col.estado].length} vazio="Nenhuma conversa." rotulo={col.titulo}>
            <div className="cartoes">
              {colunas[col.estado].map((c) => <CartaoSelecionavel key={c.id} c={c} selecionado={c.id === selecionada} />)}
            </div>
          </ColunaQuadro>
        ))}
      </div>
      {outros.length > 0 && <p className="nota">{outros.length} conversa(s) em estado não reconhecido pela interface: veja na lista.</p>}
    </>
  );
}

/** Card do quadro; o selecionado fica visível na coluna (o detalhe abre abaixo sem esconder o card). */
function CartaoSelecionavel({ c, selecionado }: { c: ResumoConversa; selecionado: boolean }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (selecionado) ref.current?.scrollIntoView?.({ block: 'nearest' });
  }, [selecionado]);
  return <div ref={ref}><CartaoConversa c={c} selecionado={selecionado} /></div>;
}

type Aba = 'conversa' | 'decisoes' | 'linha' | 'conhecimento';

const ABAS: { id: Aba; titulo: string }[] = [
  { id: 'conversa', titulo: 'Conversa e ações' },
  { id: 'decisoes', titulo: 'Decisões e envios' },
  { id: 'linha', titulo: 'Linha do tempo' },
  { id: 'conhecimento', titulo: 'Orientações e conhecimento' },
];

function DetalheConversaTela({ id }: { id: string }) {
  const { api } = useApp();
  const carregar = useCallback(() => api.conversa(id), [api, id]);
  const { res, reler } = useRecurso(carregar);
  const [mensagemSel, setMensagemSel] = useState<string | null>(null);
  const [aba, setAba] = useState<Aba>('conversa');

  return (
    <section className="detalhe-conversa detalhe-atendimento" aria-label="atendimento selecionado" data-testid="detalhe-atendimento">
      <header className="detalhe-atendimento-topo">
        <h2 className="titulo-secao">Atendimento selecionado</h2>
        <a className="botao-link secundario" href={hrefRota('atendimentos')}>Fechar</a>
      </header>
      <Carregado res={res}>
        {(d) => (
          <>
            <CabecalhoConversa d={d} aoMudar={reler} />
            <div className="abas" role="tablist" aria-label="seções do atendimento">
              {ABAS.map((a) => (
                <button key={a.id} type="button" role="tab" aria-selected={aba === a.id} className={`aba${aba === a.id ? ' aba-ativa' : ''}`} onClick={() => setAba(a.id)}>
                  {a.titulo}
                </button>
              ))}
            </div>
            {aba === 'conversa' && (
              <div className="conversa-e-acoes">
                <Painel titulo="Mensagens" className="painel-mensagens">
                  <Mensagens mensagens={d.mensagens} selecionada={mensagemSel} aoSelecionar={(m) => { setMensagemSel(m); setAba('linha'); }} />
                </Painel>
                <AcoesConversa d={d} aoMudar={reler} />
              </div>
            )}
            {aba === 'decisoes' && <div className="duas-colunas">
              <Painel titulo="Decisões do backend">
                {d.decisoes.length === 0 ? <Vazio>Nenhuma decisão.</Vazio> : (
                  <table className="tabela compacta">
                    <thead><tr><th>quando</th><th>tipo</th><th>resultado</th><th>motivo</th></tr></thead>
                    <tbody>
                      {d.decisoes.map((x, i) => (
                        <tr key={i}>
                          <td className="mono">{hora(x.criadaEm)}</td>
                          <td><TextoExterno texto={x.tipo} /></td>
                          <td><Selo cor={x.resultado.includes('bloque') ? 'falha' : x.resultado.includes('aprov') ? 'ok' : 'atencao'}><TextoExterno texto={x.resultado} /></Selo></td>
                          <td><TextoExterno texto={x.motivo ?? '—'} /></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </Painel>
              <Painel titulo="Envios">
                {d.envios.length === 0 ? <Vazio>Nenhum envio.</Vazio> : (
                  <table className="tabela compacta">
                    <thead><tr><th>quando</th><th>origem</th><th>status</th><th>motivo</th></tr></thead>
                    <tbody>
                      {d.envios.map((x) => (
                        <tr key={x.id}>
                          <td className="mono">{hora(x.criadaEm)}</td>
                          <td><TextoExterno texto={x.origem} />{x.autorId ? <> · <Mono>{curto(x.autorId)}</Mono></> : null}</td>
                          <td><Selo cor={corStatusEnvio(x.status)}><TextoExterno texto={x.status} /></Selo></td>
                          <td><TextoExterno texto={[x.motivoCodigo, x.motivo].filter(Boolean).join(': ') || '—'} /></td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </Painel>
            </div>}
            {aba === 'linha' && <LinhaDoTempoTela id={id} mensagemId={mensagemSel} aoLimpar={() => setMensagemSel(null)} />}
            {aba === 'conhecimento' && <ConhecimentoDaConversa id={id} />}
          </>
        )}
      </Carregado>
    </section>
  );
}

/**
 * Orientações e sugestões nascidas nesta conversa (QA-10). Só o filtro por `conversaOrigem` que a API devolve: para
 * o atendente, a API já o anula nas sugestões de outras pessoas. Nunca se deriva de escopo, cliente ou número
 * (revisão preventiva, seguranca 4). Avaliar, aprovar e rejeitar continuam no Conhecimento, no fluxo próprio.
 */
function ConhecimentoDaConversa({ id }: { id: string }) {
  const { api } = useApp();
  const carregar = useCallback(() => api.conhecimentos(), [api]);
  const { res } = useRecurso(carregar);
  return (
    <Painel titulo="Orientações e conhecimento desta conversa">
      <p className="nota">
        A orientação interna (aba "Conversa e ações") vira sugestão em revisão, nunca fonte direta. Abrir ou editar o atendimento não aprova nada:
        avaliar, aprovar ou rejeitar acontece no Conhecimento, conforme o papel.
      </p>
      <Carregado res={res}>
        {(itens) => {
          const daConversa = itens.filter((c) => c.conversaOrigem === id);
          if (daConversa.length === 0) return <Vazio>Nenhuma orientação ou sugestão desta conversa visível para este perfil.</Vazio>;
          return (
            <table className="tabela compacta">
              <thead><tr><th>assunto</th><th>situação</th><th>versão</th><th></th></tr></thead>
              <tbody>
                {daConversa.map((c) => (
                  <tr key={c.id}>
                    <td><NomeAssunto nome={c.assunto} id={c.assuntoId} /></td>
                    <td><Selo cor={c.status === 'Aprovado' && !c.expirado ? 'ok' : c.status === 'Rev' ? 'atencao' : 'neutro'}>{c.expirado ? 'vencido' : c.status === 'Rev' ? 'em revisão' : c.status.toLowerCase()}</Selo></td>
                    <td className="mono">v{c.ultimaVersao}</td>
                    <td><a href={hrefRota('conhecimento', c.id)}>{c.status === 'Rev' || c.temEdicaoPendente ? 'avaliar no Conhecimento' : 'abrir no Conhecimento'}</a></td>
                  </tr>
                ))}
              </tbody>
            </table>
          );
        }}
      </Carregado>
      <p className="nota">A consulta usa a mesma lista do Conhecimento, que a API limita aos itens mais recentes.</p>
    </Painel>
  );
}

export function corStatusEnvio(s: string): 'ok' | 'atencao' | 'falha' | 'neutro' {
  if (/enviad|entreg|lid/.test(s)) return 'ok';
  if (/falh|incert|bloque/.test(s)) return 'falha';
  if (/cancel|pend|aguard|nao_?submet/.test(s)) return 'atencao';
  return 'neutro';
}

function CabecalhoConversa({ d, aoMudar }: { d: DetalheConversa; aoMudar: () => void }) {
  const c = d.conversa;
  return (
    <Painel titulo={<>Conversa <Mono>{c.id}</Mono></>}>
      <dl className="propriedades">
        <dt>estado</dt><dd><Estado estado={c.estado} /> <span className="nota">versão <Mono>{c.versaoEstado}</Mono></span></dd>
        <dt>Cliente</dt><dd><ApelidoCliente c={c} aoMudar={aoMudar} /></dd>
        <dt>Número</dt><dd><Mono><TextoExterno texto={c.waIdCliente} /></Mono></dd>
        <dt>ID controle</dt><dd><Mono><TextoExterno texto={c.numeroEmpresa ?? '—'} /></Mono></dd>
        <dt>atribuída a</dt><dd><Mono>{c.atribuidaA ?? '—'}</Mono>{c.naFila && <Selo cor="atencao">na fila</Selo>}</dd>
        <dt>janela 24 h</dt><dd>{c.dentroDaJanela24h ? <Selo cor="ok">dentro</Selo> : <Selo cor="atencao">fora</Selo>}</dd>
        <dt>sinais</dt>
        <dd>
          {c.temSinalPendente ? <Selo cor="sinal">{c.sinaisPendentes} pendente(s)</Selo> : <span className="nota">nenhum pendente</span>}
          {c.temMensagemForaDeOperacao && <Selo cor="sinal">{c.mensagensForaDeOperacao} fora de operação</Selo>}
          {c.temEnvioCanceladoNumeroInativo && <Selo cor="sinal">{c.enviosCanceladosNumeroInativo} cancelada(s): número inativo</Selo>}
          {c.temEnvioCanceladoNaReativacao && <Selo cor="sinal">{c.enviosCanceladosNaReativacao} cancelada(s): reativação</Selo>}
        </dd>
        {c.marcadaRetomadaHumana && (
          <>
            <dt>retomada pelo celular</dt>
            <dd>{c.retomadaEncerradaEm ? <>encerrada em <Mono>{dataHora(c.retomadaEncerradaEm)}</Mono> (<TextoExterno texto={c.retomadaMotivo} />)</> : <Selo cor="humano">ativa</Selo>}</dd>
          </>
        )}
      </dl>
    </Painel>
  );
}

/**
 * Apelido do cliente (decisão 58): rótulo do contato só para o painel, em todos os números da empresa. Não muda o
 * telefone nem a identidade; nunca vai ao cliente nem à IA. O backend decide quem pode alterar e guarda o histórico.
 */
function ApelidoCliente({ c, aoMudar }: { c: DetalheConversa['conversa']; aoMudar: () => void }) {
  const { api } = useApp();
  const [editando, setEditando] = useState(false);
  const [valor, setValor] = useState(c.apelidoCliente ?? '');
  const salvar = useAcao(useCallback((v: string) => api.definirApelido(c.id, v), [api, c.id]), () => { setEditando(false); aoMudar(); });
  if (!editando) {
    return (
      <span className="linha-botoes">
        {c.apelidoCliente ? <strong><TextoExterno texto={c.apelidoCliente} /></strong> : <span className="nota">sem apelido</span>}
        <button type="button" className="secundario" onClick={() => { setValor(c.apelidoCliente ?? ''); setEditando(true); }}>editar apelido</button>
        <ResultadoAcao res={salvar.res} okTexto="apelido salvo" />
      </span>
    );
  }
  return (
    <form className="linha-botoes" onSubmit={(e) => { e.preventDefault(); void salvar.rodar(valor); }}>
      <input type="text" aria-label="apelido do cliente" value={valor} maxLength={60} onChange={(e) => setValor(e.target.value)} placeholder="ex.: Maria (recepção)" />
      <button type="submit" disabled={salvar.ocupado}>Salvar</button>
      <button type="button" className="secundario" onClick={() => setEditando(false)}>Cancelar</button>
      <span className="nota">vale em todos os números da empresa; sem telefone ou documento; o histórico é mantido. Vazio remove.</span>
      <ResultadoAcao res={salvar.res} okTexto="apelido salvo" />
    </form>
  );
}

function AcoesConversa({ d, aoMudar }: { d: DetalheConversa; aoMudar: () => void }) {
  const { api, sessao } = useApp();
  const c = d.conversa;
  const [texto, setTexto] = useState('');
  const [orientacao, setOrientacao] = useState('');
  const [assunto, setAssunto] = useState('');
  const [responsavel, setResponsavel] = useState('');
  const [motivo, setMotivo] = useState('');

  const assumir = useAcao(useCallback(() => api.assumir(c.id), [api, c.id]), aoMudar);
  const liberar = useAcao(useCallback(() => api.liberar(c.id, c.versaoEstado), [api, c.id, c.versaoEstado]), aoMudar);
  const responder = useAcao(useCallback((t: string) => api.responder(c.id, t), [api, c.id]), aoMudar);
  const orientar = useAcao(useCallback((t: string, a: string) => api.orientar(c.id, t, a), [api, c.id]), aoMudar);
  const atribuir = useAcao(useCallback((r: string | null) => api.atribuir(c.id, r), [api, c.id]), aoMudar);
  const visto = useAcao(useCallback((ids: string[]) => api.marcarVisto(c.id, ids), [api, c.id]), aoMudar);
  const encerrar = useAcao(useCallback((m: string) => api.encerrarRetomada(c.id, m), [api, c.id]), aoMudar);

  const idCriado = orientar.res?.ok ? (orientar.res.dados as RespostaAcao | undefined)?.id : null;
  const sugestaoCriada = idCriado && ehGuid(idCriado) ? idCriado : null;
  const sinalizadas = d.mensagens.filter((m) => m.foraDeOperacao && !m.vistaPor && ehGuid(m.id)).map((m) => m.id);

  return (
    <Painel titulo="Ações (o backend decide)">
      <p className="nota">A interface não autoriza nada: cada ação vai à API, que aceita ou recusa conforme o papel, a atribuição e o estado.</p>
      <div className="acoes-grade">
        <div className="acao">
          <button type="button" disabled={assumir.ocupado} onClick={() => void assumir.rodar()}>Assumir</button>
          <ResultadoAcao res={assumir.res} />
        </div>
        <div className="acao">
          <button type="button" disabled={liberar.ocupado} onClick={() => void liberar.rodar()}>Liberar para a IA</button>
          <span className="nota">versão esperada <Mono>{c.versaoEstado}</Mono></span>
          <ResultadoAcao res={liberar.res} />
        </div>
        <form className="acao acao-larga" onSubmit={(e) => { e.preventDefault(); if (texto.trim()) void responder.rodar(texto).then((r) => { if (r.ok) setTexto(''); }); }}>
          <label>Responder ao cliente (pelo mesmo número)
            <textarea value={texto} maxLength={4096} rows={2} onChange={(e) => setTexto(e.target.value)} />
          </label>
          <button type="submit" disabled={responder.ocupado}>Responder</button>
          <ResultadoAcao res={responder.res} okTexto="aceito pelo backend (envio sujeito à validação)" />
        </form>
        <form className="acao acao-larga" onSubmit={(e) => { e.preventDefault(); if (orientacao.trim()) void orientar.rodar(orientacao, assunto).then((r) => { if (r.ok) setOrientacao(''); }); }}>
          <label>Orientação interna (vira sugestão REV, não fonte)
            <textarea value={orientacao} maxLength={4096} rows={2} onChange={(e) => setOrientacao(e.target.value)} />
          </label>
          <label>Assunto<input type="text" value={assunto} maxLength={100} onChange={(e) => setAssunto(e.target.value)} /></label>
          <button type="submit" disabled={orientar.ocupado}>Orientar</button>
          <ResultadoAcao res={orientar.res} />
          {sugestaoCriada && (
            <a href={hrefRota('conhecimento', sugestaoCriada)}>abrir a sugestão no Conhecimento (já ligada a esta conversa)</a>
          )}
        </form>
        <div className="acao acao-larga">
          <label>Atribuir a (id do usuário)
            <input type="text" className="mono" value={responsavel} placeholder="GUID do responsável" onChange={(e) => setResponsavel(e.target.value.trim())} />
          </label>
          <div className="linha-botoes">
            <button type="button" disabled={atribuir.ocupado} onClick={() => void atribuir.rodar(responsavel)}>Atribuir</button>
            <button type="button" className="secundario" disabled={atribuir.ocupado} onClick={() => void atribuir.rodar(sessao.usuario)}>Atribuir a mim</button>
            <button type="button" className="secundario" disabled={atribuir.ocupado} onClick={() => void atribuir.rodar(null)}>Remover atribuição</button>
          </div>
          <ResultadoAcao res={atribuir.res} />
        </div>
        <div className="acao">
          <button type="button" disabled={visto.ocupado || sinalizadas.length === 0} onClick={() => void visto.rodar(sinalizadas)}>
            Marcar {sinalizadas.length} sinal(is) como visto
          </button>
          <span className="nota">não assume, não resolve, não encerra</span>
          <ResultadoAcao res={visto.res} />
        </div>
        {c.marcadaRetomadaHumana && !c.retomadaEncerradaEm && (
          <form className="acao" onSubmit={(e) => { e.preventDefault(); void encerrar.rodar(motivo); }}>
            <label>Encerrar pendência de retomada (motivo)
              <input type="text" value={motivo} maxLength={500} onChange={(e) => setMotivo(e.target.value)} />
            </label>
            <button type="submit" disabled={encerrar.ocupado}>Encerrar retomada</button>
            <ResultadoAcao res={encerrar.res} />
          </form>
        )}
      </div>
    </Painel>
  );
}

export function Mensagens({ mensagens, selecionada, aoSelecionar }: { mensagens: MensagemConversa[]; selecionada?: string | null; aoSelecionar?: (id: string) => void }) {
  if (mensagens.length === 0) return <Vazio>Nenhuma mensagem.</Vazio>;
  return (
    <ol className="mensagens">
      {mensagens.map((m, i) => {
        const cliente = m.direcao === 'entrada';
        return (
          <li key={m.id || i} className={`mensagem ${cliente ? 'mensagem-cliente' : 'mensagem-empresa'} ${selecionada === m.id ? 'selecionada' : ''}`}>
            <div className="mensagem-meta">
              <span className="mensagem-origem">{cliente ? 'CLIENTE · texto não confiável' : 'EMPRESA · saída'}</span>
              <span className="mono">{hora(m.ocorridaEm)}</span>
              {m.foraDeOperacao && <Selo cor="sinal">fora de operação</Selo>}
              {m.vistaPor && <span className="nota">visto por <Mono>{curto(m.vistaPor)}</Mono> às <Mono>{hora(m.vistaEm)}</Mono></span>}
              {aoSelecionar && ehGuid(m.id) && (
                <button type="button" className="link" onClick={() => aoSelecionar(m.id)}>linha do tempo</button>
              )}
            </div>
            <div className="mensagem-texto"><TextoExterno texto={m.texto} origem={cliente ? 'cliente' : 'sistema'} /></div>
          </li>
        );
      })}
    </ol>
  );
}

const COR_CATEGORIA: Record<string, string> = {
  entrada: 'neutro', ia: 'humano', validacao: 'atencao', envio: 'ok', entrega: 'ok', humano: 'humano', estado: 'atencao', sinal: 'sinal',
};

function LinhaDoTempoTela({ id, mensagemId, aoLimpar }: { id: string; mensagemId: string | null; aoLimpar: () => void }) {
  const { api } = useApp();
  const carregar = useCallback(() => api.linhaDoTempo(id), [api, id]);
  const { res } = useRecurso(carregar);
  return (
    <Painel
      titulo={<>Linha do tempo {mensagemId && <>da mensagem <Mono>{curto(mensagemId)}</Mono></>}</>}
      acoes={mensagemId ? <button type="button" className="secundario" onClick={aoLimpar}>ver toda a conversa</button> : undefined}
    >
      <Carregado res={res}>
        {(l) => {
          const itens = mensagemId ? l.itens.filter((x) => x.mensagemId === mensagemId) : l.itens;
          if (itens.length === 0) return <Vazio>Nenhum registro.</Vazio>;
          return (
            <ol className="linha-do-tempo">
              {itens.map((x, i) => {
                const falha = /bloque|falh|recus/.test(x.tipo);
                return (
                  <li key={i} className={`ldt-item ldt-${falha ? 'falha' : (COR_CATEGORIA[x.categoria] ?? 'neutro')}`}>
                    <span className="mono">{hora(x.em)}</span>
                    <Selo cor={falha ? 'falha' : ((COR_CATEGORIA[x.categoria] ?? 'neutro') as 'neutro')}><TextoExterno texto={x.categoria} /></Selo>
                    <span className="mono ldt-tipo"><TextoExterno texto={x.tipo} /></span>
                    <span><TextoExterno texto={x.descricao} /></span>
                  </li>
                );
              })}
            </ol>
          );
        }}
      </Carregado>
    </Painel>
  );
}

