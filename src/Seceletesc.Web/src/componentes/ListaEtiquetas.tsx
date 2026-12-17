import { useState } from 'react';
import type { RegraLista } from '../util/politica';
import { Ajuda } from './Ajuda';
import { TextoExterno } from './base';

/**
 * Lista da política editada como etiquetas (QA Lote 04, QA-17, MEL-080), no padrão da seção Assuntos: entrada para
 * adicionar, clique para ver e editar uma, Ctrl + clique (Command no Mac) ou "Seleção múltipla" para escolher várias
 * (QA-15), remoção com confirmação. É só outra forma de editar o mesmo campo da política: tudo fica no rascunho até
 * publicar, e o backend confere de novo com a mesma regra.
 */
export function ListaEtiquetas({ titulo, ajuda, rotuloEntrada, exemplo, valores, aoMudar, regra, testid }: {
  titulo: string; ajuda: string; rotuloEntrada: string; exemplo: string; valores: string[]; aoMudar: (v: string[]) => void;
  regra: RegraLista; testid: string;
}) {
  const [novo, setNovo] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  const [selecionados, setSelecionados] = useState<string[]>([]);
  const [multipla, setMultipla] = useState(false);
  const [confirmar, setConfirmar] = useState(false);
  const [edicao, setEdicao] = useState('');
  const [erroEdicao, setErroEdicao] = useState<string | null>(null);

  const lista = valores.filter((v) => v.trim() !== '');
  const exibir = (v: string) => (regra.exibir ? regra.exibir(v) : v);
  const ehSel = (v: string) => selecionados.includes(regra.chave(v));
  const existente = (v: string, exceto?: string) =>
    lista.find((x) => regra.chave(x) === regra.chave(v) && (exceto === undefined || regra.chave(x) !== regra.chave(exceto)));

  const clicar = (v: string, acumular: boolean) => {
    const k = regra.chave(v);
    setConfirmar(false);
    setErroEdicao(null);
    if (acumular || multipla) {
      setSelecionados((s) => (s.includes(k) ? s.filter((x) => x !== k) : [...s, k]));
    } else {
      setSelecionados((s) => (s.length === 1 && s[0] === k ? [] : [k]));
      setEdicao(exibir(v));
    }
  };

  const adicionar = () => {
    const n = regra.normalizar(novo);
    const p = regra.problema(n);
    if (p) { setErro(p); return; }
    const ja = existente(n);
    if (ja) {
      setErro(`já está na lista como "${exibir(ja)}": selecionado abaixo`);
      setSelecionados([regra.chave(ja)]);
      setEdicao(exibir(ja));
      return;
    }
    aoMudar([...lista, n]);
    setNovo('');
    setErro(null);
  };

  const um = selecionados.length === 1 ? lista.find((v) => regra.chave(v) === selecionados[0]) : undefined;

  const salvarEdicao = () => {
    if (um === undefined) return;
    const n = regra.normalizar(edicao);
    const p = regra.problema(n);
    if (p) { setErroEdicao(p); return; }
    if (existente(n, um)) { setErroEdicao('já existe outro registro igual nesta lista'); return; }
    aoMudar(lista.map((v) => (v === um ? n : v)));
    setSelecionados([regra.chave(n)]);
    setErroEdicao(null);
  };

  const remover = () => {
    aoMudar(lista.filter((v) => !ehSel(v)));
    setSelecionados([]);
    setConfirmar(false);
  };

  return (
    <section className="grupo-etiquetas lista-etiquetas" aria-label={titulo} data-testid={testid}>
      <div className="titulo-com-ajuda">
        <h3>{titulo}</h3>
        <Ajuda rotulo={titulo} texto={ajuda} />
        <span className="nota">{lista.length === 1 ? '1 registro' : `${lista.length} registros`}</span>
      </div>
      {lista.length > 0 ? (
        <div className="etiquetas">
          {lista.map((v) => {
            const p = regra.problema(v);
            const a = regra.aviso?.(v);
            return (
              <button
                key={regra.chave(v) || v}
                type="button"
                className={`etiqueta${ehSel(v) ? ' etiqueta-selecionada' : ''}${p ? ' etiqueta-invalida' : ''}`}
                aria-pressed={ehSel(v)}
                title={p ?? a ?? undefined}
                onClick={(e) => clicar(v, e.ctrlKey || e.metaKey)}
              >
                <TextoExterno texto={exibir(v)} />
                {p && <span className="etiqueta-motivo"> · inválido: {p}</span>}
                {!p && a && <span className="etiqueta-motivo"> · {a}</span>}
              </button>
            );
          })}
        </div>
      ) : <p className="nota">nenhum registro</p>}

      <div className="linha-entrada">
        <label className="campo-bloco">{rotuloEntrada}
          <input
            value={novo}
            placeholder={exemplo}
            maxLength={254}
            onChange={(e) => { setNovo(e.target.value); setErro(null); }}
            onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); adicionar(); } }}
          />
        </label>
        <button type="button" className="secundario" onClick={adicionar}>Adicionar</button>
        <button type="button" className="secundario" aria-pressed={multipla} onClick={() => setMultipla(!multipla)}>
          Seleção múltipla: {multipla ? 'ligada' : 'desligada'}
        </button>
      </div>
      {erro && <p className="aviso-recusa" role="alert">{erro}</p>}

      {um !== undefined && (
        <div className="etiqueta-detalhe" aria-label={`registro selecionado em ${titulo}`}>
          <label className="campo-bloco">Editar registro
            <input value={edicao} maxLength={254} onChange={(e) => { setEdicao(e.target.value); setErroEdicao(null); }}
              onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); salvarEdicao(); } }} />
          </label>
          {regra.problema(um) && <p className="aviso-recusa" role="note">Registro atual inválido: {regra.problema(um)}. Corrija ou remova antes de publicar.</p>}
          {erroEdicao && <p className="aviso-recusa" role="alert">{erroEdicao}</p>}
          <div className="linha-botoes">
            <button type="button" onClick={salvarEdicao}>Salvar alteração</button>
            <button type="button" className="secundario" onClick={() => setConfirmar(true)}>Remover</button>
            <button type="button" className="secundario" onClick={() => setSelecionados([])}>Fechar</button>
          </div>
        </div>
      )}
      {selecionados.length > 1 && (
        <div className="etiqueta-detalhe" aria-label={`ações em lote em ${titulo}`}>
          <p className="nota" aria-live="polite">{selecionados.length} registros selecionados</p>
          <div className="linha-botoes">
            <button type="button" className="secundario" onClick={() => setConfirmar(true)}>Remover selecionados</button>
            <button type="button" className="secundario" onClick={() => setSelecionados([])}>Limpar seleção</button>
          </div>
        </div>
      )}
      {confirmar && selecionados.length > 0 && (
        <div className="aviso-recusa" role="alertdialog" aria-label="confirmar remoção">
          <p>Remover {selecionados.length === 1 ? 'o registro' : `${selecionados.length} registros`} da lista? A mudança fica no rascunho e só vale ao publicar; a versão anterior continua no histórico da política.</p>
          <div className="linha-botoes">
            <button type="button" onClick={remover}>Confirmar remoção</button>
            <button type="button" className="secundario" onClick={() => setConfirmar(false)}>Cancelar</button>
          </div>
        </div>
      )}
    </section>
  );
}
