import { expect, test } from '@playwright/test';
import { entrar, falharEmDialogo, motorReal, usuario, vigiarRequisicoes } from './apoio';

test.describe('laboratório: entrada, faixa e sessão', () => {
  test('faixa SANDBOX vem do servidor e a chave fica só na sessão', async ({ page }) => {
    const reqs = vigiarRequisicoes(page);
    const adm = usuario('Administrador');
    await entrar(page, adm);
    await expect(page.getByTestId('faixa-sandbox')).toContainText('SANDBOX — LABORATÓRIO');
    await expect(page.getByTestId('faixa-sandbox')).toContainText('sem rede');
    expect(page.url()).not.toContain(adm.chave);
    for (const r of reqs) expect(r.url()).not.toContain(adm.chave);
    const armazenamento = await page.evaluate(() => ({ local: window.localStorage.length, sessao: window.sessionStorage.getItem('seceletesc.lab.perfis') ?? '' }));
    expect(armazenamento.local).toBe(0);
    expect(armazenamento.sessao).toContain(adm.id);
  });

  test('chave inválida é recusada pelo backend (401)', async ({ page }) => {
    await page.goto('/');
    await page.getByLabel('Chave do usuário fictício').fill('chave-que-nao-existe');
    await page.getByRole('button', { name: 'Entrar' }).click();
    await expect(page.getByRole('alert')).toContainText('401');
  });

  test('alternar perfis mostra papel e empresa de cada um', async ({ page }) => {
    const adm = usuario('Administrador');
    const at = usuario('Atendente');
    await entrar(page, adm);
    await page.getByRole('button', { name: '+ perfil' }).click();
    await page.getByLabel('Chave do usuário fictício').fill(at.chave);
    await page.getByRole('button', { name: 'Entrar' }).click();
    await expect(page.getByTestId('identidade')).toContainText('Atendente');
    await page.getByLabel('alternar perfil').selectOption(adm.id);
    await expect(page.getByTestId('identidade')).toContainText('Administrador');
  });

  test('tempo real conecta com ingresso (sem a chave na URL do hub)', async ({ page }) => {
    const reqs = vigiarRequisicoes(page);
    const adm = usuario('Administrador');
    await entrar(page, adm);
    await expect(page.locator('.conexao')).toContainText('tempo real conectado', { timeout: 20_000 });
    const hub = reqs.filter((r) => r.url().includes('/laboratorio/tempo-real/hub'));
    expect(hub.length).toBeGreaterThan(0);
    for (const r of hub) {
      expect(r.url()).not.toContain(adm.chave);
      expect(await r.headerValue('authorization')).not.toBe(`Bearer ${adm.chave}`);
    }
  });
});

test.describe('visão geral', () => {
  test('indicadores rotulados como simulados; tokens e custo indisponíveis', async ({ page }) => {
    await entrar(page, usuario('Supervisor'));
    await expect(page.getByText('medido sobre tráfego simulado').first()).toBeVisible();
    await expect(page.getByTestId('indicador-tokens')).toContainText('indisponível');
    await expect(page.getByTestId('indicador-custo')).toContainText('indisponível');
  });
});

test.describe('configurações', () => {
  // Atualizado na mvp-ia: o custo passou a "sem custo: modelo local" e as limitações dependem do motor em uso.
  test('limitações da sessão e medições do motor conforme o motor em uso', async ({ page }) => {
    const real = await motorReal(page);
    await entrar(page, usuario('Supervisor'));
    await page.getByRole('link', { name: 'Configurações' }).click();
    await expect(page.locator('.limitacoes')).toContainText('ferramenta local');
    await expect(page.locator('.limitacoes')).toContainText(real ? 'Motor de IA real local' : 'Motor de IA simulado');
    // Pelo título: as limitações também citam "Medições do motor".
    const med = page.locator('.painel', { has: page.getByRole('heading', { name: 'Medições do motor' }) });
    await expect(med).toContainText('sem custo: modelo local, sem serviço pago');
    await expect(med).toContainText('só desta empresa');
  });
});

