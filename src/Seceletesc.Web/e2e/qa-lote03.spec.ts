import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { entrar, falharEmDialogo, usuario } from './apoio';

/**
 * QA Lote 03 no laboratório real, sem recriar o banco. Capturas em .local/laboratorio/evidencias/qa-lote03 (fora do
 * Git). As conversas novas são criadas pelo Simulador (dados inventados); nada existente é apagado.
 */
const PASTA = fileURLToPath(new URL('../../../.local/laboratorio/evidencias/qa-lote03/', import.meta.url));
const foto = (page: Page, nome: string) => page.screenshot({ path: PASTA + nome + '.png' });

async function conversaNova(page: Page, texto: string): Promise<string> {
  await page.getByRole('link', { name: 'Simulador' }).click();
  await page.getByRole('button', { name: 'Abrir janela' }).click();
  const janela = page.getByTestId('janela-cliente').last();
  const waId = (await janela.locator('.janela-titulo .mono').first().textContent())!.trim();
  await janela.getByLabel('mensagem do cliente').fill(texto);
  await janela.getByRole('button', { name: 'Enviar' }).click();
  await expect(janela.locator('.bolha-cliente')).toContainText(texto);
  await page.getByRole('link', { name: 'Atendimentos' }).click();
  await page.getByRole('link', { name: waId }).first().click({ timeout: 20_000 });
  await expect(page.getByTestId('conversa-chat')).toBeVisible();
  return waId;
}

async function registrar(page: Page, assunto: string, conteudo: string) {
  const registro = page.locator('.registro-conhecimento');
  await registro.getByLabel('Assunto', { exact: true }).fill(assunto);
  await registro.getByLabel('Conteúdo', { exact: true }).fill(conteudo);
  await registro.getByRole('button', { name: 'Registrar sugestão' }).click();
  await expect(registro.getByText(/sugestão registrada/)).toBeVisible({ timeout: 15_000 });
  return registro;
}

