// @vitest-environment node
import { describe, expect, it } from 'vitest';
import { ESLint } from 'eslint';
import { fileURLToPath } from 'node:url';

const raiz = fileURLToPath(new URL('../..', import.meta.url));

async function erros(codigo: string, arquivo = 'src/teste-lint.tsx') {
  const eslint = new ESLint({ cwd: raiz });
  const [r] = await eslint.lintText(codigo, { filePath: `${raiz}/${arquivo}` });
  return r.messages.map((m) => m.message);
}

describe('lint de segurança da interface', () => {
  it('proíbe dangerouslySetInnerHTML', async () => {
    expect((await erros('export const X = () => <div dangerouslySetInnerHTML={{ __html: "a" }} />;')).join()).toMatch(/dangerouslySetInnerHTML/);
  });
  it('proíbe eval e Function', async () => {
    expect((await erros('export const a = eval("1");')).length).toBeGreaterThan(0);
    expect((await erros('export const f = new Function("return 1");')).length).toBeGreaterThan(0);
  });
  it('proíbe innerHTML, console e localStorage', async () => {
    expect((await erros('document.body.innerHTML = "x"; export {};')).join()).toMatch(/innerHTML/);
    expect((await erros('console.log("x"); export {};')).length).toBeGreaterThan(0);
    expect((await erros('localStorage.setItem("a", "b"); export {};')).join()).toMatch(/sessionStorage/);
  });
}, 60_000);
