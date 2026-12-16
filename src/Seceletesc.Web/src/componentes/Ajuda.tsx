import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';

/**
 * Ajuda contextual (QA-16, MEL-079): o `?` abre a explicação ao passar o mouse e a mantém enquanto o mouse estiver no
 * ícone ou na explicação; fecha ao sair dos dois (com uma pequena tolerância para atravessar o espaço entre eles).
 * Teclado: abre no foco, fecha ao perder o foco ou com Esc. Toque: abre e fecha pelo toque. A explicação vai por portal
 * ao `body`, posicionada para não sair da tela nem ser cortada por painéis com rolagem. Só texto fixo da própria tela,
 * renderizado como texto (revisão preventiva, seguranca B5); `useId` para o `aria-describedby`.
 */
export function Ajuda({ rotulo, texto }: { rotulo: string; texto: string }) {
  const id = useId();
  const botao = useRef<HTMLButtonElement>(null);
  const balao = useRef<HTMLSpanElement>(null);
  const timer = useRef<number | null>(null);
  const ultimoPonteiro = useRef<string>('mouse');
  const porPonteiro = useRef(false);
  const [aberta, setAberta] = useState(false);
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null);

  const cancelarFechamento = () => { if (timer.current !== null) { window.clearTimeout(timer.current); timer.current = null; } };
  const abrir = useCallback(() => { cancelarFechamento(); setAberta(true); }, []);
  const fechar = useCallback(() => { cancelarFechamento(); setAberta(false); }, []);
  const fecharDepois = () => { cancelarFechamento(); timer.current = window.setTimeout(() => setAberta(false), 150); };

  useEffect(() => () => cancelarFechamento(), []);

  // Esc fecha de qualquer lugar; toque fora fecha.
  useEffect(() => {
    if (!aberta) return undefined;
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') fechar(); };
    const fora = (e: PointerEvent) => {
      const alvo = e.target as Node;
      if (!botao.current?.contains(alvo) && !balao.current?.contains(alvo)) fechar();
    };
    document.addEventListener('keydown', tecla);
    document.addEventListener('pointerdown', fora);
    return () => { document.removeEventListener('keydown', tecla); document.removeEventListener('pointerdown', fora); };
  }, [aberta, fechar]);

  // Posição: abaixo do ícone, ou acima se não couber; deslocada para dentro das bordas laterais.
  useLayoutEffect(() => {
    if (!aberta) { setPos(null); return undefined; }
    const posicionar = () => {
      const b = botao.current?.getBoundingClientRect();
      const t = balao.current;
      if (!b || !t) return;
      const margem = 8;
      const largura = t.offsetWidth;
      const altura = t.offsetHeight;
      let left = b.left + b.width / 2 - largura / 2;
      left = Math.max(margem, Math.min(left, window.innerWidth - largura - margem));
      let top = b.bottom + 6;
      if (top + altura > window.innerHeight - margem && b.top - 6 - altura >= margem) top = b.top - 6 - altura;
      setPos({ top, left });
    };
    posicionar();
    window.addEventListener('resize', posicionar);
    window.addEventListener('scroll', posicionar, true);
    return () => { window.removeEventListener('resize', posicionar); window.removeEventListener('scroll', posicionar, true); };
  }, [aberta]);

  return (
    <>
      <button
        ref={botao}
        type="button"
        className="botao-ajuda"
        aria-label={`ajuda: ${rotulo}`}
        aria-expanded={aberta}
        aria-describedby={aberta ? id : undefined}
        onPointerDown={(e) => { ultimoPonteiro.current = e.pointerType; porPonteiro.current = true; }}
        onPointerEnter={(e) => { if (e.pointerType === 'mouse') abrir(); }}
        onPointerLeave={(e) => { if (e.pointerType === 'mouse') fecharDepois(); }}
        onFocus={() => { if (!porPonteiro.current) abrir(); }}
        onPointerUp={(e) => { if (e.pointerType === 'mouse') porPonteiro.current = false; }}
        onPointerCancel={() => { porPonteiro.current = false; }}
        onBlur={() => { porPonteiro.current = false; fechar(); }}
        onClick={() => {
          // Toque: alterna. Mouse: o clique não fecha o que o mouse abriu. Teclado (Enter/Espaço): abre.
          const toque = porPonteiro.current && ultimoPonteiro.current !== 'mouse';
          porPonteiro.current = false;
          if (toque) setAberta((a) => !a);
          else abrir();
        }}
        onKeyDown={(e) => { if (e.key === 'Escape') { e.stopPropagation(); fechar(); } }}
      >
        ?
      </button>
      {aberta && createPortal(
        <span
          ref={balao}
          id={id}
          role="tooltip"
          className="ajuda-balao"
          data-testid="ajuda-balao"
          style={pos ? { top: pos.top, left: pos.left } : { top: -9999, left: -9999 }}
          onPointerEnter={(e) => { if (e.pointerType === 'mouse') abrir(); }}
          onPointerLeave={(e) => { if (e.pointerType === 'mouse') fecharDepois(); }}
        >
          {texto}
        </span>,
        document.body,
      )}
    </>
  );
}
