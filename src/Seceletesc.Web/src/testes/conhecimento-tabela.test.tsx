import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';
import { usoPelaIa, situacaoAtual } from '../telas/Conhecimento';
import type { ResumoConhecimento } from '../api/tipos';

// QA Lote 04, QA-19 e QA-21 (MEL-081): tabela consolidada do Conhecimento, uma linha por configuração lógica.

const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';

const id = (n: number) => `aaaaaaaa-0000-4000-8000-${String(n).padStart(12, '0')}`;
const item = (n: number, p: Partial<ResumoConhecimento>): ResumoConhecimento => ({
  id: id(n), assunto: 'Horário', status: 'Aprovado', versaoVigente: 2, ultimaVersao: 2, temEdicaoPendente: false,
  criadoEm: `2026-12-${String(1 + (n % 28)).padStart(2, '0')}T10:00:00Z`, precisaReavaliacao: false, expirado: false, escopoTipo: 'Empresa',
  avisosUsoIa: [], classificacoes: ['Publico'], estado: est('aprovado', 'em_uso'), ...p,
});

// Estado calculado pelo backend (QA Lote 05, QA-22): a tela só traduz.
function est(conhecimento: string, uso: string, motivos: string[] = [], autonomia = 'ia_autorizada') {
  return { conhecimento, autonomia, uso, motivos };
}

const ITENS = [
  item(1, {}),
  // mesmo assunto, escopo diferente: outra configuração, outra linha
  item(2, { escopoTipo: 'Cliente', classificacoes: ['Cliente'], avisosUsoIa: ['conhecimento_de_cliente_minimizado'], estado: est('aprovado', 'nao_usado', ['conhecimento_de_cliente_minimizado']) }),
  // aprovado com edição pendente: continua uma linha só (a edição é versão do mesmo item)
  item(3, { assunto: 'Prazo de retorno', temEdicaoPendente: true, ultimaVersao: 3 }),
  item(4, { assunto: 'Informações de processos', status: 'Rejeitado', versaoVigente: 1, ultimaVersao: 1, escopoTipo: 'Atendimento', estado: est('rejeitado', 'nao_usado', ['fora_de_uso']) }),
  item(5, { assunto: 'Feriados', status: 'Rev', versaoVigente: 1, ultimaVersao: 1, estado: est('em_revisao', 'nao_usado', ['aguarda_aprovacao']) }),
  // versão vigente vencida: nunca aparece como usada, mesmo com versão antiga aprovada
  item(6, { assunto: 'Promoção', expirado: true, estado: est('expirado', 'nao_usado', ['expirado']) }),
];

function servidor(itens: ResumoConhecimento[]) {
  const json = (s: number, b: unknown) => new Response(JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel: 'Administrador', limitacoes: [] });
    if (url.startsWith('/supervisao/conhecimento')) return json(200, itens);
    if (url.startsWith('/supervisao/conversas')) return json(200, []);
    if (url.startsWith('/supervisao/politica')) return json(404, null);
    return json(404, null);
  }));
}

async function abrir(itens: ResumoConhecimento[]) {
  servidor(itens);
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel: 'Administrador', nome: 'Perfil', chave: 'chave-ficticia' });
  window.location.hash = '#/conhecimento';
  render(<App />);
  return screen.findByRole('table', { name: 'configurações de conhecimento' });
}

const filtros = () => within(document.querySelector('.filtros-conhecimento') as HTMLElement);
const linhas = (t: HTMLElement) => within(t).getAllByRole('row').slice(1);

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

describe('situação atual × uso pela IA (QA-19)', () => {
  it('aprovado não quer dizer usado: o motivo do backend aparece', () => {
    expect(situacaoAtual(ITENS[1]).rotulo).toBe('aprovado');
    expect(usoPelaIa(ITENS[1])).toMatchObject({ rotulo: 'não utilizado', pode: false, motivo: 'conhecimento de cliente não é enviado à IA' });
    expect(usoPelaIa(ITENS[0])).toMatchObject({ rotulo: 'pode ser usado', pode: true });
  });

  it('em revisão, rejeitado e vencido nunca aparecem como usados', () => {
    for (const c of [ITENS[3], ITENS[4], ITENS[5]]) expect(usoPelaIa(c).pode).toBe(false);
    expect(usoPelaIa(ITENS[5]).motivo).toBe('a validade venceu');
  });

  it('INT e RES aprovados aparecem como só interno', () => {
    expect(usoPelaIa(item(9, { classificacoes: ['Interno'] }))).toMatchObject({ rotulo: 'só interno', pode: false });
  });
});

