import { useCallback, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import type { Execucao, LimitesDisparo, PedidoFalha } from '../api/tipos';
import { Carregado, Mono, Painel, ResultadoAcao, Selo, TextoExterno, Vazio, useAcao } from '../componentes/base';
import { dataHora } from '../util/texto';

const COR_SITUACAO: Record<string, 'ok' | 'atencao' | 'falha' | 'neutro' | 'humano'> = {
  agendada: 'neutro', rodando: 'ok', pausada: 'atencao', concluida: 'humano', interrompida: 'falha',
};

/** Disparador de cenários. Os limites são do servidor; a interface só mostra e repassa as recusas (400, 403, 409). */
export function Disparador() {
  const { api } = useApp();
  const cenarios = useRecurso(useCallback(() => api.cenarios(), [api]));
  const limites = useRecurso(useCallback(() => api.limites(), [api]));
  const execucoes = useRecurso(useCallback(() => api.execucoes(), [api]), 2000);
  const numeros = useRecurso(useCallback(() => api.numeros(), [api]));

  return (
    <div className="grade-disparador">
      <Painel titulo="Novo disparo (só administrador; o backend confere)">
        <Carregado res={cenarios.res}>
          {(cs) => (
            <FormularioDisparo
              cenarios={cs}
              limites={limites.dados}
              numeros={numeros.dados?.map((n) => n.numero) ?? []}
              aoDisparar={execucoes.reler}
            />
          )}
        </Carregado>
        {limites.res && !limites.res.ok && <p className="nota">limites: <TextoExterno texto={limites.res.mensagem} /></p>}
      </Painel>
      <Painel titulo="Execuções">
        <Carregado res={execucoes.res}>
          {(es) => es.length === 0 ? <Vazio>Nenhuma execução.</Vazio> : (
            <ul className="execucoes">
              {es.map((e) => <LinhaExecucao key={e.id} e={e} aoMudar={execucoes.reler} />)}
            </ul>
          )}
        </Carregado>
      </Painel>
      <Painel titulo="Falhas programadas no transporte (só administrador)">
        <FormularioFalha numeros={numeros.dados?.map((n) => n.numero) ?? []} />
      </Painel>
    </div>
  );
}

function FormularioDisparo({ cenarios, limites, numeros, aoDisparar }: {
  cenarios: { id: string; nome: string; descricao: string }[]; limites?: LimitesDisparo; numeros: string[]; aoDisparar: () => void;
}) {
  const { api } = useApp();
  const [cenario, setCenario] = useState('');
  const [escolhidos, setEscolhidos] = useState<string[]>([]);
  const [clientes, setClientes] = useState(5);
  const [mensagensPorCliente, setMensagens] = useState(2);
  const [intervaloMs, setIntervalo] = useState(500);
  const [semente, setSemente] = useState(() => Math.floor(Math.random() * 1_000_000));
  const [duracaoMaximaS, setDuracao] = useState(120);
  const disparar = useAcao(useCallback(() => api.disparar({
    cenario: cenario || cenarios[0]?.id || '',
    numeros: escolhidos.length ? escolhidos : numeros.slice(0, 1),
    clientes, mensagensPorCliente, intervaloMs, semente, duracaoMaximaS,
  }), [api, cenario, cenarios, escolhidos, numeros, clientes, mensagensPorCliente, intervaloMs, semente, duracaoMaximaS]), aoDisparar);

  const sel = cenarios.find((c) => c.id === (cenario || cenarios[0]?.id));
  const total = clientes * mensagensPorCliente;

  return (
    <form className="formulario" onSubmit={(e) => { e.preventDefault(); void disparar.rodar(); }}>
      <label>Cenário
        <select value={cenario || cenarios[0]?.id || ''} onChange={(e) => setCenario(e.target.value)}>
          {cenarios.map((c) => <option key={c.id} value={c.id}>{c.nome}</option>)}
        </select>
      </label>
      {sel && <p className="nota"><TextoExterno texto={sel.descricao} /></p>}
      <fieldset>
        <legend>IDs controle {limites && <span className="nota">(até {limites.numeros})</span>}</legend>
        {numeros.length === 0 ? <Vazio>Nenhum ID controle disponível.</Vazio> : numeros.map((n) => (
          <label key={n} className="inline">
            <input type="checkbox" checked={escolhidos.includes(n)} onChange={(e) => setEscolhidos((xs) => (e.target.checked ? [...xs, n] : xs.filter((x) => x !== n)))} />
            <Mono>{n}</Mono>
          </label>
        ))}
      </fieldset>
      <div className="campos-numericos">
        <Campo rotulo="clientes" valor={clientes} limite={limites?.clientes} aoMudar={setClientes} />
        <Campo rotulo="mensagens por cliente" valor={mensagensPorCliente} aoMudar={setMensagens} />
        <Campo rotulo="intervalo (ms)" valor={intervaloMs} aoMudar={setIntervalo} />
        <Campo rotulo="duração máxima (s)" valor={duracaoMaximaS} limite={limites?.duracaoMaximaS} aoMudar={setDuracao} />
        <Campo rotulo="semente" valor={semente} aoMudar={setSemente} />
      </div>
      <p className="nota">
        total de mensagens: <Mono>{total}</Mono>{limites && <> (limite do servidor: <Mono>{limites.mensagens}</Mono>; simultâneos: <Mono>{limites.simultaneos}</Mono>{limites.intervaloMinimoMs !== undefined && <>; intervalo mínimo: <Mono>{limites.intervaloMinimoMs} ms</Mono></>})</>}.
        Pedidos acima do limite são recusados pelo servidor.
      </p>
      <button type="submit" disabled={disparar.ocupado || cenarios.length === 0}>Disparar</button>
      <ResultadoAcao res={disparar.res} okTexto="execução aceita pelo backend" />
    </form>
  );
}

function Campo({ rotulo, valor, limite, aoMudar }: { rotulo: string; valor: number; limite?: number; aoMudar: (n: number) => void }) {
  return (
    <label>{rotulo}{limite !== undefined && <span className="nota"> (até {limite})</span>}
      <input type="number" className="mono" value={valor} min={0} onChange={(e) => aoMudar(Math.max(0, Math.trunc(Number(e.target.value) || 0)))} />
    </label>
  );
}

function LinhaExecucao({ e, aoMudar }: { e: Execucao; aoMudar: () => void }) {
  const { api } = useApp();
  const controlar = useAcao(useCallback((a: 'pausar' | 'retomar' | 'interromper') => api.controlarExecucao(e.id, a), [api, e.id]), aoMudar);
  const pct = e.total > 0 ? Math.min(100, Math.round((e.enviadas / e.total) * 100)) : 0;
  return (
    <li className="execucao">
      <div className="execucao-topo">
        <Selo cor={COR_SITUACAO[e.situacao] ?? 'neutro'}><TextoExterno texto={e.situacao} /></Selo>
        <TextoExterno texto={e.cenario} />
        <Mono><TextoExterno texto={e.id} /></Mono>
        <span className="nota">semente <Mono>{e.semente ?? e.parametros?.semente ?? '—'}</Mono></span>
        {e.parametros && <span className="nota">clientes <Mono>{e.parametros.clientes ?? '—'}</Mono> · IDs controle <Mono>{e.parametros.numeros?.length ?? '—'}</Mono></span>}
      </div>
      <progress max={100} value={pct} aria-label="progresso" />
      <div className="execucao-numeros">
        <span>enviadas <Mono>{e.enviadas}/{e.total}</Mono></span>
        <span>respondidas <Mono>{e.respondidas}</Mono></span>
        <span className={e.erros > 0 ? 'texto-falha' : ''}>erros <Mono>{e.erros}</Mono></span>
        <span className="nota">{dataHora(e.inicio)} → {dataHora(e.fim)}</span>
      </div>
      <div className="linha-botoes">
        <button type="button" className="secundario" disabled={controlar.ocupado} onClick={() => void controlar.rodar('pausar')}>pausar</button>
        <button type="button" className="secundario" disabled={controlar.ocupado} onClick={() => void controlar.rodar('retomar')}>retomar</button>
        <button type="button" className="secundario" disabled={controlar.ocupado} onClick={() => void controlar.rodar('interromper')}>interromper</button>
      </div>
      {e.observacao && <p className="nota"><TextoExterno texto={e.observacao} /></p>}
      <ResultadoAcao res={controlar.res} />
    </li>
  );
}

const TIPOS_FALHA: PedidoFalha['tipo'][] = ['codigo-meta', 'conexao-recusada', 'excecao', 'falha-entrega'];

function FormularioFalha({ numeros }: { numeros: string[] }) {
  const { api } = useApp();
  const [numero, setNumero] = useState('');
  const [tipo, setTipo] = useState<PedidoFalha['tipo']>('codigo-meta');
  const [codigoMeta, setCodigo] = useState(131000);
  const [quantidade, setQuantidade] = useState(1);
  const programar = useAcao(useCallback(() => api.programarFalha({
    numero: numero || numeros[0] || '', tipo, quantidade, ...(tipo === 'codigo-meta' ? { codigoMeta } : {}),
  }), [api, numero, numeros, tipo, quantidade, codigoMeta]));

  return (
    <form className="formulario" onSubmit={(e) => { e.preventDefault(); void programar.rodar(); }}>
      <label>ID controle
        <select value={numero || numeros[0] || ''} onChange={(e) => setNumero(e.target.value)}>
          {numeros.map((n) => <option key={n} value={n}>{n}</option>)}
        </select>
      </label>
      <label>Tipo
        <select value={tipo} onChange={(e) => setTipo(e.target.value as PedidoFalha['tipo'])}>
          {TIPOS_FALHA.map((t) => <option key={t} value={t}>{t}</option>)}
        </select>
      </label>
      {tipo === 'codigo-meta' && <Campo rotulo="código da Meta" valor={codigoMeta} aoMudar={setCodigo} />}
      <Campo rotulo="quantidade (1 a 20)" valor={quantidade} aoMudar={setQuantidade} />
      <button type="submit" disabled={programar.ocupado || numeros.length === 0}>Programar falha</button>
      <ResultadoAcao res={programar.res} okTexto="falha programada pelo backend" />
    </form>
  );
}
