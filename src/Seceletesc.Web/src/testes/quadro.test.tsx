import { describe, expect, it } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import type { ResumoConversa } from '../api/tipos';
import { CartaoConversa, ColunaQuadro } from '../componentes/Quadro';
import { NomeAssunto } from '../componentes/base';
import { COLUNAS_ATENDIMENTO, agruparPorResponsavel, situacaoDoCartao, tempoDesde } from '../util/quadro';
import { motivoSemResposta } from '../telas/Atendimentos';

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
  it('3 colunas, sem coluna nova (CF-6): responsável calculado pelo backend', () => {
    expect(COLUNAS_ATENDIMENTO.map((c) => c.responsavel)).toEqual(['secretaria', 'aguardando_humano', 'humano']);
    expect(COLUNAS_ATENDIMENTO.map((c) => c.estado)).toEqual(['Automatico', 'TransferenciaPendente', 'Humano']);
  });

  it('agrupa pelo responsável preservando a ordem da API; sem o campo, pelo estado; desconhecido não some', () => {
    const a = conversa({ estado: 'TransferenciaPendente', waIdCliente: 'a', responsavel: 'aguardando_humano' });
    const b = conversa({ estado: 'Humano', waIdCliente: 'b', responsavel: 'humano' });
    const c = conversa({ estado: 'TransferenciaPendente', waIdCliente: 'c' });
    const x = conversa({ estado: 'EstadoNovo', waIdCliente: 'x' });
    const { colunas, outros } = agruparPorResponsavel([a, b, c, x]);
    expect(colunas.aguardando_humano.map((v) => v.waIdCliente)).toEqual(['a', 'c']);
    expect(colunas.humano).toEqual([b]);
    expect(colunas.secretaria).toEqual([]);
    expect(outros).toEqual([x]);
  });

  it('QA-12: automático liberado sem resposta aguarda humano, sem transferência, com o estado real e a situação', () => {
    const c = conversa({ estado: 'Automatico', responsavel: 'aguardando_humano', situacaoPendencia: 'anterior_liberacao', pendenteDesde: '2026-12-14T12:00:00Z' });
    expect(agruparPorResponsavel([c]).colunas.aguardando_humano).toEqual([c]);
    render(<CartaoConversa c={c} />);
    const cartao = screen.getByTestId('cartao-conversa');
    expect(within(cartao).getByTestId('situacao-pendencia')).toHaveTextContent('liberada sem resposta');
    expect(cartao).toHaveTextContent('sem transferência');
    expect(cartao).toHaveTextContent(/automático/i);
  });

  it('QA-12: situação real no card; código desconhecido não vira texto', () => {
    expect(situacaoDoCartao(conversa({ situacaoPendencia: 'aguardando_ia' }))?.texto).toBe('aguardando processamento da IA');
    expect(situacaoDoCartao(conversa({ situacaoPendencia: 'envio_na_fila' }))?.texto).toBe('resposta na fila de envio');
    expect(situacaoDoCartao(conversa({ situacaoPendencia: 'bloqueada' }))?.cor).toBe('falha');
    expect(situacaoDoCartao(conversa({ situacaoPendencia: 'sem_pendencia' }))).toBeNull();
    expect(situacaoDoCartao(conversa({ situacaoPendencia: '<b>x</b>' }))).toBeNull();
    expect(situacaoDoCartao(conversa({ estado: 'Humano', situacaoPendencia: 'bloqueada' }))?.texto).toBe('aguardando resposta humana');
  });

  it('QA-13: motivo antes de responder (previsão parcial; o backend decide)', () => {
    const base = conversa({ estado: 'Humano', atribuidaA: 'u1', dentroDaJanela24h: true });
    expect(motivoSemResposta(base, 'Atendente', 'u1')).toBeNull();
    expect(motivoSemResposta({ ...base, estado: 'Automatico' }, 'Administrador', 'u9')).toMatch(/assuma/);
    expect(motivoSemResposta({ ...base, estado: 'TransferenciaPendente' }, 'Administrador', 'u9')).toMatch(/assuma/);
    expect(motivoSemResposta({ ...base, dentroDaJanela24h: false }, 'Administrador', 'u9')).toMatch(/celular/);
    expect(motivoSemResposta(base, 'Atendente', 'u2')).toMatch(/outra pessoa/);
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
