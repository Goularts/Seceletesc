import { useCallback } from 'react';
import { useApp, useRecurso } from '../contexto';
import { Carregado, Mono, Painel, Selo, TextoExterno, Vazio } from '../componentes/base';

export function Configuracoes() {
  const { sessao, perfil, ambiente } = useApp();
  const { api } = useApp();
  const modos = useRecurso(useCallback(() => api.modosMotor(), [api]));
  const medicoes = useRecurso(useCallback(() => api.medicoesMotor(), [api]));

  return (
    <div className="grade-configuracoes">
      <Painel titulo="Sessão">
        <dl className="propriedades">
          <dt>perfil</dt><dd><TextoExterno texto={perfil.nome} /></dd>
          <dt>usuário</dt><dd><Mono>{sessao.usuario}</Mono></dd>
          <dt>empresa</dt><dd><Mono>{sessao.empresa}</Mono></dd>
          <dt>papel</dt><dd><Selo cor="humano"><TextoExterno texto={sessao.papel} /></Selo></dd>
          <dt>chave</dt><dd>guardada só nesta aba (sessionStorage); enviada só no cabeçalho Authorization</dd>
          {ambiente && (
            <>
              <dt>motor</dt><dd><TextoExterno texto={ambiente.motor} /></dd>
              <dt>transporte</dt><dd><TextoExterno texto={ambiente.transporte} /></dd>
            </>
          )}
        </dl>
      </Painel>
      <Painel titulo="Limitações">
        {sessao.limitacoes.length === 0 ? <Vazio>Nenhuma declarada pelo servidor.</Vazio> : (
          <ul className="limitacoes">{sessao.limitacoes.map((l, i) => <li key={i}><TextoExterno texto={l} /></li>)}</ul>
        )}
        <p className="nota">Operações de operador da plataforma (empresas, números, credencial, autorizar, habilitar, pausar) não existem nesta interface: só pela ferramenta local <Mono>ferramentas/laboratorio</Mono>.</p>
      </Painel>
      <Painel titulo="Modos do motor simulado">
        <Carregado res={modos.res}>
          {(ms) => (
            <table className="tabela compacta">
              <thead><tr><th>modo</th><th>marcador</th><th>descrição</th></tr></thead>
              <tbody>
                {ms.map((m) => (
                  <tr key={m.modo}><td><TextoExterno texto={m.modo} /></td><td><Mono><TextoExterno texto={m.marcador} /></Mono></td><td><TextoExterno texto={m.descricao} /></td></tr>
                ))}
              </tbody>
            </table>
          )}
        </Carregado>
      </Painel>
      <Painel titulo="Medições do motor">
        <Carregado res={medicoes.res}>
          {(m) => (
            <>
              <p className="nota"><TextoExterno texto={m.rotulo} /></p>
              <dl className="propriedades">
                <dt>latência média</dt><dd>{m.latenciaMediaMs === null ? <span className="indisponivel">indisponível</span> : <Mono>{m.latenciaMediaMs.toFixed(1)} ms</Mono>}</dd>
                <dt>tokens</dt><dd className="indisponivel"><TextoExterno texto={m.tokens} /></dd>
                <dt>custo</dt><dd className="indisponivel"><TextoExterno texto={m.custo} /></dd>
              </dl>
            </>
          )}
        </Carregado>
      </Painel>
    </div>
  );
}
