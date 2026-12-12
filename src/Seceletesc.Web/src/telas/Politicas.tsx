import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { useApp } from '../contexto';
import type { Resultado } from '../api/http';
import type { PisoPolitica } from '../api/tipos';
import { Mono, Painel, Recusa, Selo, TextoExterno } from '../componentes/base';
import {
  CLASSIFICACOES_LIBERAVEIS, CLASSIFICACOES_TODAS, NOME_CLASSIFICACAO, ROTULO_CAMPO, assuntosParecidos, chaveAssunto,
  errosFormato, lerFormulario, linhasParaLista, montarConteudo, rebasear, resumir, termosJaPadrao, type CampoPolitica, type FormPolitica,
} from '../util/politica';

/**
 * Política da empresa (marco politicas-painel). Só o administrador a gerencia (governanca-conhecimento, seção 3a);
 * o backend confere o papel, o piso (invariante 25) e o conteúdo. Para os outros papéis, nem a leitura é pedida.
 */
export function Politicas() {
  const { sessao, perfil } = useApp();
  if (sessao.papel !== 'Administrador') {
    return (
      <Painel titulo="Políticas">
        <p className="nota">A política da empresa (assuntos que a IA responde sozinha, classificações liberadas, aviso de encaminhamento) é gerenciada pelo administrador.</p>
      </Painel>
    );
  }
  // Recriada a cada troca de perfil ou empresa: nada do formulário de um perfil vai para a chave de outro.
  return <EditorPolitica key={`${perfil.usuario}:${sessao.empresa}`} />;
}

interface Carga {
  /** 0 = a empresa ainda não tem política. */
  versao: number;
  vigente: Record<string, unknown>;
  inicial: FormPolitica;
}

type Retorno =
  | { tipo: 'ok'; versao: number | null }
  | { tipo: 'conflito'; versao: number; conflitantes: CampoPolitica[] }
  | { tipo: 'recusa'; res: Resultado<unknown> }
  | { tipo: 'releitura'; res: Resultado<unknown>; publicada: number | null };

