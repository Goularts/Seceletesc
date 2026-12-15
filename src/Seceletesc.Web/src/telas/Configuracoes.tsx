import { useCallback } from 'react';
import { useApp, useRecurso } from '../contexto';
import { Carregado, Mono, Painel, Selo, TextoExterno, Vazio } from '../componentes/base';
import { SituacaoMotor } from '../componentes/SituacaoMotor';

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
              <dt>motor</dt><dd><TextoExterno texto={ambiente.motor} /> <SituacaoMotor /></dd>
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
              <p className="nota">Últimas {m.horas} h, só desta empresa e das conversas que você vê. Sem conteúdo das mensagens.</p>
              <dl className="propriedades">
                <dt>chamadas</dt><dd><Mono>{m.chamadas}</Mono> ({m.sucessos} com resposta do motor)</dd>
                <dt>falhas técnicas</dt><dd>{Object.keys(m.falhasPorTipo).length === 0 ? 'nenhuma' : Object.entries(m.falhasPorTipo).map(([t, n]) => <span key={t}><TextoExterno texto={t} /> <Mono>{n}</Mono>{' '}</span>)}</dd>
                <dt>latência</dt><dd>{m.latenciaMediaMs === null ? <span className="indisponivel">sem chamadas</span> : <Mono>média {m.latenciaMediaMs.toFixed(0)} ms, p90 {(m.latenciaP90Ms ?? 0).toFixed(0)} ms</Mono>}</dd>
                <dt>tokens médios</dt><dd>{m.tokensEntradaMedios === null ? <span className="indisponivel">indisponível (motor simulado ou sem chamadas)</span> : <Mono>entrada {m.tokensEntradaMedios.toFixed(0)}, saída {(m.tokensSaidaMedios ?? 0).toFixed(0)}</Mono>}</dd>
                <dt>custo</dt><dd>sem custo: modelo local, sem serviço pago</dd>
                {m.provedor && <><dt>provedor</dt><dd><TextoExterno texto={m.provedor} />{m.modelo && <> <Mono><TextoExterno texto={m.modelo} /></Mono></>}</dd></>}
              </dl>
            </>
          )}
        </Carregado>
      </Painel>
    </div>
  );
}
