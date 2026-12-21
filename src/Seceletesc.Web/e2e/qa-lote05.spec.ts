import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { entrar, falharEmDialogo, usuario } from './apoio';

/**
 * QA Lote 05 no laboratório real (validação integrada 1 a 9 do pedido), sem recriar o banco e sem publicar política.
 * Os conhecimentos novos são de teste, com o prefixo "Teste e2e:" e um número de 13 dígitos (que o agrupamento tira do
 * título). Nada existente é apagado. Capturas em .local/laboratorio/evidencias/qa-lote05 (fora do Git).
 */
const PASTA = fileURLToPath(new URL('../../../.local/laboratorio/evidencias/qa-lote05/', import.meta.url));
mkdirSync(PASTA, { recursive: true });
const foto = (page: Page, nome: string) => page.screenshot({ path: PASTA + nome + '.png', fullPage: true });

const marca = Date.now();
const ASSUNTO_EXAME = `Teste e2e: Prazo de resultado de exame ${marca}`;
const ASSUNTO_RETORNO = `Teste e2e: Prazo de retorno de uma solicitação ${marca}`;

type Chave = string;
const autorizacao = (chave: Chave) => ({ Authorization: `Bearer ${chave}` });

/** Cria e aprova um conhecimento PUB da empresa pela API (o mesmo fluxo da tela). */
async function conhecimentoAprovado(req: APIRequestContext, chave: Chave, assunto: string, conteudo: string): Promise<string> {
  const criado = await req.post('/supervisao/conhecimento', { headers: autorizacao(chave), data: { assunto, conteudo } });
  expect(criado.status()).toBe(201);
  const { id } = await criado.json();
  const aprovado = await req.post(`/supervisao/conhecimento/${id}/aprovar`, {
    headers: autorizacao(chave),
    data: { versaoProposta: 1, permissoes: { classificacoes: ['Publico'], escopoTipo: 'Empresa' } },
  });
  expect(aprovado.ok(), await aprovado.text()).toBe(true);
  return id;
}

async function abrirConhecimento(page: Page, id: string) {
  await page.evaluate((i) => { window.location.hash = `#/conhecimento/${i}`; }, id);
  await expect(page.getByTestId('titulo-detalhe')).toBeVisible();
}

test.describe.configure({ mode: 'serial' });

