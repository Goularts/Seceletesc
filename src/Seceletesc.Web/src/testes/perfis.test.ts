import { describe, expect, it, vi } from 'vitest';
import { listarPerfis, perfilAtivo, removerPerfil, salvarPerfil } from '../util/perfis';

const P = { usuario: '383bc098-6125-4625-94a2-e9bcd03389ba', empresa: '88768ce4-784a-494b-bd1f-bb378f4c0c5a', papel: 'Administrador', nome: 'Adm', chave: 'k' };

describe('perfis', () => {
  it('ficam só no sessionStorage, nunca no localStorage', () => {
    const setLocal = vi.spyOn(Storage.prototype, 'setItem');
    salvarPerfil(P);
    for (const call of setLocal.mock.instances) expect(call).toBe(sessionStorage);
    expect(localStorage.length).toBe(0);
    expect(perfilAtivo()?.usuario).toBe(P.usuario);
  });

  it('alternar e remover perfis', () => {
    salvarPerfil(P);
    salvarPerfil({ ...P, usuario: '5ede55b9-4307-4bbb-942b-060b0063b8cb', papel: 'Atendente' });
    expect(listarPerfis()).toHaveLength(2);
    expect(perfilAtivo()?.papel).toBe('Atendente');
    removerPerfil('5ede55b9-4307-4bbb-942b-060b0063b8cb');
    expect(listarPerfis()).toHaveLength(1);
    expect(perfilAtivo()).toBeNull();
  });

  it('descarta registros adulterados', () => {
    sessionStorage.setItem('seceletesc.lab.perfis', JSON.stringify([{ usuario: '../x', empresa: 'y', papel: 'A', nome: 'n', chave: 'k' }]));
    expect(listarPerfis()).toEqual([]);
  });
});
