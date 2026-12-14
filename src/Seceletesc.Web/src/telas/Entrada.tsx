import { useState, type FormEvent } from 'react';
import { ApiSupervisao } from '../api/supervisao';
import type { Resultado } from '../api/http';
import { listarPerfis, removerPerfil, salvarPerfil, type Perfil } from '../util/perfis';
import { curto, ehGuid } from '../util/texto';
import { Painel, Recusa, Selo, TextoExterno } from '../componentes/base';

/**
 * Entrada: cola-se a chave de um usuário fictício. A chave é conferida em GET /supervisao/laboratorio/sessao e
 * guardada só no sessionStorage (some ao fechar a aba). Nome e papel vêm do backend; o apelido é só um rótulo local.
 */
export function Entrada({ aoEntrar, aoCancelar }: { aoEntrar: (p: Perfil) => void; aoCancelar?: () => void }) {
  const [chave, setChave] = useState('');
  const [apelido, setApelido] = useState('');
  const [recusa, setRecusa] = useState<Resultado<unknown> | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [perfis, setPerfis] = useState(listarPerfis);

  async function entrar(e: FormEvent) {
    e.preventDefault();
    const c = chave.trim();
    if (!c) return;
    setOcupado(true);
    try {
      const r = await new ApiSupervisao(c).sessao();
      if (!r.ok) {
        setRecusa(r);
        return;
      }
      if (!ehGuid(r.dados.usuario) || !ehGuid(r.dados.empresa)) {
        setRecusa({ ok: false, status: 0, mensagem: 'sessão fora do formato do contrato', indisponivel: false });
        return;
      }
      const p: Perfil = {
        usuario: r.dados.usuario,
        empresa: r.dados.empresa,
        papel: r.dados.papel,
        nome: apelido.trim().slice(0, 40) || `${r.dados.papel} ${curto(r.dados.usuario)}`,
        chave: c,
      };
      salvarPerfil(p);
      setChave('');
      aoEntrar(p);
    } finally {
      setOcupado(false);
    }
  }

  return (
    <div className="entrada">
      <Painel titulo="Entrar no laboratório">
        <form onSubmit={entrar} className="formulario" autoComplete="off">
          <label>
            Chave do usuário fictício
            <input type="password" name="chave-lab" value={chave} onChange={(e) => setChave(e.target.value)} autoComplete="off" spellCheck={false} required />
          </label>
          <label>
            Apelido do perfil (opcional, só nesta aba)
            <input type="text" value={apelido} maxLength={40} onChange={(e) => setApelido(e.target.value)} />
          </label>
          <p className="nota">
            As chaves dos usuários fictícios estão em <span className="mono">.local/laboratorio/usuarios.json</span>. A chave fica só nesta aba
            (sessionStorage) e vai apenas no cabeçalho das requisições.
          </p>
          <div className="linha-botoes">
            <button type="submit" disabled={ocupado}>Entrar</button>
            {aoCancelar && <button type="button" className="secundario" onClick={aoCancelar}>Voltar</button>}
          </div>
          <Recusa res={recusa} />
        </form>
      </Painel>
      {perfis.length > 0 && (
        <Painel titulo="Perfis salvos nesta aba">
          <ul className="lista-perfis">
            {perfis.map((p) => (
              <li key={p.usuario}>
                <button type="button" onClick={() => { salvarPerfil(p); aoEntrar(p); }}>
                  <TextoExterno texto={p.nome} /> <Selo cor="humano">{p.papel}</Selo> <span className="mono">{curto(p.empresa)}</span>
                </button>
                <button type="button" className="secundario" onClick={() => { removerPerfil(p.usuario); setPerfis(listarPerfis()); }}>remover</button>
              </li>
            ))}
          </ul>
        </Painel>
      )}
    </div>
  );
}
