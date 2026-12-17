import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';
import type { EstadoOperacional, GrupoAssunto, PainelAgrupamentoAssuntos } from '../api/tipos';

// QA Lote 05, QA-23 (MEL-084, MEL-085; decisões 81 b e c): agrupamento determinístico, só apresentação.

const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';
const ITEM = 'aaaaaaaa-0000-4000-8000-000000000009';
const M1 = 'cccccccc-0000-4000-8000-000000000001';
const CONVERSA = 'dddddddd-0000-4000-8000-000000000001';
const AJUSTE = 'ffffffff-0000-4000-8000-000000000001';

const EM_USO: EstadoOperacional = { conhecimento: 'aprovado', autonomia: 'ia_autorizada', uso: 'em_uso', motivos: [] };
const AGUARDA: EstadoOperacional = { conhecimento: 'aprovado', autonomia: 'aguardando_autorizacao', uso: 'nao_usado', motivos: ['assunto_nao_autonomo'] };

const grupo = (p: Partial<GrupoAssunto>): GrupoAssunto => ({
  chave: 'horario+sabado', titulo: 'Horário de atendimento aos sábados', conceitos: ['horario', 'sabado'],
  variacoes: ['Horário sábado', 'horario de sabado'],
  conhecimentos: [{
    id: ITEM, assuntoOriginal: 'Horário sábado Teste e2e: xkcdqwzv', titulo: 'Horário sábado', status: 'Aprovado', estado: EM_USO,
    escopoTipo: 'Empresa', escopoNumero: null, classificacoes: ['PUB'], validoAte: null, versao: 2, associado: false, separado: false,
  }],
  assuntosNaPolitica: ['Horário sábado'], quantidadeSolicitacoes: 3,
  solicitacoesRecentes: [{ mensagemId: M1, conversaId: CONVERSA, numeroEmpresa: 'lab-numero-1', texto: 'Abre no sábado? <img src=x onerror=alert(1)>', recebidaEm: '2026-12-17T10:00:00Z', associada: false }],
  solicitacoesPorNumero: { 'lab-numero-1': 3 }, origem: 'algoritmo', justificativa: 'mesmos conceitos: horário, sábado', estado: EM_USO, ...p,
});

const PAINEL: PainelAgrupamentoAssuntos = {
  versao: 'agrupamento-v1',
  grupos: [
    grupo({}),
    grupo({ chave: 'exame+prazo', titulo: 'Prazo de resultados de exames', conceitos: ['exame', 'prazo'], variacoes: [], conhecimentos: [], assuntosNaPolitica: [],
      quantidadeSolicitacoes: 0, solicitacoesRecentes: [], solicitacoesPorNumero: {}, estado: AGUARDA }),
  ],
  solicitacoesSemAssunto: 1, solicitacoesConsideradas: 4,
  ajustes: [{ id: AJUSTE, tipo: 'separacao', chaveOrigem: null, chaveDestino: null, alvoTipo: 'item', alvoId: ITEM, criadoPorNome: 'Supervisor lab', criadoEm: '2026-12-17T11:00:00Z', semEfeito: false }],
};

type Chamada = { url: string; metodo: string; corpo: unknown };

function servidor(papel = 'Supervisor') {
  const chamadas: Chamada[] = [];
  const json = (s: number, b: unknown) => new Response(JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(String(init.body)) : null });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url === '/supervisao/agrupamento-assuntos') return json(200, PAINEL);
    if (url.startsWith('/supervisao/agrupamento-assuntos/')) return json(200, { id: AJUSTE, versao: null, detalhe: null });
    if (url.startsWith('/supervisao/conhecimento')) return json(200, []);
    if (url.startsWith('/supervisao/conversas')) return json(200, []);
    return json(404, null);
  }));
  return chamadas;
}

