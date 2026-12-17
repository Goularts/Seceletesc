import { useEffect, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import type { AssuntoCatalogo, EstadoAssunto, EstadoOperacional, PisoPolitica, ResumoConhecimento, VersaoPoliticaResumo } from '../api/tipos';
import { SeloUso, SelosEstado } from '../componentes/EstadoOperacional';
import { Ajuda } from '../componentes/Ajuda';
import { Mono, NomeAssunto, Painel, Selo, TextoExterno } from '../componentes/base';
import { hrefRota } from '../util/rotas';
import { dataHora } from '../util/texto';
import {
  CLASSIFICACAO_DETALHE, CONDICOES_CLASSIFICACAO, GRUPOS_CLASSIFICACAO, PRAZOS_PRONTOS, ROTULO_CAMPO,
  assuntosParecidos, chaveAssunto, definirTratamento, textoPrazo, tratamentoDe, validadeMaximaPara,
  type FormPolitica, type TratamentoAssunto,
} from '../util/politica';
import { TEXTO_AVISO_USO } from './Conhecimento';

/**
 * Painéis da página Políticas (QA Lote 01). Tudo aqui altera só o rascunho da política: nada muda para a IA até o
 * administrador publicar, e o backend valida a publicação. Os assuntos são os da política e do catálogo do backend
 * (identificação estável); o conteúdo continua no Conhecimento, sem cópia nesta tela.
 */

// ------------------------------------------------------------------ caixa com ajuda (QA-04)

export function CaixaComAjuda({ rotulo, ajuda, valor, aoMudar, desabilitado }: {
  rotulo: string; ajuda: string; valor: boolean; aoMudar: (v: boolean) => void; desabilitado?: boolean;
}) {
  return (
    <div className="caixa-ajuda">
      <label className="inline">
        <input type="checkbox" checked={valor} disabled={desabilitado} onChange={(e) => aoMudar(e.target.checked)} />
        {rotulo}
      </label>
      <Ajuda rotulo={rotulo} texto={ajuda} />
    </div>
  );
}

// ------------------------------------------------------------------ assuntos como etiquetas (QA-02, QA-03)

const NOME_TRATAMENTO: Record<TratamentoAssunto, string> = {
  autonomo: 'A IA responde sozinha',
  humano: 'Sempre exige humano',
  fora: 'Fora das listas (vai para humano)',
};

/** Tratamento na política publicada, lido do estado do backend (para avisar que o rascunho só vale ao publicar). */
function tratamentoPublicado(e: EstadoOperacional): TratamentoAssunto {
  if (e.autonomia === 'exige_humano') return 'humano';
  if (e.autonomia === 'ia_autorizada') return 'autonomo';
  return 'fora';
}

const NOME_ESCOPO: Record<string, string> = { Empresa: 'toda a empresa', Cliente: 'um cliente no ID controle', Atendimento: 'uma conversa', Proposta: 'proposta (fora de uso)' };

/** Problema de formato do nome (o backend confere de novo ao publicar). */
function problemaNome(nome: string): string | null {
  const n = nome.trim();
  if (!n) return 'informe o nome do assunto';
  if (n.length > 100) return 'até 100 caracteres';
  if (n.includes(',')) return 'sem vírgula: cada assunto é uma etiqueta';
  if (/[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(n)) return 'sem quebras de linha nem caracteres invisíveis';
  return null;
}

interface Universo {
  catalogo: Map<string, AssuntoCatalogo>;
  itens: Map<string, ResumoConhecimento[]>;
  estados: Map<string, EstadoOperacional>;
}

function idCurto(id: string): string {
  return id.slice(0, 8);
}

/** Próxima seleção das etiquetas (QA-15). Sem acumular: só a clicada, ou nenhuma se ela era a única selecionada. */
export function proximaSelecao(atual: string[], nome: string, acumular: boolean): string[] {
  const k = chaveAssunto(nome);
  const ja = atual.some((x) => chaveAssunto(x) === k);
  if (acumular) return ja ? atual.filter((x) => chaveAssunto(x) !== k) : [...atual, nome];
  return ja && atual.length === 1 ? [] : [nome];
}

/**
 * `lateral` (QA-07): espaço da página de Políticas, à direita, onde o painel do assunto ou as ações em lote são
 * renderizados por portal. O estado continua aqui; sem o espaço (testes, tela estreita), o painel fica junto da lista.
 */
export function PainelAssuntos({ form, catalogo, conhecimentos, estados = [], versoes, aoMudar, lateral, aoMudarSelecao }: {
  form: FormPolitica; catalogo: AssuntoCatalogo[]; conhecimentos: ResumoConhecimento[]; estados?: EstadoAssunto[]; versoes: VersaoPoliticaResumo[];
  aoMudar: (f: FormPolitica) => void; lateral?: HTMLElement | null; aoMudarSelecao?: (quantos: number) => void;
}) {
  const [selecionados, setSelecionados] = useState<string[]>([]);
  useEffect(() => { aoMudarSelecao?.(selecionados.length); }, [selecionados.length, aoMudarSelecao]);
  const [novo, setNovo] = useState('');
  const [erroNovo, setErroNovo] = useState<string | null>(null);
  const [confirmarRemocao, setConfirmarRemocao] = useState(false);
  const [confirmarAutorizacao, setConfirmarAutorizacao] = useState(false);

  const u: Universo = {
    catalogo: new Map(catalogo.map((a) => [chaveAssunto(a.nome), a])),
    itens: conhecimentos.reduce((m, c) => {
      const k = chaveAssunto(c.assunto);
      m.set(k, [...(m.get(k) ?? []), c]);
      return m;
    }, new Map<string, ResumoConhecimento[]>()),
    estados: new Map(estados.map((e) => [chaveAssunto(e.assunto), e.estado])),
  };
  const unicos = (l: string[]) => {
    const vistos = new Set<string>();
    return l.map((x) => x.trim()).filter((x) => x && !vistos.has(chaveAssunto(x)) && vistos.add(chaveAssunto(x)));
  };
  const autonomos = unicos(form.assuntosAutonomos);
  const humanos = unicos(form.assuntosExigemHumano);
  const nasListas = new Set([...autonomos, ...humanos].map(chaveAssunto));
  // Só assuntos que já passaram por aprovação humana (estão no catálogo): sugestão pendente ou rejeitada pode trazer
  // texto do cliente ou nome de pessoa e aparece só como contagem (revisão final, guardiao 1 e seguranca 1).
  const doAtendimento = unicos(conhecimentos.filter((c) => c.nasceuEmAtendimento && c.assuntoId).map((c) => c.assunto));
  const pendentesAtendimento = conhecimentos.filter((c) => c.nasceuEmAtendimento && !c.assuntoId && c.status === 'Rev').length;
  const chavesAtendimento = new Set(doAtendimento.map(chaveAssunto));
  // Só assuntos de conhecimento aprovado e vigente: sugestão pendente pode ter vindo de texto do cliente.
  const outros = unicos(conhecimentos.filter((c) => c.status === 'Aprovado' && !c.expirado).map((c) => c.assunto))
    .filter((a) => !nasListas.has(chaveAssunto(a)) && !chavesAtendimento.has(chaveAssunto(a)));
  const parecidos = assuntosParecidos(form);

  const ehSelecionado = (nome: string) => selecionados.some((x) => chaveAssunto(x) === chaveAssunto(nome));
  // QA-15: clique simples seleciona só a etiqueta (de novo na única selecionada, desmarca); Ctrl + clique (Command no
  // macOS), ou o modo "Seleção múltipla" (toque e navegação sem teclado), adiciona ou remove da seleção.
  const [multipla, setMultipla] = useState(false);
  const clicar = (nome: string, acumular: boolean) => {
    setConfirmarRemocao(false);
    setConfirmarAutorizacao(false);
    setSelecionados(proximaSelecao(selecionados, nome, acumular || multipla));
  };
  const aplicar = (nomes: string[], t: TratamentoAssunto) => {
    aoMudar(definirTratamento(form, nomes, t));
    setConfirmarRemocao(false);
  };
  const adicionar = (t: TratamentoAssunto) => {
    const p = problemaNome(novo);
    if (p) { setErroNovo(p); return; }
    const nome = novo.trim();
    const existente = [...autonomos, ...humanos, ...doAtendimento, ...outros].find((x) => chaveAssunto(x) === chaveAssunto(nome));
    if (existente) {
      setErroNovo(`já existe como "${existente}": selecionado abaixo`);
      setSelecionados([existente]);
      return;
    }
    aoMudar(definirTratamento(form, [nome], t));
    setNovo('');
    setErroNovo(null);
    setSelecionados([nome]);
  };

  const etiqueta = (nome: string, estado?: EstadoOperacional) => {
    const cat = u.catalogo.get(chaveAssunto(nome));
    return (
      <button
        key={chaveAssunto(nome)}
        type="button"
        className={`etiqueta${ehSelecionado(nome) ? ' etiqueta-selecionada' : ''}`}
        aria-pressed={ehSelecionado(nome)}
        onClick={(e) => clicar(nome, e.ctrlKey || e.metaKey)}
      >
        <NomeAssunto nome={nome} id={cat?.id} semId="novo, sem ID" />
        {estado && <SeloUso estado={estado} />}
      </button>
    );
  };

  const um = selecionados.length === 1 ? selecionados[0] : null;
  const noLateral = (conteudo: ReactNode) => (lateral && selecionados.length > 0 ? createPortal(conteudo, lateral) : conteudo);
  const algumDoAtendimento = selecionados.some((x) => chavesAtendimento.has(chaveAssunto(x)));

  return (
    <Painel titulo="Assuntos">
      <p className="nota">
        Cada assunto é uma etiqueta com identificação própria. A IA só responde sozinha os da primeira lista, e ainda depende de conhecimento aprovado e do validador.
        Assunto fora das listas vai para humano; "exige humano" prevalece. Clique para ver um assunto; Ctrl + clique (Command no Mac) ou o botão
        "Seleção múltipla" para escolher vários, e aí aparecem as ações em lote.
      </p>
      <div className="linha-botoes">
        <button type="button" className="secundario" aria-pressed={multipla} data-testid="selecao-multipla" onClick={() => setMultipla(!multipla)}>
          Seleção múltipla: {multipla ? 'ligada' : 'desligada'}
        </button>
        {selecionados.length > 0 && <span className="nota" aria-live="polite">{selecionados.length === 1 ? '1 assunto selecionado' : `${selecionados.length} assuntos selecionados`}</span>}
      </div>
      <div className="assuntos-layout">
        <div className="assuntos-listas">
          <GrupoEtiquetas titulo={ROTULO_CAMPO.assuntosAutonomos} vazio="nenhum">{autonomos.map((a) => etiqueta(a))}</GrupoEtiquetas>
          <GrupoEtiquetas titulo={ROTULO_CAMPO.assuntosExigemHumano} vazio="nenhum">{humanos.map((a) => etiqueta(a))}</GrupoEtiquetas>
          <GrupoEtiquetas titulo="Assuntos que a IA responde sozinha cadastrados em atendimento" vazio="nenhum assunto nasceu de atendimento">
            {doAtendimento.map((a) => etiqueta(a, u.estados.get(chaveAssunto(a))))}
          </GrupoEtiquetas>
          {pendentesAtendimento > 0 && (
            <p className="nota" data-testid="pendentes-atendimento">
              {pendentesAtendimento === 1 ? '1 sugestão de atendimento aguarda' : `${pendentesAtendimento} sugestões de atendimento aguardam`} avaliação
              e não aparece{pendentesAtendimento === 1 ? '' : 'm'} aqui até ser aprovada{pendentesAtendimento === 1 ? '' : 's'}: <a href={hrefRota('conhecimento')}>avaliar no Conhecimento</a>.
            </p>
          )}
          {doAtendimento.length > 0 && (
            <p className="nota">
              Assuntos de conhecimento sugerido em atendimentos. Selecionar não autoriza nada: o tratamento só muda ao salvar no rascunho e publicar,
              e o conhecimento continua valendo só no escopo em que foi aprovado.
            </p>
          )}
          {outros.length > 0 && <GrupoEtiquetas titulo="Outros assuntos do conhecimento (fora das listas)" vazio="">{outros.map((a) => etiqueta(a, u.estados.get(chaveAssunto(a))))}</GrupoEtiquetas>}
          <div className="novo-assunto">
            <label className="campo-bloco">Novo assunto
              <input value={novo} maxLength={100} onChange={(e) => { setNovo(e.target.value); setErroNovo(null); }} />
            </label>
            <div className="linha-botoes">
              <button type="button" className="secundario" onClick={() => adicionar('autonomo')}>+ responde sozinha</button>
              <button type="button" className="secundario" onClick={() => adicionar('humano')}>+ exige humano</button>
            </div>
            {erroNovo && <p className="aviso-recusa" role="alert">{erroNovo}</p>}
          </div>
          {parecidos.length > 0 && (
            <p className="aviso-recusa" role="note">
              Assuntos iguais no uso (sem maiúsculas e acentos): {parecidos.map((g) => g.join(' / ')).join('; ')}. Deixe só uma forma; o backend recusa a publicação com repetidos.
            </p>
          )}
        </div>

        {noLateral(<>
        {selecionados.length > 1 && (
          <aside className="assunto-lateral" aria-label="ações em lote">
            <h3>{selecionados.length} assuntos selecionados</h3>
            <p className="nota"><TextoExterno texto={selecionados.join(', ')} /></p>
            {algumDoAtendimento && <AvisoAutorizacao />}
            <div className="linha-botoes">
              <button type="button" onClick={() => (algumDoAtendimento ? setConfirmarAutorizacao(true) : aplicar(selecionados, 'autonomo'))}>Responde sozinha</button>
              <button type="button" onClick={() => aplicar(selecionados, 'humano')}>Exige humano</button>
              <button type="button" className="secundario" onClick={() => setConfirmarRemocao(true)}>Remover</button>
              <button type="button" className="secundario" onClick={() => { setSelecionados([]); setConfirmarRemocao(false); }}>Limpar seleção</button>
            </div>
            {confirmarAutorizacao && (
              <div className="aviso-amplia" role="alertdialog" aria-label="confirmar autorização">
                <p>Há assuntos criados em atendimento na seleção. Confirma que os nomes podem ir à IA em todas as conversas da empresa?</p>
                <div className="linha-botoes">
                  <button type="button" onClick={() => { aplicar(selecionados, 'autonomo'); setConfirmarAutorizacao(false); }}>Confirmar autorização</button>
                  <button type="button" className="secundario" onClick={() => setConfirmarAutorizacao(false)}>Cancelar</button>
                </div>
              </div>
            )}
            {confirmarRemocao && (
              <ConfirmacaoRemocao
                quantos={selecionados.length}
                aoConfirmar={() => { aplicar(selecionados, 'fora'); setSelecionados([]); }}
                aoCancelar={() => setConfirmarRemocao(false)}
              />
            )}
            <p className="nota">As ações mudam só o rascunho; nada muda para a IA até publicar.</p>
          </aside>
        )}

        {um && (
          <DetalheAssunto
            key={chaveAssunto(um)}
            nome={um}
            form={form}
            catalogo={u.catalogo.get(chaveAssunto(um))}
            estado={u.estados.get(chaveAssunto(um))}
            itens={u.itens.get(chaveAssunto(um)) ?? []}
            doAtendimento={chavesAtendimento.has(chaveAssunto(um))}
            versoes={versoes}
            aoSalvar={(t) => aplicar([um], t)}
            aoRemover={() => { aplicar([um], 'fora'); }}
            aoFechar={() => setSelecionados([])}
          />
        )}
        </>)}
      </div>
    </Painel>
  );
}

function GrupoEtiquetas({ titulo, vazio, children }: { titulo: string; vazio: string; children: ReactNode[] }) {
  return (
    <section className="grupo-etiquetas" aria-label={titulo}>
      <h3>{titulo}</h3>
      {children.length > 0 ? <div className="etiquetas">{children}</div> : vazio && <p className="nota">{vazio}</p>}
    </section>
  );
}

function AvisoAutorizacao() {
  return (
    <p className="aviso-amplia" role="note">
      Assunto criado num atendimento: autorizar faz o <strong>nome</strong> do assunto ir à IA em todas as conversas da empresa.
      O conhecimento dele continua valendo só no escopo em que foi aprovado (não amplia o escopo).
    </p>
  );
}

function ConfirmacaoRemocao({ quantos, aoConfirmar, aoCancelar }: { quantos: number; aoConfirmar: () => void; aoCancelar: () => void }) {
  return (
    <div className="aviso-recusa" role="alertdialog" aria-label="confirmar remoção">
      <p>
        Remover {quantos === 1 ? 'o assunto' : `${quantos} assuntos`} das listas da política? Nada é apagado: o assunto continua no catálogo, o conhecimento
        continua no Conhecimento e a remoção fica registrada na próxima versão publicada.
      </p>
      <div className="linha-botoes">
        <button type="button" onClick={aoConfirmar}>Confirmar remoção</button>
        <button type="button" className="secundario" onClick={aoCancelar}>Cancelar</button>
      </div>
    </div>
  );
}

function tratamentoNaVersao(v: VersaoPoliticaResumo, nome: string): TratamentoAssunto {
  const k = chaveAssunto(nome);
  if (v.assuntosExigemHumano.some((x) => chaveAssunto(x) === k)) return 'humano';
  if (v.assuntosAutonomos.some((x) => chaveAssunto(x) === k)) return 'autonomo';
  return 'fora';
}

function DetalheAssunto({ nome, form, catalogo, estado, itens, doAtendimento, versoes, aoSalvar, aoRemover, aoFechar }: {
  nome: string; form: FormPolitica; catalogo: AssuntoCatalogo | undefined; estado: EstadoOperacional | undefined; itens: ResumoConhecimento[]; doAtendimento: boolean;
  versoes: VersaoPoliticaResumo[]; aoSalvar: (t: TratamentoAssunto) => void; aoRemover: () => void; aoFechar: () => void;
}) {
  const atual = tratamentoDe(form, nome);
  const [escolhido, setEscolhido] = useState<TratamentoAssunto>(atual);
  const [confirmando, setConfirmando] = useState(false);
  const [ciente, setCiente] = useState(false);
  const exigeCiencia = escolhido === 'autonomo' && atual !== 'autonomo' && doAtendimento;
  const publicado = estado ? tratamentoPublicado(estado) : 'fora';

  // Histórico: só as versões em que o tratamento deste assunto mudou.
  const historico: { versao: VersaoPoliticaResumo; t: TratamentoAssunto }[] = [];
  for (const v of [...versoes].sort((a, b) => a.versao - b.versao)) {
    const t = tratamentoNaVersao(v, nome);
    if (historico.length === 0 ? t !== 'fora' : historico[historico.length - 1].t !== t) historico.push({ versao: v, t });
  }

  return (
    <aside className="assunto-lateral" aria-label="assunto selecionado">
      <header className="assunto-lateral-cabecalho">
        <div>
          <p className="rotulo-secao">Assunto selecionado</p>
          <h3 className="titulo-assunto"><TextoExterno texto={nome} /></h3>
          {catalogo && <span className="id-tecnico" title={`#${catalogo.id}`}>#{idCurto(catalogo.id)}</span>}
        </div>
        <button type="button" className="secundario" onClick={aoFechar} aria-label="fechar">×</button>
      </header>
      <dl className="detalhes">
        <dt>identificação</dt>
        <dd>{catalogo ? <span className="id-tecnico">#{catalogo.id}</span> : 'sem ID ainda: recebe identificação ao publicar a política ou aprovar um conhecimento'}</dd>
        <dt>situação</dt>
        <dd data-testid="estado-assunto">
          {estado ? <SelosEstado estado={estado} /> : <span className="nota">ainda sem estado: o assunto não está na política publicada nem no conhecimento visível</span>}
          {doAtendimento && <Selo cor="sinal">nasceu em atendimento</Selo>}
          {estado && publicado !== atual && <p className="nota" data-testid="vale-ao-publicar">O rascunho muda o tratamento para "{NOME_TRATAMENTO[atual]}": vale só ao publicar. Até lá, vale o estado acima.</p>}
        </dd>
        <dt>autonomia</dt>
        <dd>{NOME_TRATAMENTO[atual]}{atual !== escolhido && <> → <strong>{NOME_TRATAMENTO[escolhido]}</strong> (não salvo)</>}</dd>
        <dt>exige conhecimento aprovado</dt>
        <dd>sim: a IA só responde com conhecimento aprovado, vigente e no escopo deste assunto, e o validador confere antes do envio</dd>
        <dt>esclarecimento</dt>
        <dd>{form.esclarecimentoPermitido ? 'permitido (configuração geral, até 2 seguidos)' : 'desligado (configuração geral)'}</dd>
        <dt>encaminhamento</dt>
        <dd>{atual === 'autonomo' ? 'quando falta conhecimento utilizável, autorização ou segurança' : 'sempre (o assunto não é respondido pela IA)'}</dd>
        <dt>aviso ao cliente</dt>
        <dd>{form.enviarAvisoTransferencia ? (form.textoAvisoTransferencia.trim() ? <TextoExterno texto={form.textoAvisoTransferencia} /> : 'nenhum (texto vazio)') : 'desligado: nenhum aviso sai'}</dd>
      </dl>

      <fieldset>
        <legend>Tratamento</legend>
        {(Object.keys(NOME_TRATAMENTO) as TratamentoAssunto[]).map((t) => (
          <label key={t} className="inline">
            <input type="radio" name="tratamento-assunto" checked={escolhido === t} onChange={() => setEscolhido(t)} />
            {NOME_TRATAMENTO[t]}
          </label>
        ))}
      </fieldset>
      {exigeCiencia && (
        <>
          <AvisoAutorizacao />
          <label className="inline">
            <input type="checkbox" checked={ciente} onChange={(e) => setCiente(e.target.checked)} />
            Confirmo que o nome deste assunto pode ir à IA em todas as conversas
          </label>
        </>
      )}
      <div className="linha-botoes">
        <button type="button" disabled={escolhido === atual || (exigeCiencia && !ciente)} onClick={() => aoSalvar(escolhido)}>Salvar</button>
        <button type="button" className="secundario" disabled={atual === 'fora'} onClick={() => setConfirmando(true)}>Remover</button>
      </div>
      {confirmando && <ConfirmacaoRemocao quantos={1} aoConfirmar={() => { setConfirmando(false); setEscolhido('fora'); aoRemover(); }} aoCancelar={() => setConfirmando(false)} />}
      <p className="nota">Salvar muda só o rascunho; nada muda para a IA até publicar.</p>

      <h4>Conhecimento relacionado</h4>
      {itens.length === 0 ? (
        <p className="nota">Nenhum conhecimento deste assunto: a IA não terá o que responder e a conversa vai para humano. <a href={hrefRota('conhecimento')}>Cadastrar em Conhecimento</a>.</p>
      ) : (
        <div className="rolagem-x"><table className="tabela compacta">
          <thead><tr><th>item</th><th>situação</th><th>escopo</th><th>classificação</th><th>validade</th></tr></thead>
          <tbody>
            {itens.map((i) => (
              <tr key={i.id}>
                <td><a href={hrefRota('conhecimento', i.id)}>abrir</a></td>
                <td>
                  <SelosEstado estado={i.estado} compacto />
                  {(i.avisosUsoIa ?? []).some((a) => Object.hasOwn(TEXTO_AVISO_USO, a)) && (
                    <span className="nota"> {(i.avisosUsoIa ?? []).filter((a) => Object.hasOwn(TEXTO_AVISO_USO, a)).map((a) => TEXTO_AVISO_USO[a]).join('; ')}</span>
                  )}
                </td>
                <td>{NOME_ESCOPO[i.escopoTipo ?? ''] ?? '—'}</td>
                <td>{i.classificacoes?.length ? i.classificacoes.map((c) => CLASSIFICACAO_DETALHE[c]?.nome ?? c).join(', ') : '—'}</td>
                <td className="mono">{i.validoAte ? dataHora(i.validoAte) : i.status === 'Aprovado' ? 'indefinida' : '—'}</td>
              </tr>
            ))}
          </tbody>
        </table></div>
      )}

      <h4>Histórico na política</h4>
      {historico.length === 0 ? <p className="nota">nunca esteve nas listas publicadas</p> : (
        <ul className="historico-assunto">
          {historico.map(({ versao: v, t }) => (
            <li key={v.versao}><Mono>v{v.versao}</Mono> {dataHora(v.publicadaEm)}{v.publicadaPorNome && <> · <TextoExterno texto={v.publicadaPorNome} /></>}: {NOME_TRATAMENTO[t]}</li>
          ))}
        </ul>
      )}
    </aside>
  );
}

// ------------------------------------------------------------------ classificações (QA-05)

export function PainelClassificacoes({ form, piso, mudar }: {
  form: FormPolitica; piso: PisoPolitica | null; mudar: <K extends keyof FormPolitica>(k: K, v: FormPolitica[K]) => void;
}) {
  const proibidas = new Set<string>([...GRUPOS_CLASSIFICACAO.proibidas, ...(piso?.classificacoesNuncaAutomaticas ?? [])]);
  const caixa = (c: string) => {
    if (proibidas.has(c)) return null;
    const d = CLASSIFICACAO_DETALHE[c];
    return (
      <div key={c} className="caixa-ajuda">
        <label className="inline">
          <input
            type="checkbox"
            checked={form.classificacoesPermitidas.includes(c)}
            onChange={(e) => mudar('classificacoesPermitidas', e.target.checked ? [...form.classificacoesPermitidas, c] : form.classificacoesPermitidas.filter((x) => x !== c))}
          />
          {d.nome}
        </label>
        <Ajuda rotulo={d.nome} texto={d.ajuda} />
        {CONDICOES_CLASSIFICACAO[c] && <p className="nota condicao">Condição: {CONDICOES_CLASSIFICACAO[c]}</p>}
      </div>
    );
  };
  return (
    <Painel titulo="Classificações liberadas para resposta automática">
      <p className="nota">
        Marcada = autorizada, desde que todas as outras condições sejam atendidas: assunto que a IA responde sozinha, conhecimento aprovado e vigente, escopo da conversa e validação do envio.
        Liberar não cria nem aprova conhecimento.
      </p>
      <h3>Podem ser liberadas</h3>
      {GRUPOS_CLASSIFICACAO.autorizaveis.map(caixa)}
      <h3>Com condições adicionais</h3>
      {(['Negociacao', 'Excecao'] as const).map(caixa)}
      <p className="nota">A IA não negocia, não concede exceção e não oferece nada: com NEG ou EXC, ela apenas informa a condição já aprovada para aquele cliente.</p>
      {!proibidas.has('Cliente') && (
        <fieldset className="bloco-cliente">
          <legend>Conhecimento de cliente (CLI)</legend>
          {caixa('Cliente')}
          <label className="inline">
            <input type="checkbox" checked={form.enviarConhecimentoClienteAoModelo} onChange={(e) => mudar('enviarConhecimentoClienteAoModelo', e.target.checked)} />
            {ROTULO_CAMPO.enviarConhecimentoClienteAoModelo}
          </label>
          <p className="nota">
            Existir não é estar autorizado: o conhecimento de cliente é cadastrado e aprovado no Conhecimento, independentemente destas caixas.
            Elas só decidem se a IA pode usá-lo, e as duas precisam estar ligadas. Mesmo assim, vale só para o mesmo cliente no mesmo número (decisão 39), nunca para outros.
          </p>
        </fieldset>
      )}
      <h3>Nunca enviadas automaticamente</h3>
      <ul className="proibidas">
        {[...proibidas].map((c) => (
          <li key={c}>
            <span aria-hidden="true">🔒</span> {CLASSIFICACAO_DETALHE[c]?.nome ?? c}
            <span className="nota"> — políticas fundamentais: nem o administrador libera.</span>
          </li>
        ))}
      </ul>
    </Painel>
  );
}

// ------------------------------------------------------------------ validade (QA-06)

const TODAS = ['Publico', 'Temporario', 'Cliente', 'Negociacao', 'Excecao', 'Interno', 'Restrito'];

export function PainelValidade({ form, mudar }: { form: FormPolitica; mudar: <K extends keyof FormPolitica>(k: K, v: FormPolitica[K]) => void }) {
  const [outros, setOutros] = useState<Set<string>>(() => new Set(TODAS.filter((c) => {
    const d = form.validadeMaximaDias[c];
    return d !== undefined && !PRAZOS_PRONTOS.some((p) => p.dias === d);
  })));
  const definir = (c: string, dias: number | undefined) => {
    const v = { ...form.validadeMaximaDias };
    if (dias === undefined) delete v[c];
    else v[c] = dias;
    mudar('validadeMaximaDias', v);
  };
  return (
    <Painel titulo="Validade do conhecimento">
      <p className="nota">
        São três coisas diferentes. <strong>Validade do item:</strong> a data escolhida no calendário ao aprovar cada conhecimento (tela Conhecimento).{' '}
        <strong>Prazo máximo:</strong> abaixo, por classificação, limita até quando essa data pode ir.{' '}
        <strong>Restrições obrigatórias:</strong> fora de Público, todo conhecimento precisa de validade, e conhecimento vencido nunca é usado.
      </p>
      <table className="tabela compacta">
        <thead><tr><th>classificação</th><th>prazo máximo</th><th>efeito</th></tr></thead>
        <tbody>
          {TODAS.map((c) => {
            const dias = form.validadeMaximaDias[c];
            const outro = outros.has(c);
            const valorSelect = outro ? 'outro' : dias === undefined ? '' : String(dias);
            const limite = validadeMaximaPara([c], form.validadeMaximaDias);
            return (
              <tr key={c}>
                <td>{CLASSIFICACAO_DETALHE[c]?.nome ?? c}</td>
                <td>
                  <select
                    aria-label={`prazo máximo: ${CLASSIFICACAO_DETALHE[c]?.nome ?? c}`}
                    value={valorSelect}
                    onChange={(e) => {
                      const s = new Set(outros);
                      if (e.target.value === 'outro') {
                        s.add(c);
                        setOutros(s);
                        return;
                      }
                      s.delete(c);
                      setOutros(s);
                      definir(c, e.target.value === '' ? undefined : Number(e.target.value));
                    }}
                  >
                    <option value="">sem limite próprio</option>
                    {PRAZOS_PRONTOS.map((p) => <option key={p.dias} value={String(p.dias)}>{p.rotulo}</option>)}
                    <option value="outro">outro (em dias)…</option>
                  </select>
                  {outro && (
                    <input
                      type="number" min={1} max={3650} step={1} className="dias" aria-label={`dias: ${CLASSIFICACAO_DETALHE[c]?.nome ?? c}`}
                      value={dias ?? ''}
                      onChange={(e) => definir(c, e.target.value === '' ? undefined : Number(e.target.value))}
                    />
                  )}
                </td>
                <td className="nota">
                  {limite
                    ? `atual: ${textoPrazo(dias)}. Um item aprovado hoje pode valer até ${limite.toLocaleDateString('pt-BR')}. O item cuja validade passar deste prazo não é usado; se o prazo for ampliado ou retirado, ele volta a ser usado.`
                    : c === 'Publico'
                      ? 'atual: sem limite. Pode ter validade indefinida, sempre sujeita a revisão e revogação.'
                      : 'atual: sem limite próprio. A data do item continua obrigatória.'}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </Painel>
  );
}
