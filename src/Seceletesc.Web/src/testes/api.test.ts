import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiSupervisao } from '../api/supervisao';
import { ApiClienteSimulado } from '../api/clienteSimulado';

const CHAVE = 'chave-ficticia-de-teste';
const ID = '3bfb1846-56c7-4364-a584-ab82d5cbe9a8';

function mockFetch(status = 200, corpo: unknown = {}) {
  const f = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => new Response(status === 204 ? null : JSON.stringify(corpo), { status, headers: { 'content-type': 'application/json' } }));
  vi.stubGlobal('fetch', f);
  return f;
}

function chamada(f: ReturnType<typeof mockFetch>, i = 0) {
  const [url, init] = f.mock.calls[i] as [string, RequestInit];
  return { url, init, cab: init.headers as Record<string, string> };
}

afterEach(() => vi.unstubAllGlobals());

describe('cliente operacional', () => {
  it('chave só no cabeçalho Authorization, nunca na URL', async () => {
    const f = mockFetch(200, []);
    await new ApiSupervisao(CHAVE).conversas({ estado: 'Humano', sinalPendente: true });
    const { url, cab, init } = chamada(f);
    expect(cab.Authorization).toBe(`Bearer ${CHAVE}`);
    expect(url).not.toContain(CHAVE);
    expect(url).toBe('/supervisao/conversas?estado=Humano&sinalPendente=true');
    expect(init.credentials).toBe('omit');
  });

  it('id que não é GUID não gera requisição', async () => {
    const f = mockFetch();
    const api = new ApiSupervisao(CHAVE);
    for (const r of [
      await api.conversa('../politica'),
      await api.assumir('1 OR 1=1'),
      await api.linhaDoTempo(`${ID}/../../x`),
      await api.aprovar('x', 1, { classificacoes: [], escopoTipo: null, escopoRef: null, validoAte: null }),
      await api.controlarExecucao('../x', 'pausar'),
      await api.atribuir(ID, 'nao-e-guid'),
      await api.marcarVisto(ID, ['nao-e-guid']),
    ]) {
      expect(r.ok).toBe(false);
    }
    expect(f).not.toHaveBeenCalled();
  });

  it('liberar envia versaoEsperada', async () => {
    const f = mockFetch(200, { versao: 3, id: null, detalhe: null });
    await new ApiSupervisao(CHAVE).liberar(ID, 2);
    const { url, init } = chamada(f);
    expect(url).toBe(`/supervisao/conversas/${ID}/liberar`);
    expect(JSON.parse(init.body as string)).toEqual({ versaoEsperada: 2 });
  });

  it.each([
    [403, { title: 'Forbidden', detail: 'aprovar conhecimento exige supervisor ou administrador' }, /sem permissão \(403\).*exige supervisor/],
    [409, { detail: 'versão desatualizada', versaoAtual: 7 }, /conflito de estado \(409\).*versão desatualizada/],
    [404, null, /não encontrado ou fora do seu alcance \(404\)/],
  ])('recusa %i vira mensagem do backend', async (status, corpo, esperado) => {
    mockFetch(status, corpo);
    const r = await new ApiSupervisao(CHAVE).assumir(ID);
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.mensagem).toMatch(esperado);
      expect(r.indisponivel).toBe(false);
    }
  });

  it('rota do laboratório ainda inexistente (404 sem corpo) vira "indisponível neste servidor"', async () => {
    mockFetch(404, null);
    const r = await new ApiSupervisao(CHAVE).indicadores(1);
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.indisponivel).toBe(true);
      expect(r.mensagem).toContain('indisponível neste servidor');
    }
  });

  it('indicadores: horas limitadas a 1..24', async () => {
    const f = mockFetch(200, {});
    const api = new ApiSupervisao(CHAVE);
    await api.indicadores(99);
    await api.indicadores(-3);
    expect(chamada(f, 0).url).toBe('/supervisao/laboratorio/indicadores?horas=24');
    expect(chamada(f, 1).url).toBe('/supervisao/laboratorio/indicadores?horas=1');
  });
});

describe('cliente simulado (decisão 57)', () => {
  it('usa só o token da sessão, sem Authorization', async () => {
    const f = mockFetch(200, { versao: 1, numero: 'lab-x', waId: '550001234567', itens: [] });
    const c = new ApiClienteSimulado('token-sessao');
    await c.mensagens();
    await c.enviar('oi');
    await c.encerrar();
    expect(f).toHaveBeenCalledTimes(3);
    for (let i = 0; i < 3; i++) {
      const { cab, url } = chamada(f, i);
      expect(cab['X-Sessao-Cliente']).toBe('token-sessao');
      expect(cab.Authorization).toBeUndefined();
      expect(Object.keys(cab).some((k) => k.toLowerCase() === 'authorization')).toBe(false);
      expect(url.startsWith('/laboratorio/cliente/')).toBe(true);
      expect(url).not.toContain('token-sessao');
    }
  });

  it('o cliente simulado não expõe nem guarda a chave do usuário', () => {
    const c = new ApiClienteSimulado('token-sessao');
    expect(JSON.stringify(c)).not.toContain(CHAVE);
    expect(Object.keys(c)).toEqual([]);
  });
});

describe('disparador', () => {
  it('id de execução do servidor (não GUID) é aceito e codificado; caminho é recusado', async () => {
    const f = mockFetch(200, {});
    const api = new ApiSupervisao(CHAVE);
    await api.controlarExecucao('20261204-013109-c20cc2', 'pausar');
    expect(chamada(f).url).toBe('/supervisao/laboratorio/disparos/20261204-013109-c20cc2/pausar');
    expect((await api.controlarExecucao('a/../b', 'interromper')).ok).toBe(false);
    expect((await api.execucao('a?b')).ok).toBe(false);
    expect(f).toHaveBeenCalledTimes(1);
  });
});
