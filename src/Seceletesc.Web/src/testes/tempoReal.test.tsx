import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import { useEffect } from 'react';
import { ApiSupervisao } from '../api/supervisao';
import { ProvedorTempoReal, ROTA_HUB, useTempoReal, useTick } from '../tempo-real/TempoReal';

/**
 * Reconexão do tempo real sem estado inconsistente (critério da F5). O SignalR é falso, mas se comporta como o real
 * nos pontos que importam: chama o accessTokenFactory a cada (re)conexão e dispara onreconnecting/onreconnected.
 * O fetch também é falso, para conferir a rota e o método do ingresso no cliente real da API (ApiSupervisao).
 */

interface OpcoesHub {
  accessTokenFactory?: () => string | Promise<string>;
}

const hub = vi.hoisted(() => ({
  conexoes: [] as Array<{
    url: string;
    opcoes: OpcoesHub;
    nivelLog: unknown;
    tokens: string[];
    reconectar: () => Promise<void>;
  }>,
}));

vi.mock('@microsoft/signalr', () => {
  class ConexaoFalsa {
    readonly tokens: string[] = [];
    readonly #aoReconectando: Array<() => void> = [];
    readonly #aoReconectado: Array<() => void> = [];
    readonly url: string;
    readonly opcoes: OpcoesHub;
    readonly nivelLog: unknown;

    constructor(url: string, opcoes: OpcoesHub, nivelLog: unknown) {
      this.url = url;
      this.opcoes = opcoes;
      this.nivelLog = nivelLog;
    }

    on() {}
    onclose() {}
    onreconnecting(f: () => void) { this.#aoReconectando.push(f); }
    onreconnected(f: () => void) { this.#aoReconectado.push(f); }

    async #ingresso() {
      const f = this.opcoes.accessTokenFactory;
      if (!f) throw new Error('sem accessTokenFactory');
      this.tokens.push(await f());
    }

    async start() { await this.#ingresso(); }
    async stop() {}

    /** Como o cliente real: avisa a queda, negocia de novo (novo token) e avisa a volta. */
    async reconectar() {
      this.#aoReconectando.forEach((f) => f());
      await this.#ingresso();
      this.#aoReconectado.forEach((f) => f());
    }
  }

  class HubConnectionBuilder {
    #url = '';
    #opcoes: OpcoesHub = {};
    #nivel: unknown;
    withUrl(url: string, opcoes: OpcoesHub) { this.#url = url; this.#opcoes = opcoes; return this; }
    withAutomaticReconnect() { return this; }
    configureLogging(nivel: unknown) { this.#nivel = nivel; return this; }
    build() {
      const c = new ConexaoFalsa(this.#url, this.#opcoes, this.#nivel);
      hub.conexoes.push(c);
      return c;
    }
  }

  return { HubConnectionBuilder, LogLevel: { None: 6 } };
});

const CHAVE = 'chave-ficticia-do-tempo-real';

let ingressosEmitidos: string[];
let leiturasDaTela: number;
let fetchFalso: ReturnType<typeof vi.fn<(url: string, init?: RequestInit) => Promise<Response>>>;

beforeEach(() => {
  hub.conexoes.length = 0;
  ingressosEmitidos = [];
  leiturasDaTela = 0;
  fetchFalso = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url) => {
    if (url === '/supervisao/laboratorio/tempo-real/ingresso') {
      const ingresso = `ingresso-${ingressosEmitidos.length + 1}-${Math.random().toString(36).slice(2)}`;
      ingressosEmitidos.push(ingresso);
      return new Response(JSON.stringify({ ingresso, expiraEm: new Date(Date.now() + 30_000).toISOString() }), { status: 200, headers: { 'content-type': 'application/json' } });
    }
    if (url.startsWith('/supervisao/conversas')) {
      leiturasDaTela++;
      return new Response('[]', { status: 200, headers: { 'content-type': 'application/json' } });
    }
    return new Response(null, { status: 404 });
  });
  vi.stubGlobal('fetch', fetchFalso);
});

afterEach(() => vi.unstubAllGlobals());

/** Tela aberta: relê pela API toda vez que o sinal de releitura muda. */
function TelaAberta({ api }: { api: ApiSupervisao }) {
  const tick = useTick();
  const { estado } = useTempoReal();
  useEffect(() => {
    void api.conversas();
  }, [api, tick]);
  return (
    <div>
      <span data-testid="tick">{tick}</span>
      <span data-testid="estado">{estado}</span>
    </div>
  );
}

function chamadasDeIngresso() {
  return fetchFalso.mock.calls.filter(([url]) => url === '/supervisao/laboratorio/tempo-real/ingresso');
}

describe('tempo real: reconexão', () => {
  it('pede um ingresso novo na reconexão e a tela aberta relê pela API', async () => {
    const api = new ApiSupervisao(CHAVE);
    render(
      <ProvedorTempoReal api={api}>
        <TelaAberta api={api} />
      </ProvedorTempoReal>,
    );

    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('conectado'));
    const conexao = hub.conexoes[0];
    expect(hub.conexoes).toHaveLength(1);
    expect(conexao.tokens).toEqual([ingressosEmitidos[0]]);
    const tickAntes = Number(screen.getByTestId('tick').textContent);
    const leiturasAntes = leiturasDaTela;

    await act(async () => {
      await conexao.reconectar();
    });

    // Ingresso NOVO, pedido pela rota autenticada por cabeçalho (POST), e entregue ao SignalR (o anterior é de uso único).
    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('conectado'));
    expect(ingressosEmitidos).toHaveLength(2);
    expect(conexao.tokens).toEqual(ingressosEmitidos);
    expect(conexao.tokens[1]).not.toBe(conexao.tokens[0]);
    const pedidos = chamadasDeIngresso();
    expect(pedidos).toHaveLength(2);
    for (const [, init] of pedidos) {
      expect(init?.method).toBe('POST');
      expect((init?.headers as Record<string, string>).Authorization).toBe(`Bearer ${CHAVE}`);
    }

    // A tela aberta relê pela API: o sinal de releitura mudou e houve nova leitura.
    await waitFor(() => expect(Number(screen.getByTestId('tick').textContent)).toBeGreaterThan(tickAntes));
    await waitFor(() => expect(leiturasDaTela).toBeGreaterThan(leiturasAntes));
  });

  it('nem a chave nem o ingresso vão na URL do hub, e o log do SignalR fica desligado', async () => {
    const api = new ApiSupervisao(CHAVE);
    render(
      <ProvedorTempoReal api={api}>
        <TelaAberta api={api} />
      </ProvedorTempoReal>,
    );

    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('conectado'));
    const conexao = hub.conexoes[0];
    await act(async () => {
      await conexao.reconectar();
    });

    expect(new URL(conexao.url).pathname).toBe(ROTA_HUB);
    expect(conexao.url).not.toContain(CHAVE);
    for (const i of ingressosEmitidos) expect(conexao.url).not.toContain(i);
    expect(conexao.nivelLog).toBe(6);
  });

  it('durante a queda o estado aparece como reconectando', async () => {
    const api = new ApiSupervisao(CHAVE);
    let liberar: () => void = () => {};
    render(
      <ProvedorTempoReal api={api}>
        <TelaAberta api={api} />
      </ProvedorTempoReal>,
    );
    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('conectado'));
    const conexao = hub.conexoes[0];

    // O próximo ingresso demora: a reconexão fica no meio do caminho.
    const original = fetchFalso.getMockImplementation()!;
    fetchFalso.mockImplementationOnce(async (url, init) => {
      await new Promise<void>((r) => { liberar = r; });
      return original(url, init);
    });
    let reconexao: Promise<void> = Promise.resolve();
    act(() => {
      reconexao = conexao.reconectar();
    });
    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('reconectando'));

    await act(async () => {
      liberar();
      await reconexao;
    });
    await waitFor(() => expect(screen.getByTestId('estado').textContent).toBe('conectado'));
  });
});
