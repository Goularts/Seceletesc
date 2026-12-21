import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, test, type Page } from '@playwright/test';
import { entrar, falharEmDialogo, motorReal, usuario } from './apoio';

/**
 * QA Lote 04 no laboratório real, sem recriar o banco e sem publicar política (o rascunho é descartado ao sair).
 * Capturas em .local/laboratorio/evidencias/qa-lote04 (fora do Git). As conversas novas são do Simulador (dados
 * inventados); nada existente é apagado.
 */
const PASTA = fileURLToPath(new URL('../../../.local/laboratorio/evidencias/qa-lote04/', import.meta.url));
const foto = (page: Page, nome: string) => page.screenshot({ path: PASTA + nome + '.png' });

async function politicas(page: Page) {
  await page.getByRole('link', { name: 'Políticas' }).click();
  await expect(page.getByTestId('lista-termos')).toBeVisible();
}

/** Abre uma janela de cliente simulado, envia o texto e devolve o tempo até a resposta da empresa (ms) ou nulo. */
async function tempoDeResposta(page: Page, texto: string, limiteMs = 180_000): Promise<number | null> {
  await page.getByRole('link', { name: 'Simulador' }).click();
  const janelas = page.getByTestId('janela-cliente');
  await expect(page.getByRole('button', { name: 'Abrir janela', exact: true })).toBeEnabled();
  const antes = await janelas.count();
  await page.getByRole('button', { name: 'Abrir janela', exact: true }).click();
  // Espera a janela nova: a anterior fica por baixo dela e não recebe o clique.
  await expect(janelas).toHaveCount(antes + 1);
  const janela = janelas.nth(antes);
  await janela.getByLabel('mensagem do cliente').fill(texto);
  const inicio = Date.now();
  await janela.getByRole('button', { name: 'Enviar' }).click();
  try {
    await expect(janela.locator('.bolha-empresa').first()).toBeVisible({ timeout: limiteMs });
    return Date.now() - inicio;
  } catch {
    return null;
  }
}

