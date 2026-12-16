import { describe, expect, it } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import type { ResumoConversa } from '../api/tipos';
import { CartaoConversa, ColunaQuadro } from '../componentes/Quadro';
import { NomeAssunto } from '../componentes/base';
import { COLUNAS_ATENDIMENTO, agruparPorEstado, tempoDesde } from '../util/quadro';

function conversa(p: Partial<ResumoConversa>): ResumoConversa {
  return {
    id: crypto.randomUUID(), waIdCliente: '5548999990001', estado: 'Automatico', versaoEstado: 1, ultimaMensagemClienteEm: '2026-12-16T12:00:00Z',
    dentroDaJanela24h: true, marcadaRetomadaHumana: false, retomadaEncerradaEm: null, retomadaMotivo: null, atribuidaA: null,
    numeroEmpresa: 'lab-5548000000001', mensagensForaDeOperacao: 0, ultimaForaDeOperacaoEm: null, sinaisPendentes: 0,
    enviosCanceladosNaReativacao: 0, enviosCanceladosNumeroInativo: 0, temEnvioCanceladoNumeroInativo: false, temSinalPendente: false,
    temEnvioCanceladoNaReativacao: false, temMensagemForaDeOperacao: false, naFila: false, ...p,
  };
}

describe('Kanban (QA-10)', () => {
  it('colunas são só os 3 estados reais do backend', () => {
    expect(COLUNAS_ATENDIMENTO.map((c) => c.estado)).toEqual(['Automatico', 'TransferenciaPendente', 'Humano']);
  });

  it('agrupa preservando a ordem da API e não inventa coluna para estado desconhecido', () => {
    const a = conversa({ estado: 'TransferenciaPendente', waIdCliente: 'a' });
    const b = conversa({ estado: 'Humano', waIdCliente: 'b' });
    const c = conversa({ estado: 'TransferenciaPendente', waIdCliente: 'c' });
    const x = conversa({ estado: 'EstadoNovo', waIdCliente: 'x' });
    const { colunas, outros } = agruparPorEstado([a, b, c, x]);
    expect(colunas.TransferenciaPendente.map((v) => v.waIdCliente)).toEqual(['a', 'c']);
    expect(colunas.Humano).toEqual([b]);
    expect(colunas.Automatico).toEqual([]);
    expect(outros).toEqual([x]);
  });

  it('espera calculada da primeira pendente; sem instante, nada (nunca "0 min")', () => {
    const agora = new Date('2026-12-16T15:00:00Z');
    expect(tempoDesde('2026-12-16T14:48:00Z', agora)).toBe('12 min');
    expect(tempoDesde('2026-12-16T12:30:00Z', agora)).toBe('2 h 30 min');
    expect(tempoDesde('2026-12-14T13:00:00Z', agora)).toBe('2 d 2 h');
    expect(tempoDesde(null, agora)).toBeNull();
    expect(tempoDesde('lixo', agora)).toBeNull();
  });

  it('card da linha oculta (atendente) mostra só o que a API devolveu: sem apelido, telefone oculto, sem ação', () => {
    const c = conversa({ estado: 'TransferenciaPendente', waIdCliente: '*********0001', naFila: true, apelidoCliente: null, pendenteDesde: '2026-12-16T12:00:00Z' });
    render(<CartaoConversa c={c} />);
    const cartao = screen.getByTestId('cartao-conversa');
    expect(cartao).toHaveTextContent('sem apelido');
    expect(cartao).toHaveTextContent('*********0001');
    expect(cartao).toHaveTextContent(/aguardando há/);
    expect(within(cartao).queryByRole('button')).toBeNull();
  });

  it('texto do cliente no card é texto, nunca HTML', () => {
    render(<CartaoConversa c={conversa({ apelidoCliente: '<img src=x onerror=alert(1)>' })} />);
    expect(screen.getByTestId('cartao-conversa').querySelector('img')).toBeNull();
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeInTheDocument();
  });

  it('coluna vazia mantém título e contador, com estado discreto', () => {
    render(<ColunaQuadro titulo="Sinais pendentes" cor="sinal" quantidade={0} vazio="Fila vazia."><p>itens</p></ColunaQuadro>);
    expect(screen.getByRole('heading', { name: 'Sinais pendentes' })).toBeInTheDocument();
    expect(screen.getByText('0')).toBeInTheDocument();
    expect(screen.getByText('Fila vazia.')).toBeInTheDocument();
    expect(screen.queryByText('itens')).toBeNull();
  });
});

describe('Nome do assunto (QA-09)', () => {
  it('nome principal e #id separado, sem cortar palavras do nome', () => {
    const { container } = render(<NomeAssunto nome="Prazo de retorno wpcemihw" id="141254e5-81d4-4e20-b939-ff124289103d" />);
    expect(container.querySelector('.nome-assunto-nome')).toHaveTextContent(/^Prazo de retorno wpcemihw$/);
    expect(container.querySelector('.id-tecnico')).toHaveTextContent('#141254e5');
    expect(container.querySelector('.id-tecnico')).toHaveAttribute('title', '#141254e5-81d4-4e20-b939-ff124289103d');
  });
});