describe('tabela consolidada (QA-19)', () => {
  it('uma linha por configuração, com o assunto legível e sem #id no título; mesmo assunto em escopos diferentes não é consolidado', async () => {
    const t = await abrir(ITENS);
    expect(linhas(t)).toHaveLength(ITENS.length);
    const horario = linhas(t).filter((r) => within(r).queryByText('Horário'));
    expect(horario).toHaveLength(2);
    expect(within(horario[0]).queryByText(/#aaaaaaaa/)).toBeNull();
    // a edição pendente é selo da mesma linha, não outra linha
    const prazo = linhas(t).find((r) => within(r).queryByText('Prazo de retorno'))!;
    expect(prazo).toHaveTextContent('edição pendente');
    expect(prazo).toHaveTextContent('v2 (última v3)');
    // nenhuma coluna de versões ou histórico na tabela
    expect(within(t).queryByText(/histórico/i)).toBeNull();
  });

  it('filtros por uso, situação, abrangência e assunto; busca por #id', async () => {
    const t = await abrir(ITENS);
    const u = userEvent.setup();
    await u.selectOptions(filtros().getByLabelText('Uso pela IA'), 'em_uso');
    expect(linhas(t)).toHaveLength(2);
    await u.selectOptions(filtros().getByLabelText('Uso pela IA'), 'nao_usado');
    expect(linhas(t)).toHaveLength(4);
    await u.selectOptions(filtros().getByLabelText('Uso pela IA'), '');
    await u.selectOptions(filtros().getByLabelText('Situação'), 'pendentes');
    expect(linhas(t).map((r) => r.textContent)).toEqual([expect.stringContaining('Feriados'), expect.stringContaining('Prazo de retorno')]);
    await u.selectOptions(filtros().getByLabelText('Situação'), '');
    await u.selectOptions(filtros().getByLabelText('Abrangência'), 'Cliente');
    expect(linhas(t)).toHaveLength(1);
    await u.selectOptions(filtros().getByLabelText('Abrangência'), '');
    await u.selectOptions(filtros().getByLabelText('Assunto'), 'Horário');
    expect(linhas(t)).toHaveLength(2);
    await u.selectOptions(filtros().getByLabelText('Assunto'), '');
    await u.type(filtros().getByLabelText('Buscar'), `#${id(4).slice(0, 8)}`);
    expect(linhas(t)).toHaveLength(ITENS.length); // todos começam com o mesmo prefixo neste teste
    await u.clear(filtros().getByLabelText('Buscar'));
    await u.type(filtros().getByLabelText('Buscar'), 'feria');
    expect(linhas(t)).toHaveLength(1);
  });

  it('ordenação por coluna e paginação de 25 em 25', async () => {
    const muitos = Array.from({ length: 30 }, (_, i) => item(100 + i, { assunto: `Assunto ${String(i).padStart(2, '0')}` }));
    const t = await abrir(muitos);
    const u = userEvent.setup();
    expect(linhas(t)).toHaveLength(25);
    expect(linhas(t)[0]).toHaveTextContent('Assunto 00');
    await u.click(screen.getByRole('button', { name: /^Assunto/ }));
    expect(linhas(t)[0]).toHaveTextContent('Assunto 29');
    await u.click(screen.getByRole('button', { name: 'Próxima' }));
    expect(linhas(t)).toHaveLength(5);
    expect(screen.getByText('página 2 de 2')).toBeInTheDocument();
  });

  it('QA-21: o detalhe fica na coluna lateral própria', async () => {
    await abrir(ITENS);
    expect(screen.getByTestId('conhecimento-lateral')).toBeInTheDocument();
  });
});

describe('três dimensões na tabela (QA-22)', () => {
  it('aprovado e em uso são selos diferentes; aguardando autorização aparece com esse texto', async () => {
    const aguardando = item(7, { assunto: 'Resultados', estado: est('aprovado', 'nao_usado', ['assunto_nao_autonomo'], 'aguardando_autorizacao') });
    const t = await abrir([ITENS[0], aguardando]);
    const [usado, pendente] = linhas(t);
    expect(within(usado).getByText('aprovado')).toBeInTheDocument();
    expect(within(usado).getByText('Em uso pela IA')).toBeInTheDocument();
    expect(within(pendente).getByText('aprovado')).toBeInTheDocument();
    expect(within(pendente).getByText('Aguardando autorização da IA')).toBeInTheDocument();
    expect(within(pendente).getByText('Não usado pela IA')).toBeInTheDocument();
    expect(t.textContent).not.toMatch(/pendente de aprova/i);
  });

  it('título legível do backend, com o nome gravado quando dois nomes viram o mesmo título', async () => {
    const t = await abrir([
      item(8, { assunto: 'Horário sábado Teste e2e: xkcdqwzv', assuntoTitulo: 'Horário sábado' }),
      item(9, { assunto: 'horario sabado', assuntoTitulo: 'Horário sábado', escopoTipo: 'Cliente' }),
    ]);
    expect(within(t).getAllByText('Horário sábado')).toHaveLength(2);
    expect(within(t).getByText('Horário sábado Teste e2e: xkcdqwzv')).toBeInTheDocument();
  });
});
