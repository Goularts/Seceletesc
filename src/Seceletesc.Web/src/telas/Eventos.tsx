import { useMemo, useState } from 'react';
import { Painel } from '../componentes/base';
import { FeedAvisos } from '../componentes/FeedAvisos';
import { useTempoReal } from '../tempo-real/TempoReal';

/** Feed do hub nesta sessão, com filtros. Cada aviso só diz "mudou"; o link abre o item pela API. */
export function Eventos() {
  const { avisos, estado, motivo } = useTempoReal();
  const [tipo, setTipo] = useState('');
  const [busca, setBusca] = useState('');
  const [soComConversa, setSoComConversa] = useState(false);
  const tipos = useMemo(() => [...new Set(avisos.map((a) => a.tipo))].sort(), [avisos]);
  const filtrados = useMemo(() => avisos.filter((a) =>
    (!tipo || a.tipo === tipo)
    && (!busca || a.evento.toLowerCase().includes(busca.toLowerCase()) || (a.conversaId ?? '').startsWith(busca.toLowerCase()))
    && (!soComConversa || a.conversaId)), [avisos, tipo, busca, soComConversa]);

  return (
    <Painel
      titulo={`Eventos e logs (${filtrados.length}/${avisos.length})`}
      acoes={
        <div className="filtros">
          <select aria-label="tipo" value={tipo} onChange={(e) => setTipo(e.target.value)}>
            <option value="">todos os tipos</option>
            {tipos.map((t) => <option key={t} value={t}>{t}</option>)}
          </select>
          <input type="search" placeholder="evento ou id da conversa" value={busca} onChange={(e) => setBusca(e.target.value)} />
          <label className="inline"><input type="checkbox" checked={soComConversa} onChange={(e) => setSoComConversa(e.target.checked)} /> só com conversa</label>
        </div>
      }
    >
      <p className="nota">Conexão: {estado}{motivo ? ` (${motivo})` : ''}. Mantidos os últimos 500 avisos desta aba; nada é gravado.</p>
      <FeedAvisos avisos={filtrados} />
    </Painel>
  );
}
