import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { DetalheGrupoSolicitacao, GrupoSolicitacao, PermissoesConhecimento, ResultadoAgrupamento, ResumoConhecimento, ResumoConversa } from '../api/tipos';
import { Carregado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { Ajuda } from '../componentes/Ajuda';
import { hrefRota, navegar } from '../util/rotas';
import { dataHora, ehGuid } from '../util/texto';
import { FormularioNova, usoPelaIa } from './Conhecimento';

const AJUDA = 'A IA do laboratório lê as mensagens dos clientes (já mascaradas) e junta as que pedem a mesma coisa, por número de '
  + 'atendimento. É uma proposta para a sua revisão: os grupos não respondem ao cliente, não mudam a política e não criam '
  + 'conhecimento sozinhos. Pedidos que dependem dos dados do próprio cliente ficam num grupo só daquela conversa.';

const SITUACAO: Record<string, string> = {
  concluido: 'Agrupamento concluído: não há solicitações pendentes.',
  continua: 'Rodada encerrada pelo limite de tempo; continuando…',
  ocupado: 'Já há um agrupamento em andamento. Tente de novo em instantes.',
  fila_ia: 'Pausado: há mensagens de clientes esperando a IA. O atendimento tem prioridade.',
  teto: 'Limite diário de classificações da empresa atingido.',
  indisponivel: 'Motor de IA indisponível neste ambiente: nada foi classificado.',
  parado: 'Parado por você.',
};

/**
 * Solicitações agrupadas (QA-20, MEL-082). Uso interno da supervisão: a IA só propõe grupos; o humano consulta, remove,
 * separa, confirma e cria conhecimento pelo fluxo normal (sempre em revisão). Nada aqui responde ao cliente, muda a
 * política, dá autonomia à IA ou aprova conhecimento.
 */
export function Agrupamento({ id }: { id: string | null }) {
  const { sessao } = useApp();
  // O backend recusa o atendente na rota e no banco; aqui a tela nem chama a API.
  if (sessao.papel !== 'Supervisor' && sessao.papel !== 'Administrador') {
    return <Painel titulo="Solicitações agrupadas"><Vazio>Disponível só para supervisor e administrador.</Vazio></Painel>;
  }

  return <TelaAgrupamento id={id} />;
}

function TelaAgrupamento({ id }: { id: string | null }) {
  const { api } = useApp();
  const painel = useRecurso(useCallback(() => api.agrupamento(), [api]));
  const conhecimentos = useRecurso(useCallback(() => api.conhecimentos(), [api]));
  const conversas = useRecurso(useCallback(() => api.conversas(), [api]));

  return (
    <div className="grade-conhecimento">
      <Painel titulo={<span className="titulo-com-ajuda">Solicitações agrupadas <Ajuda rotulo="Solicitações agrupadas" texto={AJUDA} /></span>}>
        <BarraAgrupar aoTerminar={painel.reler} />
        <Carregado res={painel.res}>
          {(p) => (
            <>
              <p className="nota" data-testid="resumo-agrupamento">
                {p.pendentes} solicitação(ões) aguardando agrupamento · {p.falhas} sem classificação depois de 3 tentativas
                {!p.disponivel && ' · motor de IA indisponível neste ambiente'}
              </p>
              <TabelaGrupos grupos={p.grupos} selecionado={id} conhecimentos={conhecimentos.dados ?? []} />
            </>
          )}
        </Carregado>
      </Painel>
      <div className="conhecimento-lateral" data-testid="agrupamento-lateral">
        {id && ehGuid(id)
          ? <DetalheGrupo key={id} id={id} conhecimentos={conhecimentos.dados ?? []} conversas={conversas.dados ?? []}
              aoMudar={() => { painel.reler(); conhecimentos.reler(); }} />
          : <Painel titulo="Detalhe"><Vazio>Selecione um grupo para ver as solicitações e revisar.</Vazio></Painel>}
      </div>
    </div>
  );
}

function BarraAgrupar({ aoTerminar }: { aoTerminar: () => void }) {
  const { api } = useApp();
  const [rodando, setRodando] = useState(false);
  const [ultimo, setUltimo] = useState<{ situacao: string; classificadas: number; falhas: number; restantes: number } | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const parar = useRef(false);
  // Sair da tela encerra o laço depois do pedido em andamento (que termina no servidor); nada continua em segundo plano.
  useEffect(() => () => { parar.current = true; }, []);

  const agrupar = async () => {
    parar.current = false;
    setRodando(true);
    setErro(null);
    let total = { classificadas: 0, falhas: 0 };
    try {
      for (;;) {
        const r = await api.agrupar();
        if (!r.ok) { setErro(r.mensagem); break; }
        const d: ResultadoAgrupamento = r.dados;
        total = { classificadas: total.classificadas + d.classificadas, falhas: total.falhas + d.falhas };
        setUltimo({ ...total, situacao: d.situacao, restantes: d.restantes });
        aoTerminar();
        if (d.situacao !== 'continua') break;
        if (parar.current) { setUltimo({ ...total, situacao: 'parado', restantes: d.restantes }); break; }
      }
    } finally {
      setRodando(false);
    }
  };

  return (
    <div className="barra-agrupar">
      <button type="button" onClick={() => void agrupar()} disabled={rodando}>{rodando ? 'Agrupando…' : 'Agrupar agora'}</button>
      {rodando && <button type="button" className="secundario" onClick={() => { parar.current = true; }}>Parar</button>}
      {ultimo && (
        <span role="status" data-testid="situacao-agrupamento">
          {SITUACAO[ultimo.situacao] ?? ultimo.situacao} {ultimo.classificadas} classificada(s), {ultimo.falhas} sem classificação
          {ultimo.restantes > 0 && `, ${ultimo.restantes} restante(s)`}.
        </span>
      )}
      {erro && <span className="recusa" role="alert">{erro}</span>}
      <p className="nota">Uma rodada por vez, com limite de tempo; o agrupamento cede a vez às mensagens que esperam a IA.</p>
    </div>
  );
}

function relacionados(g: GrupoSolicitacao, conhecimentos: ResumoConhecimento[]): ResumoConhecimento[] {
  const chave = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
  return conhecimentos.filter((c) => c.id === g.itemConhecimentoId
    || (g.assuntoSugerido && chave(c.assunto) === chave(g.assuntoSugerido) && c.status === 'Aprovado'));
}

function TabelaGrupos({ grupos, selecionado, conhecimentos }: { grupos: GrupoSolicitacao[]; selecionado: string | null; conhecimentos: ResumoConhecimento[] }) {
  if (grupos.length === 0) return <Vazio>Nenhum grupo ainda. Use "Agrupar agora".</Vazio>;
  return (
    <table className="tabela" aria-label="grupos de solicitações">
      <thead>
        <tr><th>Assunto principal</th><th>Descrição</th><th>Solicitações</th><th>Situação</th><th>Conhecimento relacionado</th><th>Ações</th></tr>
      </thead>
      <tbody>
        {grupos.map((g) => {
          const rel = relacionados(g, conhecimentos);
          return (
            <tr key={g.id} className={g.id === selecionado ? 'selecionada' : undefined}>
              <td>
                <TextoExterno texto={g.rotulo} /> <span className="id-tecnico" title={g.id}>#{g.id.slice(0, 8)}</span>
                {g.assuntoSugerido && <div className="nota">assunto sugerido: <TextoExterno texto={g.assuntoSugerido} /></div>}
              </td>
              <td className="nota">{g.descricao ? <TextoExterno texto={g.descricao.length > 120 ? `${g.descricao.slice(0, 120)}…` : g.descricao} /> : '—'}</td>
              <td>{g.solicitacoes}</td>
              <td>
                <Selo cor={g.situacao === 'confirmado' ? 'ok' : 'atencao'}>{g.situacao === 'confirmado' ? 'confirmado' : 'proposto pela IA'}</Selo>
                {g.especifico && <> <Selo cor="humano">só desta conversa</Selo></>}
              </td>
              <td>{rel.length === 0 ? <span className="nota">nenhum</span> : `${rel.length} item(ns)`}</td>
              <td><a href={hrefRota('agrupamento', g.id)}>Abrir</a></td>
            </tr>
          );
        })}
      </tbody>
    </table>
  );
}

function DetalheGrupo({ id, conhecimentos, conversas, aoMudar }: {
  id: string; conhecimentos: ResumoConhecimento[]; conversas: ResumoConversa[]; aoMudar: () => void;
}) {
  const { api } = useApp();
  const det = useRecurso(useCallback(() => api.grupoSolicitacao(id), [api, id]));
  const mudou = useCallback(() => { det.reler(); aoMudar(); }, [det, aoMudar]);
  return (
    <Carregado res={det.res}>
      {(d) => <DetalheCarregado d={d} conhecimentos={conhecimentos} conversas={conversas} aoMudar={mudou} />}
    </Carregado>
  );
}

function DetalheCarregado({ d, conhecimentos, conversas, aoMudar }: {
  d: DetalheGrupoSolicitacao; conhecimentos: ResumoConhecimento[]; conversas: ResumoConversa[]; aoMudar: () => void;
}) {
  const { api } = useApp();
  const g = d.grupo;
  const [marcadas, setMarcadas] = useState<string[]>([]);
  const [rotuloSeparar, setRotuloSeparar] = useState('');
  const [rotuloConfirmar, setRotuloConfirmar] = useState(g.rotulo);
  const [removendo, setRemovendo] = useState<string | null>(null);
  const [criando, setCriando] = useState(false);
  const rel = relacionados(g, conhecimentos);

  const confirmar = useAcao(useCallback(
    () => api.confirmarGrupo(g.id, rotuloConfirmar.trim() === g.rotulo ? null : rotuloConfirmar.trim()), [api, g, rotuloConfirmar]), aoMudar);
  const separar = useAcao(useCallback(async () => {
    const r = await api.separarSolicitacoes(marcadas, rotuloSeparar.trim());
    if (r.ok) { setMarcadas([]); setRotuloSeparar(''); }
    return r;
  }, [api, marcadas, rotuloSeparar]), aoMudar);
  const remover = useAcao(useCallback(async () => {
    const r = await api.removerSolicitacao(removendo ?? '');
    setRemovendo(null);
    return r;
  }, [api, removendo]), aoMudar);
  const vincular = useAcao(useCallback((item: string) => api.vincularConhecimentoAoGrupo(g.id, item), [api, g.id]), aoMudar);

  // "Criar conhecimento": só preenche o formulário normal. O conteúdo é sempre escrito pelo humano; a abrangência não
  // tem padrão global, e grupo de uma conversa sugere só "um cliente em um ID controle".
  const inicial = useMemo(() => {
    const origem = g.especifico ? conversas.find((c) => c.id === d.solicitacoes[0]?.conversaId) : undefined;
    const perm: PermissoesConhecimento = origem?.clienteId
      ? { classificacoes: [], escopoTipo: 'Cliente', escopoRef: origem.clienteId, escopoNumero: origem.numeroEmpresa, validoAte: null }
      : { classificacoes: [], escopoTipo: null, escopoRef: null, escopoNumero: null, validoAte: null };
    return { assunto: g.assuntoSugerido ?? (g.situacao === 'confirmado' ? g.rotulo : ''), perm };
  }, [g, d.solicitacoes, conversas]);

  const alternar = (m: string) => setMarcadas((xs) => (xs.includes(m) ? xs.filter((x) => x !== m) : [...xs, m]));

  return (
    <>
      <Painel titulo={<>Grupo <span className="id-tecnico" title={g.id}>#{g.id.slice(0, 8)}</span></>}>
        <dl className="detalhe-grupo">
          <dt>Assunto principal</dt><dd><TextoExterno texto={g.rotulo} /></dd>
          <dt>Descrição</dt><dd>{g.descricao ? <TextoExterno texto={g.descricao} /> : '—'}</dd>
          <dt>Assunto sugerido (catálogo)</dt><dd>{g.assuntoSugerido ? <TextoExterno texto={g.assuntoSugerido} /> : 'nenhum'}</dd>
          <dt>Situação</dt>
          <dd>
            <Selo cor={g.situacao === 'confirmado' ? 'ok' : 'atencao'}>{g.situacao === 'confirmado' ? 'confirmado por humano' : 'proposto pela IA'}</Selo>
            {' '}{g.origem === 'humano' ? 'criado por humano' : 'criado pela IA'}
          </dd>
          <dt>ID controle</dt><dd><Mono>{g.numeroEmpresa}</Mono></dd>
          <dt>Solicitações</dt><dd>{g.solicitacoes}</dd>
        </dl>
        {g.especifico && <p className="nota">Pedido que depende dos dados do próprio cliente: o grupo é só desta conversa e nunca é juntado a outros clientes.</p>}

        <h3>Confirmar o grupo</h3>
        <form className="formulario" onSubmit={(e) => { e.preventDefault(); void confirmar.rodar(); }}>
          <label>Assunto principal (pode reescrever)
            <input value={rotuloConfirmar} maxLength={80} onChange={(e) => setRotuloConfirmar(e.target.value)} />
          </label>
          <p className="nota">Só grupos confirmados por um humano são mostrados à IA nas próximas classificações deste número. Antes de confirmar, confira que o assunto principal não tem nome de pessoa nem outro dado de cliente. Confirmar não aprova conhecimento.</p>
          <button type="submit" disabled={confirmar.ocupado}>{g.situacao === 'confirmado' ? 'Salvar assunto principal' : 'Confirmar grupo'}</button>
          <ResultadoAcao res={confirmar.res} okTexto="grupo confirmado" />
        </form>
      </Painel>

      <Painel titulo="Conhecimento relacionado">
        {rel.length === 0
          ? <Vazio>Nenhum conhecimento relacionado.</Vazio>
          : (
            <ul className="lista-simples">
              {rel.map((c) => {
                const uso = usoPelaIa(c);
                return (
                  <li key={c.id}>
                    <a href={hrefRota('conhecimento', c.id)}><TextoExterno texto={c.assunto} /></a>{' '}
                    <span className="id-tecnico">#{c.id.slice(0, 8)}</span>{' '}
                    <Selo cor={uso.cor}>{uso.rotulo}</Selo>
                    {c.id === g.itemConhecimentoId && <> <Selo cor="neutro">vinculado</Selo></>}
                  </li>
                );
              })}
            </ul>
          )}
        {g.especifico && !conversas.some((c) => c.id === d.solicitacoes[0]?.conversaId && c.clienteId)
          ? <p className="nota">Grupo de um único cliente, mas a conversa não está entre as que você pode ver agora: abra a conversa para criar o conhecimento no escopo do cliente.</p>
          : !criando
          ? <button type="button" className="secundario" onClick={() => setCriando(true)}>Criar conhecimento a partir do grupo</button>
          : (
            <>
              <FormularioNova
                titulo="Criar conhecimento (entra em revisão)"
                assuntos={g.assuntoSugerido ? [g.assuntoSugerido] : []}
                conversas={conversas}
                aoSugerir={() => undefined}
                inicial={inicial}
                aoCriado={(item) => { void vincular.rodar(item).then(() => { setCriando(false); navegar('agrupamento', g.id); }); }}
              />
              {g.especifico && <p className="nota">Este grupo é de um único cliente: mantenha a abrangência "Um cliente em um ID controle".</p>}
              <p className="nota">O conteúdo é escrito por você. O texto dos clientes não é copiado. A configuração entra em revisão e só é usada depois de aprovada.</p>
              <button type="button" className="link" onClick={() => setCriando(false)}>cancelar</button>
            </>
          )}
        <ResultadoAcao res={vincular.res} okTexto="conhecimento vinculado ao grupo (continua em revisão)" />
      </Painel>

      <Painel titulo={`Solicitações (${d.solicitacoes.length})`}>
        {d.solicitacoes.length === 0 ? <Vazio>Nenhuma solicitação neste grupo.</Vazio> : (
          <ul className="lista-solicitacoes" aria-label="solicitações do grupo">
            {d.solicitacoes.map((s) => (
              <li key={s.mensagemId}>
                <label className="inline">
                  <input type="checkbox" aria-label="selecionar solicitação" checked={marcadas.includes(s.mensagemId)} onChange={() => alternar(s.mensagemId)} />
                  <TextoExterno texto={s.texto} origem="cliente" />
                </label>
                <div className="nota">
                  {dataHora(s.ocorridaEm)} · <a href={hrefRota('atendimentos', s.conversaId)}>abrir conversa</a> ·{' '}
                  {removendo === s.mensagemId
                    ? <span role="group" aria-label="confirmar remoção">
                        Remover do agrupamento? Ela não volta a ser agrupada.{' '}
                        <button type="button" onClick={() => void remover.rodar()} disabled={remover.ocupado}>Confirmar remoção</button>{' '}
                        <button type="button" className="secundario" onClick={() => setRemovendo(null)}>Cancelar</button>
                      </span>
                    : <button type="button" className="link" onClick={() => setRemovendo(s.mensagemId)}>remover do grupo</button>}
                </div>
              </li>
            ))}
          </ul>
        )}
        <ResultadoAcao res={remover.res} okTexto="solicitação removida do agrupamento" />
        <form className="formulario" onSubmit={(e) => { e.preventDefault(); void separar.rodar(); }}>
          <label>Separar as selecionadas num grupo novo — assunto principal
            <input value={rotuloSeparar} maxLength={80} onChange={(e) => setRotuloSeparar(e.target.value)} />
          </label>
          <button type="submit" disabled={separar.ocupado || marcadas.length === 0 || !rotuloSeparar.trim()}>
            Separar {marcadas.length > 0 ? `${marcadas.length} selecionada(s)` : 'selecionadas'}
          </button>
          <ResultadoAcao res={separar.res} okTexto="grupo novo criado e confirmado" />
        </form>
      </Painel>
    </>
  );
}