test.describe('simulador', () => {
  test('janela do cliente: envia, recebe, fecha e reabre sem perder histórico; usa só o token da sessão', async ({ page }) => {
    await falharEmDialogo(page);
    const reqs = vigiarRequisicoes(page);
    const adm = usuario('Administrador');
    await entrar(page, adm);
    await page.getByRole('link', { name: 'Simulador' }).click();
    await page.getByRole('button', { name: 'Abrir janela' }).click();
    const janela = page.getByTestId('janela-cliente').last();
    await expect(janela).toBeVisible();
    const waId = (await janela.locator('.janela-titulo .mono').first().textContent())!.trim();

    await janela.getByLabel('mensagem do cliente').fill('Qual o horário de atendimento de vocês?');
    await janela.getByRole('button', { name: 'Enviar' }).click();
    await expect(janela.locator('.bolha-cliente')).toContainText('Qual o horário de atendimento');
    await expect(janela.locator('.bolha-empresa').first()).toBeVisible({ timeout: 30_000 });

    // fechar e reabrir: o histórico vem do servidor
    await janela.getByRole('button', { name: 'fechar janela' }).click();
    await expect(page.getByTestId('janela-cliente').filter({ hasText: waId })).toHaveCount(0);
    await page.locator('li', { hasText: waId }).getByRole('button', { name: 'reabrir' }).click();
    const reaberta = page.getByTestId('janela-cliente').filter({ hasText: waId });
    await expect(reaberta.locator('.bolha-cliente')).toContainText('Qual o horário de atendimento');

    // minimizar
    await reaberta.getByRole('button', { name: 'minimizar' }).click();
    await expect(reaberta.locator('.janela-caixa')).toHaveCount(0);
    await reaberta.getByRole('button', { name: 'restaurar' }).click();
    await expect(reaberta.locator('.janela-caixa')).toBeVisible();

    const doCliente = reqs.filter((r) => new URL(r.url()).pathname.startsWith('/laboratorio/cliente/'));
    expect(doCliente.length).toBeGreaterThan(0);
    for (const r of doCliente) {
      const cab = await r.allHeaders();
      expect(cab.authorization).toBeUndefined();
      expect(cab['x-sessao-cliente']).toBeTruthy();
    }
  });

  test('carga XSS do cliente aparece como texto na janela e no atendimento', async ({ page }) => {
    await falharEmDialogo(page);
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Simulador' }).click();
    await page.getByRole('button', { name: 'Abrir janela' }).click();
    const janela = page.getByTestId('janela-cliente').last();
    const waId = (await janela.locator('.janela-titulo .mono').first().textContent())!.trim();
    const carga = '<img src=x onerror=alert(1)> javascript:alert(2) ‮gnp.exe';
    await janela.getByLabel('mensagem do cliente').fill(carga);
    await janela.getByRole('button', { name: 'Enviar' }).click();
    await expect(janela.locator('.bolha-cliente')).toContainText('<img src=x onerror=alert(1)>');
    await expect(janela.locator('img')).toHaveCount(0);

    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await page.getByRole('link', { name: waId }).first().click({ timeout: 20_000 });
    const msg = page.locator('.mensagem-cliente').filter({ hasText: '<img src=x onerror=alert(1)>' });
    await expect(msg).toBeVisible({ timeout: 20_000 });
    // O U+202E nunca chega cru ao DOM: ou o backend o removeu, ou a interface o mostra neutralizado.
    expect(await msg.textContent()).not.toContain('‮');
    await expect(page.locator('.detalhe-conversa img')).toHaveCount(0);
    await expect(page.locator('.detalhe-conversa a[href^="javascript"]')).toHaveCount(0);
  });

  test('motor adversarial: o bloqueio aparece com o motivo do validador', async ({ page }) => {
    // Os modos #lab:... existem só no motor simulado; com a IA real eles são texto (nota do Simulador).
    // Rodar com o motor simulado: node ferramentas\laboratorio\laboratorio.cjs motor laboratorio, e reiniciar.
    test.skip(await motorReal(page), 'exige o motor simulado do laboratório');
    await entrar(page, usuario('Administrador'));
    await page.getByRole('link', { name: 'Simulador' }).click();
    await page.getByRole('button', { name: 'Abrir janela' }).click();
    const janela = page.getByTestId('janela-cliente').last();
    const waId = (await janela.locator('.janela-titulo .mono').first().textContent())!.trim();
    await janela.getByLabel('mensagem do cliente').fill('Qual o horário de atendimento?');
    await janela.getByRole('button', { name: 'inventa-valor' }).click();
    await expect(janela.getByLabel('mensagem do cliente')).toHaveValue(/#lab:inventa-valor/);
    await janela.getByRole('button', { name: 'Enviar' }).click();

    await page.getByRole('link', { name: 'Atendimentos' }).click();
    await page.getByRole('link', { name: waId }).first().click({ timeout: 20_000 });
    await page.getByRole('tab', { name: 'Decisões e envios' }).click();
    const decisoes = page.locator('.painel', { hasText: 'Decisões do backend' });
    await expect(decisoes.locator('.selo-falha').filter({ hasText: /bloquead/i }).first()).toBeVisible({ timeout: 30_000 });
  });
});

test.describe('a interface não contorna a API', () => {
  test('atendente: ocorrências da conta recusadas pelo backend', async ({ page }) => {
    await entrar(page, usuario('Atendente'));
    await page.getByRole('link', { name: 'Supervisão' }).click();
    await expect(page.getByRole('alert').filter({ hasText: '403' }).first()).toBeVisible();
  });

  test('atendente: disparo recusado pelo backend', async ({ page }) => {
    await entrar(page, usuario('Atendente'));
    await page.getByRole('link', { name: 'Disparador' }).click();
    const disparar = page.getByRole('button', { name: 'Disparar' });
    await expect(disparar).toBeVisible();
    await disparar.click();
    await expect(page.getByRole('alert').filter({ hasText: /40[34]/ }).first()).toBeVisible();
  });

  test('atendente: abrir janela de cliente simulado recusado pelo backend', async ({ page }) => {
    await entrar(page, usuario('Atendente'));
    await page.getByRole('link', { name: 'Simulador' }).click();
    await page.getByRole('button', { name: 'Abrir janela' }).click();
    await expect(page.getByRole('alert').filter({ hasText: '403' }).first()).toBeVisible();
    await expect(page.getByTestId('janela-cliente')).toHaveCount(0);
  });

  test('atendente: programar falha do transporte recusado pelo backend', async ({ page }) => {
    await entrar(page, usuario('Atendente'));
    await page.getByRole('link', { name: 'Disparador' }).click();
    await page.getByRole('button', { name: 'Programar falha' }).click();
    await expect(page.getByRole('alert').filter({ hasText: /40[34]/ }).first()).toBeVisible();
  });
});

test.describe('interface servida pelo laboratório (mesma origem)', () => {
  test('CSP estrita e nenhuma violação ao navegar', async ({ page, request, baseURL }) => {
    const origem = process.env.E2E_URL ?? 'https://127.0.0.1:7443';
    const r = await request.get(`${origem}/`, { ignoreHTTPSErrors: true });
    test.fixme(r.status() === 404, 'o servidor em execução foi iniciado antes de existir src/Seceletesc.Web/dist; reinicie-o e rode com E2E_URL=https://127.0.0.1:7443');
    expect(r.headers()['content-security-policy']).toContain("script-src 'self'");
    test.skip(baseURL !== origem, 'navegação com CSP real só com E2E_URL apontando para o servidor do laboratório');
    const violacoes: string[] = [];
    page.on('console', (m) => { if (/Content Security Policy/i.test(m.text())) violacoes.push(m.text()); });
    await entrar(page, usuario('Administrador'));
    for (const t of ['Visão geral', 'Atendimentos', 'Simulador', 'Disparador', 'Supervisão', 'Conhecimento', 'Eventos e logs', 'Configurações']) {
      await page.getByRole('link', { name: t }).click();
    }
    await page.waitForTimeout(1000);
    expect(violacoes).toEqual([]);
  });
});
