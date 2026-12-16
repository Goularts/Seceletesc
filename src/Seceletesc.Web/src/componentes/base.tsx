import { useCallback, useState, type ReactNode } from 'react';
import type { Resultado } from '../api/http';
import { neutralizarTexto } from '../util/texto';

/**
 * Texto que veio de fora (cliente, motor, API): só texto escapado pelo React, sem linkificar, com bidi e controles
 * neutralizados. `origem="cliente"` marca visualmente que é conteúdo do cliente (não confiável).
 */
export function TextoExterno({ texto, origem = 'sistema' }: { texto: unknown; origem?: 'cliente' | 'sistema' }) {
  return (
    <span className={origem === 'cliente' ? 'texto-externo texto-cliente' : 'texto-externo'} data-origem={origem}>
      {neutralizarTexto(texto)}
    </span>
  );
}

export function Painel({ titulo, children, acoes, className }: { titulo: ReactNode; children: ReactNode; acoes?: ReactNode; className?: string }) {
  return (
    <section className={`painel ${className ?? ''}`}>
      <header className="painel-cabecalho">
        <h2>{titulo}</h2>
        {acoes && <div className="painel-acoes">{acoes}</div>}
      </header>
      <div className="painel-corpo">{children}</div>
    </section>
  );
}

/** Recusa ou indisponibilidade, exatamente como o backend respondeu. */
export function Recusa({ res }: { res: Resultado<unknown> | null | undefined }) {
  if (!res || res.ok) return null;
  return (
    <div className={res.indisponivel ? 'aviso-indisponivel' : 'aviso-recusa'} role="alert">
      <TextoExterno texto={res.mensagem} />
    </div>
  );
}

/** Conteúdo do recurso ou, se a rota recusar ou não existir, a recusa. Nunca inventa um valor. */
export function Carregado<T>({ res, children }: { res: Resultado<T> | null; children: (dados: T) => ReactNode }) {
  if (!res) return <p className="carregando">carregando…</p>;
  if (!res.ok) return <Recusa res={res} />;
  return <>{children(res.dados)}</>;
}

export function Dica({ texto, children }: { texto: string; children: ReactNode }) {
  return (
    <span className="dica" title={neutralizarTexto(texto)} tabIndex={0} data-dica={neutralizarTexto(texto)}>
      {children}
    </span>
  );
}

const CLASSE_ESTADO: Record<string, string> = {
  Automatico: 'ok',
  TransferenciaPendente: 'atencao',
  Humano: 'humano',
};

const NOME_ESTADO: Record<string, string> = {
  Automatico: 'automático',
  TransferenciaPendente: 'transferência pendente',
  Humano: 'controle humano',
};

export function Estado({ estado }: { estado: string }) {
  return <span className={`selo selo-${CLASSE_ESTADO[estado] ?? 'neutro'}`}>{NOME_ESTADO[estado] ?? neutralizarTexto(estado)}</span>;
}

export function Selo({ cor, children }: { cor: 'ok' | 'atencao' | 'falha' | 'humano' | 'sinal' | 'neutro'; children: ReactNode }) {
  return <span className={`selo selo-${cor}`}>{children}</span>;
}

/**
 * Nome do assunto como informação principal e o ID do catálogo separado, com "#" (QA-09). O nome é mostrado como
 * foi gravado (sem cortar palavras); o ID é curto por padrão, com o completo no título.
 */
export function NomeAssunto({ nome, id, idCompleto, semId }: { nome: string; id?: string | null; idCompleto?: boolean; semId?: string }) {
  return (
    <span className="nome-assunto">
      <span className="nome-assunto-nome"><TextoExterno texto={nome} /></span>
      {id
        ? <span className="id-tecnico" title={`#${id}`}>#{idCompleto ? id : id.slice(0, 8)}</span>
        : semId && <span className="id-tecnico">{semId}</span>}
    </span>
  );
}

export function Mono({ children }: { children: ReactNode }) {
  return <span className="mono">{children}</span>;
}

/**
 * Ação que o backend decide. Mostra "aceito pelo backend" ou a recusa (403, 404, 409...) com o detalhe devolvido.
 */
export function useAcao<A extends unknown[]>(executar: (...args: A) => Promise<Resultado<unknown>>, depois?: () => void) {
  const [res, setRes] = useState<Resultado<unknown> | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const rodar = useCallback(async (...args: A) => {
    setOcupado(true);
    try {
      const r = await executar(...args);
      setRes(r);
      if (r.ok) depois?.();
      return r;
    } finally {
      setOcupado(false);
    }
  }, [executar, depois]);
  return { res, ocupado, rodar, limpar: () => setRes(null) };
}

export function ResultadoAcao({ res, okTexto = 'aceito pelo backend' }: { res: Resultado<unknown> | null; okTexto?: string }) {
  if (!res) return null;
  if (res.ok) return <span className="acao-ok" role="status">{okTexto}</span>;
  return <Recusa res={res} />;
}

export function Vazio({ children }: { children: ReactNode }) {
  return <p className="vazio">{children}</p>;
}