async function abrir(papel = 'Supervisor') {
  const chamadas = servidor(papel);
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel, nome: 'Perfil', chave: 'chave-ficticia' });
  window.location.hash = '#/agrupamento';
  render(<App />);
  return chamadas;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('Assuntos agrupados (QA-23)', () => {
  it('mostra títulos legíveis, sem botão de agrupar pela IA, e o estado escrito', async () => {
    const chamadas = await abrir();
    expect(await screen.findByText('Horário de atendimento aos sábados')).toBeTruthy();
    expect(screen.getByText('Prazo de resultados de exames')).toBeTruthy();
    expect(screen.queryByRole('button', { name: /agrupar agora/i })).toBeNull();
    expect(screen.getAllByText('Em uso pela IA').length).toBeGreaterThan(0);
    expect(screen.getByText('Aguardando autorização da IA')).toBeTruthy();
    expect(screen.getByTestId('agrupamento-resumo').textContent).toContain('agrupamento-v1');
    expect(chamadas.some((c) => c.url.includes('/agrupamento/executar'))).toBe(false);
  });

  it('expande o grupo com justificativa, origem e o nome original do registro; texto do cliente escapado', async () => {
    await abrir();
    await userEvent.click(await screen.findByRole('button', { name: /Horário de atendimento aos sábados/ }));
    const det = screen.getByTestId('grupo-detalhe');
    expect(within(det).getByText('mesmos conceitos: horário, sábado')).toBeTruthy();
    expect(within(det).getByText('regras fixas (sem IA)')).toBeTruthy();
    expect(within(det).getByText('Horário sábado Teste e2e: xkcdqwzv')).toBeTruthy();
    expect(det.querySelector('img')).toBeNull();
    expect(within(det).getByText(/Abre no sábado\?/)).toBeTruthy();
  });

  it('separa e confirma equivalência só por ajustes registrados no backend', async () => {
    const chamadas = await abrir();
    await userEvent.click(await screen.findByRole('button', { name: /Horário de atendimento aos sábados/ }));
    const det = screen.getByTestId('grupo-detalhe');
    await userEvent.click(within(det).getAllByRole('button', { name: 'Separar' })[0]);
    await userEvent.selectOptions(within(det).getByLabelText('grupo de destino'), 'exame+prazo');
    await userEvent.click(within(det).getByRole('button', { name: /Confirmar que equivale/ }));
    const ajustes = chamadas.filter((c) => c.url === '/supervisao/agrupamento-assuntos/ajustes' && c.metodo === 'POST').map((c) => c.corpo);
    expect(ajustes).toEqual([
      { tipo: 'separacao', alvoTipo: 'item', alvoId: ITEM },
      { tipo: 'equivalencia', chaveOrigem: 'horario+sabado', chaveDestino: 'exame+prazo' },
    ]);
  });

  it('desfaz um ajuste', async () => {
    const chamadas = await abrir();
    await userEvent.click(await screen.findByText(/Ajustes humanos/));
    await userEvent.click(screen.getByRole('button', { name: 'Desfazer' }));
    expect(chamadas.some((c) => c.url === `/supervisao/agrupamento-assuntos/ajustes/${AJUSTE}/desfazer` && c.metodo === 'POST')).toBe(true);
  });

  it('atendente não chama a API', async () => {
    const chamadas = await abrir('Atendente');
    expect(await screen.findByText('Disponível só para supervisor e administrador.')).toBeTruthy();
    expect(chamadas.some((c) => c.url.includes('agrupamento'))).toBe(false);
  });
});

describe('criar conhecimento a partir do grupo (MEL-084, herdado do MEL-082)', () => {
  it('abre o fluxo normal com o assunto do grupo e o conteúdo vazio; nada do texto do cliente é copiado', async () => {
    const chamadas = await abrir();
    await userEvent.click(await screen.findByRole('button', { name: /Horário de atendimento aos sábados/ }));
    await userEvent.click(screen.getByRole('button', { name: 'Criar conhecimento a partir do grupo' }));
    expect(screen.getByLabelText('Assunto')).toHaveValue('Horário de atendimento aos sábados');
    expect(screen.getByLabelText('Conteúdo')).toHaveValue('');
    await userEvent.type(screen.getByLabelText('Conteúdo'), 'Aos sábados, das 8h às 12h.');
    await userEvent.click(screen.getByRole('button', { name: 'Criar configuração' }));
    const pedido = chamadas.find((c) => c.url === '/supervisao/conhecimento' && c.metodo === 'POST');
    expect(pedido?.corpo).toMatchObject({ assunto: 'Horário de atendimento aos sábados', conteudo: 'Aos sábados, das 8h às 12h.' });
  });
});
