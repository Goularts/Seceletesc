import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '../App';
import { salvarPerfil } from '../util/perfis';

const CHAVE = 'chave-ficticia-politica';
const USUARIO = '383bc098-6125-4625-94a2-e9bcd03389ba';
const EMPRESA = '88768ce4-784a-494b-bd1f-bb378f4c0c5a';

const VIGENTE = {
  assuntosAutonomos: ['horario'], assuntosExigemHumano: [], classificacoesPermitidas: ['Publico'],
  textoAvisoTransferencia: 'Vou encaminhar sua mensagem para nossa equipe.', enviarConhecimentoClienteAoModelo: false,
  atrasoAvisoMinutos: 5, atrasoEscalonamentoMinutos: 15, validadeMensagemAutomaticaSegundos: 300, campoFuturo: true,
};

type Resposta = { status: number; corpo: unknown };

const ID_HORARIO = '11111111-2222-4333-8444-555555555555';
const ID_PRAZO = '66666666-7777-4888-9999-aaaaaaaaaaaa';
const ITEM_PRAZO = 'bbbbbbbb-cccc-4ddd-8eee-ffffffffffff';

function servidor(papel: string, opcoes: { politica?: Resposta; puts?: Resposta[]; empresa?: Resposta } = {}) {
  const chamadas: { url: string; metodo: string; corpo?: unknown }[] = [];
  const puts = [...(opcoes.puts ?? [{ status: 200, corpo: { versao: 4, id: null, detalhe: null } }])];
  let versao = 3;
  const json = (s: number, b: unknown) => new Response(b === null ? null : JSON.stringify(b), { status: s });
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const metodo = init?.method ?? 'GET';
    chamadas.push({ url, metodo, corpo: init?.body ? JSON.parse(init.body as string) : undefined });
    if (url === '/laboratorio/ambiente') return json(200, { laboratorio: true, motor: 'simulado', transporte: 'sem rede', aviso: 'dados inventados' });
    if (url === '/supervisao/laboratorio/sessao') return json(200, { usuario: USUARIO, empresa: EMPRESA, papel, limitacoes: [] });
    if (url === '/supervisao/politica/assuntos-estado') return json(200, [
      { assunto: 'horario', titulo: 'Horário', chave: 'horario', estado: { conhecimento: 'aprovado', autonomia: 'ia_autorizada', uso: 'em_uso', motivos: [] } },
      { assunto: 'Prazo de retorno', titulo: 'Prazo de retorno', chave: 'prazo de retorno', estado: { conhecimento: 'aprovado', autonomia: 'aguardando_autorizacao', uso: 'nao_usado', motivos: ['assunto_nao_autonomo'] } },
    ]);
    if (url === '/supervisao/politica/piso') return json(200, { classificacoesNuncaAutomaticas: ['Interno', 'Restrito'], termosCompromissoPadrao: ['garantido', 'amanha'], sufixosPublicos: ['com.br', 'github.io'], infraestruturaCompartilhada: ['amazonaws.com'] });
    if (url === '/supervisao/politica' && metodo === 'GET') {
      // Depois do 409, a versão nova traz uma mudança de outro administrador.
      const conteudo = versao === 5 ? { ...VIGENTE, assuntosExigemHumano: ['boletos'] } : VIGENTE;
      const p = opcoes.politica ?? { status: 200, corpo: { versao, conteudo } };
      return json(p.status, p.corpo);
    }
    if (url === '/supervisao/politica' && metodo === 'PUT') {
      const r = puts.shift() ?? { status: 500, corpo: null };
      if (r.status === 409) versao = 5;
      return json(r.status, r.corpo);
    }
    if (url === '/supervisao/empresa' && metodo === 'GET') {
      const e = opcoes.empresa ?? { status: 200, corpo: { empresaId: EMPRESA, nomeCadastroPlataforma: 'Clínica Teste', perfil: { versao: 1, nomeFantasia: 'Clínica Aurora', fusoHorario: 'America/Sao_Paulo', gravadoEm: '2026-12-16T12:00:00Z', gravadoPorNome: 'Adm' }, fusosPermitidos: ['America/Sao_Paulo', 'America/Noronha'] } };
      return json(e.status, e.corpo);
    }
    if (url === '/supervisao/empresa' && metodo === 'PUT') return json(200, { versao: 1, id: null, detalhe: null });
    if (url === '/supervisao/assuntos') return json(200, [{ id: ID_HORARIO, nome: 'horario', origem: 'politica', criadoEm: '2026-12-01T00:00:00Z' }, { id: ID_PRAZO, nome: 'Prazo de retorno', origem: 'aprovacao', criadoEm: '2026-12-02T00:00:00Z' }]);
    if (url === '/supervisao/politica/versoes') return json(200, [{ versao: 3, publicadaEm: '2026-12-03T00:00:00Z', publicadaPorNome: 'Adm', assuntosAutonomos: ['horario'], assuntosExigemHumano: [] }]);
    if (url.startsWith('/supervisao/conhecimento')) {
      return json(200, [
        { id: 'aaaaaaaa-0000-4000-8000-000000000001', assunto: 'processos', status: 'Aprovado', expirado: false, avisosUsoIa: ['assunto_nao_autonomo'] },
        { id: 'aaaaaaaa-0000-4000-8000-000000000002', assunto: 'sugestao-do-cliente', status: 'Rev', expirado: false },
        { id: 'aaaaaaaa-0000-4000-8000-000000000003', assunto: 'Retorno da Maria Souza', status: 'Rev', expirado: false, nasceuEmAtendimento: true, assuntoId: null },
        { id: 'aaaaaaaa-0000-4000-8000-000000000004', assunto: 'Assunto rejeitado', status: 'Rejeitado', expirado: false, nasceuEmAtendimento: true, assuntoId: null },
        { id: ITEM_PRAZO, assunto: 'Prazo de retorno', status: 'Aprovado', expirado: false, nasceuEmAtendimento: true, assuntoId: ID_PRAZO, escopoTipo: 'Cliente', classificacoes: ['Cliente'], validoAte: '2027-01-10T00:00:00Z', avisosUsoIa: ['assunto_nao_autonomo'] },
      ]);
    }
    return json(404, null);
  }));
  return chamadas;
}

