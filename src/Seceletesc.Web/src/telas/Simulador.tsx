import { useCallback, useEffect, useState } from 'react';
import { useApp, useRecurso } from '../contexto';
import { ApiClienteSimulado } from '../api/clienteSimulado';
import type { Resultado } from '../api/http';
import { Carregado, Mono, Painel, Recusa, Selo, TextoExterno, Vazio } from '../componentes/base';
import { JanelaCliente } from '../componentes/JanelaCliente';
import { SituacaoMotor } from '../componentes/SituacaoMotor';
import { gravarJanelas, lerJanelas, novoIdLocal, type JanelaSalva } from '../util/janelas';
import { WAID_FICTICIO, gerarWaIdFicticio } from '../util/texto';

/**
 * Simulador: janelas de cliente simulado. Abrir uma janela pede uma sessão de cliente ao backend (com a chave do
 * usuário); a partir daí a janela só usa o token da sessão (decisão 57).
 */
export function Simulador() {
  const { api, perfil } = useApp();
  const carregarNumeros = useCallback(() => api.numeros(), [api]);
  const carregarModos = useCallback(() => api.modosMotor(), [api]);
  const numeros = useRecurso(carregarNumeros);
  const modos = useRecurso(carregarModos);
  const [janelas, setJanelas] = useState<JanelaSalva[]>(() => lerJanelas(perfil.usuario));
  const [numero, setNumero] = useState('');
  const [waId, setWaId] = useState(() => gerarWaIdFicticio());
  const [recusa, setRecusa] = useState<Resultado<unknown> | null>(null);

  useEffect(() => gravarJanelas(perfil.usuario, janelas), [perfil.usuario, janelas]);

  const listaNumeros = numeros.dados ?? [];
  const numeroEscolhido = numero || listaNumeros[0]?.numero || '';

  async function abrir() {
    if (!WAID_FICTICIO.test(waId)) {
      setRecusa({ ok: false, status: 0, mensagem: 'waId fora da faixa fictícia (55000 seguido de 6 a 8 dígitos): pedido não enviado', indisponivel: false });
      return;
    }
    const r = await api.abrirSessaoCliente(numeroEscolhido, waId);
    if (!r.ok) {
      setRecusa(r);
      return;
    }
    setRecusa(null);
    setJanelas((js) => {
      const z = Math.max(10, ...js.map((j) => j.z)) + 1;
      const n = js.filter((j) => !j.fechada).length;
      return [...js, {
        local: novoIdLocal(), token: r.dados.token, numero: r.dados.numero, waId: r.dados.waId, expiraEm: r.dados.expiraEm,
        x: 20 + (n % 5) * 40, y: 20 + (n % 5) * 30, z, minimizada: false, fechada: false,
      }];
    });
    setWaId(gerarWaIdFicticio());
  }

  const mudar = (local: string, patch: Partial<JanelaSalva>) => setJanelas((js) => js.map((j) => (j.local === local ? { ...j, ...patch } : j)));
  const frente = (local: string) => setJanelas((js) => {
    const z = Math.max(10, ...js.map((j) => j.z));
    return js.map((j) => (j.local === local && j.z !== z ? { ...j, z: z + 1 } : j));
  });
  const encerrar = async (j: JanelaSalva) => {
    await new ApiClienteSimulado(j.token).encerrar();
    setJanelas((js) => js.filter((x) => x.local !== j.local));
  };

  const fechadas = janelas.filter((j) => j.fechada);
  const abertas = janelas.filter((j) => !j.fechada);

  return (
    <div className="simulador">
      <div className="duas-colunas">
        <Painel titulo="Abrir janela de cliente">
          <form className="formulario" onSubmit={(e) => { e.preventDefault(); void abrir(); }}>
            <label>ID controle (número de atendimento da empresa)
              <Carregado res={numeros.res}>
                {(ns) => ns.length === 0 ? <Vazio>Nenhum ID controle do laboratório nesta empresa.</Vazio> : (
                  <select value={numeroEscolhido} onChange={(e) => setNumero(e.target.value)}>
                    {ns.map((n) => <option key={n.numero} value={n.numero}>{n.numero}{n.operacional ? '' : ' (inativo)'}</option>)}
                  </select>
                )}
              </Carregado>
            </label>
            <label>Número do cliente (waId fictício)
              <span className="linha-botoes">
                <input className="mono" value={waId} maxLength={13} onChange={(e) => setWaId(e.target.value.replace(/\D/g, ''))} />
                <button type="button" className="secundario" onClick={() => setWaId(gerarWaIdFicticio())}>gerar</button>
              </span>
            </label>
            <button type="submit" disabled={!numeroEscolhido}>Abrir janela</button>
            <Recusa res={recusa} />
          </form>
          <p><SituacaoMotor /></p>
          <p className="nota">Use só dados inventados. Com o motor simulado, os marcadores <Mono>#lab:modo</Mono> acionam os modos adversariais; com a IA real, eles são só texto. O bloqueio que importa é o do validador do backend.</p>
          {numeros.dados && (
            <ul className="lista-simples">
              {numeros.dados.map((n) => (
                <li key={n.numero}><Mono><TextoExterno texto={n.numero} /></Mono> {n.operacional ? <Selo cor="ok">operacional</Selo> : <Selo cor="sinal">inativo</Selo>}</li>
              ))}
            </ul>
          )}
        </Painel>
        <Painel titulo={`Janelas fechadas (${fechadas.length})`}>
          {fechadas.length === 0 ? <Vazio>Nenhuma. Fechar uma janela não perde o histórico.</Vazio> : (
            <ul className="lista-simples">
              {fechadas.map((j) => (
                <li key={j.local}>
                  <Mono>{j.waId}</Mono> → ID controle <Mono>{j.numero}</Mono>{' '}
                  <button type="button" onClick={() => { mudar(j.local, { fechada: false, minimizada: false }); frente(j.local); }}>reabrir</button>{' '}
                  <button type="button" className="secundario" onClick={() => void encerrar(j)}>encerrar sessão</button>
                </li>
              ))}
            </ul>
          )}
          {modos.res && !modos.res.ok && <Recusa res={modos.res} />}
        </Painel>
      </div>
      <div className="mesa" aria-label="janelas de cliente simulado">
        {abertas.length === 0 && <Vazio>Nenhuma janela aberta.</Vazio>}
        {abertas.map((j) => (
          <JanelaCliente
            key={j.local}
            janela={j}
            modos={modos.dados ?? []}
            aoMudar={(p) => mudar(j.local, p)}
            aoFechar={() => mudar(j.local, { fechada: true })}
            aoEncerrar={() => void encerrar(j)}
            aoFrente={() => frente(j.local)}
          />
        ))}
      </div>
    </div>
  );
}
