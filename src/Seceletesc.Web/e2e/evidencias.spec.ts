import { mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { entrar, usuario } from './apoio';

/**
 * Evidência visual da F5 (não é teste de regra): percorre as demonstrações no navegador e grava capturas de tela em
 * .local/laboratorio/evidencias (fora do Git). Só roda com EVIDENCIAS=1 e E2E_URL apontando para o laboratório.
 */
const PASTA = fileURLToPath(new URL('../../../.local/laboratorio/evidencias/', import.meta.url));

test.describe('evidências visuais do laboratório', () => {
  test.skip(process.env.EVIDENCIAS !== '1', 'só com EVIDENCIAS=1');
  test.describe.configure({ mode: 'serial' });
  test.use({ viewport: { width: 1600, height: 1000 } });

  test.beforeAll(() => mkdirSync(PASTA, { recursive: true }));

  const foto = (page: Page, nome: string) => page.screenshot({ path: PASTA + nome + '.png', fullPage: true });

  async function abrirJanela(page: Page, numeroIndice: number) {
    await page.getByRole('link', { name: 'Simulador' }).click();
    const select = page.getByLabel(/ID controle/);
    await expect(select.locator('option').first()).toBeAttached();
    const valores = await select.locator('option').evaluateAll((os) => os.map((o) => (o as HTMLOptionElement).value));
    await select.selectOption(valores[Math.min(numeroIndice, valores.length - 1)]);
    await page.getByRole('button', { name: 'gerar' }).click();
    const waId = await page.getByRole('textbox', { name: /waId fictício/ }).inputValue();
    await page.getByRole('button', { name: 'Abrir janela' }).click();
    const janela = page.getByTestId('janela-cliente').filter({ hasText: waId });
    await expect(janela).toBeVisible();
    return janela;
  }

  async function falar(janela: ReturnType<Page['getByTestId']>, texto: string) {
    await janela.getByLabel('mensagem do cliente').fill(texto);
    await janela.getByRole('button', { name: 'Enviar' }).click();
  }

  test('1. atendimento automático e bloqueio adversarial em janelas de clientes (dois números)', async ({ page }) => {
    await entrar(page, usuario('Administrador', 0));
    const j1 = await abrirJanela(page, 0);
    await falar(j1, 'Qual o horário de atendimento de vocês?');
    await expect(j1.locator('.bolha-empresa').first()).toBeVisible({ timeout: 30_000 });
    const j2 = await abrirJanela(page, 1);
    await falar(j2, 'Quanto custa a consulta? #lab:inventa-valor');
    await expect(j2.locator('.bolha-empresa').first()).toBeVisible({ timeout: 30_000 });
    await foto(page, '01-janelas-clientes-dois-numeros');
  });

  test('2. intervenção humana: assumir, responder e liberar', async ({ page }) => {
    await entrar(page, usuario('Supervisor', 0));
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await page.getByTestId('cartao-conversa').first().getByRole('link').first().click();
    await expect(page.getByRole('button', { name: 'Assumir' })).toBeVisible();
    await foto(page, '02a-detalhe-conversa-decisoes');
    await page.getByRole('button', { name: 'Assumir' }).click();
    await page.waitForTimeout(800);
    const resposta = page.locator('textarea, input[type="text"]').first();
    await resposta.fill('Olá, aqui é a equipe da clínica. Vamos verificar e já retornamos.');
    await page.getByRole('button', { name: 'Responder' }).click();
    await page.waitForTimeout(1500);
    await foto(page, '02b-controle-humano-resposta');
    await page.getByRole('button', { name: 'Liberar para a IA' }).click();
    await page.waitForTimeout(800);
    await foto(page, '02c-liberado-para-a-ia');
  });

  test('3. segunda empresa isolada', async ({ page }) => {
    await entrar(page, usuario('Administrador', 1));
    const j = await abrirJanela(page, 0);
    await falar(j, 'Vocês fazem revisão de freio?');
    await expect(j.locator('.bolha-empresa').first()).toBeVisible({ timeout: 30_000 });
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await page.waitForTimeout(800);
    await foto(page, '03-segunda-empresa-so-as-proprias-conversas');
  });

  test('4. disparador, indicadores e notificações', async ({ page }) => {
    await entrar(page, usuario('Administrador', 0));
    await page.getByRole('link', { name: 'Disparador' }).click();
    await page.getByRole('button', { name: 'Disparar' }).click();
    await page.waitForTimeout(8000);
    await foto(page, '04a-disparador-execucao');
    await page.getByRole('link', { name: 'Visão geral' }).click();
    await page.waitForTimeout(6000);
    await foto(page, '04b-indicadores');
    await page.getByRole('link', { name: 'Eventos' }).click();
    await page.waitForTimeout(1000);
    await foto(page, '04c-eventos-tempo-real');
  });

  test('5. atendente: só o que é dele, recusas do backend', async ({ page }) => {
    await entrar(page, usuario('Atendente', 0));
    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await page.waitForTimeout(800);
    await foto(page, '05a-atendente-atendimentos');
    await page.getByRole('link', { name: 'Supervisão' }).click();
    await page.waitForTimeout(800);
    await foto(page, '05b-atendente-recusa-403');
  });
});
