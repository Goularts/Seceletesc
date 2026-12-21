import { useCallback, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { AjusteAgrupamento, GrupoAssunto, PainelAgrupamentoAssuntos } from '../api/tipos';
import { Carregado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { Ajuda } from '../componentes/Ajuda';
import { SeloUso, SelosEstado } from '../componentes/EstadoOperacional';
import { hrefRota, navegar } from '../util/rotas';
import { FormularioNova } from './Conhecimento';
import { dataHora } from '../util/texto';

const AJUDA = 'Os assuntos e as solicitações são agrupados por regras fixas e versionadas (normalização, dicionário de sinônimos e '
  + 'regras de incompatibilidade), sem IA: o resultado é o mesmo com ou sem o motor ligado. Agrupar é só apresentação: nenhum '
  + 'conhecimento, assunto, conversa ou política é mesclado, renomeado ou alterado, e cada registro mantém id, versão, aprovação e auditoria.';

const NOME_ESCOPO: Record<string, string> = { Empresa: 'toda a empresa', Cliente: 'cliente no ID controle', Atendimento: 'uma conversa', Proposta: 'proposta (fora de uso)' };

const NOME_AJUSTE: Record<string, string> = { equivalencia: 'equivalência confirmada', associacao: 'associação', separacao: 'separação' };

type PedidoAjuste = { tipo: string; chaveOrigem?: string | null; chaveDestino?: string | null; alvoTipo?: string | null; alvoId?: string | null };

/**
 * Assuntos agrupados (QA Lote 05, QA-23, MEL-084 e MEL-085; decisões 81 b e c). Uso interno de supervisor e
 * administrador: o backend recusa os demais papéis na rota, no serviço e no banco.
 */
// eslint-disable-next-line @typescript-eslint/no-unused-vars -- a rota passa o id; esta tela não abre grupo pela URL
export function Agrupamento(_props: { id: string | null }) {
  const { sessao } = useApp();
  if (sessao.papel !== 'Supervisor' && sessao.papel !== 'Administrador') {
    return <Painel titulo="Assuntos agrupados"><Vazio>Disponível só para supervisor e administrador.</Vazio></Painel>;
  }
  return <TelaAgrupamento />;
}

function TelaAgrupamento() {
  const { api } = useApp();
  const painel = useRecurso(useCallback(() => api.agrupamentoAssuntos(), [api]));
  const [aberto, setAberto] = useState<string | null>(null);
  return (
    <Painel titulo={<>Assuntos agrupados <Ajuda rotulo="Assuntos agrupados" texto={AJUDA} /></>}>
      <Carregado res={painel.res}>
        {(p) => (
          <>
            <p className="nota" data-testid="agrupamento-resumo">
              {p.grupos.length} grupo(s) · {p.solicitacoesConsideradas} solicitação(ões) dos últimos 90 dias
              {p.solicitacoesSemAssunto > 0 && ` (${p.solicitacoesSemAssunto} sem assunto reconhecido)`} · regras <Mono>{p.versao}</Mono>
            </p>
            {p.grupos.length === 0 ? <Vazio>Nada para agrupar ainda.</Vazio> : (
              <ul className="grupos-assunto" aria-label="grupos de assunto">
                {p.grupos.map((g) => (
                  <li key={g.chave} className={aberto === g.chave ? 'aberto' : ''} data-testid="grupo-assunto">
                    <button type="button" className="grupo-cabecalho" aria-expanded={aberto === g.chave} onClick={() => setAberto(aberto === g.chave ? null : g.chave)}>
                      <strong><TextoExterno texto={g.titulo} /></strong>{' '}
                      <span className="nota">{g.conhecimentos.length} conhecimento(s) · {g.quantidadeSolicitacoes} solicitação(ões)</span>{' '}
                      <SeloUso estado={g.estado} />
                      {g.origem === 'ajuste_humano' && <> <Selo cor="sinal">ajuste humano</Selo></>}
                    </button>
                    {aberto === g.chave && <DetalheGrupo g={g} painel={p} aoMudar={painel.reler} />}
                  </li>
                ))}
              </ul>
            )}
            <Ajustes ajustes={p.ajustes} aoMudar={painel.reler} />
          </>
        )}
      </Carregado>
    </Painel>
  );
}

function DetalheGrupo({ g, painel, aoMudar }: { g: GrupoAssunto; painel: PainelAgrupamentoAssuntos; aoMudar: () => void }) {
  const { api } = useApp();
  const outros = painel.grupos.filter((x) => x.chave !== g.chave);
  const [destino, setDestino] = useState('');
  const ajustar = useAcao((a: PedidoAjuste) => api.ajustarAgrupamento(a), aoMudar);
  const tituloDe = (chave: string) => painel.grupos.find((x) => x.chave === chave)?.titulo ?? chave;

  return (
    <div className="grupo-detalhe" data-testid="grupo-detalhe">
      <p><SelosEstado estado={g.estado} /></p>
      <dl className="propriedades">
        <dt>por que estão juntos</dt><dd><TextoExterno texto={g.justificativa} /></dd>
        <dt>origem</dt><dd>{g.origem === 'ajuste_humano' ? 'regras e ajuste humano registrado' : 'regras fixas (sem IA)'}</dd>
        <dt>variações</dt><dd>{g.variacoes.length ? g.variacoes.map((v) => <Selo key={v} cor="neutro"><TextoExterno texto={v} /></Selo>) : '—'}</dd>
        <dt>na política</dt><dd>{g.assuntosNaPolitica.length ? g.assuntosNaPolitica.map((v) => <Selo key={v} cor="neutro"><TextoExterno texto={v} /></Selo>) : 'nenhum assunto da política'}</dd>
        <dt>solicitações por ID controle</dt>
        <dd>{Object.keys(g.solicitacoesPorNumero).length ? Object.entries(g.solicitacoesPorNumero).map(([n, q]) => <span key={n}><Mono>{n}</Mono>: {q}{' '}</span>) : '—'}</dd>
      </dl>

      <div className="linha-botoes">
        <label>Grupo de destino{' '}
          <select aria-label="grupo de destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
            <option value="">escolha o grupo…</option>
            {outros.map((x) => <option key={x.chave} value={x.chave}>{x.titulo}</option>)}
          </select>
        </label>
        <button type="button" disabled={ajustar.ocupado || !destino} onClick={() => void ajustar.rodar({ tipo: 'equivalencia', chaveOrigem: g.chave, chaveDestino: destino })}>
          Confirmar que equivale a {destino ? `"${tituloDe(destino)}"` : 'outro grupo'}
        </button>
      </div>

      <h4>Conhecimentos ({g.conhecimentos.length})</h4>
      {g.conhecimentos.length === 0 ? <Vazio>Nenhum conhecimento neste grupo.</Vazio> : (
        <table className="tabela">
          <thead><tr><th>Assunto</th><th>Uso</th><th>Escopo</th><th>Classificação</th><th>Validade</th><th>Ações</th></tr></thead>
          <tbody>
            {g.conhecimentos.map((c) => (
              <tr key={c.id}>
                <td>
                  <a href={hrefRota('conhecimento', c.id)} title={c.assuntoOriginal}><TextoExterno texto={c.titulo} /></a>
                  {c.titulo !== c.assuntoOriginal && <span className="nota"> (registrado como <TextoExterno texto={c.assuntoOriginal} />)</span>}
                  <span className="nota mono"> v{c.versao}</span>
                  {c.associado && <> <Selo cor="sinal">associado</Selo></>}
                  {c.separado && <> <Selo cor="sinal">separado</Selo></>}
                </td>
                <td><SeloUso estado={c.estado} /></td>
                <td>{c.escopoTipo ? NOME_ESCOPO[c.escopoTipo] ?? c.escopoTipo : '—'}{c.escopoNumero && <> · <Mono>{c.escopoNumero}</Mono></>}</td>
                <td>{c.classificacoes.join(', ') || '—'}</td>
                <td className="mono">{c.validoAte ? dataHora(c.validoAte) : '—'}</td>
                <td>
                  <button type="button" className="secundario" disabled={ajustar.ocupado} onClick={() => void ajustar.rodar({ tipo: 'separacao', alvoTipo: 'item', alvoId: c.id })}>Separar</button>{' '}
                  <button type="button" className="secundario" disabled={ajustar.ocupado || !destino} onClick={() => void ajustar.rodar({ tipo: 'associacao', chaveDestino: destino, alvoTipo: 'item', alvoId: c.id })}>
                    Mover para o destino
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      <h4>Solicitações recentes ({g.quantidadeSolicitacoes})</h4>
      {g.solicitacoesRecentes.length === 0 ? <Vazio>Sem solicitações nos últimos 90 dias.</Vazio> : (
        <ul className="lista-simples">
          {g.solicitacoesRecentes.map((s) => (
            <li key={s.mensagemId}>
              <Mono>{dataHora(s.recebidaEm)}</Mono> <Mono>{s.numeroEmpresa ?? '—'}</Mono>{' '}
              <a href={hrefRota('atendimentos', s.conversaId)}><TextoExterno texto={s.texto} /></a>
              {s.associada && <> <Selo cor="sinal">associada</Selo></>}{' '}
              <button type="button" className="secundario" disabled={ajustar.ocupado} onClick={() => void ajustar.rodar({ tipo: 'separacao', alvoTipo: 'mensagem', alvoId: s.mensagemId })}>Separar</button>{' '}
              <button type="button" className="secundario" disabled={ajustar.ocupado || !destino} onClick={() => void ajustar.rodar({ tipo: 'associacao', chaveDestino: destino, alvoTipo: 'mensagem', alvoId: s.mensagemId })}>Mover</button>
            </li>
          ))}
        </ul>
      )}

      <p className="nota">
        Confirmar equivalência, mover ou separar muda só esta apresentação e fica registrado com autor e data; pode ser desfeito em "Ajustes humanos".
        Grupos incompatíveis (por exemplo, retorno de solicitação e resultado de exame) não se juntam. Para criar ou alterar conhecimento, use o Conhecimento.
      </p>
      <ResultadoAcao res={ajustar.res} okTexto="ajuste registrado" />
      <CriarConhecimento g={g} />
    </div>
  );
}

/**
 * Criar conhecimento a partir do grupo (requisito herdado do MEL-082 pelo MEL-084): o fluxo normal do Conhecimento,
 * sempre em revisão. Só o assunto vem preenchido com o título do grupo; o conteúdo é escrito pela pessoa (nada do
 * texto dos clientes é copiado).
 */
function CriarConhecimento({ g }: { g: GrupoAssunto }) {
  const [criando, setCriando] = useState(false);
  if (!criando) {
    return <button type="button" className="secundario" onClick={() => setCriando(true)}>Criar conhecimento a partir do grupo</button>;
  }
  return <FormularioDoGrupo g={g} aoCancelar={() => setCriando(false)} />;
}

function FormularioDoGrupo({ g, aoCancelar }: { g: GrupoAssunto; aoCancelar: () => void }) {
  const { api } = useApp();
  const conversas = useRecurso(useCallback(() => api.conversas(), [api]));
  return (
    <>
      <FormularioNova
        titulo="Criar conhecimento (entra em revisão)"
        assuntos={[g.titulo, ...g.assuntosNaPolitica]}
        conversas={conversas.dados ?? []}
        aoSugerir={() => undefined}
        inicial={{ assunto: g.titulo, perm: { classificacoes: ['Publico'], escopoTipo: 'Empresa', escopoRef: null, validoAte: null, escopoNumero: null } }}
        aoCriado={(id) => navegar('conhecimento', id)}
      />
      <button type="button" className="secundario" onClick={aoCancelar}>Cancelar</button>
    </>
  );
}

function Ajustes({ ajustes, aoMudar }: { ajustes: AjusteAgrupamento[]; aoMudar: () => void }) {
  const { api } = useApp();
  const desfazer = useAcao((id: string) => api.desfazerAjuste(id), aoMudar);
  if (ajustes.length === 0) return null;
  return (
    <details className="ajustes-agrupamento">
      <summary>Ajustes humanos ({ajustes.length})</summary>
      <ul className="lista-simples">
        {ajustes.map((a) => (
          <li key={a.id}>
            <Mono>{dataHora(a.criadoEm)}</Mono> {NOME_AJUSTE[a.tipo] ?? a.tipo} por <TextoExterno texto={a.criadoPorNome ?? '—'} />
            {a.semEfeito && <> <Selo cor="atencao">sem efeito nesta versão das regras</Selo></>}{' '}
            <button type="button" className="secundario" disabled={desfazer.ocupado} onClick={() => void desfazer.rodar(a.id)}>Desfazer</button>
          </li>
        ))}
      </ul>
      <ResultadoAcao res={desfazer.res} okTexto="ajuste desfeito" />
    </details>
  );
}
