import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';
import type { DetalheGrupoSolicitacao, GrupoSolicitacao, PainelAgrupamento, ResumoConhecimento } from '../api/tipos';

// QA Lote 04, QA-20 (MEL-082): tela "Solicitações agrupadas". A IA só propõe; ações humanas pelo backend.

const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';
const G1 = 'bbbbbbbb-0000-4000-8000-000000000001';
const G2 = 'bbbbbbbb-0000-4000-8000-000000000002';
const M1 = 'cccccccc-0000-4000-8000-000000000001';
const M2 = 'cccccccc-0000-4000-8000-000000000002';
const CONVERSA = 'dddddddd-0000-4000-8000-000000000001';
const CLIENTE = 'eeeeeeee-0000-4000-8000-000000000001';
const ITEM = 'aaaaaaaa-0000-4000-8000-000000000009';

const grupo = (p: Partial<GrupoSolicitacao>): GrupoSolicitacao => ({
  id: G1, numeroEmpresa: 'lab-numero-1', especifico: false, rotulo: 'horário de funcionamento no fim de semana', descricao: 'quer saber se abre aos sábados',
  assuntoSugerido: 'Horário', origem: 'modelo', situacao: 'provisorio', solicitacoes: 2, itemConhecimentoId: null, criadoEm: '2026-12-17T10:00:00Z', ultimaEm: '2026-12-17T10:00:00Z', ...p,
});

const PAINEL: PainelAgrupamento = {
  grupos: [grupo({}), grupo({ id: G2, especifico: true, rotulo: 'segunda via de boleto', assuntoSugerido: null, solicitacoes: 1 })],
  pendentes: 3, falhas: 1, disponivel: true,
};

const DETALHE: DetalheGrupoSolicitacao = {
  grupo: PAINEL.grupos[0],
  solicitacoes: [
    { mensagemId: M1, conversaId: CONVERSA, texto: 'Vocês abrem no sábado? <img src=x onerror=alert(1)>', ocorridaEm: '2026-12-17T10:00:00Z' },
    { mensagemId: M2, conversaId: CONVERSA, texto: 'Funciona sábado?', ocorridaEm: '2026-12-17T10:01:00Z' },
  ],
};

const CONHECIMENTO: ResumoConhecimento[] = [{
  id: ITEM, assunto: 'Horário', status: 'Aprovado', versaoVigente: 2, ultimaVersao: 2, temEdicaoPendente: false, criadoEm: '2026-12-01T10:00:00Z',
  precisaReavaliacao: false, expirado: false, escopoTipo: 'Empresa', avisosUsoIa: [], classificacoes: ['Publico'],
}];

type Chamada = { url: string; metodo: string; corpo: unknown };

function servidor(papel = 'Supervisor', rodadas: string[] = ['concluido']) {
  const chamadas: Chamada[] = [];
  const json = (s: number, b: unknown) => new Response(JSON.stringify(b), { status: s });
  let rodada = 0;
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(String(init.body)) : null });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url === '/supervisao/agrupamento/executar') {
      await new Promise((r) => setTimeout(r, 5)); // cada rodada leva tempo, como no servidor
      const s = rodadas[Math.min(rodada++, rodadas.length - 1)];
      return json(200, { situacao: s, classificadas: 2, falhas: 0, restantes: s === 'continua' ? 4 : 0 });
    }
    if (url === '/supervisao/agrupamento') return json(200, PAINEL);
    if (url === `/supervisao/agrupamento/grupos/${G1}`) return json(200, DETALHE);
    if (url === `/supervisao/agrupamento/grupos/${G2}`) return json(200, { grupo: PAINEL.grupos[1], solicitacoes: [{ ...DETALHE.solicitacoes[0], mensagemId: M2 }] });
    if (url.startsWith('/supervisao/agrupamento/')) return json(200, { id: G1, versao: null, detalhe: null });
    if (url === '/supervisao/conhecimento' && metodo === 'POST') return json(201, { id: ITEM, versao: 1, detalhe: null });
    if (url.startsWith('/supervisao/conhecimento')) return json(200, CONHECIMENTO);
    if (url.startsWith('/supervisao/conversas')) return json(200, [{ id: CONVERSA, clienteId: CLIENTE, numeroEmpresa: 'lab-numero-1', waIdCliente: '5511***7777', estado: 'Automatico' }]);
    if (url.startsWith('/supervisao/politica')) return json(404, null);
    return json(404, null);
  }));
  return chamadas;
}

