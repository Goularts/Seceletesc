import js from '@eslint/js';
import globals from 'globals';
import tseslint from 'typescript-eslint';
import reactHooks from 'eslint-plugin-react-hooks';

// Regras de segurança da interface (plano F5, seção 3, "Interface (XSS e engano)"):
// nada de HTML cru, eval, console (a chave nunca vai a log) nem localStorage (a chave fica só na sessão).
const seguranca = {
  'no-eval': 'error',
  'no-implied-eval': 'error',
  'no-new-func': 'error',
  'no-script-url': 'error',
  'no-console': 'error',
  'no-restricted-globals': [
    'error',
    { name: 'eval', message: 'eval é proibido.' },
    { name: 'localStorage', message: 'A chave e os perfis ficam só no sessionStorage.' },
  ],
  'no-restricted-properties': [
    'error',
    { object: 'window', property: 'eval', message: 'eval é proibido.' },
    { object: 'window', property: 'localStorage', message: 'Use sessionStorage.' },
    { object: 'document', property: 'write', message: 'document.write é proibido.' },
    { object: 'document', property: 'writeln', message: 'document.writeln é proibido.' },
  ],
  'no-restricted-syntax': [
    'error',
    { selector: "JSXAttribute[name.name='dangerouslySetInnerHTML']", message: 'dangerouslySetInnerHTML é proibido: só texto escapado pelo React.' },
    { selector: "Property[key.name='dangerouslySetInnerHTML']", message: 'dangerouslySetInnerHTML é proibido.' },
    { selector: "AssignmentExpression > MemberExpression.left[property.name=/^(innerHTML|outerHTML)$/]", message: 'innerHTML/outerHTML é proibido.' },
    { selector: "CallExpression[callee.property.name='insertAdjacentHTML']", message: 'insertAdjacentHTML é proibido.' },
    { selector: "CallExpression[callee.property.name='createContextualFragment']", message: 'createContextualFragment é proibido.' },
  ],
};

export default tseslint.config(
  { ignores: ['dist', 'node_modules', 'test-results', 'playwright-report'] },
  {
    files: ['**/*.{ts,tsx,js}'],
    extends: [js.configs.recommended, ...tseslint.configs.recommended],
    languageOptions: { ecmaVersion: 2023, globals: { ...globals.browser, ...globals.node } },
    plugins: { 'react-hooks': reactHooks },
    rules: {
      ...seguranca,
      'react-hooks/rules-of-hooks': 'error',
      'react-hooks/exhaustive-deps': 'warn',
    },
  },
  {
    // Os testes usam cargas maliciosas como texto e conferem que o localStorage fica vazio.
    files: ['src/testes/**', 'e2e/**'],
    rules: {
      'no-script-url': 'off',
      'no-restricted-globals': ['error', { name: 'eval', message: 'eval é proibido.' }],
      'no-restricted-properties': ['error', { object: 'window', property: 'eval', message: 'eval é proibido.' }],
    },
  },
);