test.describe('QA Lote 04', () => {
  test('QA-17 (1 a 5): etiquetas por categoria, inválidos destacados, duplicidade, edição e remoção em lote', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await politicas(page);
    for (const id of ['lista-termos', 'lista-emails', 'lista-ceps', 'lista-dominios']) await expect(page.getByTestId(id)).toBeVisible();
    await foto(page, '17a-categorias');

    const dominios = page.getByTestId('lista-dominios');
    const novo = dominios.getByLabel('Novo domínio');
    await novo.fill('com.br');
    await novo.press('Enter');
    await expect(dominios.getByRole('alert')).toBeVisible(); // recusado na entrada, com o motivo
    await expect(dominios.getByRole('button', { name: /^com\.br/ })).toHaveCount(0);
    await novo.fill('clinica-aurora-lab.com.br');
    await novo.press('Enter');
    await novo.fill('CLINICA-AURORA-LAB.com.br');
    await novo.press('Enter');
    await expect(dominios.getByRole('button', { name: /clinica-aurora-lab\.com\.br/ })).toHaveCount(1); // duplicada não entra
    await foto(page, '17b-dominio-invalido-e-duplicado');

    const ceps = page.getByTestId('lista-ceps');
    await ceps.getByLabel('Novo CEP').fill('01310100');
    await ceps.getByLabel('Novo CEP').press('Enter');
    await expect(ceps.getByRole('button', { name: /01310-100/ })).toBeVisible(); // exibido legível

    const termos = page.getByTestId('lista-termos');
    for (const t of ['brinde lab', 'cortesia lab']) {
      await termos.getByLabel('Novo termo').fill(t);
      await termos.getByLabel('Novo termo').press('Enter');
    }
    await termos.getByRole('button', { name: /brinde lab/ }).click();
    const editar = termos.getByLabel('Editar registro');
    await editar.fill('brinde especial lab');
    await termos.getByRole('button', { name: 'Salvar alteração' }).click();
    await expect(termos.getByRole('button', { name: /brinde especial lab/ })).toBeVisible();
    await foto(page, '17c-edicao');

    // Depois de salvar, o registro editado continua selecionado; Ctrl + clique acrescenta outro.
    await expect(termos.getByRole('button', { name: /brinde especial lab/ })).toHaveAttribute('aria-pressed', 'true');
    await termos.getByRole('button', { name: /cortesia lab/ }).click({ modifiers: ['Control'] });
    await expect(termos.getByText('2 registros selecionados')).toBeVisible();
    await termos.getByRole('button', { name: 'Remover selecionados' }).click();
    await expect(termos.getByRole('alertdialog', { name: 'confirmar remoção' })).toBeVisible();
    await foto(page, '17d-remocao-em-lote');
    await termos.getByRole('button', { name: 'Confirmar remoção' }).click();
    await expect(termos.getByRole('button', { name: /cortesia lab/ })).toHaveCount(0);

    // Rascunho: nada é publicado neste roteiro.
    await foto(page, '17e-rascunho');
  });

  test('QA-18 (6, 7): prazos com unidade, limites, valor publicado e ajuda', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Administrador'));
    await politicas(page);
    const grade = page.locator('.grade-prazos');
    await grade.scrollIntoViewIfNeeded();
    await expect(grade).toContainText('minutos');
    await expect(grade).toContainText('segundos');
    await expect(grade).toContainText(/publicado:/);
    await page.getByRole('button', { name: /ajuda: Validade da mensagem automática/ }).hover();
    await expect(page.getByRole('tooltip')).toContainText(/já/);
    await foto(page, '18a-validade-ajuda');
    await page.mouse.move(5, 5);
    await expect(page.getByRole('tooltip')).toHaveCount(0);
    await page.getByRole('button', { name: /ajuda: Encaminhar a humano por atraso/ }).focus();
    await expect(page.getByRole('tooltip')).toBeVisible();
    await foto(page, '18b-encaminhar-ajuda');
  });

  test('QA-19 e QA-21 (8 a 11): tabela consolidada, filtros, ordenação e painel lateral fixo', async ({ page }) => {
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 900 });
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Conhecimento' }).click();
    const tabela = page.getByRole('table', { name: 'configurações de conhecimento' });
    await expect(tabela).toBeVisible();
    await foto(page, '19a-tabela');
    const filtros = page.locator('.filtros-conhecimento');
    // Lote 05 (QA-22): o filtro usa o estado calculado pelo backend.
    await filtros.getByLabel('Uso pela IA').selectOption('em_uso');
    await expect(tabela.locator('tbody tr').first()).toContainText('Em uso pela IA');
    await foto(page, '19b-filtro-uso');
    await filtros.getByLabel('Uso pela IA').selectOption('');
    await tabela.getByRole('button', { name: 'Assunto' }).click();
    await expect(tabela.getByRole('columnheader', { name: /Assunto/ })).toHaveAttribute('aria-sort', /ascending|descending/);

    await tabela.getByRole('link', { name: 'Abrir' }).first().click();
    const lateral = page.getByTestId('conhecimento-lateral');
    await expect(lateral).not.toBeEmpty();
    await page.mouse.wheel(0, 2000);
    await page.waitForTimeout(300);
    const caixa = (await lateral.boundingBox())!;
    expect(caixa.y).toBeGreaterThanOrEqual(0);
    expect(caixa.y).toBeLessThan(200); // continua visível no alto ao rolar
    await foto(page, '21a-lateral-fixa');

    await page.setViewportSize({ width: 900, height: 900 });
    await expect(lateral).toHaveCSS('position', 'static');
    await foto(page, '21b-tela-estreita');
  });

  test('QA-20 (12 a 15): agrupar com o Ollama, revisar e medir o atraso das respostas', async ({ page }) => {
    // Superado pela decisão 81 b (QA Lote 05): o agrupamento passou a ser só algorítmico, sem o Ollama e sem "Agrupar
    // agora". A tela nova é validada em qa-lote05.spec.ts. O teste fica como registro do comportamento homologado no lote 04.
    test.skip(true, 'superado pela decisão 81 b; coberto por qa-lote05.spec.ts');
    test.setTimeout(900_000);
    await falharEmDialogo(page);
    await page.setViewportSize({ width: 1600, height: 1000 });
    await entrar(page, usuario('Supervisor'));
    test.skip(!(await motorReal(page)), 'validação com o Ollama');

    const base = await tempoDeResposta(page, 'Vocês abrem no sábado de manhã?');
    // Solicitações novas, para o agrupamento ter trabalho enquanto a resposta é medida (o histórico já pode estar classificado).
    for (const t of ['Quanto tempo demora o resultado do hemograma?', 'Vocês aceitam o convênio da empresa?', 'Preciso remarcar minha consulta de quinta',
      'Onde fica a clínica?', 'Tem estacionamento aí?', 'Fazem exame de vista?']) {
      await tempoDeResposta(page, t, 60_000);
    }

    await page.getByRole('link', { name: 'Solicitações agrupadas' }).click();
    await page.getByRole('button', { name: 'Agrupar agora' }).click();
    // Durante o agrupamento, uma mensagem nova: a resposta não espera o agrupamento (ele cede à fila da IA).
    const durante = await tempoDeResposta(page, 'Tem atendimento no sábado?');
    await page.getByRole('link', { name: 'Solicitações agrupadas' }).click();
    if (await page.getByRole('button', { name: 'Agrupar agora' }).isEnabled()) {
      await page.getByRole('button', { name: 'Agrupar agora' }).click();
    }
    await expect(page.getByRole('button', { name: 'Agrupar agora' })).toBeEnabled({ timeout: 800_000 });
    const situacao = await page.getByTestId('situacao-agrupamento').textContent();
    writeFileSync(PASTA + 'medicao.json', JSON.stringify({ respostaSemAgrupamentoMs: base, respostaDuranteAgrupamentoMs: durante, situacao }, null, 2));
    await foto(page, '20a-grupos');

    const tabela = page.getByRole('table', { name: 'grupos de solicitações' });
    await expect(tabela).toBeVisible();
    await tabela.getByRole('link', { name: 'Abrir' }).first().click();
    const lateral = page.getByTestId('agrupamento-lateral');
    await expect(lateral.getByRole('list', { name: 'solicitações do grupo' })).toBeVisible();
    await foto(page, '20b-detalhe');
    await lateral.getByRole('button', { name: 'Criar conhecimento a partir do grupo' }).click();
    await expect(lateral.getByLabel('Conteúdo')).toHaveValue('');
    await foto(page, '20c-criar-conhecimento-formulario');
    // Atendente não vê a tela (sai da sessão do supervisor antes de entrar com outra chave).
    await page.getByRole('button', { name: 'sair' }).click();
    await entrar(page, usuario('Atendente'));
    await expect(page.getByRole('link', { name: 'Solicitações agrupadas' })).toHaveCount(0);
  });
});
