import { useCallback, useEffect, useMemo, useState } from 'react';
import { ApiSupervisao, obterAmbiente } from './api/supervisao';
import type { Resultado } from './api/http';
import type { Ambiente, CadastroEmpresa, SessaoUsuario } from './api/tipos';
import { ContextoApp, useApp, type ValorApp } from './contexto';
import { Faixa } from './componentes/Faixa';
import { Toasts } from './componentes/Toasts';
import { Recusa, Selo, TextoExterno } from './componentes/base';
import { ProvedorTempoReal, useTempoReal } from './tempo-real/TempoReal';
import { ativarPerfil, listarPerfis, perfilAtivo, removerPerfil, type Perfil } from './util/perfis';
import { hrefRota, lerRota, telasDoPapel, type Rota } from './util/rotas';
import { Entrada } from './telas/Entrada';
import { VisaoGeral } from './telas/VisaoGeral';
import { Atendimentos } from './telas/Atendimentos';
import { Simulador } from './telas/Simulador';
import { Disparador } from './telas/Disparador';
import { Supervisao } from './telas/Supervisao';
import { Conhecimento } from './telas/Conhecimento';
import { Agrupamento } from './telas/Agrupamento';
import { Politicas } from './telas/Politicas';
import { Eventos } from './telas/Eventos';
import { Configuracoes } from './telas/Configuracoes';
import { Empresa, FormularioEmpresa } from './telas/Empresa';

function useRota(): Rota {
  const [rota, setRota] = useState(() => lerRota(window.location.hash));
  useEffect(() => {
    const f = () => setRota(lerRota(window.location.hash));
    window.addEventListener('hashchange', f);
    return () => window.removeEventListener('hashchange', f);
  }, []);
  return rota;
}

export function App() {
  const [ambiente, setAmbiente] = useState<Resultado<Ambiente> | null>(null);
  const [perfil, setPerfil] = useState<Perfil | null>(perfilAtivo);
  const [adicionando, setAdicionando] = useState(false);
  const [sessao, setSessao] = useState<Resultado<SessaoUsuario> | null>(null);
  const api = useMemo(() => (perfil ? new ApiSupervisao(perfil.chave) : null), [perfil]);

  useEffect(() => {
    void obterAmbiente().then(setAmbiente);
  }, []);

  useEffect(() => {
    setSessao(null);
    if (!api) return;
    let vivo = true;
    void api.sessao().then((r) => {
      if (vivo) setSessao(r);
    });
    return () => {
      vivo = false;
    };
  }, [api]);

  const sair = () => {
    if (perfil) removerPerfil(perfil.usuario);
    setPerfil(null);
  };

  if (!perfil || !api || adicionando) {
    return (
      <div className="app app-entrada">
        <Faixa ambiente={ambiente} />
        <Entrada
          aoEntrar={(p) => { setAdicionando(false); setPerfil(p); }}
          aoCancelar={perfil && adicionando ? () => setAdicionando(false) : undefined}
        />
      </div>
    );
  }

  if (!sessao || !sessao.ok) {
    return (
      <div className="app app-entrada">
        <Faixa ambiente={ambiente} />
        <div className="entrada">
          {sessao ? <Recusa res={sessao} /> : <p className="carregando">conferindo a sessão…</p>}
          {sessao && (
            <div className="linha-botoes">
              <button type="button" onClick={() => { ativarPerfil(null); setPerfil(null); }}>Trocar de perfil</button>
              <button type="button" className="secundario" onClick={sair}>Remover este perfil</button>
            </div>
          )}
        </div>
      </div>
    );
  }

  const valor: ValorApp = { perfil, api, sessao: sessao.dados, ambiente: ambiente?.ok ? ambiente.dados : null, sair };
  return (
    <ContextoApp.Provider value={valor}>
      <ProvedorTempoReal api={api}>
        <Casca
          ambiente={ambiente}
          aoTrocar={(p) => { ativarPerfil(p.usuario); setPerfil(p); }}
          aoAdicionar={() => setAdicionando(true)}
          aoSair={sair}
        />
      </ProvedorTempoReal>
    </ContextoApp.Provider>
  );
}

