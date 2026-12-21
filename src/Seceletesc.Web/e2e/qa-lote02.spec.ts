import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { entrar, falharEmDialogo, usuario } from './apoio';

/**
 * QA Lote 02 no laboratório real: layout medido no navegador (não só CSS) e capturas em
 * .local/laboratorio/evidencias/qa-lote02 (fora do Git). Nada é publicado nem alterado: seleções e abas apenas.
 */
const PASTA = fileURLToPath(new URL('../../../.local/laboratorio/evidencias/qa-lote02/', import.meta.url));
const foto = (page: Page, nome: string) => page.screenshot({ path: PASTA + nome + '.png' });

const TITULOS_SUPERVISAO = [
  'Transferência pendente', 'Sob controle humano', 'Sinais pendentes', 'Mensagens fora de operação',
  'Minhas mensagens não enviadas', 'Ocorrências da conta do WhatsApp',
];

async function seisQuadrosVisiveis(page: Page) {
  const quadro = page.getByTestId('quadro-supervisao');
  await expect(quadro).toHaveClass(/ajustada/);
  const altura = page.viewportSize()!.height;
  for (const t of TITULOS_SUPERVISAO) {
    const caixa = await quadro.locator('.coluna-quadro').filter({ has: page.getByRole('heading', { name: t, exact: true }) }).boundingBox();
    expect(caixa, t).not.toBeNull();
    expect(caixa!.y + caixa!.height, `${t} cabe na altura`).toBeLessThanOrEqual(altura + 1);
  }
  // Sem rolagem da página só para ver os quadros.
  expect(await page.evaluate(() => document.documentElement.scrollHeight - window.innerHeight)).toBeLessThanOrEqual(1);
}

