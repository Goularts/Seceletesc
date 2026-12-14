import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';

const CHAVE = 'chave-ficticia-atendente';
const USUARIO = '5ede55b9-4307-4bbb-942b-060b0063b8cb';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';
const CONVERSA = '3bfb1846-56c7-4364-a584-ab82d5cbe9a8';

const resumo = {
  id: CONVERSA, waIdCliente: '550000449651', estado: 'TransferenciaPendente', versaoEstado: 4, ultimaMensagemClienteEm: '2026-12-03T10:00:00Z',
  dentroDaJanela24h: true, marcadaRetomadaHumana: false, retomadaEncerradaEm: null, retomadaMotivo: null, atribuidaA: null,
  numeroEmpresa: 'lab-2c9697174faa', mensagensForaDeOperacao: 0, ultimaForaDeOperacaoEm: null, sinaisPendentes: 0,
  enviosCanceladosNaReativacao: 0, enviosCanceladosNumeroInativo: 0, temEnvioCanceladoNumeroInativo: false, temSinalPendente: false,
  temEnvioCanceladoNaReativacao: false, temMensagemForaDeOperacao: false, naFila: true,
};

function servidor() {
  const chamadas: { url: string; init?: RequestInit }[] = [];
  const json = (s: number, b: unknown) => new Response(b === null ? null : JSON.stringify(b), { status: s });
  const f = vi.fn(async (url: string, init?: RequestInit) => {
    chamadas.push({ url, init });
    const m = init?.method ?? 'GET';
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'use só dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel: 'Atendente', limitacoes: ['Operador da plataforma: só pela ferramenta local.'] });
    if (url === '/supervisao/laboratorio/tempo-real/ingresso') return json(404, null);
    if (url.startsWith('/supervisao/laboratorio/indicadores')) return json(404, null);
    if (url.startsWith('/supervisao/conversas?') || url === '/supervisao/conversas') return json(200, [resumo]);
    if (url === `/supervisao/conversas/${CONVERSA}` && m === 'GET') {
      return json(200, {
        conversa: resumo,
        mensagens: [{ direcao: 'entrada', texto: '<img src=x onerror=alert(1)>', ocorridaEm: '2026-12-03T10:00:00Z', foraDeOperacao: false, id: '7ef909d2-2d41-479c-9ac6-00a4f679161a', vistaPor: null, vistaEm: null }],
        decisoes: [{ tipo: 'resposta', resultado: 'bloqueada', motivo: 'valor sem fonte', criadaEm: '2026-12-03T10:00:01Z' }],
        envios: [],
      });
    }
    if (url === `/supervisao/conversas/${CONVERSA}/assumir`) return json(403, { title: 'Forbidden', status: 403, detail: 'atendente só assume pela fila' });
    if (url === `/supervisao/conversas/${CONVERSA}/liberar`) return json(409, { detail: 'versão desatualizada', versaoAtual: 5 });
    if (url.endsWith('/linha-do-tempo')) return json(404, null);
    return json(404, null);
  });
  vi.stubGlobal('fetch', f);
  return chamadas;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('App', () => {
  it('mostra papel e empresa, faixa SANDBOX e indicadores indisponíveis sem quebrar', async () => {
    const chamadas = servidor();
    salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel: 'Atendente', nome: 'Atendente 1', chave: CHAVE });
    render(<App />);
    expect(await screen.findByTestId('identidade')).toHaveTextContent('Atendente');
    expect(screen.getByTestId('identidade')).toHaveTextContent(EMPRESA);
    expect(screen.getByTestId('faixa-sandbox')).toHaveTextContent('SANDBOX — LABORATÓRIO');
    expect(screen.getByTestId('faixa-sandbox')).toHaveTextContent('use só dados inventados');
    expect(await screen.findByText(/indisponível neste servidor/)).toBeInTheDocument();
    for (const c of chamadas) expect(c.url).not.toContain(CHAVE);
  });

  it('recusas 403 e 409 do backend aparecem como recusas, com o detalhe', async () => {
    const chamadas = servidor();
    salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel: 'Atendente', nome: 'Atendente 1', chave: CHAVE });
    window.location.hash = `#/atendimentos/${CONVERSA}`;
    render(<App />);
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: 'Assumir' }));
    expect(await screen.findByText(/sem permissão \(403\): atendente só assume pela fila/)).toBeInTheDocument();
    await u.click(screen.getByRole('button', { name: 'Liberar para a IA' }));
    expect(await screen.findByText(/conflito de estado \(409\): versão desatualizada/)).toBeInTheDocument();
    const liberar = chamadas.find((c) => c.url.endsWith('/liberar'));
    expect(JSON.parse(liberar!.init!.body as string)).toEqual({ versaoEsperada: 4 });
    // texto do cliente como texto
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeInTheDocument();
    expect(document.querySelector('img')).toBeNull();
    for (const c of chamadas) {
      expect(c.url).not.toContain(CHAVE);
      const cab = (c.init?.headers ?? {}) as Record<string, string>;
      if (c.url.startsWith('/supervisao/')) expect(cab.Authorization).toBe(`Bearer ${CHAVE}`);
      if (c.url === '/laboratorio/ambiente') expect(cab.Authorization).toBeUndefined();
    }
  });

  it('entrada: a chave colada é conferida e guardada só na sessão', async () => {
    servidor();
    render(<App />);
    const u = userEvent.setup();
    await u.type(screen.getByLabelText('Chave do usuário fictício'), CHAVE);
    await act(async () => {
      await u.click(screen.getByRole('button', { name: 'Entrar' }));
    });
    await waitFor(() => expect(screen.getByTestId('identidade')).toBeInTheDocument());
    expect(sessionStorage.getItem('seceletesc.lab.perfis')).toContain(USUARIO);
    expect(localStorage.length).toBe(0);
    expect(window.location.href).not.toContain(CHAVE);
  });
});