test.describe('QA Lote 05', () => {
  let itemExame = '';
  let itemRetorno = '';

  test.beforeAll(async ({ request }) => {
    const adm = usuario('Administrador');
    itemExame = await conhecimentoAprovado(request, adm.chave, ASSUNTO_EXAME, 'O resultado do exame fica pronto conforme o tipo de exame.');
    itemRetorno = await conhecimentoAprovado(request, adm.chave, ASSUNTO_RETORNO, 'A equipe retorna as solicitações pela ordem de chegada.');
  });

  test('1, 6: aprovado e não autorizado aparece coerente no Conhecimento e nas Políticas; detalhe em duas partes', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Conhecimento', exact: true }).click();
    await abrirConhecimento(page, itemExame);
    // Título legível: sem o prefixo de teste nem o número artificial.
    await expect(page.getByTestId('titulo-detalhe')).toHaveText('Prazo de resultado de exame');
    const det = page.locator('.detalhe-conhecimento');
    await expect(det.getByText('Conhecimento: aprovado').first()).toBeVisible();
    await expect(det.getByText('Aguardando autorização da IA').first()).toBeVisible();
    await expect(det.getByText('Não usado pela IA').first()).toBeVisible();
    await expect(det).not.toContainText(/pendente de aprova/i);
    // Parte A visível; parte B recolhida, com id, versão e histórico.
    await expect(page.getByTestId('conteudo-factual')).toBeVisible();
    const detalhes = page.getByTestId('detalhes-item');
    await expect(detalhes.locator('dl')).toBeHidden();
    await foto(page, '01a-conhecimento-aguardando');
    await detalhes.locator('summary').click();
    await expect(detalhes).toContainText(`#${itemExame}`);
    await expect(detalhes).toContainText(ASSUNTO_EXAME);
    await foto(page, '06a-detalhes-abertos');

    await page.getByRole('link', { name: 'Políticas', exact: true }).click();
    const outros = page.getByRole('region', { name: 'Outros assuntos do conhecimento (fora das listas)' });
    await outros.getByRole('button', { name: new RegExp(`Prazo de resultado de exame ${marca}`) }).click();
    const lateral = page.getByRole('complementary', { name: 'assunto selecionado' });
    await expect(lateral.getByTestId('estado-assunto')).toContainText('Aguardando autorização da IA');
    await expect(lateral.getByTestId('estado-assunto')).toContainText('Conhecimento: aprovado');
    await foto(page, '01b-politicas-aguardando');
  });

  test('7, 8, 9: várias orientações, aprovação, edição com versões e recusa de conteúdo que burla política', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1100 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Conhecimento', exact: true }).click();
    await abrirConhecimento(page, itemExame);

    const sugerir = async (finalidade: string, texto: string) => {
      await page.getByLabel(/^Finalidade/).selectOption(finalidade);
      await page.getByLabel(/Texto \(até 300/).fill(texto);
      await page.getByRole('button', { name: 'Sugerir orientação' }).click();
    };
    await sugerir('perguntar', 'Pergunte qual exame o cliente fez antes de explicar.');
    await expect(page.getByText('orientação registrada (em revisão)')).toBeVisible();
    await sugerir('explicar', 'Explique com calma e sem prometer nada.');
    await expect(page.getByTestId('orientacao')).toHaveCount(2);

    // 9: pedir documento e prometer prazo são recusados pelo backend.
    await sugerir('perguntar', 'Peça o CPF do cliente para localizar o exame.');
    await expect(page.getByRole('alert').first()).toBeVisible();
    await sugerir('explicar', 'Diga que fica pronto em 2 dias.');
    await expect(page.getByTestId('orientacao')).toHaveCount(2);
    await foto(page, '09a-orientacao-recusada');

    // 7 e 8: aprovar as duas; editar uma e aprovar a edição, com histórico.
    for (const texto of ['Pergunte qual exame', 'Explique com calma']) {
      const o = page.getByTestId('orientacao').filter({ hasText: texto });
      await o.locator('.orientacao-corpo').click();
      await o.getByRole('button', { name: 'Aprovar v1' }).click();
      // O conhecimento não está em uso (assunto não autorizado): a orientação aprovada fica "fora de uso", com o motivo.
      await expect(o).toContainText('aprovada, mas fora de uso', { timeout: 15_000 });
    }
    const primeira = page.getByTestId('orientacao').filter({ hasText: 'Pergunte qual exame' });
    await expect(primeira).toContainText('o conhecimento não está em uso pela IA');
    await primeira.locator('.orientacao-corpo').click();
    await primeira.getByLabel(/^Editar/).fill('Pergunte qual exame o cliente fez e quando coletou.');
    await primeira.getByRole('button', { name: 'Propor edição' }).click();
    await expect(primeira).toContainText('edição pendente');
    // Quem aprova lê o texto novo antes: a aprovação da v1 gerou a v2, e a edição é a v3 (aprovada como v4).
    await expect(primeira.getByTestId('edicao-pendente')).toContainText('quando coletou');
    await foto(page, '08b-edicao-pendente');
    await primeira.getByRole('button', { name: 'Aprovar v3' }).click();
    await expect(primeira.locator('.orientacao-corpo')).toContainText('quando coletou');
    await primeira.getByText('Histórico').click();
    await expect(primeira.getByTestId('orientacao-detalhe')).toContainText('v4');
    await expect(primeira.getByTestId('orientacao-detalhe')).toContainText('v1');
    await foto(page, '08a-orientacao-historico');

    // 9: a orientação aprovada não muda a autonomia do assunto.
    await expect(page.locator('.detalhe-conhecimento').getByText('Aguardando autorização da IA').first()).toBeVisible();
    await expect(page.locator('table[aria-label="configurações de conhecimento"]')).toContainText('2 aprovada(s)');
    await foto(page, '07a-orientacoes');
  });

  test('2: revogar o conhecimento reflete nas duas telas', async ({ page, request }) => {
    await falharEmDialogo(page);
    const adm = usuario('Administrador');
    const r = await request.post(`/supervisao/conhecimento/${itemRetorno}/revogar`, { headers: autorizacao(adm.chave), data: { motivo: 'teste e2e do lote 05' } });
    expect(r.ok(), await r.text()).toBe(true);
    await entrar(page, adm);
    await page.getByRole('link', { name: 'Conhecimento', exact: true }).click();
    await abrirConhecimento(page, itemRetorno);
    await expect(page.locator('.detalhe-conhecimento').getByText('Conhecimento: revogado').first()).toBeVisible();
    await expect(page.locator('.detalhe-conhecimento').getByText('Não usado pela IA').first()).toBeVisible();
    await foto(page, '02a-revogado');
    const estados = await (await request.get('/supervisao/politica/assuntos-estado', { headers: autorizacao(adm.chave) })).json() as { assunto: string; estado: { uso: string; autonomia: string } }[];
    const e = estados.find((x) => x.assunto === ASSUNTO_RETORNO);
    if (e) {
      expect(e.estado.uso).not.toBe('em_uso');
      expect(e.estado.autonomia).not.toBe('aguardando_autorizacao');
    }
    await page.getByRole('link', { name: 'Políticas', exact: true }).click();
    await expect(page.getByRole('region', { name: 'Outros assuntos do conhecimento (fora das listas)' })).not.toContainText(`Prazo de retorno de uma solicitação ${marca}`);
  });

  test('3, 4, 5: agrupamento reproduzível sem IA, sem juntar exame e retorno, sem outra empresa', async ({ page, request }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1100 });
    const sup = usuario('Supervisor');
    const ler = async (chave: Chave) => {
      const r = await request.get('/supervisao/agrupamento-assuntos', { headers: autorizacao(chave) });
      expect(r.ok()).toBe(true);
      return r.json() as Promise<{ versao: string; grupos: { chave: string; titulo: string; conhecimentos: { id: string }[] }[] }>;
    };
    const a = await ler(sup.chave);
    const b = await ler(sup.chave);
    expect(a.versao).toBe('agrupamento-v1');
    // 3: mesmo resultado em duas leituras (regras fixas, sem o Ollama).
    const resumo = (p: typeof a) => p.grupos.map((g) => `${g.chave}:${g.conhecimentos.map((c) => c.id).sort().join(',')}`).sort();
    expect(resumo(b)).toEqual(resumo(a));
    // 4: exame e retorno em grupos diferentes.
    const grupoDe = (id: string) => a.grupos.find((g) => g.conhecimentos.some((c) => c.id === id));
    const gExame = grupoDe(itemExame);
    expect(gExame).toBeTruthy();
    const gRetorno = grupoDe(itemRetorno);
    if (gRetorno) expect(gRetorno.chave).not.toBe(gExame!.chave);
    writeFileSync(PASTA + 'agrupamento.json', JSON.stringify({ versao: a.versao, grupos: a.grupos.map((g) => ({ chave: g.chave, titulo: g.titulo, conhecimentos: g.conhecimentos.length })) }, null, 2));

    // 5: outra empresa não vê os itens nem as orientações.
    const outra = usuario('Administrador', 1);
    const o = await ler(outra.chave);
    expect(JSON.stringify(o)).not.toContain(itemExame);
    expect((await request.get(`/supervisao/conhecimento/${itemExame}/orientacoes`, { headers: autorizacao(outra.chave) })).status()).toBe(404);
    // Atendente não usa o agrupamento.
    expect((await request.get('/supervisao/agrupamento-assuntos', { headers: autorizacao(usuario('Atendente').chave) })).status()).toBe(403);

    await entrar(page, sup);
    await page.getByRole('link', { name: 'Assuntos agrupados' }).click();
    await expect(page.getByRole('button', { name: /agrupar agora/i })).toHaveCount(0);
    const grupo = page.getByTestId('grupo-assunto').filter({ hasText: gExame!.titulo }).first();
    await grupo.locator('.grupo-cabecalho').click();
    const det = grupo.getByTestId('grupo-detalhe');
    await expect(det).toContainText('regras fixas (sem IA)');
    await expect(det).toContainText(ASSUNTO_EXAME);
    await foto(page, '03a-agrupamento');
  });
});
