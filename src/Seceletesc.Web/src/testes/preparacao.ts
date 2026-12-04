import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach } from 'vitest';

afterEach(() => {
  cleanup();
  // Testes no ambiente node (lint.test.ts) não têm sessionStorage, salvo em versões do Node que o expõem globalmente.
  if (typeof sessionStorage !== 'undefined') sessionStorage.clear();
});