afterEach(() => {
  vi.unstubAllGlobals();
  window.location.hash = '';
});

const VIGENTE_LISTAS = { ...VIGENTE, termosCompromisso: ['reembolso'], emailsInstitucionais: ['contato@clinica.com.br'], cepsInstitucionais: ['01310100'], dominiosPermitidos: ['clinica.com.br'] };

async function abrir(papelGuardado: string) {
  salvarPerfil({ usuario: USUARIO, empresa: EMPRESA, papel: papelGuardado, nome: 'Perfil', chave: CHAVE });
  window.location.hash = '#/politicas';
  render(<App />);
  await screen.findByTestId('identidade');
}

/** Seleciona a etiqueta, escolhe "A IA responde sozinha" no painel lateral e salva no rascunho. */
async function autorizar(u: ReturnType<typeof userEvent.setup>, nome: RegExp) {
  await u.click(await screen.findByRole('button', { name: nome }));
  const lateral = screen.getByRole('complementary', { name: 'assunto selecionado' });
  await u.click(within(lateral).getByRole('radio', { name: 'A IA responde sozinha' }));
  await u.click(within(lateral).getByRole('button', { name: 'Salvar' }));
}

describe('Políticas', () => {
  it('papel que não é administrador (vindo do backend) não vê a aba nem chama a API da política', async () => {
    // O perfil guardado no navegador diz Administrador, mas o backend diz Supervisor: vale o backend.
    const chamadas = servidor('Supervisor');
    await abrir('Administrador');
    expect(await screen.findByText(/é gerenciada pelo administrador/)).toBeInTheDocument();
    expect(within(screen.getByRole('navigation', { name: 'navegação' })).queryByText('Políticas')).toBeNull();
    expect(chamadas.some((c) => c.url.startsWith('/supervisao/politica'))).toBe(false);
  });

  it('administrador publica só o que mudou sobre a versão vista, com confirmação e destaque do que amplia', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    expect(within(screen.getByRole('navigation', { name: 'navegação' })).getByText('Políticas')).toBeInTheDocument();
    const u = userEvent.setup();
    await autorizar(u, /processos/);
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    const resumo = screen.getByTestId('resumo-politica');
    expect(resumo).toHaveTextContent('amplia');
    expect(resumo).toHaveTextContent('horario, processos');
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/publicada pelo backend como v4/)).toBeInTheDocument();
    const put = chamadas.filter((c) => c.metodo === 'PUT');
    expect(put).toHaveLength(1);
    expect(put[0].corpo).toEqual({
      versaoEsperada: 3,
      conteudo: { ...VIGENTE, assuntosAutonomos: ['horario', 'processos'] },
    });
    // Depois do sucesso, relê pelo GET.
    expect(chamadas.filter((c) => c.url === '/supervisao/politica' && c.metodo === 'GET').length).toBeGreaterThanOrEqual(2);
  });

  it('409 com versaoAtual mantém o rascunho, relê a vigente e não reenvia sozinho', async () => {
    const chamadas = servidor('Administrador', { puts: [{ status: 409, corpo: { detail: 'a política mudou desde a última consulta', versaoAtual: 5 } }, { status: 200, corpo: { versao: 6, id: null, detalhe: null } }] });
    await abrir('Administrador');
    const u = userEvent.setup();
    await autorizar(u, /processos/);
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/A política mudou enquanto você editava \(agora v5\)/)).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Publicar como v6' })).toBeInTheDocument());
    expect(screen.getByTestId('resumo-politica')).toHaveTextContent('horario, processos');
    expect(chamadas.filter((c) => c.metodo === 'PUT')).toHaveLength(1);
    // Confirmando de novo, a mudança do outro administrador ("boletos") não é desfeita.
    await u.click(screen.getByRole('button', { name: 'Publicar como v6' }));
    await waitFor(() => expect(chamadas.filter((c) => c.metodo === 'PUT')).toHaveLength(2));
    expect(chamadas.filter((c) => c.metodo === 'PUT')[1].corpo).toEqual({
      versaoEsperada: 5,
      conteudo: { ...VIGENTE, assuntosExigemHumano: ['boletos'], assuntosAutonomos: ['horario', 'processos'] },
    });
  });

  it('sugere só assuntos de conhecimento aprovado e vigente', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    expect(await screen.findByRole('button', { name: /processos/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /sugestao-do-cliente/ })).toBeNull();
  });

  it('etiquetas mostram o ID do catálogo; selecionar não altera o rascunho e abre o painel com o conhecimento ligado', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const horario = await screen.findByRole('button', { name: /horario/ });
    expect(horario).toHaveTextContent(`#${ID_HORARIO.slice(0, 8)}`);
    expect(screen.getByRole('button', { name: /processos/ })).toHaveTextContent('novo, sem ID');
    await u.click(horario);
    expect(horario).toHaveAttribute('aria-pressed', 'true');
    const lateral = screen.getByRole('complementary', { name: 'assunto selecionado' });
    expect(lateral).toHaveTextContent(ID_HORARIO);
    expect(lateral).toHaveTextContent('v3');
    expect(screen.getByRole('button', { name: 'Revisar e publicar' })).toBeDisabled();
  });

  it('QA-07: o painel abre na coluna lateral da página (fora do bloco de assuntos); lote também; fechar libera o espaço', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const coluna = await screen.findByTestId('politicas-lateral');
    const pagina = coluna.parentElement!;
    expect(coluna).toBeEmptyDOMElement();
    expect(pagina).not.toHaveClass('com-lateral');
    const blocoAssuntos = screen.getByRole('heading', { name: 'Assuntos' }).closest('section')!;

    await u.click(await screen.findByRole('button', { name: /horario/ }));
    const painel = within(coluna).getByRole('complementary', { name: 'assunto selecionado' });
    expect(blocoAssuntos).not.toContainElement(painel);
    expect(pagina).toHaveClass('com-lateral');
    // Nada sai do painel ao mudar de lugar: autonomia, conhecimento, encaminhamento, esclarecimento e histórico.
    for (const t of ['autonomia', 'esclarecimento', 'encaminhamento', 'aviso ao cliente']) expect(within(painel).getByText(t)).toBeInTheDocument();
    expect(within(painel).getByText('Conhecimento relacionado')).toBeInTheDocument();
    expect(within(painel).getByText('Histórico na política')).toBeInTheDocument();

    await u.keyboard('{Control>}');
    await u.click(screen.getByRole('button', { name: /processos/ }));
    await u.keyboard('{/Control}');
    expect(within(coluna).getByRole('complementary', { name: 'ações em lote' })).toBeInTheDocument();
    expect(within(coluna).queryByRole('complementary', { name: 'assunto selecionado' })).toBeNull();

    await u.click(within(coluna).getByRole('button', { name: 'Limpar seleção' }));
    expect(coluna).toBeEmptyDOMElement();
    expect(pagina).not.toHaveClass('com-lateral');
  });

  it('QA-09: nome do assunto como texto principal e o ID separado, com #, na etiqueta e no painel', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const secao = await screen.findByRole('region', { name: 'Assuntos que a IA responde sozinha cadastrados em atendimento' });
    const prazo = within(secao).getByRole('button', { name: /Prazo de retorno/ });
    const nome = prazo.querySelector('.nome-assunto-nome')!;
    const id = prazo.querySelector('.id-tecnico')!;
    expect(nome).toHaveTextContent(/^Prazo de retorno$/);
    expect(id).toHaveTextContent(`#${ID_PRAZO.slice(0, 8)}`);
    expect(nome).not.toContainElement(id as HTMLElement);
    await u.click(prazo);
    const painel = screen.getByRole('complementary', { name: 'assunto selecionado' });
    expect(within(painel).getByRole('heading', { level: 3, name: 'Prazo de retorno' })).toBeInTheDocument();
    expect(within(painel).getByText(`#${ID_PRAZO}`)).toBeInTheDocument();
  });

  it('QA-03: assunto nascido em atendimento aparece com ID real e situação; clicar não autoriza; o item abre no Conhecimento', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const secao = await screen.findByRole('region', { name: 'Assuntos que a IA responde sozinha cadastrados em atendimento' });
    const prazo = within(secao).getByRole('button', { name: /Prazo de retorno/ });
    expect(prazo).toHaveTextContent(`#${ID_PRAZO.slice(0, 8)}`);
    expect(prazo).toHaveTextContent('Aguardando autorização da IA');
    await u.click(prazo);
    const lateral = screen.getByRole('complementary', { name: 'assunto selecionado' });
    expect(within(lateral).getByRole('link', { name: 'abrir' })).toHaveAttribute('href', `#/conhecimento/${ITEM_PRAZO}`);
    expect(screen.getByRole('button', { name: 'Revisar e publicar' })).toBeDisabled();
    await u.click(within(lateral).getByRole('radio', { name: 'A IA responde sozinha' }));
    expect(within(lateral).getByText(/autorizar faz o/)).toBeInTheDocument();
    // Autorizar assunto de atendimento exige ciência explícita antes de salvar no rascunho.
    expect(within(lateral).getByRole('button', { name: 'Salvar' })).toBeDisabled();
    await u.click(within(lateral).getByRole('checkbox', { name: /Confirmo que o nome deste assunto/ }));
    expect(within(lateral).getByRole('button', { name: 'Salvar' })).toBeEnabled();
  });

  it('QA-03: sugestão pendente ou rejeitada de atendimento não vira etiqueta; pendente aparece só como contagem', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    await screen.findByRole('region', { name: 'Assuntos que a IA responde sozinha cadastrados em atendimento' });
    expect(screen.queryByRole('button', { name: /Maria Souza/ })).toBeNull();
    expect(screen.queryByRole('button', { name: /Assunto rejeitado/ })).toBeNull();
    expect(screen.getByTestId('pendentes-atendimento')).toHaveTextContent('1 sugestão de atendimento aguarda');
  });

  it('seleção múltipla esconde o painel individual e remove em lote só com confirmação', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    await autorizar(u, /processos/);
    // "processos" continua selecionado depois de salvar; com "horario", são dois: o painel individual some.
    expect(screen.getByRole('complementary', { name: 'assunto selecionado' })).toBeInTheDocument();
    await u.keyboard('{Control>}');
    await u.click(screen.getByRole('button', { name: /horario/ }));
    await u.keyboard('{/Control}');
    expect(screen.queryByRole('complementary', { name: 'assunto selecionado' })).toBeNull();
    const lote = screen.getByRole('complementary', { name: 'ações em lote' });
    await u.click(within(lote).getByRole('button', { name: 'Remover' }));
    await u.click(within(lote).getByRole('button', { name: 'Confirmar remoção' }));
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    await screen.findByText(/publicada pelo backend como v4/);
    expect(chamadas.find((c) => c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 3, conteudo: { ...VIGENTE, assuntosAutonomos: [] } });
  });

  it('QA-04: desligar o aviso publica enviarAvisoTransferencia=false e destaca que muda o que o cliente recebe', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    await u.click(await screen.findByRole('checkbox', { name: /Enviar aviso padrão ao cliente/ }));
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    expect(screen.getByTestId('resumo-politica')).toHaveTextContent('muda o que o cliente recebe');
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    await screen.findByText(/publicada pelo backend como v4/);
    expect(chamadas.find((c) => c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 3, conteudo: { ...VIGENTE, enviarAvisoTransferencia: false } });
  });

  it('QA-15: clique simples seleciona só uma; de novo desmarca; Ctrl e Command acumulam; voltar a uma mostra o detalhe', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const horario = await screen.findByRole('button', { name: /horario/ });
    const processos = screen.getByRole('button', { name: /processos/ });
    await u.click(horario);
    await u.click(processos);
    expect(horario).toHaveAttribute('aria-pressed', 'false');
    expect(processos).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('complementary', { name: 'assunto selecionado' })).toBeInTheDocument();
    await u.click(processos);
    expect(processos).toHaveAttribute('aria-pressed', 'false');
    expect(screen.queryByRole('complementary', { name: 'assunto selecionado' })).toBeNull();

    await u.click(horario);
    await u.keyboard('{Meta>}');
    await u.click(processos);
    await u.keyboard('{/Meta}');
    expect(screen.getByRole('complementary', { name: 'ações em lote' })).toBeInTheDocument();
    expect(screen.queryByRole('complementary', { name: 'assunto selecionado' })).toBeNull();
    await u.keyboard('{Control>}');
    await u.click(processos);
    await u.keyboard('{/Control}');
    expect(screen.queryByRole('complementary', { name: 'ações em lote' })).toBeNull();
    expect(screen.getByRole('complementary', { name: 'assunto selecionado' })).toBeInTheDocument();
  });

  it('QA-15: "Seleção múltipla" acumula sem teclado (toque e acessibilidade)', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const modo = await screen.findByTestId('selecao-multipla');
    expect(modo).toHaveAttribute('aria-pressed', 'false');
    await u.click(modo);
    expect(modo).toHaveAttribute('aria-pressed', 'true');
    await u.click(screen.getByRole('button', { name: /horario/ }));
    await u.click(screen.getByRole('button', { name: /processos/ }));
    expect(screen.getByRole('complementary', { name: 'ações em lote' })).toBeInTheDocument();
  });

  it('QA-16: ajuda abre no mouse e no foco, fica sobre a explicação, fecha ao sair e com Esc; toque alterna', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    const ajuda = await screen.findByRole('button', { name: /ajuda: Pedido de esclarecimento/ });
    await u.hover(ajuda);
    const balao = await screen.findByRole('tooltip');
    expect(balao).toHaveTextContent(/no máximo 2 vezes seguidas/);
    expect(ajuda).toHaveAttribute('aria-describedby', balao.id);
    await u.hover(balao);
    await new Promise((r) => setTimeout(r, 250));
    expect(screen.getByRole('tooltip')).toBeInTheDocument();
    await u.unhover(balao);
    await waitFor(() => expect(screen.queryByRole('tooltip')).toBeNull());

    ajuda.focus();
    expect(await screen.findByRole('tooltip')).toBeInTheDocument();
    await u.keyboard('{Escape}');
    expect(screen.queryByRole('tooltip')).toBeNull();
    ajuda.blur();

    await u.pointer({ keys: '[TouchA]', target: ajuda });
    expect(await screen.findByRole('tooltip')).toBeInTheDocument();
    await u.pointer({ keys: '[TouchA]', target: ajuda });
    await waitFor(() => expect(screen.queryByRole('tooltip')).toBeNull());
  });

  it('QA-04/05: ajuda dos tipos; INT e RES sem caixa (cadeado); nomes completos das classificações', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    await u.click(await screen.findByRole('button', { name: /ajuda: Pedido de esclarecimento/ }));
    expect(screen.getByText(/no máximo 2 vezes seguidas/)).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Público (PUB)' })).toBeChecked();
    expect(screen.queryByRole('checkbox', { name: /Interno/ })).toBeNull();
    expect(screen.queryByRole('checkbox', { name: /Restrito/ })).toBeNull();
    expect(screen.getAllByText(/Interno \(INT\)/).length).toBeGreaterThan(0);
  });

  it('QA-06: prazo máximo por opção pronta, sem campo incremental, e publicado em dias', async () => {
    const chamadas = servidor('Administrador');
    await abrir('Administrador');
    const u = userEvent.setup();
    await u.selectOptions(await screen.findByRole('combobox', { name: 'prazo máximo: Temporário (TMP)' }), '90');
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    await screen.findByText(/publicada pelo backend como v4/);
    expect(chamadas.find((c) => c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 3, conteudo: { ...VIGENTE, validadeMaximaDias: { Temporario: 90 } } });
  });

  it('409 sem versaoAtual (trava do banco) e 422 aparecem como recusa do backend, sem recarregar', async () => {
    servidor('Administrador', {
      puts: [
        { status: 409, corpo: { detail: 'operação recusada pelo banco' } },
        { status: 422, corpo: { detail: 'domínio permitido genérico demais: \'<b>com</b>\'' } },
      ],
    });
    await abrir('Administrador');
    const u = userEvent.setup();
    await autorizar(u, /processos/);
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/conflito de estado \(409\): operação recusada pelo banco/)).toBeInTheDocument();
    expect(screen.queryByText(/A política mudou enquanto você editava/)).toBeNull();
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    expect(await screen.findByText(/regra não atendida \(422\): domínio permitido genérico demais: '<b>com<\/b>'/)).toBeInTheDocument();
    expect(document.querySelector('.painel b')).toBeNull();
  });

  it('sem política (404): o resumo avisa que a primeira versão ativa o atendimento automático', async () => {
    const chamadas = servidor('Administrador', { politica: { status: 404, corpo: null }, puts: [{ status: 200, corpo: { versao: 1, id: null, detalhe: null } }] });
    await abrir('Administrador');
    const u = userEvent.setup();
    expect(await screen.findByText(/hoje toda mensagem vai para atendimento humano/)).toBeInTheDocument();
    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    expect(screen.getByTestId('resumo-politica')).toHaveTextContent('Primeira política: ativa o atendimento automático');
    await u.click(screen.getByRole('button', { name: 'Publicar como v1' }));
    await screen.findByText(/publicada pelo backend como v1/);
    expect(chamadas.find((c) => c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 0, conteudo: {} });
  });
});

