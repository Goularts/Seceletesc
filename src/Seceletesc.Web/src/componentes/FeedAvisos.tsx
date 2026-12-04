import type { AvisoRecebido } from '../tempo-real/avisos';
import { descreverEvento } from '../tempo-real/avisos';
import { hrefRota } from '../util/rotas';
import { curto, ehGuid, hora } from '../util/texto';
import { Vazio } from './base';

const COR: Record<string, string> = { conversa: 'ok', fila: 'atencao', conta: 'sinal', conhecimento: 'humano', execucao: 'neutro' };

/** Lista de avisos do hub. O aviso só diz "mudou"; o link abre o item pela API autorizada. */
export function FeedAvisos({ avisos, limite }: { avisos: AvisoRecebido[]; limite?: number }) {
  const lista = limite ? avisos.slice(0, limite) : avisos;
  if (lista.length === 0) return <Vazio>Nenhum aviso recebido nesta sessão.</Vazio>;
  return (
    <ol className="feed">
      {lista.map((a) => {
        const falha = a.evento.includes('bloque') || a.evento.includes('falh');
        return (
          <li key={a.seq} className={`feed-item feed-${falha ? 'falha' : (COR[a.tipo] ?? 'neutro')}`}>
            <span className="mono feed-hora">{hora(a.em)}</span>
            <span className="feed-tipo">{a.tipo}</span>
            <span className="feed-evento" title={a.evento}>{descreverEvento(a.evento)}</span>
            {a.conversaId && ehGuid(a.conversaId)
              ? <a className="mono" href={hrefRota('atendimentos', a.conversaId)}>{curto(a.conversaId)}</a>
              : <span className="mono feed-sem-id">—</span>}
          </li>
        );
      })}
    </ol>
  );
}
