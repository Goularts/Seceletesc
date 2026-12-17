import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';
import type { DetalheConhecimento, OrientacaoResposta } from '../api/tipos';
import { proximaSelecaoIds } from '../telas/Orientacoes';

// QA Lote 05, QA-24 e QA-25 (MEL-086, MEL-087; decisão 81 a): detalhe em duas partes e orientações de resposta.

const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';
const ITEM = 'aaaaaaaa-0000-4000-8000-000000000001';
const O1 = 'bbbbbbbb-0000-4000-8000-000000000001';
const O2 = 'bbbbbbbb-0000-4000-8000-000000000002';
const O3 = 'bbbbbbbb-0000-4000-8000-000000000003';

const detalhe = (classificacoes: string[]): DetalheConhecimento => ({
  item: {
    id: ITEM, assunto: 'Prazo exame Teste e2e: qzxkwvjp', assuntoTitulo: 'Prazo de resultado de exame', status: 'Aprovado', versaoVigente: 1, ultimaVersao: 1,
    temEdicaoPendente: false, criadoEm: '2026-12-17T10:00:00Z', precisaReavaliacao: false, expirado: false, escopoTipo: 'Empresa', avisosUsoIa: [],
    classificacoes, estado: { conhecimento: 'aprovado', autonomia: 'aguardando_autorizacao', uso: 'nao_usado', motivos: ['assunto_nao_autonomo'] },
  },
  versoes: [{
    versao: 1, conteudo: 'O resultado sai em até 3 dias úteis.', classificacoes, escopoTipo: 'Empresa', escopoRef: null, validoAte: null, origem: 'humano',
    aprovadaPor: USUARIO, aprovadaEm: '2026-12-17T10:05:00Z', criadaEm: '2026-12-17T10:00:00Z', escopoNumero: null, propostaPorNome: 'Atendente lab', aprovadaPorNome: 'Supervisor lab',
  }],
  auditoria: [{ tipo: 'conhecimento_aprovado', dados: null, ocorridoEm: '2026-12-17T10:05:00Z' }],
});

const ori = (id: string, p: Partial<OrientacaoResposta>): OrientacaoResposta => ({
  id, itemId: ITEM, finalidade: 'perguntar', texto: 'Pergunte qual exame o cliente fez.', status: 'Aprovado', versaoVigente: 1, ultimaVersao: 1,
  temEdicaoPendente: false, situacao: 'em_uso', motivos: [], propostaPorNome: 'Atendente lab', aprovadaPorNome: 'Supervisor lab',
  aprovadaEm: '2026-12-17T11:00:00Z', criadaEm: '2026-12-17T10:50:00Z', ...p,
});

const ORIENTACOES = [
  ori(O1, {}),
  ori(O2, { finalidade: 'explicar', texto: 'Explique que o prazo conta em dias úteis.' }),
  ori(O3, { finalidade: 'encaminhar', texto: 'Encaminhe se o cliente <b>reclamar</b>.', status: 'Rev', situacao: 'em_revisao', aprovadaPorNome: null, aprovadaEm: null }),
];

type Chamada = { url: string; metodo: string; corpo: unknown };

function servidor(papel: string, classificacoes: string[], orientacoes = ORIENTACOES) {
  const chamadas: Chamada[] = [];
  const json = (s: number, b: unknown) => new Response(JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(String(init.body)) : null });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url === `/supervisao/conhecimento/${ITEM}/orientacoes` && metodo === 'GET') return json(200, orientacoes);
    if (metodo === 'POST') return json(200, { id: O1, versao: 1, detalhe: null });
    if (url === `/supervisao/conhecimento/${ITEM}`) return json(200, detalhe(classificacoes));
    if (url === `/supervisao/conhecimento/${O1}`) {
      const d = detalhe(classificacoes);
      return json(200, { ...d, versoes: [{ ...d.versoes[0], conteudo: 'texto antigo' }, { ...d.versoes[0], versao: 2, conteudo: 'texto novo proposto', aprovadaPor: null }] });
    }
    if (url.startsWith('/supervisao/conhecimento/')) return json(200, { ...detalhe(classificacoes), versoes: [] });
    if (url.startsWith('/supervisao/conhecimento')) return json(200, [detalhe(classificacoes).item]);
    if (url.startsWith('/supervisao/conversas')) return json(200, []);
    return json(404, null);
  }));
  return chamadas;
}

async function abrir(papel = 'Supervisor', classificacoes = ['Publico'], orientacoes = ORIENTACOES) {
  const chamadas = servidor(papel, classificacoes, orientacoes);
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel, nome: 'Perfil', chave: 'chave-ficticia' });
  window.location.hash = `#/conhecimento/${ITEM}`;
  render(<App />);
  await screen.findAllByTestId('orientacao');
  return chamadas;
}

