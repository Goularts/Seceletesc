import { useState } from 'react';
import { useApp } from '../contexto';
import type { CadastroEmpresa } from '../api/tipos';
import type { Resultado } from '../api/http';
import { Mono, Painel, Recusa, Selo, TextoExterno } from '../componentes/base';
import { dataHora } from '../util/texto';

/**
 * Cadastro da empresa (QA-01, decisão 60). A empresa é criada pelo operador da plataforma; aqui o administrador
 * completa o nome fantasia e o fuso horário, em versões (nada é sobrescrito). Os outros papéis só leem. Nada daqui vai à
 * IA como conhecimento: o fuso só define a data que o backend informa (decisão 69).
 */
export function Empresa({ cadastro, aoGravar }: { cadastro: Resultado<CadastroEmpresa> | null; aoGravar: () => void }) {
  if (!cadastro) return <p className="carregando">carregando…</p>;
  if (!cadastro.ok) return <Painel titulo="Cadastro da empresa"><Recusa res={cadastro} /></Painel>;
  return (
    <Painel titulo="Cadastro da empresa">
      <FormularioEmpresa cadastro={cadastro.dados} aoGravar={aoGravar} />
    </Painel>
  );
}

const NOME_FUSO: Record<string, string> = {
  'America/Sao_Paulo': 'Brasília (Sul, Sudeste, GO, DF)',
  'America/Noronha': 'Fernando de Noronha',
  'America/Manaus': 'Amazonas (Manaus)',
  'America/Cuiaba': 'Mato Grosso (Cuiabá)',
  'America/Campo_Grande': 'Mato Grosso do Sul (Campo Grande)',
  'America/Porto_Velho': 'Rondônia (Porto Velho)',
  'America/Boa_Vista': 'Roraima (Boa Vista)',
  'America/Rio_Branco': 'Acre (Rio Branco)',
  'America/Belem': 'Pará e Amapá (Belém)',
  'America/Fortaleza': 'Ceará, RN, PB, PI, MA (Fortaleza)',
  'America/Recife': 'Pernambuco (Recife)',
  'America/Maceio': 'Alagoas e Sergipe (Maceió)',
  'America/Bahia': 'Bahia (Salvador)',
  'America/Araguaina': 'Tocantins (Araguaína)',
  'America/Santarem': 'Oeste do Pará (Santarém)',
  'America/Eirunepe': 'Oeste do Amazonas (Eirunepé)',
};

export function FormularioEmpresa({ cadastro, aoGravar }: { cadastro: CadastroEmpresa; aoGravar: () => void }) {
  const { api, sessao } = useApp();
  const admin = sessao.papel === 'Administrador';
  const p = cadastro.perfil;
  const [nome, setNome] = useState(p?.nomeFantasia ?? cadastro.nomeCadastroPlataforma);
  const [fuso, setFuso] = useState(p?.fusoHorario ?? 'America/Sao_Paulo');
  const [ocupado, setOcupado] = useState(false);
  const [res, setRes] = useState<Resultado<unknown> | null>(null);
  const mudou = !p || nome.trim() !== p.nomeFantasia || fuso !== p.fusoHorario;

  const gravar = async () => {
    setOcupado(true);
    try {
      const r = await api.gravarEmpresa(p?.versao ?? 0, nome.trim(), fuso);
      setRes(r);
      if (r.ok) aoGravar();
    } finally {
      setOcupado(false);
    }
  };

  return (
    <div className="cadastro-empresa">
      <dl className="detalhes">
        <dt>empresa em uso</dt><dd><Mono>{cadastro.empresaId}</Mono> (identificação técnica: não muda com o nome)</dd>
        <dt>nome dado pela plataforma</dt><dd><TextoExterno texto={cadastro.nomeCadastroPlataforma} /></dd>
        <dt>situação</dt>
        <dd>{p
          ? <>cadastro completo <Mono>v{p.versao}</Mono> · {dataHora(p.gravadoEm)}{p.gravadoPorNome && <> · <TextoExterno texto={p.gravadoPorNome} /></>}</>
          : <Selo cor="atencao">cadastro pendente</Selo>}</dd>
      </dl>
      {admin ? (
        <form onSubmit={(e) => { e.preventDefault(); void gravar(); }}>
          <label className="campo-bloco">Nome fantasia (obrigatório)
            <input value={nome} maxLength={120} required onChange={(e) => { setNome(e.target.value); setRes(null); }} />
          </label>
          <label className="campo-bloco">Fuso horário (obrigatório)
            <select value={fuso} onChange={(e) => { setFuso(e.target.value); setRes(null); }}>
              {cadastro.fusosPermitidos.map((f) => <option key={f} value={f}>{NOME_FUSO[f] ?? f} · {f}</option>)}
            </select>
          </label>
          <p className="nota">
            O fuso define o "hoje" e o "amanhã" que o backend informa à secretária. O nome identifica a empresa no painel; não vai à IA
            (para a IA usar uma informação da empresa, cadastre-a como conhecimento e aprove).
          </p>
          <div className="linha-botoes">
            <button type="submit" disabled={ocupado || !nome.trim() || !mudou}>{ocupado ? 'gravando…' : p ? 'Gravar nova versão' : 'Concluir cadastro'}</button>
            {!mudou && <span className="nota">sem alterações</span>}
          </div>
          {res?.ok && <span className="acao-ok" role="status">cadastro gravado pelo backend</span>}
          {res && !res.ok && <Recusa res={res} />}
        </form>
      ) : (
        <>
          {p && <dl className="detalhes"><dt>nome fantasia</dt><dd><TextoExterno texto={p.nomeFantasia} /></dd><dt>fuso horário</dt><dd>{NOME_FUSO[p.fusoHorario] ?? p.fusoHorario}</dd></dl>}
          <p className="nota">O cadastro da empresa é completado e editado pelo administrador.</p>
        </>
      )}
    </div>
  );
}
