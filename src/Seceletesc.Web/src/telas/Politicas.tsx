import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { useApp } from '../contexto';
import type { Resultado } from '../api/http';
import type { AssuntoCatalogo, PisoPolitica, ResumoConhecimento, VersaoPoliticaResumo, EstadoAssunto } from '../api/tipos';
import { Mono, Painel, Recusa, Selo, TextoExterno } from '../componentes/base';
import {
  REGRA_CEP, REGRA_EMAIL, ROTULO_CAMPO, errosFormato, lerFormulario, montarConteudo, rebasear, regraDominio, regraTermo, resumir,
  type CampoPolitica, type FormPolitica, type RegraLista,
} from '../util/politica';
import { Ajuda } from '../componentes/Ajuda';
import { ListaEtiquetas } from '../componentes/ListaEtiquetas';
import { CaixaComAjuda, PainelAssuntos, PainelClassificacoes, PainelValidade } from './PoliticasPaineis';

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
  const [conhecimentos, setConhecimentos] = useState<ResumoConhecimento[]>([]);
  // Estado de cada assunto na política publicada, calculado pelo backend (QA-22): a única fonte da situação.
  const [estados, setEstados] = useState<EstadoAssunto[]>([]);
  const [catalogo, setCatalogo] = useState<AssuntoCatalogo[]>([]);
  const [versoes, setVersoes] = useState<VersaoPoliticaResumo[]>([]);
  const [confirmando, setConfirmando] = useState(false);
  const [ocupado, setOcupado] = useState(false);
  const [retorno, setRetorno] = useState<Retorno | null>(null);
  // QA-07: coluna direita da página, onde abre o painel do assunto (ou as ações em lote) quando há seleção.
  const [lateral, setLateral] = useState<HTMLDivElement | null>(null);
  const [selecionados, setSelecionados] = useState(0);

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
    void api.conhecimentos().then((r) => { if (vivo.current && r.ok) setConhecimentos(r.dados); });
    void api.estadoAssuntos().then((r) => { if (vivo.current && r.ok) setEstados(r.dados); });
    void api.assuntos().then((r) => { if (vivo.current && r.ok) setCatalogo(r.dados); });
    void api.versoesPolitica().then((r) => { if (vivo.current && r.ok) setVersoes(r.dados); });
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
          // A publicação cadastra os assuntos novos no catálogo e cria uma versão no histórico.
          void api.assuntos().then((x) => { if (vivo.current && x.ok) setCatalogo(x.dados); });
          void api.versoesPolitica().then((x) => { if (vivo.current && x.ok) setVersoes(x.dados); });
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
  const mudarVarios = (f: FormPolitica) => {
    setForm(f);
    setConfirmando(false);
    if (retorno?.tipo !== 'conflito') setRetorno(null);
  };
  const resumo = resumir(carga.inicial, form);
  // QA-17: registro inválido em qualquer lista impede publicar (o backend recusaria com a mesma regra).
  const regras: [CampoPolitica, RegraLista][] = [
    ['termosCompromisso', regraTermo(piso?.termosCompromissoPadrao ?? [])],
    ['emailsInstitucionais', REGRA_EMAIL],
    ['cepsInstitucionais', REGRA_CEP],
    ['dominiosPermitidos', regraDominio(piso?.sufixosPublicos ?? [], piso?.infraestruturaCompartilhada ?? [])],
  ];
  const erros = [
    ...errosFormato(form).filter((e) => !e.startsWith('cada CEP')),
    ...regras.flatMap(([campo, r]) => ((form[campo] as string[]).some((v) => v.trim() && r.problema(r.normalizar(v)))
      ? [`${ROTULO_CAMPO[campo]}: há registro inválido (destacado na lista)`] : [])),
  ];
  const primeira = carga.versao === 0;
  const podePublicar = erros.length === 0 && (primeira || resumo.diferencas.length > 0);

  return (
    <div className={`pagina-politicas${selecionados > 0 ? ' com-lateral' : ''}`}>
    <div className="grade-politicas">
      <Painel titulo={<>Políticas da empresa {primeira ? <Selo cor="atencao">sem política</Selo> : <Mono>v{carga.versao}</Mono>}</>}>
        <p className="nota">
          Cada publicação cria uma nova versão (as anteriores ficam no histórico) e muda o que a IA responde sozinha.
          A política só acrescenta restrições ao piso das políticas fundamentais, que vale para toda empresa e nem o administrador desativa.
        </p>
        {primeira && <p className="aviso-recusa" role="note">A empresa ainda não tem política: hoje toda mensagem vai para atendimento humano.</p>}
      </Painel>

      <PainelAssuntos
        form={form}
        catalogo={catalogo}
        conhecimentos={conhecimentos}
        estados={estados}
        versoes={versoes}
        aoMudar={(f) => mudarVarios(f)}
        lateral={lateral}
        aoMudarSelecao={setSelecionados}
      />

      <Painel titulo="Tipos de resposta e aviso">
        <p className="nota">Cada tipo é validado pelo backend antes do envio. Desligar só restringe.</p>
        <CaixaComAjuda
          rotulo={ROTULO_CAMPO.respostaSocialPermitida}
          ajuda="Saudação e agradecimento sem fonte. Não pode afirmar nada sobre a empresa nem trazer número, prazo, compromisso ou link."
          valor={form.respostaSocialPermitida}
          aoMudar={(v) => mudar('respostaSocialPermitida', v)}
        />
        <CaixaComAjuda
          rotulo={ROTULO_CAMPO.esclarecimentoPermitido}
          ajuda="A IA só pergunta, no máximo 2 vezes seguidas por pedido (depois, encaminha). Nunca pede dado protegido. Desligado: o pedido ambíguo vai para humano."
          valor={form.esclarecimentoPermitido}
          aoMudar={(v) => mudar('esclarecimentoPermitido', v)}
        />
        <p className="nota">
          <strong>Resposta informativa</strong> (sempre disponível): só com conhecimento aprovado, vigente e no escopo, de assunto que a IA responde sozinha.{' '}
          <strong>Encaminhamento</strong> (sempre disponível): sem informação, autorização ou segurança, a conversa vai para humano e o painel sinaliza.
        </p>
        <CaixaComAjuda
          rotulo={`${ROTULO_CAMPO.enviarAvisoTransferencia}.`}
          ajuda="Ligado: o cliente recebe só o texto aprovado abaixo, validado antes do envio. Desligado: nenhum aviso sai, mas o encaminhamento e a sinalização no painel continuam iguais."
          valor={form.enviarAvisoTransferencia}
          aoMudar={(v) => mudar('enviarAvisoTransferencia', v)}
        />
        <label className="campo-bloco">{ROTULO_CAMPO.textoAvisoTransferencia}
          <textarea rows={2} maxLength={4096} value={form.textoAvisoTransferencia} disabled={!form.enviarAvisoTransferencia} onChange={(e) => mudar('textoAvisoTransferencia', e.target.value)} />
        </label>
        <p className="nota">
          {form.enviarAvisoTransferencia
            ? 'É o único texto que o cliente recebe ao ser encaminhado (a IA não escreve encaminhamento). Vazio = sem aviso. Passa pela mesma validação do envio: sem prazo, promessa, valor ou dado protegido.'
            : 'Aviso desligado: o texto fica guardado, mas não é enviado.'}
        </p>
      </Painel>

      <PainelClassificacoes form={form} piso={piso} mudar={mudar} />

      <PainelValidade form={form} mudar={mudar} />

      <Painel titulo="Termos, contatos e links">
        <p className="nota">
          Cada categoria é uma lista própria de etiquetas. Digite e adicione; clique numa etiqueta para ver ou editar; Ctrl + clique (Command no Mac)
          ou "Seleção múltipla" para escolher várias. Tudo fica no rascunho até publicar, e cada publicação vira uma versão no histórico.
        </p>
        <details className="termos-padrao">
          <summary>Termos de compromisso padrão ({piso ? piso.termosCompromissoPadrao.length : '…'}): sempre valem e não podem ser removidos nem editados</summary>
          {piso ? <div className="etiquetas">{piso.termosCompromissoPadrao.map((t) => <span key={t} className="etiqueta etiqueta-fixa"><TextoExterno texto={t} /></span>)}</div>
            : <p className="nota">indisponível neste servidor</p>}
        </details>
        <div className="grade-listas">
          <ListaEtiquetas
            titulo={ROTULO_CAMPO.termosCompromisso} testid="lista-termos" rotuloEntrada="Novo termo" exemplo="ex.: garantimos"
            valores={form.termosCompromisso} aoMudar={(v) => mudar('termosCompromisso', v)} regra={regras[0][1]}
            ajuda="Palavras ou expressões de compromisso que a IA só pode usar se estiverem na fonte aprovada citada. Os termos adicionais só ampliam as restrições da lista padrão, nunca a enfraquecem. Sem maiúsculas e acentos na comparação."
          />
          <ListaEtiquetas
            titulo={ROTULO_CAMPO.emailsInstitucionais} testid="lista-emails" rotuloEntrada="Novo e-mail" exemplo="contato@empresa.com.br"
            valores={form.emailsInstitucionais} aoMudar={(v) => mudar('emailsInstitucionais', v)} regra={regras[1][1]}
            ajuda="Só endereços da empresa, nunca de pessoas ou clientes (decisão 29). Um e-mail listado pode sair numa resposta automática quando constar numa fonte aprovada citada; qualquer outro e-mail é tratado como dado protegido."
          />
          <ListaEtiquetas
            titulo={ROTULO_CAMPO.cepsInstitucionais} testid="lista-ceps" rotuloEntrada="Novo CEP" exemplo="01310-100"
            valores={form.cepsInstitucionais} aoMudar={(v) => mudar('cepsInstitucionais', v)} regra={regras[2][1]}
            ajuda="CEPs dos endereços da empresa, com 8 dígitos (o hífen é opcional ao digitar). Qualquer outro CEP é tratado como dado do cliente e não sai numa resposta automática."
          />
          <ListaEtiquetas
            titulo={ROTULO_CAMPO.dominiosPermitidos} testid="lista-dominios" rotuloEntrada="Novo domínio" exemplo="empresa.com.br"
            valores={form.dominiosPermitidos} aoMudar={(v) => mudar('dominiosPermitidos', v)} regra={regras[3][1]}
            ajuda="Sites que podem aparecer em links numa resposta. O domínio libera também os subdomínios dele (empresa.com.br libera agenda.empresa.com.br) e qualquer página dentro dele: não liste sites onde terceiros publicam conteúdo. Sufixos públicos (com.br, github.io) são recusados. Vazio = nenhum link. As demais validações continuam."
          />
        </div>
      </Painel>

      <Painel titulo="Fila e prazos">
        <p className="nota">Prazos do processamento automático. Valem ao publicar; nenhum envia mensagem ao cliente por conta própria.</p>
        <div className="grade-prazos">
          <CampoPrazo
            rotulo="Aviso de atraso na fila" unidade="minutos" min={1} max={1440} publicado={carga.inicial.atrasoAvisoMinutos}
            valor={form.atrasoAvisoMinutos} aoMudar={(v) => mudar('atrasoAvisoMinutos', v)}
            ajuda={'O que controla: quando registrar que uma mensagem do cliente esperou demais para a IA tratá-la. Quando vale: no momento em que a IA pega a mensagem na fila; o atraso conta desde o recebimento. Exemplo: com 5, uma mensagem tratada 7 minutos depois de chegar ganha o registro "mensagem atrasada" na linha do tempo, e a IA ainda responde. Ao atingir: só o registro; não avisa o cliente, não transfere e não notifica ninguém. Mensagens pendentes: vale também para as que já estão na fila, porque a política é lida na hora do tratamento. Precisa ser menor ou igual ao encaminhamento.'}
          />
          <CampoPrazo
            rotulo="Encaminhar a humano por atraso" unidade="minutos" min={1} max={1440} publicado={carga.inicial.atrasoEscalonamentoMinutos}
            valor={form.atrasoEscalonamentoMinutos} aoMudar={(v) => mudar('atrasoEscalonamentoMinutos', v)}
            ajuda={'O que controla: a partir de quanto tempo de espera a IA deixa de responder uma mensagem (resposta atrasada não é pertinente). Quando vale: quando a IA pega a mensagem na fila; não é um cronômetro, então com o processamento parado nada acontece até ele voltar. Exemplo: com 15, uma mensagem que só é tratada 20 minutos depois de chegar não recebe resposta automática e a conversa vai para atendimento humano. Ao atingir: transfere para humano (motivo "mensagem atrasada"); o cliente recebe só o aviso de encaminhamento aprovado, se estiver ligado. Mensagens pendentes: vale também para as que já estão na fila. Máximo de 24 horas.'}
          />
          <CampoPrazo
            rotulo="Validade da mensagem automática" unidade="segundos" min={30} max={3600} publicado={carga.inicial.validadeMensagemAutomaticaSegundos}
            valor={form.validadeMensagemAutomaticaSegundos} aoMudar={(v) => mudar('validadeMensagemAutomaticaSegundos', v)}
            ajuda={'O que controla: por quanto tempo uma resposta automática já aprovada pode esperar na fila de envio. Vale também para o aviso de encaminhamento. Quando vale: o prazo é gravado na resposta no momento em que ela entra na fila de envio. Exemplo: com 300, uma resposta que não saiu em 5 minutos (por exemplo, por limite de envio) não é mais enviada. Ao atingir: a resposta é cancelada como "mensagem automática vencida" e a conversa vai para atendimento humano. Mensagens pendentes: não muda as respostas que já estão na fila; vale para as próximas. A resposta humana tem validade própria de 10 minutos, fora da política.'}
          />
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
    <div className="politicas-lateral" ref={setLateral} data-testid="politicas-lateral" />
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
        <p className="aviso-amplia" role="note">A validade máxima ficou menor ou passou a existir: o conhecimento aprovado cuja validade passar do novo prazo deixa de ser usado (volta se o prazo for ampliado ou retirado).</p>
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

/** Prazo com unidade, limites e valor publicado à vista (QA-18). Não muda nada sozinho: só o rascunho. */
function CampoPrazo({ rotulo, unidade, valor, aoMudar, min, max, publicado, ajuda }: {
  rotulo: string; unidade: string; valor: number; aoMudar: (v: number) => void; min: number; max: number; publicado: number; ajuda: string;
}) {
  const invalido = !Number.isInteger(valor) || valor < min || valor > max;
  return (
    <div className={`campo-prazo${invalido ? ' campo-invalido' : ''}`}>
      <div className="titulo-com-ajuda">
        <label htmlFor={`prazo-${rotulo}`} className="rotulo-prazo">{rotulo}</label>
        <Ajuda rotulo={rotulo} texto={ajuda} />
      </div>
      <div className="entrada-unidade">
        <input id={`prazo-${rotulo}`} type="number" min={min} max={max} step={1} value={Number.isFinite(valor) ? valor : ''}
          aria-describedby={`limites-${rotulo}`} aria-invalid={invalido}
          onChange={(e) => aoMudar(e.target.value === '' ? Number.NaN : Number(e.target.value))} />
        <span className="unidade">{unidade}</span>
      </div>
      <p className="nota" id={`limites-${rotulo}`}>de {min} a {max} {unidade} · publicado: {publicado} {unidade}</p>
      {invalido && <p className="aviso-recusa" role="alert">Use um número inteiro de {min} a {max} {unidade}.</p>}
    </div>
  );
}