function EditorPolitica() {
  const { api: apiAtual } = useApp();
  // A chave usada é a do perfil que abriu a tela (a tela é recriada na troca).
  const [api] = useState(apiAtual);
  const vivo = useRef(true);
  const [carga, setCarga] = useState<Carga | null>(null);
  const [falha, setFalha] = useState<Resultado<unknown> | null>(null);
  const [form, setForm] = useState<FormPolitica | null>(null);
  const [piso, setPiso] = useState<PisoPolitica | null>(null);
  const [assuntosConhecimento, setAssuntosConhecimento] = useState<string[]>([]);
  const [confirmando, setConfirmando] = useState(false);
  const [ocupado, setOcupado] = useState(false);
  const [retorno, setRetorno] = useState<Retorno | null>(null);

  /** Política vigente; a falha volta para quem chamou (na abertura vira erro da tela; depois, aviso sem perder o rascunho). */
  const carregar = useCallback(async (): Promise<Carga | Resultado<unknown>> => {
    const r = await api.politica();
    if (r.ok) {
      const vigente = r.dados.conteudo && typeof r.dados.conteudo === 'object' ? r.dados.conteudo : {};
      return { versao: r.dados.versao, vigente, inicial: lerFormulario(vigente) };
    }
    if (r.status === 404) return { versao: 0, vigente: {}, inicial: lerFormulario({}) };
    return r;
  }, [api]);

  useEffect(() => {
    vivo.current = true;
    void carregar().then((c) => {
      if (!vivo.current) return;
      if ('inicial' in c) {
        setCarga(c);
        setForm(c.inicial);
      } else {
        setFalha(c);
      }
    });
    void api.pisoPolitica().then((r) => { if (vivo.current && r.ok) setPiso(r.dados); });
    void api.conhecimentos().then((r) => {
      // Só assuntos de conhecimento aprovado e vigente: sugestão pendente pode ter vindo de texto do cliente.
      if (vivo.current && r.ok) setAssuntosConhecimento([...new Set(r.dados.filter((c) => c.status === 'Aprovado' && !c.expirado).map((c) => c.assunto))].sort());
    });
    return () => { vivo.current = false; };
  }, [api, carregar]);

  const publicar = async () => {
    if (!carga || !form || ocupado) return;
    setOcupado(true);
    try {
      const r = await api.publicarPolitica(carga.versao, montarConteudo(carga.vigente, carga.inicial, form));
      if (!vivo.current) return;
      if (r.ok) {
        const c = await carregar();
        if (!vivo.current) return;
        setConfirmando(false);
        if ('inicial' in c) {
          setCarga(c);
          setForm(c.inicial);
          setRetorno({ tipo: 'ok', versao: r.dados.versao });
        } else {
          setRetorno({ tipo: 'releitura', res: c, publicada: r.dados.versao });
        }
      } else if (r.status === 409 && typeof r.versaoAtual === 'number') {
        // A política mudou: a base passa a ser a vigente e do rascunho entram só os campos alterados. Nada é reenviado sozinho.
        const c = await carregar();
        if (!vivo.current) return;
        if ('inicial' in c) {
          const { form: novo, conflitantes } = rebasear(carga.inicial, c.inicial, form);
          setCarga(c);
          setForm(novo);
          setRetorno({ tipo: 'conflito', versao: r.versaoAtual, conflitantes });
        } else {
          setConfirmando(false);
          setRetorno({ tipo: 'releitura', res: c, publicada: null });
        }
      } else {
        setRetorno({ tipo: 'recusa', res: r });
      }
    } finally {
      if (vivo.current) setOcupado(false);
    }
  };

  if (falha) return <Painel titulo="Políticas"><Recusa res={falha} /></Painel>;
  if (!carga || !form) return <p className="carregando">carregando…</p>;

  const mudar = <K extends keyof FormPolitica>(k: K, v: FormPolitica[K]) => {
    setForm({ ...form, [k]: v });
    setConfirmando(false);
    if (retorno?.tipo !== 'conflito') setRetorno(null);
  };
  const resumo = resumir(carga.inicial, form);
  const erros = errosFormato(form);
  const parecidos = assuntosParecidos(form);
  const sugestoes = assuntosConhecimento.filter((a) =>
    ![...form.assuntosAutonomos, ...form.assuntosExigemHumano].some((x) => chaveAssunto(x) === chaveAssunto(a)));
  const primeira = carga.versao === 0;
  const podePublicar = erros.length === 0 && (primeira || resumo.diferencas.length > 0);

  return (
    <div className="grade-politicas">
      <Painel titulo={<>Políticas da empresa {primeira ? <Selo cor="atencao">sem política</Selo> : <Mono>v{carga.versao}</Mono>}</>}>
        <p className="nota">
          Cada publicação cria uma nova versão (as anteriores ficam no histórico) e muda o que a IA responde sozinha.
          A política só acrescenta restrições ao piso das políticas fundamentais, que vale para toda empresa e nem o administrador desativa.
        </p>
        {primeira && <p className="aviso-recusa" role="note">A empresa ainda não tem política: hoje toda mensagem vai para atendimento humano.</p>}
      </Painel>

      <Painel titulo="Assuntos">
        <p className="nota">A IA só responde sozinha os assuntos da primeira lista. Assunto que não está em nenhuma das duas vai para humano. "Exige humano" prevalece sobre "responde sozinha". Responder sozinha ainda depende de conhecimento aprovado e do validador.</p>
        <CampoLista rotulo={ROTULO_CAMPO.assuntosAutonomos} valor={form.assuntosAutonomos} aoMudar={(v) => mudar('assuntosAutonomos', v)} />
        <CampoLista rotulo={ROTULO_CAMPO.assuntosExigemHumano} valor={form.assuntosExigemHumano} aoMudar={(v) => mudar('assuntosExigemHumano', v)} />
        {sugestoes.length > 0 && (
          <div className="linha-botoes">
            <span className="nota">Assuntos do conhecimento fora das listas:</span>
            {sugestoes.map((a) => (
              <button key={a} type="button" className="secundario" onClick={() => mudar('assuntosAutonomos', [...form.assuntosAutonomos, a])}>
                + <TextoExterno texto={a} />
              </button>
            ))}
          </div>
        )}
        {parecidos.length > 0 && (
          <p className="aviso-recusa" role="note">
            Assuntos iguais no uso (sem maiúsculas e acentos): {parecidos.map((g) => g.join(' / ')).join('; ')}. Deixe só uma forma; se estiver nas duas listas, "exige humano" prevalece.
          </p>
        )}
      </Painel>

      <Painel titulo="Tipos de resposta e aviso">
        <label className="inline">
          <input type="checkbox" checked={form.respostaSocialPermitida} onChange={(e) => mudar('respostaSocialPermitida', e.target.checked)} />
          {ROTULO_CAMPO.respostaSocialPermitida}
        </label>
        <label className="inline">
          <input type="checkbox" checked={form.esclarecimentoPermitido} onChange={(e) => mudar('esclarecimentoPermitido', e.target.checked)} />
          {ROTULO_CAMPO.esclarecimentoPermitido}
        </label>
        <p className="nota">Desligar só restringe. Sem esclarecimento, o pedido ambíguo vai para humano. O limite de 2 esclarecimentos seguidos é fixo.</p>
        <label className="campo-bloco">{ROTULO_CAMPO.textoAvisoTransferencia}
          <textarea rows={2} maxLength={4096} value={form.textoAvisoTransferencia} onChange={(e) => mudar('textoAvisoTransferencia', e.target.value)} />
        </label>
        <p className="nota">É o único texto que o cliente recebe ao ser encaminhado (a IA não escreve encaminhamento). Vazio = sem aviso. Passa pela mesma validação do envio: sem prazo, promessa, valor ou dado protegido.</p>
      </Painel>

      <Painel titulo="Classificações e conhecimento de cliente">
        <div className="classificacoes">
          {CLASSIFICACOES_TODAS.map((c) => {
            // O piso do backend prevalece; a lista fixa é só reserva se o endpoint não responder.
            const nunca = !(CLASSIFICACOES_LIBERAVEIS as readonly string[]).includes(c) || (piso?.classificacoesNuncaAutomaticas.includes(c) ?? false);
            return (
              <label key={c} className="inline" title={nunca ? 'nunca vai para resposta automática (políticas fundamentais)' : undefined}>
                <input
                  type="checkbox"
                  disabled={nunca}
                  checked={!nunca && form.classificacoesPermitidas.includes(c)}
                  onChange={(e) => mudar('classificacoesPermitidas', e.target.checked
                    ? [...form.classificacoesPermitidas, c]
                    : form.classificacoesPermitidas.filter((x) => x !== c))}
                />
                {NOME_CLASSIFICACAO[c]}{nunca && ' (nunca)'}
              </label>
            );
          })}
        </div>
        <p className="nota">
          Liberar uma classificação só deixa a IA usar como fonte o conhecimento já aprovado dela. A IA não negocia, não concede exceção e não oferece nada:
          com NEG ou EXC, ela apenas informa a condição já aprovada para aquele cliente, e valores e termos continuam exigindo fonte. INT e RES nunca vão ao cliente automaticamente.
        </p>
        <label className="inline">
          <input type="checkbox" checked={form.enviarConhecimentoClienteAoModelo} onChange={(e) => mudar('enviarConhecimentoClienteAoModelo', e.target.checked)} />
          {ROTULO_CAMPO.enviarConhecimentoClienteAoModelo}
        </label>
        <p className="nota">O conhecimento CLI só é usado com as duas opções: a classificação CLI liberada e esta ligada. Mesmo assim, vale só para o mesmo cliente no mesmo número (decisão 39), nunca para outros.</p>
      </Painel>

      <Painel titulo="Validade máxima do conhecimento (dias)">
        <p className="nota">Em branco = sem prazo próprio (fora de PUB, a validade continua obrigatória). Reduzir um prazo tira de uso, até a reavaliação humana, o conhecimento aprovado que passar dele.</p>
        <div className="grade-validade">
          {CLASSIFICACOES_TODAS.map((c) => (
            <label key={c} className="campo-bloco">{NOME_CLASSIFICACAO[c]}
              <input
                type="number" min={1} max={3650} step={1}
                value={form.validadeMaximaDias[c] ?? ''}
                onChange={(e) => {
                  const v = { ...form.validadeMaximaDias };
                  if (e.target.value === '') delete v[c];
                  else v[c] = Number(e.target.value);
                  mudar('validadeMaximaDias', v);
                }}
              />
            </label>
          ))}
        </div>
      </Painel>

      <Painel titulo="Termos, contatos e links">
        <details>
          <summary>Termos de compromisso padrão ({piso ? piso.termosCompromissoPadrao.length : '…'}): sempre valem e não podem ser removidos</summary>
          {piso ? <p className="nota">{piso.termosCompromissoPadrao.join(', ')}</p> : <p className="nota">indisponível neste servidor</p>}
        </details>
        <CampoLista rotulo={ROTULO_CAMPO.termosCompromisso} valor={form.termosCompromisso} aoMudar={(v) => mudar('termosCompromisso', v)}>
          Termo que só pode aparecer numa resposta se estiver na fonte citada. A política só acrescenta à lista padrão.
        </CampoLista>
        {piso && termosJaPadrao(form, piso.termosCompromissoPadrao).length > 0 && (
          <p className="nota">Já estão na lista padrão (não precisam ser repetidos): <TextoExterno texto={termosJaPadrao(form, piso.termosCompromissoPadrao).join(', ')} />.</p>
        )}
        <CampoLista rotulo={ROTULO_CAMPO.emailsInstitucionais} valor={form.emailsInstitucionais} aoMudar={(v) => mudar('emailsInstitucionais', v)}>
          Só endereços da empresa, nunca de pessoas ou clientes (decisão 29). Um e-mail listado pode sair numa resposta quando constar numa fonte aprovada.
        </CampoLista>
        <CampoLista rotulo={ROTULO_CAMPO.cepsInstitucionais} valor={form.cepsInstitucionais} aoMudar={(v) => mudar('cepsInstitucionais', v)}>
          CEPs dos endereços da empresa (8 dígitos). Qualquer outro CEP é tratado como dado do cliente.
        </CampoLista>
        <CampoLista rotulo={ROTULO_CAMPO.dominiosPermitidos} valor={form.dominiosPermitidos} aoMudar={(v) => mudar('dominiosPermitidos', v)}>
          Só limitam quais links podem aparecer numa resposta; as demais validações continuam. Vazio = nenhum link.
        </CampoLista>
      </Painel>

      <Painel titulo="Fila e prazos">
        <div className="grade-validade">
          <CampoNumero rotulo={ROTULO_CAMPO.atrasoAvisoMinutos} valor={form.atrasoAvisoMinutos} aoMudar={(v) => mudar('atrasoAvisoMinutos', v)} min={1} max={1440} />
          <CampoNumero rotulo={ROTULO_CAMPO.atrasoEscalonamentoMinutos} valor={form.atrasoEscalonamentoMinutos} aoMudar={(v) => mudar('atrasoEscalonamentoMinutos', v)} min={1} max={1440} />
          <CampoNumero rotulo={ROTULO_CAMPO.validadeMensagemAutomaticaSegundos} valor={form.validadeMensagemAutomaticaSegundos} aoMudar={(v) => mudar('validadeMensagemAutomaticaSegundos', v)} min={30} max={3600} />
        </div>
      </Painel>

      <Painel titulo="Publicar">
        {erros.length > 0 && <ul className="aviso-recusa">{erros.map((e) => <li key={e}>{e}</li>)}</ul>}
        {retorno?.tipo === 'conflito' && (
          <p className="aviso-recusa" role="alert">
            A política mudou enquanto você editava (agora v{retorno.versao}). As mudanças da versão nova foram mantidas e as suas foram reaplicadas por cima; o resumo abaixo compara com a versão nova. Confira e confirme de novo.
            {retorno.conflitantes.length > 0 && <> Campos alterados também na versão nova (vale o seu valor, confira): {retorno.conflitantes.map((k) => ROTULO_CAMPO[k]).join(', ')}.</>}
          </p>
        )}
        {!confirmando ? (
          <div className="linha-botoes">
            <button type="button" disabled={!podePublicar} onClick={() => setConfirmando(true)}>Revisar e publicar</button>
            <button type="button" className="secundario" disabled={resumo.diferencas.length === 0} onClick={() => { setForm(carga.inicial); setRetorno(null); }}>Descartar alterações</button>
            {!primeira && resumo.diferencas.length === 0 && <span className="nota">sem alterações</span>}
          </div>
        ) : (
          <ResumoPublicacao carga={carga} form={form} resumo={resumo}>
            <div className="linha-botoes">
              <button type="button" disabled={ocupado || !podePublicar} onClick={() => void publicar()}>
                {ocupado ? 'publicando…' : `Publicar como v${carga.versao + 1}`}
              </button>
              <button type="button" className="secundario" disabled={ocupado} onClick={() => setConfirmando(false)}>Voltar</button>
            </div>
          </ResumoPublicacao>
        )}
        {retorno?.tipo === 'ok' && <span className="acao-ok" role="status">publicada pelo backend{retorno.versao ? ` como v${retorno.versao}` : ''}</span>}
        {retorno?.tipo === 'recusa' && <Recusa res={retorno.res} />}
        {retorno?.tipo === 'releitura' && (
          <>
            <p className="aviso-recusa" role="alert">
              {retorno.publicada ? `A política foi publicada como v${retorno.publicada}, mas não foi possível relê-la.` : 'A política mudou, mas não foi possível ler a versão nova.'} Seu formulário foi mantido; recarregue a página antes de publicar de novo.
            </p>
            <Recusa res={retorno.res} />
          </>
        )}
      </Painel>
    </div>
  );
}