it('QA-25: com edição pendente, quem aprova vê o texto novo antes de aprovar', async () => {
  await abrir('Supervisor', ['Publico'], [ori(O1, { temEdicaoPendente: true, ultimaVersao: 2 })]);
  const o = screen.getByTestId('orientacao');
  await userEvent.click(within(o).getByRole('button', { name: /o que perguntar/ }));
  const pendente = await within(o).findByTestId('edicao-pendente');
  expect(await within(pendente).findByText('texto novo proposto')).toBeTruthy();
  expect(within(pendente).queryByText('texto antigo')).toBeNull();
  expect(within(o).getByRole('button', { name: 'Aprovar v2' })).toHaveProperty('disabled', false);
});

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('detalhe do conhecimento (QA-24)', () => {
  it('parte principal com título legível, conteúdo e estado; detalhes técnicos recolhidos', async () => {
    await abrir();
    expect(screen.getByTestId('titulo-detalhe')).toHaveTextContent('Prazo de resultado de exame');
    expect(screen.getByTestId('conteudo-factual')).toHaveTextContent('O resultado sai em até 3 dias úteis.');
    expect(screen.getAllByText('Aguardando autorização da IA').length).toBeGreaterThan(0);
    const detalhes = screen.getByTestId('detalhes-item') as HTMLDetailsElement;
    expect(detalhes.open).toBe(false);
    expect(within(detalhes).getByText(`#${ITEM}`)).toBeInTheDocument();
    expect(within(detalhes).getByText('Prazo exame Teste e2e: qzxkwvjp')).toBeInTheDocument();
  });
});

describe('orientações de resposta (QA-25)', () => {
  it('lista separada por orientação, com finalidade e situação; HTML do texto não é interpretado', async () => {
    await abrir();
    const itens = screen.getAllByTestId('orientacao');
    expect(itens).toHaveLength(3);
    expect(itens[0]).toHaveTextContent('o que perguntar ao cliente');
    expect(itens[0]).toHaveTextContent('em uso pela IA junto com o conhecimento');
    expect(itens[2]).toHaveTextContent('em revisão');
    expect(itens[2].querySelector('b')).toBeNull();
  });

  it('Ctrl + clique acumula a seleção; a revogação em lote pede motivo e confirmação e só envia as aprovadas', async () => {
    const chamadas = await abrir();
    const u = userEvent.setup();
    const itens = screen.getAllByTestId('orientacao');
    await u.click(within(itens[0]).getByText(/Pergunte qual exame/));
    await u.keyboard('{Control>}');
    await u.click(within(itens[1]).getByText(/Explique que o prazo/));
    await u.click(within(itens[2]).getByText(/Encaminhe se/));
    await u.keyboard('{/Control}');
    const lote = screen.getByRole('region', { name: 'ações nas orientações selecionadas' });
    expect(lote).toHaveTextContent('3 orientações selecionadas (2 aprovada(s) podem ser revogadas)');
    await u.click(within(lote).getByRole('button', { name: 'Revogar selecionadas' }));
    const confirmar = within(lote).getByRole('button', { name: 'Confirmar revogação de 2' });
    expect(confirmar).toBeDisabled();
    await u.type(within(lote).getByLabelText('motivo da revogação'), 'texto antigo');
    await u.click(confirmar);
    const pedido = chamadas.find((c) => c.url === '/supervisao/orientacoes/revogar');
    expect(pedido?.corpo).toEqual({ orientacoes: [O1, O2], motivo: 'texto antigo' });
  });

  it('nova orientação vai em revisão, com finalidade e texto', async () => {
    const chamadas = await abrir('Atendente');
    const u = userEvent.setup();
    await u.selectOptions(screen.getByLabelText(/Finalidade/), 'explicar');
    await u.type(screen.getByLabelText(/Texto \(até 300/), 'Explique com calma.');
    await u.click(screen.getByRole('button', { name: 'Sugerir orientação' }));
    const pedido = chamadas.find((c) => c.url === `/supervisao/conhecimento/${ITEM}/orientacoes` && c.metodo === 'POST');
    expect(pedido?.corpo).toEqual({ finalidade: 'explicar', texto: 'Explique com calma.' });
    // atendente não vê o botão de revogar
    await u.click(within(screen.getAllByTestId('orientacao')[0]).getByText(/Pergunte qual exame/));
    expect(screen.queryByRole('button', { name: 'Revogar selecionadas' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Propor edição' })).toBeNull();
  });

  it('conhecimento CLI, NEG, EXC ou RES: o supervisor não aprova nem revoga a orientação', async () => {
    await abrir('Supervisor', ['Cliente']);
    const u = userEvent.setup();
    expect(screen.getByText(/só o administrador aprova ou revoga/)).toBeInTheDocument();
    await u.click(within(screen.getAllByTestId('orientacao')[2]).getByText(/Encaminhe se/));
    expect(screen.queryByRole('button', { name: /^Aprovar/ })).toBeNull();
  });

  it('seleção: clique simples troca, Ctrl acumula e desmarca', () => {
    expect(proximaSelecaoIds([], 'a', false)).toEqual(['a']);
    expect(proximaSelecaoIds(['a'], 'b', false)).toEqual(['b']);
    expect(proximaSelecaoIds(['a'], 'b', true)).toEqual(['a', 'b']);
    expect(proximaSelecaoIds(['a', 'b'], 'a', true)).toEqual(['b']);
    expect(proximaSelecaoIds(['a'], 'a', false)).toEqual([]);
  });
});