test.describe('QA Lote 03', () => {
  test('QA-12 (1, 2): colunas por responsável; liberada sem resposta aguarda humano, sem transferência', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Supervisor'));
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    const quadro = page.getByTestId('quadro-atendimentos');
    await expect(quadro.getByRole('heading', { name: 'Secretária virtual', exact: true })).toBeVisible();
    await page.waitForTimeout(1200);
    const secretaria = quadro.locator('.coluna-quadro').filter({ has: page.getByRole('heading', { name: 'Secretária virtual', exact: true }) });
    const aguardando = quadro.locator('.coluna-quadro').filter({ has: page.getByRole('heading', { name: 'Aguardando atendimento humano', exact: true }) });
    // Nada que a IA não vai tratar aparece na coluna da secretária.
    await expect(secretaria.getByTestId('situacao-pendencia').filter({ hasText: /liberada sem resposta|bloqueada|número inativo|incerto|sem tratamento/ })).toHaveCount(0);
    const semTransferencia = aguardando.getByTestId('cartao-conversa').filter({ hasText: 'sem transferência' });
    if (await semTransferencia.count()) {
      await expect(semTransferencia.first()).toContainText(/automático/i);
      await expect(semTransferencia.first().getByTestId('situacao-pendencia')).toBeVisible();
    }
    await foto(page, '12a-atendimentos-colunas-por-responsavel');
    await page.getByRole('button', { name: 'Lista' }).click();
    await foto(page, '12b-atendimentos-lista-com-situacao');
  });

  test('QA-13 (3, 4, 5): resposta na base da conversa; histórico com rolagem; envio humano pelo número da conversa', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Supervisor'));
    await conversaNova(page, 'Preciso falar com uma pessoa, por favor.');
    const chat = page.getByTestId('conversa-chat');
    const form = chat.getByTestId('formulario-resposta');
    const historico = chat.getByTestId('chat-historico');
    await expect(page.getByTestId('formulario-resposta')).toHaveCount(1);
    expect(await historico.evaluate((e) => getComputedStyle(e).overflowY)).toBe('auto');
    const cChat = (await chat.boundingBox())!;
    const cForm = (await form.boundingBox())!;
    const cHist = (await historico.boundingBox())!;
    expect(cForm.y).toBeGreaterThanOrEqual(cHist.y + cHist.height - 1);
    expect(cChat.y + cChat.height - (cForm.y + cForm.height)).toBeLessThan(24);
    // Ações administrativas à direita.
    const acoes = page.getByRole('heading', { name: /Ações do atendimento/ });
    expect((await acoes.boundingBox())!.x).toBeGreaterThan(cChat.x + cChat.width - 1);
    // Antes de assumir: motivo e campo desabilitado.
    await expect(form.getByTestId('motivo-sem-resposta')).toBeVisible({ timeout: 15_000 });
    await expect(form.getByLabel('Responder ao cliente')).toBeDisabled();
    await foto(page, '13a-conversa-antes-de-assumir');

    await page.getByRole('button', { name: 'Assumir' }).click();
    await expect(form.getByLabel('Responder ao cliente')).toBeEnabled({ timeout: 15_000 });
    await form.getByLabel('Responder ao cliente').fill('Olá! Aqui é a equipe. Já vamos ajudar.');
    await form.getByRole('button', { name: 'Enviar' }).click();
    await expect(form.getByText(/aceito pelo backend/)).toBeVisible();
    await expect(form).toContainText(/ID controle\s*lab-/);
    await page.waitForTimeout(2500);
    await foto(page, '13b-conversa-resposta-enviada');
    await page.getByRole('button', { name: 'Liberar para a IA' }).click();
  });

  test('QA-14 (7, 9): administrador registra e aprova explicitamente no atendimento; item aparece no Conhecimento', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await conversaNova(page, 'Vocês abrem no sábado?');
    const registro = await registrar(page, 'Teste e2e: sábado', 'Aos sábados, atendimento das 8h às 12h.');
    const passo2 = registro.getByTestId('aprovacao-no-atendimento');
    const aprovar = passo2.getByRole('button', { name: /^Aprovar v/ });
    await expect(aprovar).toBeVisible({ timeout: 15_000 });
    await expect(passo2.getByLabel('PUB · público')).not.toBeChecked();
    await expect(passo2.getByLabel('NEG · negociação')).toBeVisible();
    await foto(page, '14a-admin-passo2-aprovacao');
    await passo2.getByLabel('PUB · público').check();
    await aprovar.click();
    await expect(passo2.getByTestId('resultado-aprovacao')).toContainText(/aprovad|em uso/i, { timeout: 15_000 });
    await foto(page, '14b-admin-aprovado-no-atendimento');
    await passo2.getByRole('link', { name: 'abrir no Conhecimento' }).click();
    const det = page.locator('.detalhe-conhecimento');
    await expect(det.getByRole('heading', { level: 2 }).first()).toContainText(/em uso|aprovado/, { timeout: 15_000 });
    await det.getByTestId('detalhes-item').locator('summary').click(); // lote 05 (QA-24): histórico em "Detalhes"
    await expect(det).toContainText('aprovação da v1');
    await foto(page, '14c-conhecimento-fonte-canonica');
  });

  test('QA-14 (6, 8): atendente só sugere; supervisor sem NEG/EXC/RES/CLI; outra empresa não vê o item', async ({ page, browser }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    const atendente = usuario('Atendente');
    await entrar(page, usuario('Supervisor'));
    const waId = await conversaNova(page, 'Qual o prazo do resultado?');
    // Supervisor: passo 2 sem as classificações de alto risco.
    const registro = await registrar(page, 'Teste e2e: prazo do resultado', 'O resultado sai em até 3 dias úteis.');
    const passo2 = registro.getByTestId('aprovacao-no-atendimento');
    await expect(passo2.getByRole('button', { name: /^Aprovar v/ })).toBeVisible({ timeout: 15_000 });
    await expect(passo2.getByLabel('NEG · negociação')).toHaveCount(0);
    await expect(passo2.getByLabel('CLI · do cliente')).toHaveCount(0);
    await foto(page, '14d-supervisor-sem-alto-risco');
    const href = await passo2.getByRole('link', { name: 'abrir no Conhecimento' }).getAttribute('href');
    const itemId = href!.split('/').pop()!;
    // Atribui ao atendente para ele poder orientar (o backend confere a atribuição).
    await page.getByLabel('Atribuir a (id do usuário)').fill(atendente.id);
    // Enquanto a IA ainda processa, o backend recusa a atribuição (409): repete até a conversa sair da IA.
    await expect(async () => {
      const [r] = await Promise.all([
        page.waitForResponse((x) => x.request().method() === 'POST' && /\/atribuir/.test(x.url()), { timeout: 5_000 }),
        page.getByRole('button', { name: 'Atribuir', exact: true }).click(),
      ]);
      expect(r.ok()).toBe(true);
    }).toPass({ timeout: 40_000, intervals: [1_500] });

    const ctx = await browser.newContext({ ignoreHTTPSErrors: true, baseURL: test.info().project.use.baseURL, viewport: { width: 1600, height: 1000 } });
    const p2 = await ctx.newPage();
    await entrar(p2, atendente);
    await p2.getByRole('link', { name: 'Atendimentos' }).click();
    await p2.getByRole('link', { name: waId }).first().click({ timeout: 20_000 });
    const reg2 = await registrar(p2, 'Teste e2e: prazo do resultado', 'Pelo telefone também informamos o prazo.');
    await expect(reg2.getByText(/A sugestão fica em revisão/)).toBeVisible();
    await expect(reg2.getByRole('button', { name: /^Aprovar/ })).toHaveCount(0);
    await p2.screenshot({ path: PASTA + '14e-atendente-so-sugere.png' });
    await ctx.close();

    // Isolamento: o administrador da outra empresa não encontra o item.
    const outra = usuario('Administrador', 1);
    const r = await page.request.get(`/supervisao/conhecimento/${itemId}`, { headers: { Authorization: `Bearer ${outra.chave}` } });
    expect(r.status()).toBe(404);
  });

  test('QA-15 (10, 11): clique simples, Ctrl + clique e seleção múltipla', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1920, height: 1080 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Políticas' }).click();
    const etiquetas = page.locator('.grupo-etiquetas .etiqueta');
    const a = etiquetas.nth(0);
    const b = etiquetas.nth(1);
    const lateral = page.getByTestId('politicas-lateral');
    await a.click();
    await b.click();
    await expect(a).toHaveAttribute('aria-pressed', 'false');
    await expect(b).toHaveAttribute('aria-pressed', 'true');
    await expect(lateral.getByRole('complementary', { name: 'assunto selecionado' })).toBeVisible();
    await foto(page, '15a-clique-simples');
    await a.click({ modifiers: ['Control'] });
    await expect(lateral.getByRole('complementary', { name: 'ações em lote' })).toBeVisible();
    await expect(lateral.getByRole('complementary', { name: 'assunto selecionado' })).toHaveCount(0);
    await foto(page, '15b-ctrl-clique-lote');
    await a.click({ modifiers: ['Control'] });
    await expect(lateral.getByRole('complementary', { name: 'assunto selecionado' })).toBeVisible();
    await b.click();
    await expect(lateral).toBeEmpty();
    await page.getByTestId('selecao-multipla').click();
    await a.click();
    await b.click();
    await expect(lateral.getByRole('complementary', { name: 'ações em lote' })).toBeVisible();
    await foto(page, '15c-selecao-multipla-sem-teclado');
    await expect(page.getByRole('button', { name: 'Revisar e publicar' })).toBeDisabled();
  });

  test('QA-16 (12): ajuda por mouse e teclado, sem corte na borda', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1366, height: 768 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Políticas' }).click();
    const ajuda = page.getByRole('button', { name: /ajuda: Pedido de esclarecimento/ });
    await ajuda.hover();
    const balao = page.getByRole('tooltip');
    await expect(balao).toContainText(/no máximo 2 vezes seguidas/);
    const c = (await balao.boundingBox())!;
    expect(c.x).toBeGreaterThanOrEqual(0);
    expect(c.x + c.width).toBeLessThanOrEqual(1366);
    await balao.hover();
    await page.waitForTimeout(300);
    await expect(balao).toBeVisible();
    await foto(page, '16a-ajuda-mouse');
    await page.mouse.move(5, 5);
    await expect(page.getByRole('tooltip')).toHaveCount(0);
    await ajuda.focus();
    await expect(page.getByRole('tooltip')).toBeVisible();
    await foto(page, '16b-ajuda-teclado');
    await page.keyboard.press('Escape');
    await expect(page.getByRole('tooltip')).toHaveCount(0);
  });
});

test.describe('QA Lote 03 (toque)', () => {
  test.use({ hasTouch: true });
  test('QA-16 (12): ajuda abre e fecha pelo toque', async ({ page }) => {
    await page.setViewportSize({ width: 820, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Políticas' }).click();
    const ajuda = page.getByRole('button', { name: /ajuda: Pedido de esclarecimento/ });
    await ajuda.tap();
    await expect(page.getByRole('tooltip')).toBeVisible();
    const c = (await page.getByRole('tooltip').boundingBox())!;
    expect(c.x + c.width).toBeLessThanOrEqual(820);
    await foto(page, '16c-ajuda-toque');
    await ajuda.tap();
    await expect(page.getByRole('tooltip')).toHaveCount(0);
  });
});
