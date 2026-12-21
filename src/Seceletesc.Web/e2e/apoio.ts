import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { expect, type Page, type Request } from '@playwright/test';

/** Usuários fictícios do laboratório, lidos do arquivo local em tempo de execução (nunca copiados para o código). */
interface UsuarioLab { empresa: string; tenant: string; id: string; nome: string; papel: string; semente: boolean; chave: string }

const ARQUIVO = fileURLToPath(new URL('../../../.local/laboratorio/usuarios.json', import.meta.url));

export function usuario(papel: 'Administrador' | 'Supervisor' | 'Atendente', empresa = 0): UsuarioLab {
  const todos = JSON.parse(readFileSync(ARQUIVO, 'utf8')) as UsuarioLab[];
  const tenants = [...new Set(todos.map((u) => u.tenant))];
  const u = todos.find((x) => x.papel === papel && !x.semente && x.tenant === tenants[empresa]);
  if (!u) throw new Error(`usuário ${papel} não encontrado no laboratório`);
  return u;
}

/** Registra todas as requisições, para conferir que a chave nunca vai em URL e que o cliente simulado não a usa. */
export function vigiarRequisicoes(page: Page): Request[] {
  const reqs: Request[] = [];
  page.on('request', (r) => reqs.push(r));
  return reqs;
}

export async function entrar(page: Page, u: UsuarioLab) {
  await page.goto('/');
  await page.getByLabel('Chave do usuário fictício').fill(u.chave);
  await page.getByRole('button', { name: 'Entrar' }).click();
  await expect(page.getByTestId('identidade')).toContainText(u.papel);
  await expect(page.getByTestId('identidade')).toContainText(u.tenant);
}

/** Motor em uso no servidor (rota pública do laboratório): os testes do motor simulado não valem com a IA real. */
export async function motorReal(page: Page): Promise<boolean> {
  const r = await page.request.get('/laboratorio/ambiente');
  if (!r.ok()) return false;
  return /Ollama/i.test(String((await r.json()).motor ?? ''));
}

export async function falharEmDialogo(page: Page) {
  page.on('dialog', async (d) => {
    await d.dismiss();
    throw new Error(`diálogo inesperado (possível XSS): ${d.message()}`);
  });
}
