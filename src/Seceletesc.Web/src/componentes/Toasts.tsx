import { useTempoReal } from '../tempo-real/TempoReal';
import { descreverEvento, destinoDoGrupo } from '../tempo-real/avisos';
import { navegar } from '../util/rotas';
import { curto } from '../util/texto';

const COR: Record<string, string> = { conversa: 'ok', fila: 'atencao', conta: 'sinal', conhecimento: 'humano', execucao: 'neutro' };

/** Notificações derivadas dos avisos do hub, já agrupadas por conversa e tipo (3 s). Cada uma leva ao item. */
export function Toasts() {
  const { toasts, fecharToast } = useTempoReal();
  if (toasts.length === 0) return null;
  return (
    <div className="toasts" aria-live="polite">
      {toasts.map((t) => {
        const eventos = t.eventos.map(descreverEvento);
        const bloqueio = t.eventos.some((e) => e.includes('bloque') || e.includes('falh'));
        return (
          <div key={t.id} className={`toast toast-${bloqueio ? 'falha' : (COR[t.tipo] ?? 'neutro')}`}>
            <button
              type="button"
              className="toast-corpo"
              onClick={() => {
                const d = destinoDoGrupo(t);
                navegar(d.tela, d.id);
                fecharToast(t.id);
              }}
            >
              <span className="toast-tipo">{t.tipo}{t.conversaId ? <> · <span className="mono">{curto(t.conversaId)}</span></> : null}</span>
              <span>{eventos.join(', ')}{t.total > 1 ? ` (${t.total})` : ''}</span>
            </button>
            <button type="button" className="toast-fechar" aria-label="fechar notificação" onClick={() => fecharToast(t.id)}>×</button>
          </div>
        );
      })}
    </div>
  );
}
