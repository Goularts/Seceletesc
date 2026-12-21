import { describe, expect, it } from 'vitest';
import { render } from '@testing-library/react';
import { CartaoIndicador } from '../telas/VisaoGeral';

describe('indicadores', () => {
  it('indisponível aparece como indisponível com o motivo, nunca zero', () => {
    const { container } = render(<CartaoIndicador ind={{ id: 'custo', nome: 'Custo', valor: null, unidade: 'R$', definicao: 'custo do provedor', disponivel: false, motivo: 'motor simulado' }} />);
    expect(container.textContent).toContain('indisponível');
    expect(container.textContent).toContain('motor simulado');
    expect(container.textContent).not.toMatch(/\b0\b/);
  });

  it('disponivel=false com valor numérico continua indisponível', () => {
    const { container } = render(<CartaoIndicador ind={{ id: 'x', nome: 'X', valor: 0, unidade: '', definicao: 'd', disponivel: false }} />);
    expect(container.textContent).toContain('indisponível');
    expect(container.querySelector('.indicador-valor')?.textContent).not.toContain('0');
  });

  it('disponível mostra valor e a definição como dica', () => {
    const { container } = render(<CartaoIndicador ind={{ id: 't', nome: 'Transferências', valor: 12, unidade: 'conversas', definicao: 'conversas com transferência iniciada na janela', disponivel: true }} />);
    expect(container.textContent).toContain('12');
    expect(container.querySelector('[title="conversas com transferência iniciada na janela"]')).not.toBeNull();
  });
});
