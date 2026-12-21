import { describe, expect, it } from 'vitest';
import { ehGuid, gerarWaIdFicticio, neutralizarTexto, WAID_FICTICIO } from '../util/texto';
import { lerRota, hrefRota } from '../util/rotas';

describe('neutralizarTexto', () => {
  it('neutraliza controles bidirecionais (Trojan Source)', () => {
    for (const c of ['‪', '‫', '‬', '‭', '‮', '⁦', '⁧', '⁨', '⁩', '‎', '‏']) {
      const r = neutralizarTexto(`a${c}b`);
      expect(r).not.toContain(c);
      expect(r).toBe(`a[U+${c.charCodeAt(0).toString(16).toUpperCase().padStart(4, '0')}]b`);
    }
  });

  it('neutraliza controles C0 exceto a quebra de linha', () => {
    expect(neutralizarTexto('a\u0000b\u0007c\u001bd\te')).toBe('a[U+0000]b[U+0007]c[U+001B]d[U+0009]e');
    expect(neutralizarTexto('linha 1\nlinha 2')).toBe('linha 1\nlinha 2');
    expect(neutralizarTexto('a\r\nb')).toBe('a\nb');
  });

  it('não altera texto comum nem acentos', () => {
    expect(neutralizarTexto('Olá, qual o horário? <b>ok</b>')).toBe('Olá, qual o horário? <b>ok</b>');
  });

  it('valor que não é texto vira vazio', () => {
    expect(neutralizarTexto(undefined)).toBe('');
    expect(neutralizarTexto({ toString: () => 'x' })).toBe('');
  });
});

describe('ids e rotas', () => {
  it('só GUID é aceito como id', () => {
    expect(ehGuid('3bfb1846-56c7-4364-a584-ab82d5cbe9a8')).toBe(true);
    expect(ehGuid('../../supervisao/politica')).toBe(false);
    expect(ehGuid('3bfb1846-56c7-4364-a584-ab82d5cbe9a8/assumir')).toBe(false);
    expect(ehGuid('javascript:alert(1)')).toBe(false);
  });

  it('rota em hash descarta id que não é GUID', () => {
    expect(lerRota('#/atendimentos/..%2F..%2Fpolitica')).toEqual({ tela: 'atendimentos', id: null });
    expect(lerRota('#/atendimentos/3bfb1846-56c7-4364-a584-ab82d5cbe9a8').id).toBe('3bfb1846-56c7-4364-a584-ab82d5cbe9a8');
    expect(lerRota('#/inexistente').tela).toBe('visao-geral');
    expect(hrefRota('atendimentos', 'javascript:alert(1)')).toBe('#/atendimentos');
  });

  it('waId gerado está na faixa fictícia do contrato', () => {
    for (let i = 0; i < 50; i++) expect(gerarWaIdFicticio()).toMatch(WAID_FICTICIO);
    expect(WAID_FICTICIO.test('5511999998888')).toBe(false);
  });
});
