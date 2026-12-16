import { useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import type { ResumoConversa } from '../api/tipos';
import { hrefRota } from '../util/rotas';
import { aguardaSemTransferencia, situacaoDoCartao, tempoDesde } from '../util/quadro';
import { curto, hora } from '../util/texto';
import { Estado, Selo, TextoExterno } from './base';

/**
 * Componentes comuns aos quadros de Atendimentos e Supervisão (QA Lote 02). Só exibem o que a listagem da API
 * devolve: na linha oculta do atendente (decisão 53), o telefone já vem parcialmente oculto e sem apelido.
 * Não há arrastar entre colunas: mudar de estado é sempre uma ação que a API decide.
 */

export function ColunaQuadro({ titulo, cor, quantidade, vazio, children, className, rotulo }: {
  titulo: ReactNode; cor: 'ok' | 'atencao' | 'humano' | 'sinal' | 'falha' | 'neutro'; quantidade?: number | null;
  vazio?: string; children: ReactNode; className?: string; rotulo?: string;
}) {
  const semItens = quantidade === 0;
  return (
    <section className={`coluna-quadro coluna-${cor}${semItens ? ' coluna-vazia' : ''} ${className ?? ''}`} aria-label={rotulo}>
      <header className="coluna-cabecalho">
        <h2>{titulo}</h2>
        {typeof quantidade === 'number' && <Selo cor={cor}>{quantidade}</Selo>}
      </header>
      <div className="coluna-corpo">{semItens && vazio ? <p className="vazio-discreto">{vazio}</p> : children}</div>
    </section>
  );
}

/** Espera desde a primeira mensagem pendente (calculada pelo backend); sem pendência, a última mensagem do cliente. */
export function EsperaConversa({ c }: { c: ResumoConversa }) {
  const espera = tempoDesde(c.pendenteDesde);
  if (espera) {
    return <span className="cartao-espera" title={`primeira mensagem pendente às ${hora(c.pendenteDesde)}`}>aguardando há {espera}</span>;
  }
  return <span className="nota">sem pendência · última do cliente {hora(c.ultimaMensagemClienteEm)}</span>;
}

export function CartaoConversa({ c, selecionado, acao, mostrarEstado }: { c: ResumoConversa; selecionado?: boolean; acao?: ReactNode; mostrarEstado?: boolean }) {
  const href = hrefRota('atendimentos', c.id);
  const situacao = situacaoDoCartao(c);
  const semTransferencia = aguardaSemTransferencia(c);
  return (
    <article className={`cartao${selecionado ? ' cartao-selecionado' : ''}`} data-testid="cartao-conversa" aria-current={selecionado ? 'true' : undefined}>
      <header className="cartao-topo">
        <a className="cartao-titulo" href={href}>
          {c.apelidoCliente ? <TextoExterno texto={c.apelidoCliente} /> : <span className="nota">sem apelido</span>}
        </a>
        {(mostrarEstado || semTransferencia) && <Estado estado={c.estado} />}
        {c.naFila && <Selo cor="atencao">fila</Selo>}
      </header>
      {situacao && <p className={`cartao-situacao situacao-${situacao.cor}`} data-testid="situacao-pendencia">{situacao.texto}</p>}
      {semTransferencia && <p className="nota">sem transferência: a conversa continua no estado automático, mas ninguém da IA vai respondê-la</p>}
      <dl className="cartao-campos">
        <dt>Número</dt><dd className="mono"><a href={href}><TextoExterno texto={c.waIdCliente} /></a></dd>
        <dt>ID controle</dt><dd className="mono"><TextoExterno texto={c.numeroEmpresa ?? '—'} /></dd>
        <dt>Atribuída a</dt><dd className="mono">{c.atribuidaA ? curto(c.atribuidaA) : '—'}</dd>
      </dl>
      <EsperaConversa c={c} />
      <div className="cartao-selos">
        {c.temSinalPendente && <Selo cor="sinal">{c.sinaisPendentes} sinal</Selo>}
        {c.temMensagemForaDeOperacao && <Selo cor="sinal">fora de operação</Selo>}
        {c.temEnvioCanceladoNumeroInativo && <Selo cor="sinal">cancelada (inativo)</Selo>}
        {c.temEnvioCanceladoNaReativacao && <Selo cor="sinal">cancelada (reativação)</Selo>}
        {c.marcadaRetomadaHumana && !c.retomadaEncerradaEm && <Selo cor="humano">retomada pelo celular</Selo>}
        {!c.dentroDaJanela24h && <Selo cor="neutro">fora da janela 24 h</Selo>}
      </div>
      {acao && <div className="cartao-acao">{acao}</div>}
    </article>
  );
}

/**
 * Altura útil abaixo do elemento: da posição dele até o fim da janela, descontando a margem. Recalculada no
 * redimensionamento. Nulo antes da primeira medida.
 */
export function useAlturaUtil<T extends HTMLElement>(margem = 14) {
  const ref = useRef<T | null>(null);
  const [altura, setAltura] = useState<number | null>(null);
  useLayoutEffect(() => {
    const medir = () => {
      const el = ref.current;
      if (!el) return;
      const topo = el.getBoundingClientRect().top + window.scrollY;
      setAltura(Math.floor(window.innerHeight - topo - margem));
    };
    medir();
    window.addEventListener('resize', medir);
    return () => window.removeEventListener('resize', medir);
  }, [margem]);
  return { ref, altura };
}
