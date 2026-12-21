import { expect, test, type Page } from '@playwright/test';
import { entrar, falharEmDialogo, usuario } from './apoio';

/**
 * QA-01 e QA-02 da F5 (regressão do 422): a orientação de uma conversa vira sugestão ligada à conversa; a aprovação
 * escolhe a abrangência por seletores (sem GUID digitado) e o backend continua decidindo pelo papel.
 */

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
  return waId;
}

/**
 * Assuntos com nome fixo e legível, identificados como teste (QA-09 do lote 02). Antes havia um sufixo aleatório no
 * nome ("Prazo de retorno wpcemihw"), que ficava gravado no catálogo do laboratório e parecia um ID concatenado. O
 * nome repetido reaproveita o mesmo assunto do catálogo; cada execução cria só uma nova sugestão, aberta pelo link.
 */
const ASSUNTO_PRAZO = 'Teste e2e: prazo de retorno';
const ASSUNTO_SABADOS = 'Teste e2e: sábados';

async function orientarEAbrir(page: Page, assunto: string, texto: string) {
  const registro = page.locator('.registro-conhecimento');
  await registro.getByLabel('Assunto', { exact: true }).fill(assunto);
  await registro.getByLabel('Conteúdo', { exact: true }).fill(texto);
  await registro.getByRole('button', { name: 'Registrar sugestão' }).click();
  await registro.getByRole('link', { name: 'abrir no Conhecimento' }).click();
  await expect(page.getByRole('heading', { name: /Aprovar/ })).toBeVisible();
}

test.describe('QA-02: conhecimento a partir de uma conversa', () => {
  test('administrador aprova no escopo "este cliente neste ID controle" sem digitar id (antes: 422)', async ({ page }) => {
    await falharEmDialogo(page);
    await entrar(page, usuario('Administrador'));
    const waId = await conversaNova(page, 'Qual o prazo do retorno do exame?');
    await orientarEAbrir(page, ASSUNTO_PRAZO, 'O retorno do exame sai em até dois dias úteis.');

    await expect(page.locator('input[placeholder*="GUID"], input.mono')).toHaveCount(0);
    await expect(page.getByRole('radio', { name: /Proposta/ })).toHaveCount(0);
    await page.getByRole('button', { name: 'este cliente neste ID controle' }).click();
    await expect(page.getByLabel('cliente e ID controle').locator('option:checked')).toContainText(waId);
    await expect(page.getByText(/Ampliação ou troca de abrangência/)).toBeVisible();
    await page.getByLabel('PUB · público').first().check();
    await expect(page.getByRole('button', { name: /^Aprovar v/ })).toBeDisabled();
    await page.getByLabel('Confirmo a abrangência diferente da origem').check();
    await page.getByRole('button', { name: /^Aprovar v/ }).click();

    // Aprovado sem 422. Desde a mvp-ia (MEL-005), o selo diz "aprovado · a IA não usa" quando o assunto não é autônomo
    // na política; "em uso" só quando a IA de fato o usa. As duas situações são aprovação.
    const det = page.locator('.detalhe-conhecimento');
    await expect(det.getByRole('heading', { level: 2 }).first()).toContainText(/em uso|aprovado/, { timeout: 15_000 });
    await expect(page.getByRole('alert').filter({ hasText: '422' })).toHaveCount(0);
    await expect(det).toContainText(waId);
    await det.getByTestId('detalhes-item').locator('summary').click(); // lote 05 (QA-24): histórico em "Detalhes"
    await expect(det).toContainText('aprovação da v1');
  });

  test('supervisor: ampliar para o cliente é recusado pelo backend; na própria conversa, aprova', async ({ page }) => {
    await falharEmDialogo(page);
    await entrar(page, usuario('Supervisor'));
    await conversaNova(page, 'Vocês atendem aos sábados?');
    await orientarEAbrir(page, ASSUNTO_SABADOS, 'Atendimento aos sábados só com agendamento.');

    await page.getByLabel('PUB · público').first().check();
    await page.getByRole('button', { name: 'este cliente neste ID controle' }).click();
    await expect(page.getByText(/só o administrador aprova/)).toBeVisible();
    await page.getByLabel('Confirmo a abrangência diferente da origem').check();
    await page.getByRole('button', { name: /^Aprovar v/ }).click();
    await expect(page.getByRole('alert').filter({ hasText: '403' }).first()).toBeVisible();

    await page.getByRole('button', { name: 'esta conversa' }).click();
    await page.getByRole('button', { name: /^Aprovar v/ }).click();
    await expect(page.locator('.detalhe-conhecimento').getByRole('heading', { level: 2 }).first()).toContainText(/em uso|aprovado/, { timeout: 15_000 });
  });
});

test.describe('QA-01: rótulos e apelido do cliente', () => {
  test('apelido editável aparece como Cliente; telefone no apelido é recusado', async ({ page }) => {
    await falharEmDialogo(page);
    await entrar(page, usuario('Supervisor'));
    const waId = await conversaNova(page, 'Bom dia, tudo bem?');
    const apelido = `Cliente QA ${Date.now() % 100000}`;

    await page.getByRole('button', { name: 'editar apelido' }).click();
    await page.getByLabel('apelido do cliente').fill('ligar 11987654321');
    await page.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByRole('alert').filter({ hasText: '422' }).first()).toBeVisible();

    await page.getByLabel('apelido do cliente').fill(apelido);
    await page.getByRole('button', { name: 'Salvar' }).click();
    await expect(page.getByText('apelido salvo')).toBeVisible();

    await page.getByRole('link', { name: 'Atendimentos' }).click();
    // No quadro, o card mostra o apelido; a lista continua como alternativa, com as mesmas colunas.
    await expect(page.getByTestId('cartao-conversa').filter({ hasText: waId }).getByRole('link', { name: apelido })).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Lista' }).click();
    const linha = page.locator('table.tabela tbody tr', { hasText: waId });
    await expect(linha.getByRole('link', { name: apelido })).toBeVisible({ timeout: 15_000 });
    for (const cab of ['Cliente', 'Número', 'ID controle']) {
      await expect(page.locator('table.tabela thead th', { hasText: new RegExp(`^${cab}$`) })).toHaveCount(1);
    }
  });
});