async function abrir(rota: string, papel = 'Supervisor', rodadas?: string[]) {
  const chamadas = servidor(papel, rodadas);
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel, nome: 'Perfil', chave: 'chave-ficticia' });
  window.location.hash = rota;
  render(<App />);
  return chamadas;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('Solicitações agrupadas (QA-20)', () => {
  it('lista os grupos com assunto, descrição, quantidade, situação e conhecimento relacionado', async () => {
    await abrir('#/agrupamento');
    const tabela = await screen.findByRole('table', { name: 'grupos de solicitações' });
    const linhas = within(tabela).getAllByRole('row').slice(1);
    expect(linhas).toHaveLength(2);
    expect(within(linhas[0]).getByText('horário de funcionamento no fim de semana')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('proposto pela IA')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('1 item(ns)')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('só desta conversa')).toBeInTheDocument();
    expect(screen.getByTestId('resumo-agrupamento')).toHaveTextContent('3 solicitação(ões) aguardando agrupamento');
  });

  it('atendente não vê o menu nem a tela', async () => {
    const chamadas = await abrir('#/agrupamento', 'Atendente');
    expect(await screen.findByText('Disponível só para supervisor e administrador.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Solicitações agrupadas' })).not.toBeInTheDocument();
    expect(chamadas.some((c) => c.url.startsWith('/supervisao/agrupamento'))).toBe(false);
  });

  it('"Agrupar agora" repete enquanto houver rodada a continuar e informa a pausa pela fila da IA', async () => {
    const chamadas = await abrir('#/agrupamento', 'Administrador', ['continua', 'fila_ia']);
    await userEvent.click(await screen.findByRole('button', { name: 'Agrupar agora' }));
    await vi.waitFor(() => expect(screen.getByTestId('situacao-agrupamento')).toHaveTextContent('O atendimento tem prioridade'));
    expect(chamadas.filter((c) => c.url === '/supervisao/agrupamento/executar')).toHaveLength(2);
    expect(screen.getByTestId('situacao-agrupamento')).toHaveTextContent('4 classificada(s)');
  });

  it('sair da tela durante o agrupamento encerra o laço (nada continua em segundo plano)', async () => {
    // 200 rodadas "continua" e depois "concluido": sem o encerramento, o laço faria as 201 chamadas.
    const chamadas = await abrir('#/agrupamento', 'Supervisor', [...Array<string>(200).fill('continua'), 'concluido']);
    await userEvent.click(await screen.findByRole('button', { name: 'Agrupar agora' }));
    const executar = () => chamadas.filter((c) => c.url === '/supervisao/agrupamento/executar').length;
    await vi.waitFor(() => expect(executar()).toBeGreaterThan(1));
    window.location.hash = '#/conhecimento';
    await screen.findByRole('link', { name: 'Conhecimento', current: 'page' });
    const aoSair = executar();
    await new Promise((r) => setTimeout(r, 300));
    expect(executar()).toBeLessThanOrEqual(aoSair + 1); // só o pedido que já estava em andamento
  });

  it('detalhe fixo na lateral: texto do cliente escapado, remover com confirmação, separar e confirmar', async () => {
    const chamadas = await abrir(`#/agrupamento/${G1}`);
    const lateral = await screen.findByTestId('agrupamento-lateral');
    const lista = await within(lateral).findByRole('list', { name: 'solicitações do grupo' });
    expect(lista).toHaveTextContent('<img src=x onerror=alert(1)>');
    expect(document.querySelector('img[src="x"]')).toBeNull();

    // Remover: pede confirmação e só então chama o backend.
    await userEvent.click(within(lista).getAllByRole('button', { name: 'remover do grupo' })[0]);
    expect(chamadas.some((c) => c.url.endsWith('/remover'))).toBe(false);
    await userEvent.click(within(lista).getByRole('button', { name: 'Confirmar remoção' }));
    expect(chamadas.find((c) => c.url === `/supervisao/agrupamento/solicitacoes/${M1}/remover`)?.metodo).toBe('POST');

    // Separar: seleção e rótulo humano.
    const caixas = await within(lateral).findAllByRole('checkbox', { name: 'selecionar solicitação' });
    await userEvent.click(caixas[1]);
    await userEvent.type(within(lateral).getByLabelText(/Separar as selecionadas/), 'Atendimento aos domingos');
    await userEvent.click(within(lateral).getByRole('button', { name: 'Separar 1 selecionada(s)' }));
    expect(chamadas.find((c) => c.url === '/supervisao/agrupamento/separar')?.corpo).toEqual({ solicitacoes: [M2], rotulo: 'Atendimento aos domingos' });

    // Confirmar sem reescrever: rótulo nulo.
    await userEvent.click(within(lateral).getByRole('button', { name: 'Confirmar grupo' }));
    expect(chamadas.find((c) => c.url === `/supervisao/agrupamento/grupos/${G1}/confirmar`)?.corpo).toEqual({ rotulo: null });
  });

  it('criar conhecimento usa o formulário normal: conteúdo do humano, sem abrangência global por padrão, e depois vincula', async () => {
    const chamadas = await abrir(`#/agrupamento/${G1}`);
    const lateral = await screen.findByTestId('agrupamento-lateral');
    await userEvent.click(await within(lateral).findByRole('button', { name: 'Criar conhecimento a partir do grupo' }));
    const form = within(lateral).getByRole('button', { name: 'Criar configuração' });
    expect(form).toBeDisabled(); // ninguém escolheu a quem se aplica
    expect(within(lateral).getByLabelText('Assunto')).toHaveValue('Horário');
    expect(within(lateral).getByLabelText('Conteúdo')).toHaveValue(''); // nada do texto dos clientes

    await userEvent.click(within(lateral).getByRole('radio', { name: 'Toda a empresa' }));
    await userEvent.type(within(lateral).getByLabelText('Conteúdo'), 'Aos sábados atendemos das 8h às 12h.');
    await userEvent.click(within(lateral).getByRole('button', { name: 'Criar configuração' }));

    const criado = chamadas.find((c) => c.url === '/supervisao/conhecimento' && c.metodo === 'POST');
    expect(criado?.corpo).toMatchObject({ assunto: 'Horário', conteudo: 'Aos sábados atendemos das 8h às 12h.', sugeridas: { escopoTipo: 'Empresa', classificacoes: [] } });
    await vi.waitFor(() => expect(chamadas.find((c) => c.url === `/supervisao/agrupamento/grupos/${G1}/conhecimento`)?.corpo).toEqual({ item: ITEM }));
    expect(chamadas.some((c) => /\/aprovar$/.test(c.url))).toBe(false); // nada é aprovado
  });

  it('grupo de uma conversa sugere só "um cliente em um ID controle"', async () => {
    await abrir(`#/agrupamento/${G2}`);
    const lateral = await screen.findByTestId('agrupamento-lateral');
    await userEvent.click(await within(lateral).findByRole('button', { name: 'Criar conhecimento a partir do grupo' }));
    expect(within(lateral).getByRole('radio', { name: 'Um cliente em um ID controle' })).toBeChecked();
    expect(within(lateral).getByLabelText('Assunto')).toHaveValue(''); // provisório: rótulo da IA não vira assunto
  });
});