const NOME_CONEXAO: Record<string, string> = {
  conectado: 'tempo real conectado',
  conectando: 'conectando ao tempo real…',
  reconectando: 'reconectando…',
  desligado: 'tempo real desligado',
  indisponivel: 'tempo real indisponível',
};

function Casca({ ambiente, aoTrocar, aoAdicionar, aoSair }: {
  ambiente: Resultado<Ambiente> | null; aoTrocar: (p: Perfil) => void; aoAdicionar: () => void; aoSair: () => void;
}) {
  const rota = useRota();
  const { estado, motivo } = useTempoReal();
  const perfis = listarPerfis();
  const { perfil, sessao, api } = useApp();
  // Cadastro da empresa (QA-01): lido uma vez por sessão e relido só depois de gravar.
  const [cadastro, setCadastro] = useState<Resultado<CadastroEmpresa> | null>(null);
  const lerCadastro = useCallback(() => { void api.empresa().then(setCadastro); }, [api]);
  useEffect(() => { lerCadastro(); }, [lerCadastro]);
  const perfilEmpresa = cadastro?.ok ? cadastro.dados.perfil : null;

  return (
    <div className="app">
      <Faixa ambiente={ambiente} />
      <header className="cabecalho">
        <div className="marca">Seceletesc · Laboratório</div>
        <div className="identidade" data-testid="identidade">
          <TextoExterno texto={perfil.nome} />
          <Selo cor="humano">{sessao.papel}</Selo>
          <span className="rotulo">empresa</span>{' '}
          {perfilEmpresa && <span className="nome-empresa"><TextoExterno texto={perfilEmpresa.nomeFantasia} /></span>}{' '}
          <span className="mono" title={sessao.empresa}>{sessao.empresa}</span>
        </div>
        <div className={`conexao conexao-${estado}`} title={motivo ?? ''}>
          <span className="ponto" /> {NOME_CONEXAO[estado]}{motivo ? `: ${motivo}` : ''}
        </div>
        <div className="perfis">
          <select
            aria-label="alternar perfil"
            value={perfil.usuario}
            onChange={(e) => { const p = perfis.find((x) => x.usuario === e.target.value); if (p) aoTrocar(p); }}
          >
            {perfis.map((p) => <option key={p.usuario} value={p.usuario}>{p.nome} ({p.papel})</option>)}
          </select>
          <button type="button" className="secundario" onClick={aoAdicionar}>+ perfil</button>
          <button type="button" className="secundario" onClick={aoSair}>sair</button>
        </div>
      </header>
      <nav className="navegacao" aria-label="navegação">
        {telasDoPapel(sessao.papel).map((t) => (
          <a key={t.id} href={hrefRota(t.id)} className={rota.tela === t.id ? 'ativa' : ''} aria-current={rota.tela === t.id ? 'page' : undefined}>{t.nome}</a>
        ))}
      </nav>
      <main className="conteudo">
        {cadastro?.ok && !cadastro.dados.perfil && rota.tela !== 'empresa' && (
          <section className="bloco-empresa" aria-label="cadastro da empresa pendente" data-testid="cadastro-pendente">
            <h2>Cadastro da empresa</h2>
            {sessao.papel === 'Administrador'
              ? <><p className="nota">Primeiro uso: complete o cadastro da empresa em uso. É feito uma vez; depois, edite em "Cadastro da empresa".</p>
                  <FormularioEmpresa cadastro={cadastro.dados} aoGravar={lerCadastro} /></>
              : <p className="nota">O administrador ainda não completou o cadastro desta empresa.</p>}
          </section>
        )}
        {rota.tela === 'empresa' ? <Empresa cadastro={cadastro} aoGravar={lerCadastro} /> : <Tela rota={rota} />}
      </main>
      <Toasts />
    </div>
  );
}

function Tela({ rota }: { rota: Rota }) {
  switch (rota.tela) {
    case 'atendimentos': return <Atendimentos id={rota.id} />;
    case 'simulador': return <Simulador />;
    case 'disparador': return <Disparador />;
    case 'supervisao': return <Supervisao />;
    case 'conhecimento': return <Conhecimento id={rota.id} />;
    case 'agrupamento': return <Agrupamento id={rota.id} />;
    case 'politicas': return <Politicas />;
    case 'eventos': return <Eventos />;
    case 'configuracoes': return <Configuracoes />;
    default: return <VisaoGeral />;
  }
}
