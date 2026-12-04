import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AgrupadorAvisos, destinoDoGrupo, validarAviso, type GrupoAvisos } from '../tempo-real/avisos';

const C1 = '3bfb1846-56c7-4364-a584-ab82d5cbe9a8';
const C2 = '7ef909d2-2d41-479c-9ac6-00a4f679161a';

describe('validarAviso', () => {
  it('aceita o formato do contrato', () => {
    expect(validarAviso({ tipo: 'conversa', conversaId: C1, evento: 'resposta_aprovada', em: '2026-12-03T10:00:00Z' }))
      .toEqual({ tipo: 'conversa', conversaId: C1, evento: 'resposta_aprovada', em: '2026-12-03T10:00:00Z' });
  });

  it('descarta id que não é GUID e formas inesperadas', () => {
    expect(validarAviso({ tipo: 'conversa', conversaId: 'javascript:alert(1)', evento: 'x', em: '' })?.conversaId).toBeNull();
    expect(validarAviso({ tipo: '<img>', evento: 'x' })).toBeNull();
    expect(validarAviso({ tipo: 'conversa', evento: '<script>' })).toBeNull();
    expect(validarAviso(null)).toBeNull();
    expect(validarAviso('conversa')).toBeNull();
  });
});

describe('AgrupadorAvisos (janela de 3 s)', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('agrupa por conversa e tipo e emite ao fim da janela', () => {
    const emitidos: GrupoAvisos[] = [];
    const a = new AgrupadorAvisos((g) => emitidos.push(g), 3000);
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'mensagem_recebida', em: '' });
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'resposta_bloqueada', em: '' });
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'resposta_bloqueada', em: '' });
    a.adicionar({ tipo: 'conversa', conversaId: C2, evento: 'mensagem_recebida', em: '' });
    a.adicionar({ tipo: 'fila', conversaId: null, evento: 'fila', em: '' });
    vi.advanceTimersByTime(2999);
    expect(emitidos).toHaveLength(0);
    vi.advanceTimersByTime(1);
    expect(emitidos).toHaveLength(3);
    const g1 = emitidos.find((g) => g.conversaId === C1)!;
    expect(g1.total).toBe(3);
    expect(g1.eventos).toEqual(['mensagem_recebida', 'resposta_bloqueada']);
  });

  it('nova janela depois de emitir', () => {
    const emitidos: GrupoAvisos[] = [];
    const a = new AgrupadorAvisos((g) => emitidos.push(g), 3000);
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'x', em: '' });
    vi.advanceTimersByTime(3000);
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'y', em: '' });
    vi.advanceTimersByTime(3000);
    expect(emitidos.map((g) => g.eventos)).toEqual([['x'], ['y']]);
  });

  it('descartar cancela as pendentes', () => {
    const emitir = vi.fn();
    const a = new AgrupadorAvisos(emitir, 3000);
    a.adicionar({ tipo: 'conversa', conversaId: C1, evento: 'x', em: '' });
    a.descartar();
    vi.advanceTimersByTime(5000);
    expect(emitir).not.toHaveBeenCalled();
  });

  it('cada notificação leva ao item', () => {
    expect(destinoDoGrupo({ tipo: 'conversa', conversaId: C1 })).toEqual({ tela: 'atendimentos', id: C1 });
    expect(destinoDoGrupo({ tipo: 'fila', conversaId: null }).tela).toBe('supervisao');
    expect(destinoDoGrupo({ tipo: 'conhecimento', conversaId: null }).tela).toBe('conhecimento');
    expect(destinoDoGrupo({ tipo: 'execucao', conversaId: null }).tela).toBe('disparador');
  });
});
