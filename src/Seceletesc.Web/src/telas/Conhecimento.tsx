import { useCallback, useMemo, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import {
  CLASSIFICACOES, ESCOPOS,
  type DetalheConhecimento, type PermissoesConhecimento, type ResumoConhecimento, type ResumoConversa, type VersaoConhecimento,
} from '../api/tipos';
import { Carregado, Mono, NomeAssunto, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { hrefRota } from '../util/rotas';
import { curto, dataHora, ehGuid } from '../util/texto';
import { lerFormulario, validadeMaximaPara } from '../util/politica';
import { SelosEstado, TEXTO_AUTONOMIA, TEXTO_CONHECIMENTO, TEXTO_USO } from '../componentes/EstadoOperacional';
import { Orientacoes } from './Orientacoes';

/**
 * Conhecimento (QA-02): o que a secretária sabe, organizado por assunto. Cada item é uma "configuração" com conteúdo,
 * abrangência, situação e ações; as versões ficam no histórico (a aprovação grava uma versão nova com as permissões de
 * quem aprova, por isso v1 = proposta e v2 = aprovada). Só pela API (invariantes 16, 17 e 20): o backend decide pelo
 * papel; a interface não autoriza nada. A abrangência é escolhida em seletores montados a partir das conversas que a
 * própria API mostra ao usuário, nunca por GUID digitado.
 */

const NOME_CLASSIFICACAO: Record<string, string> = {
  Publico: 'PUB · público', Interno: 'INT · interno', Temporario: 'TMP · temporário', Cliente: 'CLI · do cliente',
  Negociacao: 'NEG · negociação', Excecao: 'EXC · exceção', Restrito: 'RES · restrito',
};
const NOME_ESCOPO: Record<string, string> = { Empresa: 'Toda a empresa', Cliente: 'Um cliente em um ID controle', Atendimento: 'Somente uma conversa' };
const AMPLITUDE: Record<string, number> = { Atendimento: 0, Cliente: 1, Empresa: 2 };
const ALTO_RISCO: readonly string[] = ['Cliente', 'Negociacao', 'Excecao', 'Restrito'];

interface Situacao { rotulo: string; cor: 'ok' | 'atencao' | 'falha' | 'neutro' | 'sinal'; emUso: boolean }

/** INT e RES nunca são divulgados automaticamente (decisão 32): "em uso" não quer dizer "a IA envia ao cliente". */
const NUNCA_AUTOMATICAS = ['Interno', 'Restrito'];

export function situacaoDe(c: ResumoConhecimento, classificacoes?: readonly string[]): Situacao {
  const s = situacaoBase(c);
  if (s.emUso && classificacoes?.some((x) => NUNCA_AUTOMATICAS.includes(x))) {
    return { ...s, rotulo: 'aprovado · nunca enviado automaticamente ao cliente', cor: 'neutro' };
  }
  return s;
}

/** Motivos, calculados pelo backend, pelos quais a IA não usa um item (critério A6). */
export const TEXTO_AVISO_USO: Record<string, string> = {
  assunto_nao_autonomo: 'o assunto não está entre os que a IA responde sozinha',
  assunto_exige_humano: 'o assunto exige atendimento humano',
  classificacao_nao_permitida: 'a classificação não é liberada para resposta automática',
  conhecimento_de_cliente_minimizado: 'conhecimento de cliente não é enviado à IA',
  expirado: 'a validade venceu',
  sem_validade: 'falta validade (obrigatória fora de Público)',
  validade_acima_da_politica: 'a validade passa do prazo máximo da política',
  escopo_proposta: 'escopo de proposta não é usado (decisão 18)',
  cliente_sem_numero: 'escopo de cliente sem o número de atendimento (decisão 39): reaprove indicando o número',
};

/** Avisos que impedem o uso de um item aprovado (os de status já aparecem no selo). */
export function avisosDeUso(c: ResumoConhecimento): string[] {
  return (c.avisosUsoIa ?? []).filter((a) => Object.hasOwn(TEXTO_AVISO_USO, a));
}

/** Avisos que dependem da política da empresa (ajustáveis só pelo administrador, na página Políticas). */
export const AVISOS_DA_POLITICA = ['assunto_nao_autonomo', 'assunto_exige_humano', 'classificacao_nao_permitida', 'conhecimento_de_cliente_minimizado'];

export function AvisoUsoIa({ item }: { item: ResumoConhecimento }) {
  const { sessao } = useApp();
  const avisos = avisosDeUso(item);
  if (avisos.length === 0) return null;
  const daPolitica = avisos.some((a) => AVISOS_DA_POLITICA.includes(a));
  return (
    <p className="aviso-recusa" role="note">
      A IA não vai usar este item: {avisos.map((a) => TEXTO_AVISO_USO[a]).join('; ')}.
      {daPolitica && (sessao.papel === 'Administrador'
        ? <> <a href={hrefRota('politicas')}>Ajustar em Políticas</a>.</>
        : ' A política da empresa é ajustada pelo administrador.')}
    </p>
  );
}

function situacaoBase(c: ResumoConhecimento): Situacao {
  if (c.status === 'Revogado') return { rotulo: 'revogado (arquivado)', cor: 'falha', emUso: false };
  if (c.status === 'Rejeitado') return { rotulo: 'rejeitado (arquivado)', cor: 'falha', emUso: false };
  if (c.status === 'Rev') return { rotulo: 'em revisão · não é usado', cor: 'atencao', emUso: false };
  if (c.status === 'Aprovado' && (c.expirado || c.precisaReavaliacao)) {
    return { rotulo: c.expirado ? 'fora de uso · validade vencida' : 'fora de uso · precisa reavaliação', cor: 'sinal', emUso: false };
  }
  if (c.status === 'Aprovado' && avisosDeUso(c).length > 0) return { rotulo: 'aprovado · a IA não usa', cor: 'sinal', emUso: false };
  if (c.status === 'Aprovado') return { rotulo: 'em uso', cor: 'ok', emUso: true };
  return { rotulo: c.status, cor: 'neutro', emUso: false };
}


/** Rótulo do contato: apelido, senão o número (telefone). Só a partir das linhas que a API mostrou por inteiro. */
function rotuloContato(c: ResumoConversa): string {
  return c.apelidoCliente ? `${c.apelidoCliente} · ${c.waIdCliente}` : c.waIdCliente;
}

/** Abrangência por extenso, resolvida só pelas conversas visíveis ao usuário (revisão preventiva, seguranca 10). */
export function abrangenciaTexto(tipo: string | null | undefined, ref: string | null | undefined, numero: string | null | undefined, conversas: ResumoConversa[]): string {
  if (tipo === 'Empresa') return 'Toda a empresa';
  if (tipo === 'Cliente') {
    const c = conversas.find((x) => x.clienteId && x.clienteId === ref);
    return `Cliente (apelido) ${c ? rotuloContato(c) : 'fora da sua visão'} · ID controle ${numero ?? '—'}`;
  }
  if (tipo === 'Atendimento') {
    const c = conversas.find((x) => x.id === ref && x.clienteId);
    return c ? `Somente a conversa com ${rotuloContato(c)} · ID controle ${c.numeroEmpresa ?? '—'}` : 'Somente uma conversa (fora da sua visão)';
  }
  return tipo ?? '—';
}

/** Situação atual do registro (QA-19): só o status do item; o uso pela IA é outra coluna. */
export function situacaoAtual(c: ResumoConhecimento): { rotulo: string; cor: Situacao['cor'] } {
  if (c.status === 'Rev') return { rotulo: 'em revisão', cor: 'atencao' };
  if (c.status === 'Aprovado') return { rotulo: 'aprovado', cor: 'ok' };
  if (c.status === 'Rejeitado') return { rotulo: 'rejeitado (arquivado)', cor: 'falha' };
  if (c.status === 'Revogado') return { rotulo: 'revogado (arquivado)', cor: 'falha' };
  return { rotulo: c.status, cor: 'neutro' };
}

/**
 * Uso pela IA (QA-19): derivado só do que o backend calcula sobre a versão vigente (status, vencimento, reavaliação e
 * `avisosUsoIa`), sem regra própria na tela (decisão 79). "Pode ser usado" não promete mais do que isso: o item vale só
 * nas conversas do escopo, e o validador confere de novo antes de cada envio (revisão preventiva, guardião 8).
 */
export function usoPelaIa(c: ResumoConhecimento): { rotulo: string; cor: Situacao['cor']; pode: boolean; motivo: string | null } {
  if (c.status === 'Rev') return { rotulo: 'não utilizado', cor: 'neutro', pode: false, motivo: 'ainda não aprovado' };
  if (c.status !== 'Aprovado') return { rotulo: 'não utilizado', cor: 'neutro', pode: false, motivo: 'arquivado' };
  if (c.expirado) return { rotulo: 'não utilizado', cor: 'sinal', pode: false, motivo: 'a validade venceu' };
  if (c.precisaReavaliacao) return { rotulo: 'não utilizado', cor: 'sinal', pode: false, motivo: 'precisa reavaliação' };
  const avisos = avisosDeUso(c);
  if (avisos.length > 0) return { rotulo: 'não utilizado', cor: 'sinal', pode: false, motivo: avisos.map((a) => TEXTO_AVISO_USO[a]).join('; ') };
  if (c.classificacoes?.some((x) => NUNCA_AUTOMATICAS.includes(x))) {
    return { rotulo: 'só interno', cor: 'neutro', pode: false, motivo: 'INT e RES nunca são enviados automaticamente ao cliente' };
  }
  return { rotulo: 'pode ser usado', cor: 'ok', pode: true, motivo: 'nas conversas do escopo, sempre conferido pelo validador antes do envio' };
}

type Ordem = 'assunto' | 'abrangencia' | 'situacao' | 'uso' | 'criado';

/** Título legível calculado pelo backend (QA-23); sem ele, o nome gravado. */
export function tituloAssunto(c: ResumoConhecimento): string {
  return c.assuntoTitulo?.trim() || c.assunto;
}

/** Autonomia (política) e uso, as duas dimensões da IA, com o motivo no título. */
function SelosEstadoIa({ c }: { c: ResumoConhecimento }) {
  if (!c.estado) return <span className="nota">—</span>;
  const a = TEXTO_AUTONOMIA[c.estado.autonomia] ?? { texto: c.estado.autonomia, cor: 'neutro' as const };
  const u = TEXTO_USO[c.estado.uso] ?? { texto: c.estado.uso, cor: 'neutro' as const };
  const motivo = c.estado.motivos.map((m) => TEXTO_AVISO_USO[m] ?? m).join('; ');
  return (
    <>
      <span title={'ajuda' in a ? a.ajuda : undefined}><Selo cor={a.cor}>{a.texto}</Selo></span>{' '}
      <span title={motivo || ('condicao' in u ? u.condicao : undefined)}><Selo cor={u.cor}>{u.texto}</Selo></span>
    </>
  );
}
const POR_PAGINA = 25;

function textoEscopoCurto(tipo: string | null | undefined): string {
  return tipo === 'Empresa' ? 'Toda a empresa' : tipo === 'Cliente' ? 'Um cliente' : tipo === 'Atendimento' ? 'Uma conversa' : '—';
}

export function Conhecimento({ id }: { id: string | null }) {
  const { api } = useApp();
  const [reavaliacao, setReavaliacao] = useState(false);
  const lista = useRecurso(useCallback(() => api.conhecimentos(undefined, reavaliacao), [api, reavaliacao]));
  const conversasRes = useRecurso(useCallback(() => api.conversas(), [api]));
  const conversas = conversasRes.dados ?? [];

  return (
    <div className="grade-conhecimento">
      <Painel
        titulo="Conhecimento"
        acoes={
          <div className="filtros">
            <label className="inline"><input type="checkbox" checked={reavaliacao} onChange={(e) => setReavaliacao(e.target.checked)} /> precisa reavaliação</label>
            <a href={hrefRota('conhecimento')} className="botao-link">+ nova configuração</a>
          </div>
        }
      >
        <Carregado res={lista.res}>
          {(cs) => <TabelaConhecimento itens={cs} selecionado={id} conversas={conversas} />}
        </Carregado>
      </Painel>
      <div className="conhecimento-lateral" data-testid="conhecimento-lateral">
        {id && ehGuid(id)
          ? <DetalheItem key={id} id={id} conversas={conversas} aoMudar={lista.reler} />
          : <FormularioNova assuntos={[...new Set((lista.dados ?? []).map((c) => c.assunto))]} conversas={conversas} aoSugerir={lista.reler} />}
      </div>
    </div>
  );
}

/**
 * Tabela consolidada (QA-19, MEL-081): uma linha por item de conhecimento (configuração lógica), com a versão vigente.
 * Itens diferentes do mesmo assunto continuam linhas diferentes (com o #id); versões e auditoria só no detalhe.
 */
function TabelaConhecimento({ itens, selecionado, conversas }: { itens: ResumoConhecimento[]; selecionado: string | null; conversas: ResumoConversa[] }) {
  const [busca, setBusca] = useState('');
  const [assunto, setAssunto] = useState('');
  const [situacao, setSituacao] = useState('');
  const [abrangencia, setAbrangencia] = useState('');
  const [uso, setUso] = useState('');
  const [ordem, setOrdem] = useState<{ campo: Ordem; desc: boolean }>({ campo: 'assunto', desc: false });
  const [pagina, setPagina] = useState(0);

  const assuntos = useMemo(() => [...new Map(itens.map((c) => [c.assunto.trim().toLocaleLowerCase('pt-BR'), c.assunto.trim()])).values()]
    .sort((a, b) => a.localeCompare(b, 'pt-BR')), [itens]);

  const filtrados = useMemo(() => {
    const b = busca.trim().toLocaleLowerCase('pt-BR').replace(/^#/, '');
    const linhas = itens.filter((c) => {
      if (b && !c.assunto.toLocaleLowerCase('pt-BR').includes(b) && !tituloAssunto(c).toLocaleLowerCase('pt-BR').includes(b) && !c.id.startsWith(b)) return false;
      if (assunto && c.assunto.trim().toLocaleLowerCase('pt-BR') !== assunto.toLocaleLowerCase('pt-BR')) return false;
      if (situacao === 'pendentes' && !(c.status === 'Rev' || c.temEdicaoPendente)) return false;
      if (situacao && situacao !== 'pendentes' && c.status !== situacao) return false;
      if (abrangencia && c.escopoTipo !== abrangencia) return false;
      if (uso && c.estado?.uso !== uso) return false;
      return true;
    });
    const valor = (c: ResumoConhecimento): string => {
      switch (ordem.campo) {
        case 'abrangencia': return textoEscopoCurto(c.escopoTipo);
        case 'situacao': return TEXTO_CONHECIMENTO[c.estado?.conhecimento ?? '']?.texto ?? c.status;
        case 'uso': return `${TEXTO_USO[c.estado?.uso ?? '']?.texto ?? ''} ${TEXTO_AUTONOMIA[c.estado?.autonomia ?? '']?.texto ?? ''}`;
        case 'criado': return c.criadoEm;
        default: return tituloAssunto(c);
      }
    };
    return [...linhas].sort((x, y) => (ordem.desc ? -1 : 1) * (valor(x).localeCompare(valor(y), 'pt-BR') || x.id.localeCompare(y.id)));
  }, [itens, busca, assunto, situacao, abrangencia, uso, ordem]);

  // Títulos legíveis iguais para nomes originais diferentes: o original aparece (segurança M7).
  const colisoes = useMemo(() => {
    const porTitulo = new Map<string, Set<string>>();
    for (const c of itens) {
      const t = tituloAssunto(c).toLocaleLowerCase('pt-BR');
      porTitulo.set(t, (porTitulo.get(t) ?? new Set()).add(c.assunto));
    }
    return new Set([...porTitulo].filter(([, nomes]) => nomes.size > 1).map(([t]) => t));
  }, [itens]);

  const paginas = Math.max(1, Math.ceil(filtrados.length / POR_PAGINA));
  const atual = Math.min(pagina, paginas - 1);
  const visiveis = filtrados.slice(atual * POR_PAGINA, (atual + 1) * POR_PAGINA);
  const ordenar = (campo: Ordem) => { setOrdem((o) => ({ campo, desc: o.campo === campo ? !o.desc : false })); setPagina(0); };
  const cab = (campo: Ordem, rotulo: string) => (
    <th aria-sort={ordem.campo === campo ? (ordem.desc ? 'descending' : 'ascending') : 'none'}>
      <button type="button" className="cabecalho-ordenavel" onClick={() => ordenar(campo)}>
        {rotulo}{ordem.campo === campo ? (ordem.desc ? ' ▼' : ' ▲') : ''}
      </button>
    </th>
  );
  const filtro = (f: () => void) => { f(); setPagina(0); };

  return (
    <div className="tabela-conhecimento">
      <div className="filtros-conhecimento">
        <label className="campo-bloco">Buscar<input value={busca} placeholder="assunto ou #id" onChange={(e) => filtro(() => setBusca(e.target.value))} /></label>
        <label className="campo-bloco">Assunto
          <select value={assunto} onChange={(e) => filtro(() => setAssunto(e.target.value))}>
            <option value="">todos</option>
            {assuntos.map((a) => <option key={a} value={a}>{a}</option>)}
          </select>
        </label>
        <label className="campo-bloco">Situação
          <select value={situacao} onChange={(e) => filtro(() => setSituacao(e.target.value))}>
            <option value="">todas</option>
            <option value="pendentes">pendentes de revisão</option>
            <option value="Aprovado">aprovado</option>
            <option value="Rev">em revisão</option>
            <option value="Rejeitado">rejeitado</option>
            <option value="Revogado">revogado</option>
          </select>
        </label>
        <label className="campo-bloco">Abrangência
          <select value={abrangencia} onChange={(e) => filtro(() => setAbrangencia(e.target.value))}>
            <option value="">todas</option>
            <option value="Empresa">toda a empresa</option>
            <option value="Cliente">um cliente</option>
            <option value="Atendimento">uma conversa</option>
          </select>
        </label>
        <label className="campo-bloco">Uso pela IA
          <select value={uso} onChange={(e) => filtro(() => setUso(e.target.value))}>
            <option value="">todos</option>
            <option value="em_uso">em uso pela IA</option>
            <option value="nao_usado">não usado pela IA</option>
            <option value="so_consulta_humana">só consulta humana</option>
          </select>
        </label>
      </div>
      <p className="nota">
        Uma linha por configuração, com a versão vigente; versões, aprovações e auditoria ficam no detalhe. "Aprovado" é o estado do conhecimento;
        "Em uso pela IA" vale só nas conversas do escopo, com o número ativo, e o backend confere de novo a cada resposta. Hoje, ampliar o prazo máximo na política devolve ao uso o item que tinha passado do
        prazo (decisão 80; a correção está planejada).
      </p>
      {visiveis.length === 0 ? <Vazio>Nenhuma configuração visível para este perfil com estes filtros.</Vazio> : (
        <table className="tabela compacta" aria-label="configurações de conhecimento">
          <thead>
            <tr>{cab('assunto', 'Assunto')}{cab('abrangencia', 'Abrangência')}{cab('situacao', 'Conhecimento')}{cab('uso', 'IA (política e uso)')}<th>Orientações</th>{cab('criado', 'Criada')}<th>Ações</th></tr>
          </thead>
          <tbody>
            {visiveis.map((c) => {
              const s = situacaoAtual(c);
              const titulo = tituloAssunto(c);
              return (
                <tr key={c.id} className={c.id === selecionado ? 'selecionada' : ''} aria-selected={c.id === selecionado}>
                  <td>
                    <span className="nome-assunto-nome" title={c.assunto}><TextoExterno texto={titulo} /></span>
                    {colisoes.has(titulo.toLocaleLowerCase('pt-BR')) && titulo !== c.assunto && <span className="nota"> (registrado como <TextoExterno texto={c.assunto} />)</span>}
                  </td>
                  <td title={abrangenciaTexto(c.escopoTipo, c.escopoRef, c.escopoNumero, conversas)}>{textoEscopoCurto(c.escopoTipo)}</td>
                  <td>
                    {c.estado
                      ? <Selo cor={TEXTO_CONHECIMENTO[c.estado.conhecimento]?.cor ?? 'neutro'}>{TEXTO_CONHECIMENTO[c.estado.conhecimento]?.texto ?? c.estado.conhecimento}</Selo>
                      : <Selo cor={s.cor}>{s.rotulo}</Selo>}
                    {c.temEdicaoPendente && <> <Selo cor="atencao">edição pendente</Selo></>}
                    <span className="nota mono"> v{c.versaoVigente}{c.ultimaVersao !== c.versaoVigente ? ` (última v${c.ultimaVersao})` : ''}</span>
                  </td>
                  <td><SelosEstadoIa c={c} /></td>
                  <td>{c.orientacoesAprovadas ? `${c.orientacoesAprovadas} aprovada(s)` : '—'}</td>
                  <td className="mono">{dataHora(c.criadoEm)}</td>
                  <td><a href={hrefRota('conhecimento', c.id)} aria-label={`abrir ${c.assunto} #${c.id.slice(0, 8)}`}>Abrir</a></td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      <div className="paginacao">
        <span className="nota">{filtrados.length} configuração(ões){filtrados.length !== itens.length ? ` de ${itens.length}` : ''}</span>
        <button type="button" className="secundario" disabled={atual === 0} onClick={() => setPagina(atual - 1)}>Anterior</button>
        <span className="nota">página {atual + 1} de {paginas}</span>
        <button type="button" className="secundario" disabled={atual >= paginas - 1} onClick={() => setPagina(atual + 1)}>Próxima</button>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ abrangência e permissões

interface OpcaoCliente { clienteId: string; numero: string; rotulo: string }

function opcoesCliente(conversas: ResumoConversa[]): OpcaoCliente[] {
  const m = new Map<string, OpcaoCliente>();
  for (const c of conversas) {
    if (!c.clienteId || !c.numeroEmpresa) continue; // telefone oculto: fora do seletor (decisão 53)
    const k = `${c.clienteId}|${c.numeroEmpresa}`;
    if (!m.has(k)) m.set(k, { clienteId: c.clienteId, numero: c.numeroEmpresa, rotulo: `${rotuloContato(c)} · ID controle ${c.numeroEmpresa}` });
  }
  return [...m.values()].sort((a, b) => a.rotulo.localeCompare(b.rotulo, 'pt-BR'));
}

function SeletorAbrangencia({ valor, aoMudar, conversas, origem }: {
  valor: PermissoesConhecimento; aoMudar: (p: PermissoesConhecimento) => void; conversas: ResumoConversa[]; origem?: ResumoConversa | null;
}) {
  const clientes = opcoesCliente(conversas);
  const visiveis = conversas.filter((c) => c.clienteId);
  const escolherTipo = (t: string) => {
    if (t === 'Empresa') aoMudar({ ...valor, escopoTipo: 'Empresa', escopoRef: null, escopoNumero: null });
    else if (t === 'Cliente') {
      const o = origem?.clienteId && origem.numeroEmpresa ? { clienteId: origem.clienteId, numero: origem.numeroEmpresa } : clientes[0];
      aoMudar({ ...valor, escopoTipo: 'Cliente', escopoRef: o?.clienteId ?? null, escopoNumero: o?.numero ?? null });
    } else aoMudar({ ...valor, escopoTipo: 'Atendimento', escopoRef: origem?.id ?? visiveis[0]?.id ?? null, escopoNumero: null });
  };
  return (
    <fieldset className="abrangencia">
      <legend>Abrangência</legend>
      {ESCOPOS.map((e) => (
        <label key={e} className="inline">
          <input type="radio" name="abrangencia" checked={valor.escopoTipo === e} onChange={() => escolherTipo(e)} /> {NOME_ESCOPO[e]}
        </label>
      ))}
      {origem && (
        <p className="nota">
          Atalhos da conversa de origem:{' '}
          <button type="button" className="link" onClick={() => aoMudar({ ...valor, escopoTipo: 'Atendimento', escopoRef: origem.id, escopoNumero: null })}>esta conversa</button>
          {origem.clienteId && origem.numeroEmpresa && (
            <> · <button type="button" className="link" onClick={() => aoMudar({ ...valor, escopoTipo: 'Cliente', escopoRef: origem.clienteId ?? null, escopoNumero: origem.numeroEmpresa })}>este cliente neste ID controle</button></>
          )}
        </p>
      )}
      {valor.escopoTipo === 'Cliente' && (
        <label>Cliente e ID controle
          <select aria-label="cliente e ID controle" value={`${valor.escopoRef ?? ''}|${valor.escopoNumero ?? ''}`}
            onChange={(e) => { const [ref, num] = e.target.value.split('|'); aoMudar({ ...valor, escopoRef: ref || null, escopoNumero: num || null }); }}>
            {!clientes.some((o) => o.clienteId === valor.escopoRef && o.numero === valor.escopoNumero) && <option value={`${valor.escopoRef ?? ''}|${valor.escopoNumero ?? ''}`}>(fora da sua visão)</option>}
            {clientes.map((o) => <option key={`${o.clienteId}|${o.numero}`} value={`${o.clienteId}|${o.numero}`}>{o.rotulo}</option>)}
          </select>
        </label>
      )}
      {valor.escopoTipo === 'Atendimento' && (
        <label>Conversa
          <select aria-label="conversa" value={valor.escopoRef ?? ''} onChange={(e) => aoMudar({ ...valor, escopoRef: e.target.value || null })}>
            {!visiveis.some((c) => c.id === valor.escopoRef) && <option value={valor.escopoRef ?? ''}>(fora da sua visão)</option>}
            {visiveis.map((c) => <option key={c.id} value={c.id}>{rotuloContato(c)} · ID controle {c.numeroEmpresa ?? '—'}</option>)}
          </select>
        </label>
      )}
      <p className="nota">As opções vêm das 200 conversas mais recentes que você pode ver. O backend confere tudo de novo.</p>
    </fieldset>
  );
}

function FormularioPermissoes({ valor, aoMudar, conversas, origem, aprovacao }: {
  valor: PermissoesConhecimento; aoMudar: (p: PermissoesConhecimento) => void; conversas: ResumoConversa[]; origem?: ResumoConversa | null; aprovacao?: boolean;
}) {
  // QA-06: o prazo máximo da política vigente (todos os papéis leem, decisão 73) limita o calendário; o backend confere de novo.
  const { api, sessao } = useApp();
  const politica = useRecurso(useCallback(() => api.politica(), [api]));
  const maxima = politica.dados ? validadeMaximaPara(valor.classificacoes, lerFormulario(politica.dados.conteudo ?? {}).validadeMaximaDias) : null;
  // Na aprovação, NEG, EXC, RES e CLI são só do administrador (decisão 22): para os outros papéis, nem aparecem como
  // opção, salvo quando já estão no item (exibidas para não esconder o que existe). O backend recusa de qualquer forma.
  // Sugerir e propor edição continuam com todas as opções, como antes.
  const podeAltoRisco = !aprovacao || sessao.papel === 'Administrador';
  const classificacoesVisiveis = CLASSIFICACOES.filter((c) => podeAltoRisco || !ALTO_RISCO.includes(c) || valor.classificacoes.includes(c));
  return (
    <fieldset className="permissoes">
      <legend>Permissões</legend>
      <div className="classificacoes" aria-label="classificações">
        {classificacoesVisiveis.map((c) => (
          <label key={c} className="inline">
            <input
              type="checkbox"
              disabled={!podeAltoRisco && ALTO_RISCO.includes(c) && !valor.classificacoes.includes(c)}
              checked={valor.classificacoes.includes(c)}
              onChange={(e) => aoMudar({ ...valor, classificacoes: e.target.checked ? [...valor.classificacoes, c] : valor.classificacoes.filter((x) => x !== c) })}
            />
            {NOME_CLASSIFICACAO[c] ?? c}
          </label>
        ))}
      </div>
      <SeletorAbrangencia valor={valor} aoMudar={aoMudar} conversas={conversas} origem={origem} />
      <label>Válido até (obrigatório fora de PUB)
        <input
          type="datetime-local"
          value={paraCampoData(valor.validoAte)}
          max={maxima ? paraCampoData(maxima.toISOString()) : undefined}
          onChange={(e) => aoMudar({ ...valor, validoAte: e.target.value ? new Date(e.target.value).toISOString() : null })}
        />
      </label>
      <p className="nota">
        {maxima
          ? `Máximo permitido pela política para estas classificações: ${dataHora(maxima.toISOString())}. Depois da data escolhida, o item deixa de ser usado.`
          : 'Sem prazo máximo próprio na política para estas classificações. Depois da data escolhida, o item deixa de ser usado.'}
      </p>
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

/**
 * Formulário de sugestão de conhecimento (o único caminho para criar um item; entra em revisão). O agrupamento (QA-20)
 * só o preenche com o assunto e a abrangência iniciais; o conteúdo é sempre escrito pelo humano.
 */
export function FormularioNova({ assuntos, conversas, aoSugerir, inicial, aoCriado, titulo = 'Nova configuração (entra em revisão)' }: {
  assuntos: string[]; conversas: ResumoConversa[]; aoSugerir: () => void;
  inicial?: { assunto: string; perm: PermissoesConhecimento }; aoCriado?: (id: string) => void; titulo?: string;
}) {
  const { api } = useApp();
  const [assunto, setAssunto] = useState(inicial?.assunto ?? '');
  const [conteudo, setConteudo] = useState('');
  const [perm, setPerm] = useState<PermissoesConhecimento>(inicial?.perm ?? { classificacoes: ['Publico'], escopoTipo: 'Empresa', escopoRef: null, validoAte: null, escopoNumero: null });
  const sugerir = useAcao(useCallback(() => api.sugerir(assunto, conteudo, perm), [api, assunto, conteudo, perm]), aoSugerir);
  return (
    <Painel titulo={titulo}>
      <form className="formulario" onSubmit={(e) => {
        e.preventDefault();
        void sugerir.rodar().then((r) => { if (r.ok && aoCriado && (r.dados as { id?: string | null } | null)?.id) aoCriado((r.dados as { id: string }).id); });
      }}>
        <label>Assunto
          <input value={assunto} maxLength={100} list="assuntos-existentes" onChange={(e) => setAssunto(e.target.value)} />
          <datalist id="assuntos-existentes">{assuntos.map((a) => <option key={a} value={a} />)}</datalist>
        </label>
        <label>Conteúdo<textarea rows={4} value={conteudo} maxLength={4000} onChange={(e) => setConteudo(e.target.value)} /></label>
        <FormularioPermissoes valor={perm} aoMudar={setPerm} conversas={conversas} />
        <p className="nota">Nada é usado sem aprovação humana; a configuração fica em revisão. Saber um assunto não autoriza a IA a responder sobre ele: isso é da política de assuntos.</p>
        {!perm.escopoTipo && <p className="nota">Escolha a quem se aplica este conhecimento.</p>}
        <button type="submit" disabled={sugerir.ocupado || !perm.escopoTipo}>Criar configuração</button>
        <ResultadoAcao res={sugerir.res} okTexto="configuração registrada pelo backend (em revisão)" />
      </form>
    </Painel>
  );
}

// ------------------------------------------------------------------ detalhe

function permissoesDe(v: VersaoConhecimento | undefined): PermissoesConhecimento {
  return v
    ? { classificacoes: [...v.classificacoes], escopoTipo: v.escopoTipo, escopoRef: v.escopoRef, validoAte: v.validoAte, escopoNumero: v.escopoNumero }
    : { classificacoes: [], escopoTipo: null, escopoRef: null, validoAte: null, escopoNumero: null };
}

function DetalheItem({ id, conversas, aoMudar }: { id: string; conversas: ResumoConversa[]; aoMudar: () => void }) {
  const { api } = useApp();
  const det = useRecurso(useCallback(() => api.conhecimento(id), [api, id]));
  const reler = () => { det.reler(); aoMudar(); };
  return <Carregado res={det.res}>{(d) => <DetalheCarregado key={`${d.item.ultimaVersao}-${d.item.status}`} d={d} conversas={conversas} aoMudar={reler} />}</Carregado>;
}

/** O que cada versão é, pela origem gravada pelo backend. */
function tipoVersao(v: VersaoConhecimento): string {
  if (v.origem.startsWith('aprovacao:')) {
    const base = /:base:(\d+)/.exec(v.origem)?.[1];
    return base ? `aprovação da v${base}` : 'aprovação';
  }
  if (v.origem.startsWith('edicao:')) return 'edição proposta';
  if (v.origem.startsWith('orientacao_interna:')) return 'proposta (orientação interna)';
  if (v.origem.startsWith('sugestao:')) return 'proposta';
  return 'proposta';
}

function quem(nome: string | null | undefined, id: string | null | undefined): string {
  return nome ?? (id ? curto(id) : '—');
}

function DetalheCarregado({ d, conversas, aoMudar }: { d: DetalheConhecimento; conversas: ResumoConversa[]; aoMudar: () => void }) {
  const { sessao } = useApp();
  const gestor = sessao.papel === 'Supervisor' || sessao.papel === 'Administrador';
  const admin = sessao.papel === 'Administrador';
  const versoes = [...d.versoes].sort((a, b) => a.versao - b.versao);
  const v1 = versoes.find((v) => v.versao === 1);
  const vigente = d.item.status === 'Aprovado' ? versoes.find((v) => v.versao === d.item.versaoVigente) : undefined;
  const ultima = versoes[versoes.length - 1];
  const pendente = ultima && !ultima.aprovadaPor && !ultima.rejeitadaPorNome && (d.item.status === 'Rev' || d.item.temEdicaoPendente) ? ultima : undefined;
  const exibida = vigente ?? ultima;
  const origem = conversas.find((c) => c.id === d.item.conversaOrigem && c.clienteId) ?? null;

  return (
    <div className="detalhe-conhecimento">
      {/* QA-24, parte A: o que importa para operar (conteúdo, abrangência, uso pela IA, orientações e ações). */}
      <Painel
        titulo={<><span data-testid="titulo-detalhe"><TextoExterno texto={tituloAssunto(d.item)} /></span>{' '}
          {d.item.estado && <Selo cor={TEXTO_CONHECIMENTO[d.item.estado.conhecimento]?.cor ?? 'neutro'}>{TEXTO_CONHECIMENTO[d.item.estado.conhecimento]?.texto ?? d.item.estado.conhecimento}</Selo>}</>}
        acoes={<a href={hrefRota('conhecimento')} className="botao-link">+ nova configuração</a>}
      >
        <h3 className="rotulo-secao">Conteúdo e orientações</h3>
        <p><SelosEstado estado={d.item.estado} />{d.item.temEdicaoPendente && <> <Selo cor="atencao">edição pendente</Selo></>}</p>
        <AvisoUsoIa item={d.item} />
        {exibida ? (
          <>
            <p className="nota">{vigente ? `Em vigor: v${vigente.versao}` : `Proposta: v${exibida.versao} (ainda não é usada)`}</p>
            <div className="versao-conteudo" data-testid="conteudo-factual"><TextoExterno texto={exibida.conteudo} /></div>
            <dl className="propriedades">
              <dt>a quem se aplica</dt><dd><TextoExterno texto={abrangenciaTexto(exibida.escopoTipo, exibida.escopoRef, exibida.escopoNumero, conversas)} /></dd>
            </dl>
            <p className="nota">Conhecimento aprovado não autoriza a IA a responder sozinha: isso depende dos assuntos autônomos da política, das permissões e do validador. INT e RES nunca vão ao cliente automaticamente.</p>
          </>
        ) : <Vazio>Sem versão visível.</Vazio>}
      </Painel>

      <Orientacoes item={d.item} vigente={vigente} />

      {pendente && vigente && (
        <Painel titulo={<>Edição pendente <Mono>v{pendente.versao}</Mono></>}>
          <div className="versao-conteudo"><TextoExterno texto={pendente.conteudo} /></div>
          <p className="nota">Proposta por <TextoExterno texto={quem(pendente.propostaPorNome, pendente.propostaPor)} /> em <Mono>{dataHora(pendente.criadaEm)}</Mono>. A versão em vigor continua valendo até a aprovação.</p>
        </Painel>
      )}

      {gestor && (pendente || d.item.status === 'Rev') && (
        <Aprovacao d={d} v1={v1} vigente={vigente} proposta={pendente ?? ultima} conversas={conversas} origem={origem} admin={admin} aoMudar={aoMudar} />
      )}
      {gestor && d.item.status === 'Aprovado' && !d.item.temEdicaoPendente && exibida && (
        <Edicao d={d} base={exibida} conversas={conversas} origem={origem} aoMudar={aoMudar} />
      )}
      {gestor && (d.item.status === 'Rev' || d.item.temEdicaoPendente || d.item.status === 'Aprovado') && (
        <Encerramento d={d} admin={admin} aoMudar={aoMudar} />
      )}
      {!gestor && <Painel titulo="Ações"><p className="nota">Aprovar, editar, rejeitar e revogar são de supervisor ou administrador (o backend confere).</p></Painel>}

      {/* QA-24, parte B: dados de rastreio, recolhidos por padrão. */}
      <Painel titulo="Detalhes">
        <details data-testid="detalhes-item">
          <summary>Validade, autoria, origem, identificação, versões e auditoria</summary>
          {exibida && (
            <dl className="propriedades">
              <dt>assunto registrado</dt><dd><NomeAssunto nome={d.item.assunto} id={d.item.assuntoId} /></dd>
              <dt>classificação</dt><dd>{exibida.classificacoes.length ? exibida.classificacoes.map((c) => <Selo key={c} cor="neutro">{NOME_CLASSIFICACAO[c] ?? c}</Selo>) : <span className="nota">a definir na aprovação</span>}</dd>
              <dt>validade</dt><dd className="mono">{exibida.validoAte ? dataHora(exibida.validoAte) : 'indefinida (só PUB)'}</dd>
              <dt>ID controle e escopo</dt><dd>{textoEscopoCurto(exibida.escopoTipo)}{exibida.escopoNumero ? <> · <Mono>{exibida.escopoNumero}</Mono></> : ''}</dd>
              <dt>proposta por</dt><dd><TextoExterno texto={quem(v1?.propostaPorNome, v1?.propostaPor)} /> {v1 && <span className="mono">{dataHora(v1.criadaEm)}</span>}</dd>
              {vigente && (<><dt>aprovada por</dt><dd><TextoExterno texto={quem(vigente.aprovadaPorNome, vigente.aprovadaPor)} /> <span className="mono">{dataHora(vigente.aprovadaEm)}</span></dd></>)}
              {d.item.conversaOrigem && (
                <><dt>conversa de origem</dt><dd>{origem
                  ? <a href={hrefRota('atendimentos', d.item.conversaOrigem)}><TextoExterno texto={`${rotuloContato(origem)} · ID controle ${origem.numeroEmpresa ?? '—'}`} /></a>
                  : <span className="nota">fora da sua visão</span>}</dd></>
              )}
              <dt>identificação</dt><dd className="mono">#{d.item.id}</dd>
              <dt>versão</dt><dd className="mono">v{d.item.versaoVigente}{d.item.ultimaVersao !== d.item.versaoVigente ? ` (última v${d.item.ultimaVersao})` : ''}</dd>
              <dt>criada em</dt><dd className="mono">{dataHora(d.item.criadoEm)}</dd>
            </dl>
          )}
          <h4>Histórico</h4>
          <p className="nota">{versoes.length} versão(ões) e {d.auditoria.length} evento(s) de auditoria</p>
          <ol className="versoes">
            {[...versoes].reverse().map((v) => (
              <li key={v.versao} className={v.versao === d.item.versaoVigente && d.item.status === 'Aprovado' ? 'vigente' : ''}>
                <div className="versao-meta">
                  <Mono>v{v.versao}</Mono> <strong>{tipoVersao(v)}</strong>
                  <span>por <TextoExterno texto={quem(v.propostaPorNome ?? v.aprovadaPorNome, v.propostaPor ?? v.aprovadaPor)} /> em <Mono>{dataHora(v.criadaEm)}</Mono></span>
                  {v.aprovadaPor ? <Selo cor="ok">aprovada por <TextoExterno texto={quem(v.aprovadaPorNome, v.aprovadaPor)} /></Selo> : <Selo cor="atencao">não aprovada</Selo>}
                  {v.rejeitadaPorNome && <Selo cor="falha">rejeitada por <TextoExterno texto={v.rejeitadaPorNome} /> em {dataHora(v.rejeitadaEm)}</Selo>}
                </div>
                <div className="versao-meta">
                  {v.classificacoes.map((c) => <Selo key={c} cor="neutro">{NOME_CLASSIFICACAO[c] ?? c}</Selo>)}
                  <span><TextoExterno texto={abrangenciaTexto(v.escopoTipo, v.escopoRef, v.escopoNumero, conversas)} /></span>
                  <span>validade <Mono>{v.validoAte ? dataHora(v.validoAte) : '—'}</Mono></span>
                </div>
                {v.motivoRejeicao && <p className="nota">motivo da rejeição: <TextoExterno texto={v.motivoRejeicao} /></p>}
                <div className="versao-conteudo"><TextoExterno texto={v.conteudo} /></div>
              </li>
            ))}
          </ol>
          <ol className="lista-simples">
            {d.auditoria.map((a, i) => <li key={i}><Mono>{dataHora(a.ocorridoEm)}</Mono> <TextoExterno texto={a.tipo} /></li>)}
          </ol>
        </details>
      </Painel>
    </div>
  );
}

/**
 * Aprovação a partir do atendimento (QA-14, MEL-078): o MESMO formulário de aprovação do Conhecimento, sobre o item
 * lido pela API (id devolvido pelo registro da orientação; versão vinda do servidor), sem cópia e sem aprovação
 * automática. Classificação começa vazia (a sugestão nasce sem classificação), a abrangência pré-selecionada é a da
 * origem, e ampliar exige a confirmação (revisão preventiva do lote 03, seguranca M3 e M4, guardião 5).
 */
export function AprovacaoDoItem({ id, origem, aoMudar }: { id: string; origem: ResumoConversa; aoMudar?: () => void }) {
  const { api, sessao } = useApp();
  const det = useRecurso(useCallback(() => api.conhecimento(id), [api, id]));
  const reler = () => { det.reler(); aoMudar?.(); };
  return (
    <Carregado res={det.res}>
      {(d) => {
        const versoes = [...d.versoes].sort((a, b) => a.versao - b.versao);
        const v1 = versoes.find((v) => v.versao === 1);
        const vigente = d.item.status === 'Aprovado' ? versoes.find((v) => v.versao === d.item.versaoVigente) : undefined;
        const ultima = versoes[versoes.length - 1];
        if (d.item.status !== 'Rev') {
          const s = situacaoDe(d.item, vigente?.classificacoes);
          return (
            <p className="nota" data-testid="resultado-aprovacao">
              Situação no Conhecimento: <Selo cor={s.cor}>{s.rotulo}</Selo>
              {vigente && <> · v{vigente.versao} aprovada por <TextoExterno texto={quem(vigente.aprovadaPorNome, vigente.aprovadaPor)} /> em <Mono>{dataHora(vigente.aprovadaEm)}</Mono></>}
            </p>
          );
        }
        // O texto que será aprovado aparece aqui, lido do servidor (revisão final do lote 03, seguranca 1). Se outra
        // pessoa já propôs uma edição (versão > 1), a aprovação vai para o Conhecimento, onde a comparação aparece.
        if (d.item.ultimaVersao > 1) {
          return (
            <p className="aviso-recusa" role="note" data-testid="aprovacao-outra-versao">
              Já existe uma edição proposta (v{d.item.ultimaVersao}) para esta sugestão. Revise e aprove no Conhecimento, onde as versões aparecem lado a lado.
            </p>
          );
        }
        return (
          <>
            <div className="texto-a-aprovar" data-testid="texto-a-aprovar">
              <p className="nota">Texto que será aprovado (<Mono>v{ultima?.versao}</Mono>):</p>
              <p><strong><TextoExterno texto={d.item.assunto} /></strong></p>
              <div className="versao-conteudo"><TextoExterno texto={ultima?.conteudo ?? ''} /></div>
            </div>
            <Aprovacao key={d.item.ultimaVersao} d={d} v1={v1} vigente={vigente} proposta={ultima} conversas={[origem]} origem={origem} admin={sessao.papel === 'Administrador'} aoMudar={reler} />
          </>
        );
      }}
    </Carregado>
  );
}

/** Ampliação em relação à origem (v1): mais amplo, ou o mesmo tipo com outra referência. */
export function ehAmpliacao(origem: PermissoesConhecimento | undefined, nova: PermissoesConhecimento): boolean {
  if (!origem?.escopoTipo || !nova.escopoTipo) return false;
  if (origem.escopoTipo === 'Empresa') return false;
  if ((AMPLITUDE[nova.escopoTipo] ?? 9) !== (AMPLITUDE[origem.escopoTipo] ?? 9)) return true;
  return nova.escopoRef !== origem.escopoRef || (nova.escopoNumero ?? null) !== (origem.escopoNumero ?? null);
}

function Aprovacao({ d, v1, vigente, proposta, conversas, origem, admin, aoMudar }: {
  d: DetalheConhecimento; v1?: VersaoConhecimento; vigente?: VersaoConhecimento; proposta: VersaoConhecimento | undefined;
  conversas: ResumoConversa[]; origem: ResumoConversa | null; admin: boolean; aoMudar: () => void;
}) {
  const { api } = useApp();
  // Pré-selecionado: a abrangência da ORIGEM (v1); classificação e validade da proposta. Ampliar exige escolher de
  // novo e marcar a confirmação (revisão final do QA). O resumo mostra origem, vigente, proposta e o que será gravado.
  const [perm, setPerm] = useState<PermissoesConhecimento>(() => {
    const p = permissoesDe(proposta);
    return v1 ? { ...p, escopoTipo: v1.escopoTipo, escopoRef: v1.escopoRef, escopoNumero: v1.escopoNumero } : p;
  });
  const [confirmaAmpliacao, setConfirmaAmpliacao] = useState(false);
  const aprovar = useAcao(useCallback(() => api.aprovar(d.item.id, d.item.ultimaVersao, perm), [api, d.item.id, d.item.ultimaVersao, perm]), aoMudar);
  const ampliacao = ehAmpliacao(v1 ? permissoesDe(v1) : undefined, perm);
  const linha = (rotulo: string, p: PermissoesConhecimento | undefined) => (
    <tr><th>{rotulo}</th>
      <td>{p ? <TextoExterno texto={abrangenciaTexto(p.escopoTipo, p.escopoRef, p.escopoNumero, conversas)} /> : '—'}</td>
      <td>{p ? p.classificacoes.map((c) => NOME_CLASSIFICACAO[c] ?? c).join(', ') || '—' : '—'}</td>
      <td className="mono">{p?.validoAte ? dataHora(p.validoAte) : '—'}</td></tr>
  );
  return (
    <Painel titulo={<>Aprovar <Mono>v{d.item.ultimaVersao}</Mono> (o backend decide pelo papel)</>}>
      <form className="formulario" onSubmit={(e) => { e.preventDefault(); void aprovar.rodar(); }}>
        <FormularioPermissoes valor={perm} aoMudar={setPerm} conversas={conversas} origem={origem} aprovacao />
        {avisosDeUso(d.item).some((a) => a.startsWith('assunto_')) && (
          <p className="aviso-recusa" role="note">Mesmo aprovado, a IA não vai usar este item: {avisosDeUso(d.item).filter((a) => a.startsWith('assunto_')).map((a) => TEXTO_AVISO_USO[a]).join('; ')}.</p>
        )}
        <table className="tabela compacta" aria-label="resumo da aprovação">
          <thead><tr><th></th><th>abrangência</th><th>classificação</th><th>validade</th></tr></thead>
          <tbody>
            {linha('origem (v1)', v1 ? permissoesDe(v1) : undefined)}
            {linha('em vigor', vigente ? permissoesDe(vigente) : undefined)}
            {proposta && proposta.versao !== 1 && linha(`proposta (v${proposta.versao})`, permissoesDe(proposta))}
            {linha('será gravado', perm)}
          </tbody>
        </table>
        {ampliacao && (
          <>
            <p className="aviso-recusa">Ampliação ou troca de abrangência em relação à origem: {admin ? 'confira antes de aprovar.' : 'só o administrador aprova (o backend recusa para outros papéis).'}</p>
            <label className="inline">
              <input type="checkbox" checked={confirmaAmpliacao} onChange={(e) => setConfirmaAmpliacao(e.target.checked)} />
              Confirmo a abrangência diferente da origem
            </label>
          </>
        )}
        <button type="submit" disabled={aprovar.ocupado || (ampliacao && !confirmaAmpliacao)}>Aprovar v{d.item.ultimaVersao}</button>
        <ResultadoAcao res={aprovar.res} okTexto="aprovado pelo backend" />
      </form>
    </Painel>
  );
}

function Edicao({ d, base, conversas, origem, aoMudar }: {
  d: DetalheConhecimento; base: VersaoConhecimento; conversas: ResumoConversa[]; origem: ResumoConversa | null; aoMudar: () => void;
}) {
  const { api } = useApp();
  const [aberta, setAberta] = useState(false);
  const [conteudo, setConteudo] = useState(base.conteudo);
  const [perm, setPerm] = useState<PermissoesConhecimento>(() => permissoesDe(base));
  const editar = useAcao(useCallback(() => api.editar(d.item.id, d.item.ultimaVersao, conteudo, perm), [api, d.item.id, d.item.ultimaVersao, conteudo, perm]), aoMudar);
  return (
    <Painel titulo="Editar (nova versão em revisão)">
      {!aberta ? (
        <button type="button" className="secundario" onClick={() => setAberta(true)}>Editar conteúdo ou permissões</button>
      ) : (
        <form className="formulario" onSubmit={(e) => { e.preventDefault(); void editar.rodar(); }}>
          <label>Conteúdo<textarea rows={4} value={conteudo} maxLength={4000} onChange={(e) => setConteudo(e.target.value)} /></label>
          <FormularioPermissoes valor={perm} aoMudar={setPerm} conversas={conversas} origem={origem} />
          <p className="nota">A versão em vigor continua valendo até a nova ser aprovada. Nada é aprovado automaticamente.</p>
          <div className="linha-botoes">
            <button type="submit" disabled={editar.ocupado}>Propor edição</button>
            <button type="button" className="secundario" onClick={() => setAberta(false)}>Cancelar</button>
          </div>
          <ResultadoAcao res={editar.res} okTexto="edição registrada (pendente de aprovação)" />
        </form>
      )}
    </Painel>
  );
}

function Encerramento({ d, admin, aoMudar }: { d: DetalheConhecimento; admin: boolean; aoMudar: () => void }) {
  const { api } = useApp();
  const [motivo, setMotivo] = useState('');
  const [ciente, setCiente] = useState(false);
  const rejeitar = useAcao(useCallback(() => api.rejeitar(d.item.id, motivo), [api, d.item.id, motivo]), aoMudar);
  const revogar = useAcao(useCallback(() => api.revogar(d.item.id, motivo), [api, d.item.id, motivo]), aoMudar);
  const podeRejeitar = d.item.status === 'Rev' || d.item.temEdicaoPendente;
  return (
    <Painel titulo="Rejeitar ou revogar">
      <div className="formulario">
        <label>Motivo (obrigatório, sem dado pessoal)<input value={motivo} maxLength={500} onChange={(e) => setMotivo(e.target.value)} /></label>
        <div className="linha-botoes">
          {podeRejeitar && (
            <button type="button" className="secundario" disabled={rejeitar.ocupado} onClick={() => void rejeitar.rodar()}>
              {d.item.status === 'Rev' ? 'Rejeitar sugestão' : 'Rejeitar edição pendente'}
            </button>
          )}
        </div>
        <ResultadoAcao res={rejeitar.res} okTexto="rejeitado pelo backend" />
        {d.item.status === 'Aprovado' && (
          <>
            <label className="inline">
              <input type="checkbox" checked={ciente} onChange={(e) => setCiente(e.target.checked)} />
              Entendo que revogar é final: a configuração sai de uso na hora, inclusive para mensagens já na fila, e fica só no histórico (arquivada).
            </label>
            <button type="button" className="secundario" disabled={revogar.ocupado || !ciente} onClick={() => void revogar.rodar()}>Revogar (arquivar)</button>
            {!admin && <span className="nota">revogar é do administrador; o backend recusa para outros papéis</span>}
            <ResultadoAcao res={revogar.res} okTexto="revogado pelo backend" />
          </>
        )}
      </div>
    </Painel>
  );
}
