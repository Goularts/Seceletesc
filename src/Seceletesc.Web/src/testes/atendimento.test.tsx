import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';

/**
 * QA Lote 03: resposta na base da conversa (QA-13) e conhecimento a partir do atendimento conforme o papel (QA-14).
 * A interface não autoriza nada: as chamadas vão à API, que decide; aqui se confere o que a tela oferece a cada papel.
 */
const CHAVE = 'chave-ficticia-lote03';
const USUARIO = '5ede55b9-4307-4bbb-942b-060b0063b8cb';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';
const CONVERSA = '3bfb1846-56c7-4364-a584-ab82d5cbe9a8';
const CLIENTE = '9a1d2b3c-4d5e-4f60-8172-839405162738';
const ITEM = 'c0ffee00-1111-4222-8333-444455556666';

function resumo(estado: string) {
  return {
    id: CONVERSA, waIdCliente: '550000449651', estado, versaoEstado: 4, ultimaMensagemClienteEm: '2026-12-03T10:00:00Z',
    dentroDaJanela24h: true, marcadaRetomadaHumana: false, retomadaEncerradaEm: null, retomadaMotivo: null, atribuidaA: USUARIO,
    numeroEmpresa: 'lab-2c9697174faa', mensagensForaDeOperacao: 0, ultimaForaDeOperacaoEm: null, sinaisPendentes: 0,
    enviosCanceladosNaReativacao: 0, enviosCanceladosNumeroInativo: 0, temEnvioCanceladoNumeroInativo: false, temSinalPendente: false,
    temEnvioCanceladoNaReativacao: false, temMensagemForaDeOperacao: false, naFila: false, clienteId: CLIENTE,
    situacaoPendencia: 'sem_tratamento', responsavel: estado === 'Humano' ? 'humano' : 'aguardando_humano',
  };
}

function servidor(papel: string, estado = 'Humano', edicaoProposta = false) {
  const chamadas: { url: string; metodo: string; corpo?: unknown }[] = [];
  let aprovado = false;
  const json = (s: number, b: unknown) => new Response(b === null ? null : JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(init.body as string) : undefined });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url.startsWith('/supervisao/conversas?') || url === '/supervisao/conversas') return json(200, [resumo(estado)]);
    if (url === `/supervisao/conversas/${CONVERSA}` && metodo === 'GET') {
      return json(200, {
        conversa: resumo(estado),
        mensagens: Array.from({ length: 30 }, (_, i) => ({ direcao: i % 2 ? 'saida' : 'entrada', texto: `mensagem ${i}`, ocorridaEm: '2026-12-03T10:00:00Z', foraDeOperacao: false, id: `7ef909d2-2d41-479c-9ac6-${String(i).padStart(12, '0')}`, vistaPor: null, vistaEm: null })),
        decisoes: [], envios: [],
      });
    }
    if (url === `/supervisao/conversas/${CONVERSA}/orientar`) return json(201, { versao: null, id: ITEM, detalhe: null });
    if (url === `/supervisao/conversas/${CONVERSA}/responder`) return json(201, { versao: 4, id: null, detalhe: null });
    if (url === `/supervisao/conhecimento/${ITEM}` && metodo === 'GET') {
      return json(200, {
        item: { id: ITEM, assunto: 'Horário de sábado', status: aprovado ? 'Aprovado' : 'Rev', versaoVigente: aprovado ? 2 : 1, ultimaVersao: aprovado || edicaoProposta ? 2 : 1, temEdicaoPendente: false, criadoEm: '2026-12-16T10:00:00Z', precisaReavaliacao: false, conversaOrigem: CONVERSA, avisosUsoIa: [] },
        versoes: [
          { versao: 1, conteudo: 'Sábado das 8h às 12h.', classificacoes: [], escopoTipo: 'Atendimento', escopoRef: CONVERSA, validoAte: null, origem: `orientacao_interna:usuario:${USUARIO}`, aprovadaPor: null, aprovadaEm: null, criadaEm: '2026-12-16T10:00:00Z', escopoNumero: null, propostaPor: USUARIO, propostaPorNome: 'Pessoa' },
          ...(aprovado ? [{ versao: 2, conteudo: 'Sábado das 8h às 12h.', classificacoes: ['Publico'], escopoTipo: 'Atendimento', escopoRef: CONVERSA, validoAte: null, origem: 'aprovacao:base:1', aprovadaPor: USUARIO, aprovadaEm: '2026-12-16T10:01:00Z', criadaEm: '2026-12-16T10:01:00Z', escopoNumero: null, aprovadaPorNome: 'Pessoa' }] : []),
        ],
        auditoria: [],
      });
    }
    if (url === `/supervisao/conhecimento/${ITEM}/aprovar`) { aprovado = true; return json(200, { versao: 2, id: ITEM, detalhe: null }); }
    if (url.startsWith('/supervisao/conhecimento')) return json(200, []);
    return json(404, null);
  }));
  return chamadas;
}

async function abrir(papel: string) {
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel, nome: 'Perfil', chave: CHAVE });
  window.location.hash = `#/atendimentos/${CONVERSA}`;
  render(<App />);
  await screen.findByTestId('conversa-chat');
}

