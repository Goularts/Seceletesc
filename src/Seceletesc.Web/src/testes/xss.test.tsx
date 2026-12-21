import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import { TextoExterno } from '../componentes/base';
import { Mensagens } from '../telas/Atendimentos';
import { JanelaCliente } from '../componentes/JanelaCliente';
import type { MensagemConversa } from '../api/tipos';
import { vi } from 'vitest';

const CARGAS = [
  '<img src=x onerror=alert(1)>',
  '<script>alert(1)</script>',
  'javascript:alert(document.cookie)',
  '<a href="javascript:alert(1)">clique</a>',
  '<svg onload=alert(1)>',
  '"><iframe src="https://exemplo.invalido"></iframe>',
  'https://phishing.exemplo.invalido/login',
  '{{constructor.constructor("alert(1)")()}}',
];

function semElementosAtivos(c: HTMLElement) {
  expect(c.querySelector('img, script, iframe, svg, object, embed')).toBeNull();
  expect(c.querySelector('a[href^="javascript"], a[href^="http"]')).toBeNull();
  expect(c.querySelector('[onerror], [onload]')).toBeNull();
}

describe('XSS: texto do cliente só como texto', () => {
  it.each(CARGAS)('TextoExterno renderiza %s literalmente', (carga) => {
    const { container } = render(<TextoExterno texto={carga} origem="cliente" />);
    semElementosAtivos(container);
    expect(container.textContent).toBe(carga);
  });

  it('mensagens da conversa: cliente separado do sistema e sem HTML ativo', () => {
    const msgs: MensagemConversa[] = CARGAS.map((t, i) => ({
      direcao: i % 2 === 0 ? 'entrada' : 'saida', texto: t, ocorridaEm: '2026-12-03T10:00:00Z', foraDeOperacao: false,
      id: `00000000-0000-4000-8000-00000000000${i}`, vistaPor: null, vistaEm: null,
    }));
    const { container } = render(<Mensagens mensagens={msgs} />);
    semElementosAtivos(container);
    const cliente = container.querySelectorAll('[data-origem="cliente"]');
    const sistema = container.querySelectorAll('[data-origem="sistema"]');
    expect(cliente.length).toBe(4);
    expect(sistema.length).toBe(4);
    expect(screen.getAllByText(/CLIENTE · texto não confiável/).length).toBe(4);
    for (const c of CARGAS) expect(container.textContent).toContain(c);
  });

  it('caracteres bidi do cliente aparecem neutralizados', () => {
    const { container } = render(<TextoExterno texto={'pague ‮adc.exe‬ agora'} origem="cliente" />);
    expect(container.textContent).toBe('pague [U+202E]adc.exe[U+202C] agora');
  });

  it('janela do cliente simulado também mostra a carga como texto', async () => {
    const fetchMock = vi.fn(async () => new Response(JSON.stringify({
      versao: 1, numero: 'lab-1', waId: '550001234567',
      itens: CARGAS.map((t, i) => ({ id: `w${i}`, direcao: i % 2 ? 'empresa' : 'cliente', texto: t, em: '2026-12-03T10:00:00Z', status: i % 2 ? 'entregue' : null })),
    }), { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);
    const { container, findByText } = render(
      <JanelaCliente
        janela={{ local: 'a', token: 'tok', numero: 'lab-1', waId: '550001234567', expiraEm: '', x: 0, y: 0, z: 1, minimizada: false, fechada: false }}
        modos={[]} aoMudar={() => {}} aoFechar={() => {}} aoEncerrar={() => {}} aoFrente={() => {}}
      />,
    );
    await findByText(CARGAS[0]);
    semElementosAtivos(container);
    vi.unstubAllGlobals();
  });
});