describe('Termos, contatos e links como etiquetas (QA-17) e Fila e prazos (QA-18)', () => {
  const abrirComListas = async () => {
    const chamadas = servidor('Administrador', { politica: { status: 200, corpo: { versao: 3, conteudo: VIGENTE_LISTAS } } });
    await abrir('Administrador');
    await screen.findByTestId('lista-dominios');
    return chamadas;
  };

  it('quatro categorias separadas, com os registros como etiquetas e o CEP legível', async () => {
    await abrirComListas();
    const termos = screen.getByTestId('lista-termos');
    expect(within(termos).getByRole('button', { name: /reembolso/ })).toBeInTheDocument();
    expect(within(screen.getByTestId('lista-emails')).getByRole('button', { name: /contato@clinica\.com\.br/ })).toBeInTheDocument();
    expect(within(screen.getByTestId('lista-ceps')).getByRole('button', { name: /01310-100/ })).toBeInTheDocument();
    expect(within(screen.getByTestId('lista-dominios')).getByRole('button', { name: /clinica\.com\.br/ })).toBeInTheDocument();
    // nenhuma lista mistura categorias
    expect(within(termos).queryByText(/@/)).toBeNull();
  });

  it('adiciona, recusa duplicado e inválido com o motivo, edita e remove com confirmação; publica nos mesmos campos', async () => {
    const chamadas = await abrirComListas();
    const u = userEvent.setup();
    const dom = screen.getByTestId('lista-dominios');
    const entrada = within(dom).getByLabelText('Novo domínio');
    await u.type(entrada, 'com.br{Enter}');
    expect(within(dom).getByRole('alert')).toHaveTextContent('sufixo público');
    await u.clear(entrada);
    await u.type(entrada, 'https://agenda.clinica.com.br/x{Enter}');
    expect(within(dom).getByRole('alert')).toHaveTextContent('só o nome do site');
    await u.clear(entrada);
    await u.type(entrada, 'CLINICA.com.br{Enter}');
    expect(within(dom).getByRole('alert')).toHaveTextContent('já está na lista');
    await u.clear(entrada);
    await u.type(entrada, 'agenda-aurora.com.br{Enter}');
    expect(within(dom).getByRole('button', { name: /agenda-aurora\.com\.br/ })).toBeInTheDocument();

    const ceps = screen.getByTestId('lista-ceps');
    await u.type(within(ceps).getByLabelText('Novo CEP'), '04538-133{Enter}');
    expect(within(ceps).getByRole('button', { name: /04538-133/ })).toBeInTheDocument();
    await u.type(within(ceps).getByLabelText('Novo CEP'), '123{Enter}');
    expect(within(ceps).getByRole('alert')).toHaveTextContent('8 dígitos');

    const emails = screen.getByTestId('lista-emails');
    await u.type(within(emails).getByLabelText('Novo e-mail'), 'atendimento@gmail.com{Enter}');
    expect(within(emails).getByRole('button', { name: /atendimento@gmail\.com/ })).toHaveTextContent('provedor gratuito');

    // editar o termo
    const termos = screen.getByTestId('lista-termos');
    await u.click(within(termos).getByRole('button', { name: /reembolso/ }));
    const edicao = within(termos).getByLabelText('Editar registro');
    await u.clear(edicao);
    await u.type(edicao, 'reembolso integral');
    await u.click(within(termos).getByRole('button', { name: 'Salvar alteração' }));
    expect(within(termos).getByRole('button', { name: /reembolso integral/ })).toBeInTheDocument();

    // remover dois domínios com Ctrl + clique, só depois de confirmar
    await u.click(within(dom).getByRole('button', { name: /agenda-aurora/ }));
    await u.keyboard('{Control>}');
    await u.click(within(dom).getByRole('button', { name: /^clinica\.com\.br/ }));
    await u.keyboard('{/Control}');
    await u.click(within(dom).getByRole('button', { name: 'Remover selecionados' }));
    expect(within(dom).getByRole('button', { name: /agenda-aurora/ })).toBeInTheDocument();
    await u.click(within(dom).getByRole('button', { name: 'Confirmar remoção' }));
    expect(within(dom).queryByRole('button', { name: /agenda-aurora/ })).toBeNull();
    expect(within(dom).getByText('nenhum registro')).toBeInTheDocument();

    await u.click(screen.getByRole('button', { name: 'Revisar e publicar' }));
    await u.click(screen.getByRole('button', { name: 'Publicar como v4' }));
    await screen.findByText(/publicada pelo backend como v4/);
    const put = chamadas.find((c) => c.metodo === 'PUT')!.corpo as { conteudo: Record<string, unknown> };
    expect(put.conteudo).toMatchObject({
      termosCompromisso: ['reembolso integral'],
      emailsInstitucionais: ['atendimento@gmail.com', 'contato@clinica.com.br'],
      cepsInstitucionais: ['01310100', '04538133'],
      dominiosPermitidos: [],
    });
  });

  it('registro inválido já gravado aparece destacado com o motivo e impede publicar', async () => {
    servidor('Administrador', { politica: { status: 200, corpo: { versao: 3, conteudo: { ...VIGENTE_LISTAS, dominiosPermitidos: ['com.br'] } } } });
    await abrir('Administrador');
    const dom = await screen.findByTestId('lista-dominios');
    expect(within(dom).getByRole('button', { name: /com\.br/ })).toHaveTextContent('inválido: sufixo público');
    expect(screen.getByText(/há registro inválido/)).toBeInTheDocument();
  });

  it('termos padrão aparecem à parte, sem edição; termo adicional igual ao padrão é avisado', async () => {
    await abrirComListas();
    const u = userEvent.setup();
    const termos = screen.getByTestId('lista-termos');
    await u.type(within(termos).getByLabelText('Novo termo'), 'Garantido{Enter}');
    expect(within(termos).getByRole('button', { name: /Garantido/ })).toHaveTextContent('já é termo padrão');
    expect(screen.getByText(/não podem ser removidos nem editados/)).toBeInTheDocument();
  });

  it('QA-18: prazos com unidade, limites, valor publicado e ajuda com o comportamento real', async () => {
    await abrirComListas();
    const u = userEvent.setup();
    const aviso = screen.getByLabelText('Aviso de atraso na fila');
    expect(aviso).toHaveValue(5);
    expect(screen.getByText(/de 1 a 1440 minutos · publicado: 5 minutos/)).toBeInTheDocument();
    expect(screen.getByText(/de 30 a 3600 segundos · publicado: 300 segundos/)).toBeInTheDocument();
    await u.hover(screen.getByRole('button', { name: 'ajuda: Aviso de atraso na fila' }));
    expect(await screen.findByRole('tooltip')).toHaveTextContent('não avisa o cliente, não transfere');
    await u.unhover(screen.getByRole('button', { name: 'ajuda: Aviso de atraso na fila' }));
    await u.hover(screen.getByRole('button', { name: 'ajuda: Validade da mensagem automática' }));
    await waitFor(() => expect(screen.getByRole('tooltip')).toHaveTextContent('não muda as respostas que já estão na fila'));
    await u.clear(aviso);
    await u.type(aviso, '5000');
    expect(screen.getByText('Use um número inteiro de 1 a 1440 minutos.')).toBeInTheDocument();
  });
});