test.describe('QA Lote 02', () => {
  test('QA-11: seis quadros da Supervisão visíveis em 1920×1080 e 1366×768, com rolagem interna; 2 colunas em 1100', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1920, height: 1080 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Supervisão' }).click();
    await expect(page.getByRole('heading', { name: 'Transferência pendente' })).toBeVisible();
    await page.waitForTimeout(1500);
    await seisQuadrosVisiveis(page);
    // Cada corpo de quadro rola sozinho; o cabeçalho fica fora da rolagem.
    for (const corpo of await page.locator('.quadro-supervisao .coluna-corpo').all()) {
      expect(await corpo.evaluate((e) => getComputedStyle(e).overflowY)).toBe('auto');
    }
    await foto(page, '11a-supervisao-1920x1080');

    await page.setViewportSize({ width: 1366, height: 768 });
    await page.waitForTimeout(500);
    await seisQuadrosVisiveis(page);
    await foto(page, '11b-supervisao-1366x768');

    await page.setViewportSize({ width: 1100, height: 800 });
    await page.waitForTimeout(500);
    const colunas = await page.getByTestId('quadro-supervisao').evaluate((e) => getComputedStyle(e).gridTemplateColumns.split(' ').length);
    expect(colunas).toBe(2);
    for (const t of TITULOS_SUPERVISAO) await expect(page.getByRole('heading', { name: t, exact: true })).toBeAttached();
    await page.screenshot({ path: PASTA + '11c-supervisao-1100-duas-colunas.png', fullPage: true });
  });

  test('QA-10: quadro de Atendimentos com os estados reais; card abre o detalhe abaixo sem esconder o card', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Supervisor'));
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    const quadro = page.getByTestId('quadro-atendimentos');
    for (const t of ['Secretária virtual', 'Aguardando atendimento humano', 'Atendimento humano']) {
      await expect(quadro.getByRole('heading', { name: t, exact: true })).toBeVisible();
    }
    await foto(page, '10a-atendimentos-quadro');

    const cartao = page.getByTestId('cartao-conversa').first();
    await cartao.getByRole('link').first().click();
    const detalhe = page.getByTestId('detalhe-atendimento');
    await expect(detalhe).toBeVisible();
    const caixaQuadro = (await quadro.boundingBox())!;
    const caixaDetalhe = (await detalhe.boundingBox())!;
    expect(caixaDetalhe.y).toBeGreaterThanOrEqual(caixaQuadro.y + caixaQuadro.height);
    await expect(page.locator('.cartao-selecionado')).toBeVisible();
    for (const aba of ['Conversa e ações', 'Decisões e envios', 'Linha do tempo', 'Orientações e conhecimento']) {
      await expect(detalhe.getByRole('tab', { name: aba })).toBeVisible();
    }
    await expect(detalhe.getByRole('button', { name: 'Assumir' })).toBeVisible();
    await foto(page, '10b-atendimentos-card-selecionado-detalhe');
    await detalhe.getByRole('tab', { name: 'Decisões e envios' }).click();
    await expect(detalhe.getByText('Decisões do backend')).toBeVisible();
    await detalhe.getByRole('tab', { name: 'Orientações e conhecimento' }).click();
    await expect(detalhe.getByText(/Abrir o atendimento não aprova nada/)).toBeVisible();
    await foto(page, '10c-atendimentos-aba-conhecimento');

    await page.getByRole('button', { name: 'Lista' }).click();
    await expect(page.locator('table.tabela thead th', { hasText: /^Número$/ })).toHaveCount(1);
    await page.getByRole('button', { name: 'Quadro' }).click();

    await page.setViewportSize({ width: 800, height: 900 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: PASTA + '10d-atendimentos-800.png', fullPage: true });
  });

  test('QA-10: atendente vê a fila parcialmente oculta e o backend recusa abrir a conversa de outros', async ({ page }) => {
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Atendente'));
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await expect(page.getByTestId('quadro-atendimentos')).toBeVisible();
    const daFila = page.getByTestId('cartao-conversa').filter({ hasText: /\*{4,}/ }).first();
    if (await daFila.count()) {
      await expect(daFila).toContainText('sem apelido');
      await daFila.getByRole('link').first().click();
      await expect(page.getByTestId('detalhe-atendimento').getByRole('alert')).toBeVisible();
      await foto(page, '10e-atendente-fila-recusa');
    }
  });

  test('QA-07, QA-08, QA-09: painel do assunto na coluna direita; lote; gaveta em tela estreita; nome e #id separados', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1920, height: 1080 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Políticas' }).click();
    const lista = page.getByRole('region', { name: 'A IA responde sozinha (assuntos autônomos)' }).or(page.locator('.grupo-etiquetas').first());
    const etiqueta = lista.first().locator('.etiqueta').first();
    await expect(etiqueta.locator('.nome-assunto-nome')).toBeVisible();
    await expect(etiqueta.locator('.id-tecnico')).toHaveText(/^#[0-9a-f]{8}$/);
    await foto(page, '07a-politicas-sem-selecao');

    await etiqueta.click();
    const lateral = page.getByTestId('politicas-lateral');
    const painel = lateral.getByRole('complementary', { name: 'assunto selecionado' });
    await expect(painel).toBeVisible();
    const caixaPainel = (await lateral.boundingBox())!;
    const caixaConteudo = (await page.locator('.grade-politicas').boundingBox())!;
    expect(caixaPainel.x).toBeGreaterThanOrEqual(caixaConteudo.x + caixaConteudo.width);
    expect(caixaPainel.width).toBeGreaterThan(400);
    await expect(painel.locator('.id-tecnico').first()).toHaveText(/^#[0-9a-f]{8}/);
    await foto(page, '07b-politicas-painel-lateral');

    await page.locator('.grupo-etiquetas .etiqueta').nth(1).click({ modifiers: ['Control'] });
    await expect(lateral.getByRole('complementary', { name: 'ações em lote' })).toBeVisible();
    await foto(page, '07c-politicas-lote');
    await lateral.getByRole('button', { name: 'Limpar seleção' }).click();
    await expect(lateral).toBeEmpty();

    await page.setViewportSize({ width: 1100, height: 800 });
    await page.locator('.grupo-etiquetas .etiqueta').first().click();
    await expect(lateral).toHaveCSS('position', 'fixed');
    await foto(page, '07d-politicas-gaveta-1100');
    await lateral.getByRole('button', { name: 'fechar' }).click();
    await expect(page.getByRole('button', { name: 'Revisar e publicar' })).toBeDisabled();
  });

  test('QA-08 e QA-09: Conhecimento com nome e #id; hierarquia de rótulos e valores', async ({ page }) => {
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Conhecimento' }).click();
    // Lote 05 (QA-24): a tabela mostra o título legível; o #id completo fica em "Detalhes".
    await page.locator('table[aria-label="configurações de conhecimento"]').getByRole('link', { name: 'Abrir' }).first().click();
    await page.getByTestId('detalhes-item').locator('summary').click();
    await expect(page.getByTestId('detalhes-item')).toContainText(/#[0-9a-f]{8}-/);
    await foto(page, '08a-conhecimento');
    await page.getByRole('link', { name: 'Cadastro da empresa' }).click();
    const dt = page.locator('dl.detalhes dt').first();
    const dd = page.locator('dl.detalhes dd').first();
    if (await dt.count()) {
      const peso = async (l: typeof dt) => Number(await l.evaluate((e) => getComputedStyle(e).fontWeight));
      expect(await peso(dt)).toBeGreaterThan(await peso(dd));
    }
  });
});