function ResumoPublicacao({ carga, form, resumo, children }: { carga: Carga; form: FormPolitica; resumo: ReturnType<typeof resumir>; children: ReactNode }) {
  const ampliacoes = resumo.diferencas.filter((d) => d.amplia);
  return (
    <div className="resumo-publicacao" data-testid="resumo-politica">
      {carga.versao === 0 && (
        <div className="aviso-recusa" role="note">
          <strong>Primeira política: ativa o atendimento automático.</strong> Hoje toda mensagem vai para humano. Com ela, a IA passa a responder sozinha
          {form.assuntosAutonomos.length ? <> os assuntos: <TextoExterno texto={form.assuntosAutonomos.filter((a) => a.trim()).join(', ')} /></> : ' nenhum assunto (lista vazia)'}
          {form.respostaSocialPermitida && '; saudações e agradecimentos'}
          {form.esclarecimentoPermitido && '; pedidos de esclarecimento'}.
        </div>
      )}
      {ampliacoes.length > 0 && (
        <p className="aviso-amplia" role="note">
          Atenção: {ampliacoes.length === 1 ? 'esta mudança amplia' : 'estas mudanças ampliam'} o que a IA faz sozinha ou o que pode sair da empresa (marcadas abaixo).
        </p>
      )}
      {resumo.reduzValidade && (
        <p className="aviso-amplia" role="note">A validade máxima ficou menor ou passou a existir: o conhecimento aprovado que passar do novo prazo sai de uso até a reavaliação humana.</p>
      )}
      {resumo.diferencas.length > 0 ? (
        <table className="tabela compacta">
          <thead><tr><th>campo</th><th>antes</th><th>depois</th></tr></thead>
          <tbody>
            {resumo.diferencas.map((d) => (
              <tr key={d.campo} className={d.amplia || d.mudaCliente ? 'linha-amplia' : ''}>
                <td>{ROTULO_CAMPO[d.campo]}{d.amplia && <> <Selo cor="atencao">amplia</Selo></>}{d.mudaCliente && <> <Selo cor="atencao">muda o que o cliente recebe</Selo></>}</td>
                <td><TextoExterno texto={d.antes} /></td>
                <td><TextoExterno texto={d.depois} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : <p className="nota">Nenhum campo alterado: a versão 1 usa os valores mostrados.</p>}
      {children}
    </div>
  );
}

function CampoLista({ rotulo, valor, aoMudar, children }: { rotulo: string; valor: string[]; aoMudar: (v: string[]) => void; children?: ReactNode }) {
  return (
    <label className="campo-bloco">{rotulo} <span className="nota">(um por linha)</span>
      <textarea rows={Math.min(8, Math.max(2, valor.length + 1))} value={valor.join('\n')} onChange={(e) => aoMudar(linhasParaLista(e.target.value))} />
      {children && <span className="nota">{children}</span>}
    </label>
  );
}

function CampoNumero({ rotulo, valor, aoMudar, min, max }: { rotulo: string; valor: number; aoMudar: (v: number) => void; min: number; max: number }) {
  return (
    <label className="campo-bloco">{rotulo}
      <input type="number" min={min} max={max} step={1} value={Number.isFinite(valor) ? valor : ''} onChange={(e) => aoMudar(e.target.value === '' ? Number.NaN : Number(e.target.value))} />
    </label>
  );
}