describe('Cadastro da empresa (QA-01)', () => {
  const SEM_PERFIL = { status: 200, corpo: { empresaId: EMPRESA, nomeCadastroPlataforma: 'Clínica Teste', perfil: null, fusosPermitidos: ['America/Sao_Paulo', 'America/Noronha'] } };

  it('primeiro uso: o administrador vê o bloco separado e grava nome fantasia e fuso sobre a versão 0', async () => {
    const chamadas = servidor('Administrador', { empresa: SEM_PERFIL });
    await abrir('Administrador');
    const bloco = await screen.findByTestId('cadastro-pendente');
    const u = userEvent.setup();
    const nome = within(bloco).getByRole('textbox', { name: /Nome fantasia/ });
    await u.clear(nome);
    await u.type(nome, 'Clínica Aurora');
    await u.selectOptions(within(bloco).getByRole('combobox', { name: /Fuso horário/ }), 'America/Noronha');
    await u.click(within(bloco).getByRole('button', { name: 'Concluir cadastro' }));
    await waitFor(() => expect(chamadas.some((c) => c.url === '/supervisao/empresa' && c.metodo === 'PUT')).toBe(true));
    expect(chamadas.find((c) => c.url === '/supervisao/empresa' && c.metodo === 'PUT')!.corpo).toEqual({ versaoEsperada: 0, nomeFantasia: 'Clínica Aurora', fusoHorario: 'America/Noronha' });
  });

  it('outros papéis só leem e não veem o formulário', async () => {
    servidor('Atendente', { empresa: SEM_PERFIL });
    await abrir('Atendente');
    const bloco = await screen.findByTestId('cadastro-pendente');
    expect(bloco).toHaveTextContent('O administrador ainda não completou o cadastro');
    expect(within(bloco).queryByRole('textbox')).toBeNull();
  });

  it('com cadastro feito: sem bloco a cada acesso e o nome fantasia aparece no cabeçalho', async () => {
    servidor('Administrador');
    await abrir('Administrador');
    expect(await within(screen.getByTestId('identidade')).findByText('Clínica Aurora')).toBeInTheDocument();
    expect(screen.queryByTestId('cadastro-pendente')).toBeNull();
  });
});