async function registrar(u: ReturnType<typeof userEvent.setup>) {
  const painel = screen.getByRole('heading', { name: 'Registrar para o conhecimento' }).closest('section')!;
  await u.type(within(painel).getByLabelText('Assunto'), 'Horário de sábado');
  await u.type(within(painel).getByLabelText('Conteúdo'), 'Sábado das 8h às 12h.');
  await u.click(within(painel).getByRole('button', { name: 'Registrar sugestão' }));
  return painel;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('Atendimento (QA Lote 03)', () => {
  it('QA-13: um único formulário de resposta, na base do histórico com rolagem própria; envia pela API', async () => {
    const chamadas = servidor('Atendente');
    await abrir('Atendente');
    const chat = screen.getByTestId('conversa-chat');
    expect(screen.getAllByTestId('formulario-resposta')).toHaveLength(1);
    expect(within(chat).getByTestId('chat-historico')).toBeInTheDocument();
    expect(within(chat).getByTestId('formulario-resposta')).toBeInTheDocument();
    // o formulário fica depois do histórico, na mesma área
    const historico = within(chat).getByTestId('chat-historico');
    expect(historico.compareDocumentPosition(within(chat).getByTestId('formulario-resposta')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    const u = userEvent.setup();
    await u.type(within(chat).getByLabelText('Responder ao cliente'), 'Olá, aqui é a equipe.');
    await u.click(within(chat).getByRole('button', { name: 'Enviar' }));
    await screen.findByText(/aceito pelo backend/);
    expect(chamadas.find((c) => c.url.endsWith('/responder'))!.corpo).toEqual({ texto: 'Olá, aqui é a equipe.' });
  });

  it('QA-13: sem poder responder, mostra o motivo e desabilita (o backend continua decidindo)', async () => {
    servidor('Administrador', 'TransferenciaPendente');
    await abrir('Administrador');
    expect(screen.getByTestId('motivo-sem-resposta')).toHaveTextContent(/assuma o atendimento/);
    expect(screen.getByLabelText('Responder ao cliente')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Enviar' })).toBeDisabled();
  });

  it('QA-14: atendente só registra sugestão; não há aprovação', async () => {
    const chamadas = servidor('Atendente');
    await abrir('Atendente');
    const u = userEvent.setup();
    const painel = await registrar(u);
    await within(painel).findByText(/A sugestão fica em revisão/);
    expect(within(painel).queryByRole('button', { name: /Aprovar/ })).toBeNull();
    expect(chamadas.find((c) => c.url.endsWith('/orientar'))!.corpo).toEqual({ texto: 'Sábado das 8h às 12h.', assunto: 'Horário de sábado' });
    expect(chamadas.some((c) => c.url.endsWith('/aprovar'))).toBe(false);
  });

  it('QA-14: administrador registra e aprova com clique explícito, pelo mesmo formulário do Conhecimento (duas chamadas)', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const painel = await registrar(u);
    const passo2 = await within(painel).findByTestId('aprovacao-no-atendimento');
    // nada aprovado só por registrar; classificação começa vazia
    expect(chamadas.some((c) => c.url.endsWith('/aprovar'))).toBe(false);
    const aprovar = await within(passo2).findByRole('button', { name: 'Aprovar v1' });
    // o texto que será aprovado aparece, lido do servidor (revisão final, seguranca 1)
    expect(within(passo2).getByTestId('texto-a-aprovar')).toHaveTextContent('Sábado das 8h às 12h.');
    expect(within(passo2).getByRole('checkbox', { name: /PUB/ })).not.toBeChecked();
    // administrador vê as classificações de alto risco
    expect(within(passo2).getByRole('checkbox', { name: /NEG/ })).toBeInTheDocument();
    await u.click(within(passo2).getByRole('checkbox', { name: /PUB/ }));
    await u.click(aprovar);
    await within(painel).findByTestId('resultado-aprovacao');
    const corpo = chamadas.find((c) => c.url.endsWith('/aprovar'))!.corpo as { versaoProposta: number; permissoes: { classificacoes: string[]; escopoTipo: string; escopoRef: string } };
    expect(corpo.versaoProposta).toBe(1);
    expect(corpo.permissoes).toMatchObject({ classificacoes: ['Publico'], escopoTipo: 'Atendimento', escopoRef: CONVERSA });
    expect(chamadas.filter((c) => c.metodo === 'POST' && /conversas|conhecimento/.test(c.url)).map((c) => c.url.split('/').pop())).toEqual(['orientar', 'aprovar']);
  });

  it('QA-14: com edição proposta por outra pessoa, a aprovação vai para o Conhecimento (nada aprovado sem ver o texto)', async () => {
    const chamadas = servidor('Administrador', 'Humano', true);
    await abrir('Administrador');
    const u = userEvent.setup();
    const painel = await registrar(u);
    const passo2 = await within(painel).findByTestId('aprovacao-no-atendimento');
    await within(passo2).findByTestId('aprovacao-outra-versao');
    expect(within(passo2).queryByRole('button', { name: /Aprovar/ })).toBeNull();
    expect(chamadas.some((c) => c.url.endsWith('/aprovar'))).toBe(false);
  });

  it('QA-14: ampliar a abrangência exige a confirmação; supervisor não vê NEG, EXC, RES nem CLI', async () => {
    servidor('Supervisor');
    await abrir('Supervisor');
    const u = userEvent.setup();
    const painel = await registrar(u);
    const passo2 = await within(painel).findByTestId('aprovacao-no-atendimento');
    const aprovar = await within(passo2).findByRole('button', { name: 'Aprovar v1' });
    for (const c of [/NEG/, /EXC/, /RES/, /CLI/]) expect(within(passo2).queryByRole('checkbox', { name: c })).toBeNull();
    await u.click(within(passo2).getByRole('radio', { name: /Toda a empresa/ }));
    expect(aprovar).toBeDisabled();
    await u.click(within(passo2).getByRole('checkbox', { name: /Confirmo a abrangência/ }));
    await waitFor(() => expect(aprovar).toBeEnabled());
  });
});
