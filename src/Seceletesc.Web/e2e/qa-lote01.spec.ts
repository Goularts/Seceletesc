import { expect, test } from '@playwright/test';
import { entrar, falharEmDialogo, usuario } from './apoio';

/**
 * QA Lote 01 no laboratório real. Para preservar os dados de homologação, nada aqui publica política: as mudanças ficam
 * no rascunho e são descartadas. O cadastro da empresa só é gravado na segunda empresa fictícia (a primeira fica para o
 * reteste do primeiro uso).
 */

test.describe('QA Lote 01', () => {
  test('QA-01: primeiro uso do cadastro na segunda empresa; depois, sem bloco e com o nome no cabeçalho', async ({ page }) => {
    await falharEmDialogo(page);
    const adm = usuario('Administrador', 1);
    await entrar(page, adm);
    const bloco = page.getByTestId('cadastro-pendente');
    if (await bloco.waitFor({ timeout: 8_000 }).then(() => true, () => false)) {
      await expect(bloco).toContainText('Primeiro uso');
      await bloco.getByLabel(/Nome fantasia/).fill('Laboratório Empresa B');
      await bloco.getByLabel(/Fuso horário/).selectOption('America/Manaus');
      await bloco.getByRole('button', { name: 'Concluir cadastro' }).click();
    }
    await expect(page.getByTestId('identidade')).toContainText('Laboratório Empresa B', { timeout: 15_000 });
    await expect(page.getByTestId('cadastro-pendente')).toHaveCount(0);
    await page.reload();
    await expect(page.getByTestId('identidade')).toContainText('Laboratório Empresa B');
    await expect(page.getByTestId('cadastro-pendente')).toHaveCount(0);
    await page.getByRole('link', { name: 'Cadastro da empresa' }).click();
    await expect(page.getByText('cadastro completo')).toBeVisible();
    await expect(page.getByLabel(/Fuso horário/)).toHaveValue('America/Manaus');
  });

  test('QA-01: atendente da segunda empresa só lê o cadastro', async ({ page }) => {
    await entrar(page, usuario('Atendente', 1));
    await page.getByRole('link', { name: 'Cadastro da empresa' }).click();
    await expect(page.getByText('O cadastro da empresa é completado e editado pelo administrador.')).toBeVisible();
    await expect(page.getByRole('textbox', { name: /Nome fantasia/ })).toHaveCount(0);
  });

  test('QA-02 a QA-06: etiquetas com ID, painel lateral, lote, assuntos de atendimento, aviso, classificações e validade', async ({ page }) => {
    await falharEmDialogo(page);
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Políticas' }).click();

    // QA-02: etiquetas com a identificação do catálogo.
    const autonomos = page.getByRole('region', { name: 'Assuntos que a IA responde sozinha' });
    const primeira = autonomos.getByRole('button').first();
    await expect(primeira).toContainText(/#[0-9a-f]{8}/);
    await primeira.click();
    const lateral = page.getByRole('complementary', { name: 'assunto selecionado' });
    await expect(lateral).toContainText(/[0-9a-f]{8}-[0-9a-f]{4}-/);
    await expect(lateral).toContainText('Conhecimento relacionado');
    await expect(lateral).toContainText('Histórico na política');

    // QA-03: assuntos nascidos em atendimento, com ID real e situação; selecionar não muda o rascunho.
    const atendimento = page.getByRole('region', { name: 'Assuntos que a IA responde sozinha cadastrados em atendimento' });
    const tag = atendimento.getByRole('button').first();
    await expect(tag).toContainText(/#[0-9a-f]{8}/);
    await expect(tag).toContainText(/Em uso pela IA|Aguardando autorização da IA|Não usado pela IA|Só consulta humana/); // lote 05 (QA-22): estado do backend
    await primeira.click(); // desmarca
    await tag.click();
    await expect(page.getByRole('button', { name: 'Revisar e publicar' })).toBeDisabled();
    const link = page.getByRole('complementary', { name: 'assunto selecionado' }).getByRole('link', { name: 'abrir' }).first();
    const href = await link.getAttribute('href');
    expect(href).toMatch(/^#\/conhecimento\/[0-9a-f-]{36}$/);

    // Seleção múltipla (Ctrl + clique, QA-15): some o painel individual, aparecem as ações em lote.
    await primeira.click({ modifiers: ['Control'] });
    await expect(page.getByRole('complementary', { name: 'assunto selecionado' })).toHaveCount(0);
    const lote = page.getByRole('complementary', { name: 'ações em lote' });
    await expect(lote).toContainText('2 assuntos selecionados');
    await lote.getByRole('button', { name: 'Remover' }).click();
    await expect(lote.getByRole('alertdialog', { name: 'confirmar remoção' })).toBeVisible();
    await lote.getByRole('button', { name: 'Cancelar' }).click();
    await lote.getByRole('button', { name: 'Limpar seleção' }).click();

    // QA-04: aviso ligável; desligado, o texto fica guardado e não editável.
    const aviso = page.getByRole('checkbox', { name: /Enviar aviso padrão ao cliente/ });
    await expect(aviso).toBeVisible();
    await page.getByRole('button', { name: /ajuda: Resposta social/ }).click();
    await expect(page.getByText(/Saudação e agradecimento sem fonte/)).toBeVisible();
    if (await aviso.isChecked()) {
      await aviso.uncheck();
      await expect(page.getByLabel('Aviso de encaminhamento ao cliente')).toBeDisabled();
    }

    // QA-05: INT e RES sem caixa.
    await expect(page.getByRole('checkbox', { name: /Interno/ })).toHaveCount(0);
    await expect(page.getByRole('checkbox', { name: /Restrito/ })).toHaveCount(0);
    await expect(page.getByRole('checkbox', { name: 'Público (PUB)' })).toBeVisible();

    // QA-06: prazo por opção pronta.
    await page.getByRole('combobox', { name: 'prazo máximo: Temporário (TMP)' }).selectOption('90');
    await expect(page.getByText(/Um item aprovado hoje pode valer até/).first()).toBeVisible();

    // Nada publicado: descarta o rascunho.
    await page.getByRole('button', { name: 'Descartar alterações' }).click();
    await expect(page.getByText('sem alterações')).toBeVisible();

    // O link do painel abre o mesmo item no Conhecimento (mesmo registro).
    await page.goto(`/${href}`);
    await expect(page.locator('.detalhe-conhecimento')).toBeVisible();
  });
});
