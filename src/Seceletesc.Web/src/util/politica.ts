/**
 * Política da empresa na tela (marco politicas-painel). Funções puras: ler o JSON vigente para o formulário,
 * normalizar como o backend (PoliticaJson), calcular as diferenças e montar o que é publicado.
 *
 * A autoridade é do backend: ele exige administrador, recusa INT e RES, reaplica os termos padrão e valida o resto.
 * Aqui só se evita enviar o que ele recusaria por formato e se mostra ao administrador o que muda.
 */

export const CLASSIFICACOES_LIBERAVEIS = ['Publico', 'Temporario', 'Cliente', 'Negociacao', 'Excecao'] as const;
export const CLASSIFICACOES_TODAS = ['Publico', 'Interno', 'Temporario', 'Cliente', 'Negociacao', 'Excecao', 'Restrito'] as const;

export interface FormPolitica {
  assuntosAutonomos: string[];
  assuntosExigemHumano: string[];
  respostaSocialPermitida: boolean;
  esclarecimentoPermitido: boolean;
  /** QA-04 (MEL-072): desligado, nenhum aviso sai; o encaminhamento e a sinalização seguem iguais. */
  enviarAvisoTransferencia: boolean;
  textoAvisoTransferencia: string;
  classificacoesPermitidas: string[];
  enviarConhecimentoClienteAoModelo: boolean;
  /** Prazo máximo em dias por classificação; ausente = sem prazo próprio (vale a regra geral). */
  validadeMaximaDias: Record<string, number>;
  termosCompromisso: string[];
  emailsInstitucionais: string[];
  cepsInstitucionais: string[];
  dominiosPermitidos: string[];
  atrasoAvisoMinutos: number;
  atrasoEscalonamentoMinutos: number;
  validadeMensagemAutomaticaSegundos: number;
}

export type CampoPolitica = keyof FormPolitica;

/**
 * O que o backend assume quando o campo está ausente (PoliticaJson.Ler e PoliticaTenant). Serve só para exibir:
 * campo ausente e não tocado continua ausente na publicação, e o backend aplica o próprio padrão.
 * Social e esclarecimento ligados é o padrão da decisão 65, não o mais restritivo.
 */
export const PADRAO_EXIBICAO: FormPolitica = {
  assuntosAutonomos: [],
  assuntosExigemHumano: [],
  respostaSocialPermitida: true,
  esclarecimentoPermitido: true,
  enviarAvisoTransferencia: true,
  textoAvisoTransferencia: '',
  classificacoesPermitidas: ['Publico'],
  enviarConhecimentoClienteAoModelo: false,
  validadeMaximaDias: {},
  termosCompromisso: [],
  emailsInstitucionais: [],
  cepsInstitucionais: [],
  dominiosPermitidos: [],
  atrasoAvisoMinutos: 5,
  atrasoEscalonamentoMinutos: 15,
  validadeMensagemAutomaticaSegundos: 300,
};

export const CAMPOS = Object.keys(PADRAO_EXIBICAO) as CampoPolitica[];

export const ROTULO_CAMPO: Record<CampoPolitica, string> = {
  assuntosAutonomos: 'Assuntos que a IA responde sozinha',
  assuntosExigemHumano: 'Assuntos que sempre exigem humano',
  respostaSocialPermitida: 'Resposta social (saudação, agradecimento)',
  esclarecimentoPermitido: 'Pedido de esclarecimento',
  enviarAvisoTransferencia: 'Enviar aviso padrão ao cliente quando o atendimento for encaminhado',
  textoAvisoTransferencia: 'Aviso de encaminhamento ao cliente',
  classificacoesPermitidas: 'Classificações liberadas para resposta automática',
  enviarConhecimentoClienteAoModelo: 'Enviar conhecimento de cliente à IA',
  validadeMaximaDias: 'Validade máxima por classificação',
  termosCompromisso: 'Termos de compromisso adicionais',
  emailsInstitucionais: 'E-mails institucionais',
  cepsInstitucionais: 'CEPs institucionais',
  dominiosPermitidos: 'Domínios permitidos em links',
  atrasoAvisoMinutos: 'Atraso na fila: aviso (minutos)',
  atrasoEscalonamentoMinutos: 'Atraso na fila: encaminhar a humano (minutos)',
  validadeMensagemAutomaticaSegundos: 'Validade da mensagem automática (segundos)',
};

export const NOME_CLASSIFICACAO: Record<string, string> = {
  Publico: 'PUB · público', Interno: 'INT · interno', Temporario: 'TMP · temporário', Cliente: 'CLI · do cliente',
  Negociacao: 'NEG · negociação', Excecao: 'EXC · exceção', Restrito: 'RES · restrito',
};

const NUNCA_AUTOMATICAS = new Set(['Interno', 'Restrito']);

function lista(v: unknown, padrao: string[]): string[] {
  return Array.isArray(v) ? v.filter((x): x is string => typeof x === 'string') : [...padrao];
}

function inteiro(v: unknown, padrao: number): number {
  return typeof v === 'number' && Number.isInteger(v) ? v : padrao;
}

/** JSON vigente (ou `{}` sem política) para o formulário. Campo ausente ou de tipo errado mostra o padrão do backend. */
export function lerFormulario(json: Record<string, unknown>): FormPolitica {
  const p = PADRAO_EXIBICAO;
  const validade: Record<string, number> = {};
  const v = json.validadeMaximaDias;
  if (v && typeof v === 'object' && !Array.isArray(v)) {
    for (const [k, d] of Object.entries(v as Record<string, unknown>)) {
      if (typeof d === 'number' && Number.isInteger(d)) validade[k] = d;
    }
  }
  return {
    assuntosAutonomos: lista(json.assuntosAutonomos, p.assuntosAutonomos),
    assuntosExigemHumano: lista(json.assuntosExigemHumano, p.assuntosExigemHumano),
    respostaSocialPermitida: typeof json.respostaSocialPermitida === 'boolean' ? json.respostaSocialPermitida : p.respostaSocialPermitida,
    esclarecimentoPermitido: typeof json.esclarecimentoPermitido === 'boolean' ? json.esclarecimentoPermitido : p.esclarecimentoPermitido,
    enviarAvisoTransferencia: json.enviarAvisoTransferencia !== false,
    textoAvisoTransferencia: typeof json.textoAvisoTransferencia === 'string' ? json.textoAvisoTransferencia : p.textoAvisoTransferencia,
    classificacoesPermitidas: lista(json.classificacoesPermitidas, p.classificacoesPermitidas),
    enviarConhecimentoClienteAoModelo: json.enviarConhecimentoClienteAoModelo === true,
    validadeMaximaDias: validade,
    termosCompromisso: lista(json.termosCompromisso, p.termosCompromisso),
    emailsInstitucionais: lista(json.emailsInstitucionais, p.emailsInstitucionais),
    cepsInstitucionais: lista(json.cepsInstitucionais, p.cepsInstitucionais),
    dominiosPermitidos: lista(json.dominiosPermitidos, p.dominiosPermitidos),
    atrasoAvisoMinutos: inteiro(json.atrasoAvisoMinutos, p.atrasoAvisoMinutos),
    atrasoEscalonamentoMinutos: inteiro(json.atrasoEscalonamentoMinutos, p.atrasoEscalonamentoMinutos),
    // O backend troca 0 ou negativo pelo padrão em silêncio: a tela mostra o padrão nesse caso.
    validadeMensagemAutomaticaSegundos: (() => {
      const s = inteiro(json.validadeMensagemAutomaticaSegundos, p.validadeMensagemAutomaticaSegundos);
      return s > 0 ? s : p.validadeMensagemAutomaticaSegundos;
    })(),
  };
}

function limpar(l: string[], f: (x: string) => string = (x) => x.trim()): string[] {
  const vistos = new Set<string>();
  const r: string[] = [];
  for (const x of l) {
    const y = f(x);
    if (y && !vistos.has(y)) {
      vistos.add(y);
      r.push(y);
    }
  }
  return r;
}

/** Forma canônica, como o backend grava: aparado, sem vazios nem repetidos, e-mail minúsculo, CEP só dígitos, sem INT/RES. */
export function normalizar(f: FormPolitica): FormPolitica {
  const validade: Record<string, number> = {};
  for (const c of CLASSIFICACOES_TODAS) {
    const d = f.validadeMaximaDias[c];
    if (typeof d === 'number' && Number.isFinite(d)) validade[c] = d;
  }
  return {
    ...f,
    assuntosAutonomos: limpar(f.assuntosAutonomos),
    assuntosExigemHumano: limpar(f.assuntosExigemHumano),
    classificacoesPermitidas: CLASSIFICACOES_TODAS.filter((c) => !NUNCA_AUTOMATICAS.has(c) && f.classificacoesPermitidas.includes(c)),
    validadeMaximaDias: validade,
    termosCompromisso: limpar(f.termosCompromisso),
    emailsInstitucionais: limpar(f.emailsInstitucionais, (x) => x.trim().toLowerCase()).sort(),
    cepsInstitucionais: limpar(f.cepsInstitucionais, (x) => x.replace(/\D/g, '')).sort(),
    dominiosPermitidos: limpar(f.dominiosPermitidos),
  };
}

function igual(a: unknown, b: unknown): boolean {
  if (Array.isArray(a) && Array.isArray(b)) {
    return a.length === b.length && [...a].sort().every((x, i) => x === [...b].sort()[i]);
  }
  if (a && b && typeof a === 'object' && typeof b === 'object') {
    const ka = Object.keys(a).sort();
    const kb = Object.keys(b).sort();
    return igual(ka, kb) && ka.every((k) => (a as Record<string, unknown>)[k] === (b as Record<string, unknown>)[k]);
  }
  return a === b;
}

/** Campos que o administrador mudou (comparando a forma canônica). */
export function camposAlterados(inicial: FormPolitica, editado: FormPolitica): CampoPolitica[] {
  const a = normalizar(inicial);
  const b = normalizar(editado);
  return CAMPOS.filter((k) => !igual(a[k], b[k]));
}

/**
 * Conteúdo publicado: parte do JSON vigente e troca só os campos alterados. Campo desconhecido pela tela é
 * preservado; campo ausente e não tocado continua ausente (o backend aplica o próprio padrão).
 */
export function montarConteudo(vigente: Record<string, unknown>, inicial: FormPolitica, editado: FormPolitica): Record<string, unknown> {
  const b = normalizar(editado);
  const r: Record<string, unknown> = { ...vigente };
  for (const k of camposAlterados(inicial, editado)) r[k] = b[k];
  if (Array.isArray(r.classificacoesPermitidas)) {
    r.classificacoesPermitidas = r.classificacoesPermitidas.filter((c) => !NUNCA_AUTOMATICAS.has(c as string));
  }
  return r;
}

export interface Diferenca {
  campo: CampoPolitica;
  antes: string;
  depois: string;
  /** Amplia o que a IA faz sozinha ou o que pode sair da empresa: destacado na confirmação. */
  amplia: boolean;
  /** Muda o texto que o cliente recebe (aviso de encaminhamento, decisão 66): destacado à parte. */
  mudaCliente: boolean;
}

function texto(v: unknown, campo: CampoPolitica): string {
  if (typeof v === 'boolean') return v ? 'ligado' : 'desligado';
  if (Array.isArray(v)) {
    const l = campo === 'classificacoesPermitidas' ? v.map((c) => NOME_CLASSIFICACAO[c] ?? c) : v;
    return l.length ? l.join(', ') : '(vazio)';
  }
  if (v && typeof v === 'object') {
    const e = Object.entries(v as Record<string, number>);
    return e.length ? e.map(([c, d]) => `${NOME_CLASSIFICACAO[c] ?? c}: ${d} dias`).join(', ') : '(sem prazos próprios)';
  }
  if (v === '') return '(vazio)';
  return String(v);
}

const acrescentou = (a: string[], b: string[]) => b.some((x) => !a.includes(x));
const retirou = (a: string[], b: string[]) => a.some((x) => !b.includes(x));

/** Prazo que ficou mais longo ou deixou de existir (afrouxa) / mais curto ou novo (tira itens de uso). */
function compararValidade(a: Record<string, number>, b: Record<string, number>) {
  let afrouxa = false;
  let reduz = false;
  for (const c of new Set([...Object.keys(a), ...Object.keys(b)])) {
    if (!(c in b) || (c in a && b[c] > a[c])) afrouxa = true;
    if (!(c in a) || b[c] < a[c]) reduz = true;
  }
  return { afrouxa, reduz };
}

export interface Resumo {
  diferencas: Diferenca[];
  /** Validade máxima reduzida ou criada: conhecimento aprovado que passar do prazo sai de uso até reavaliação. */
  reduzValidade: boolean;
}

export function resumir(inicial: FormPolitica, editado: FormPolitica): Resumo {
  const a = normalizar(inicial);
  const b = normalizar(editado);
  const v = compararValidade(a.validadeMaximaDias, b.validadeMaximaDias);
  const amplia: Record<CampoPolitica, boolean> = {
    assuntosAutonomos: acrescentou(a.assuntosAutonomos, b.assuntosAutonomos),
    assuntosExigemHumano: retirou(a.assuntosExigemHumano, b.assuntosExigemHumano),
    respostaSocialPermitida: !a.respostaSocialPermitida && b.respostaSocialPermitida,
    esclarecimentoPermitido: !a.esclarecimentoPermitido && b.esclarecimentoPermitido,
    // Ligar o aviso só deixa sair o texto aprovado (destacado como "muda o que o cliente recebe"), não amplia a IA.
    enviarAvisoTransferencia: false,
    textoAvisoTransferencia: false,
    classificacoesPermitidas: acrescentou(a.classificacoesPermitidas, b.classificacoesPermitidas),
    enviarConhecimentoClienteAoModelo: !a.enviarConhecimentoClienteAoModelo && b.enviarConhecimentoClienteAoModelo,
    validadeMaximaDias: v.afrouxa,
    termosCompromisso: retirou(a.termosCompromisso, b.termosCompromisso),
    emailsInstitucionais: acrescentou(a.emailsInstitucionais, b.emailsInstitucionais),
    cepsInstitucionais: acrescentou(a.cepsInstitucionais, b.cepsInstitucionais),
    dominiosPermitidos: acrescentou(a.dominiosPermitidos, b.dominiosPermitidos),
    atrasoAvisoMinutos: false,
    atrasoEscalonamentoMinutos: b.atrasoEscalonamentoMinutos > a.atrasoEscalonamentoMinutos,
    validadeMensagemAutomaticaSegundos: b.validadeMensagemAutomaticaSegundos > a.validadeMensagemAutomaticaSegundos,
  };
  return {
    diferencas: camposAlterados(inicial, editado).map((k) => ({ campo: k, antes: texto(a[k], k), depois: texto(b[k], k), amplia: amplia[k], mudaCliente: k === 'textoAvisoTransferencia' || k === 'enviarAvisoTransferencia' })),
    reduzValidade: v.reduz,
  };
}

/**
 * Depois de um 409: a nova base é a versão vigente, e do rascunho entram só os campos que o administrador mudou.
 * Assim o que outro administrador publicou nesse meio-tempo não é desfeito em silêncio. `conflitantes` são os campos
 * que os dois mudaram (vale o rascunho, mas a tela aponta).
 */
export function rebasear(inicialAntiga: FormPolitica, novaInicial: FormPolitica, rascunho: FormPolitica): { form: FormPolitica; conflitantes: CampoPolitica[] } {
  const meus = camposAlterados(inicialAntiga, rascunho);
  const deles = new Set(camposAlterados(inicialAntiga, novaInicial));
  const form = { ...novaInicial } as Record<CampoPolitica, unknown>;
  for (const k of meus) form[k] = rascunho[k];
  return { form: form as unknown as FormPolitica, conflitantes: meus.filter((k) => deles.has(k)) };
}

/** Termos digitados como adicionais que já estão na lista padrão (o backend os descarta). */
export function termosJaPadrao(f: FormPolitica, padrao: readonly string[]): string[] {
  const p = new Set(padrao);
  return normalizar(f).termosCompromisso.filter((t) => p.has(t));
}

/** Erros de formato que o backend recusaria (a regra continua lá; isto só evita um envio inútil). */
export function errosFormato(f: FormPolitica): string[] {
  const e: string[] = [];
  const n = normalizar(f);
  if ([...n.assuntosAutonomos, ...n.assuntosExigemHumano].some((a) => a.length > 100)) e.push('assunto com mais de 100 caracteres');
  if ([...n.assuntosAutonomos, ...n.assuntosExigemHumano].some((a) => a.includes(','))) e.push('nome de assunto com vírgula (cada assunto é uma etiqueta)');
  if (!Number.isInteger(f.atrasoAvisoMinutos) || f.atrasoAvisoMinutos < 1) e.push('aviso de atraso: a partir de 1 minuto');
  if (!Number.isInteger(f.atrasoEscalonamentoMinutos) || f.atrasoEscalonamentoMinutos > 1440) e.push('encaminhamento por atraso: até 1440 minutos (24 h)');
  if (f.atrasoAvisoMinutos > f.atrasoEscalonamentoMinutos) e.push('o aviso de atraso precisa ser menor ou igual ao encaminhamento');
  if (!Number.isInteger(f.validadeMensagemAutomaticaSegundos) || f.validadeMensagemAutomaticaSegundos < 30 || f.validadeMensagemAutomaticaSegundos > 3600) {
    e.push('validade da mensagem automática: de 30 a 3600 segundos');
  }
  if (Object.values(n.validadeMaximaDias).some((d) => !Number.isInteger(d) || d < 1 || d > 3650)) e.push('validade máxima: de 1 a 3650 dias');
  if (n.cepsInstitucionais.some((c) => c.length !== 8)) e.push('cada CEP institucional precisa ter 8 dígitos');
  if (f.textoAvisoTransferencia.length > 4096) e.push('aviso de encaminhamento muito longo');
  return e;
}

/** Comparação de assunto como no uso (sem maiúsculas, acentos nem espaços extras). */
export function chaveAssunto(a: string): string {
  // Como Normalizacao.ParaComparacao no backend: largura total, invisíveis e acentos não distinguem assuntos.
  return a.normalize('NFKC').replace(/\p{Cf}/gu, '').normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().replace(/\s+/g, ' ').trim();
}

/** Assuntos diferentes na escrita mas iguais no uso, dentro de uma lista ou entre as duas. */
export function assuntosParecidos(f: FormPolitica): string[][] {
  const grupos = new Map<string, Set<string>>();
  for (const a of [...f.assuntosAutonomos, ...f.assuntosExigemHumano].map((x) => x.trim()).filter(Boolean)) {
    const k = chaveAssunto(a);
    grupos.set(k, (grupos.get(k) ?? new Set()).add(a));
  }
  const nas2 = f.assuntosAutonomos.map(chaveAssunto).filter((k) => f.assuntosExigemHumano.map(chaveAssunto).includes(k));
  return [...grupos.entries()]
    .filter(([k, g]) => g.size > 1 || nas2.includes(k))
    .map(([, g]) => [...g]);
}

/** Texto em várias linhas (um item por linha) para lista. */
export function linhasParaLista(t: string): string[] {
  return t.split(/\r?\n/);
}

// ------------------------------------------------------------------ QA Lote 01: classificações (QA-05)

/** Nome completo e explicação de cada classificação, para quem não conhece as siglas. */
export const CLASSIFICACAO_DETALHE: Record<string, { nome: string; ajuda: string }> = {
  Publico: { nome: 'Público (PUB)', ajuda: 'Informação que a empresa divulga a qualquer cliente: horário, endereço, serviços. Pode ter validade indefinida.' },
  Temporario: { nome: 'Temporário (TMP)', ajuda: 'Informação com prazo: feriado, mudança de horário, campanha. Sempre com data de validade.' },
  Cliente: { nome: 'Do cliente (CLI)', ajuda: 'Informação de um cliente específico, válida só para ele e só no número de atendimento indicado.' },
  Negociacao: { nome: 'Negociação (NEG)', ajuda: 'Condição já negociada e aprovada pelo administrador para um cliente ou atendimento. A IA só informa; nunca negocia.' },
  Excecao: { nome: 'Exceção (EXC)', ajuda: 'Exceção aprovada pelo administrador, só dentro do escopo autorizado. A IA só informa; nunca concede.' },
  Interno: { nome: 'Interno (INT)', ajuda: 'Uso interno da equipe. Nunca vai ao cliente automaticamente (políticas fundamentais).' },
  Restrito: { nome: 'Restrito (RES)', ajuda: 'Acesso restrito. Nunca vai ao cliente automaticamente (políticas fundamentais).' },
};

/** Grupos da tela: liberáveis, liberáveis com condições adicionais e proibidas para resposta automática. */
export const GRUPOS_CLASSIFICACAO = {
  autorizaveis: ['Publico', 'Temporario'],
  comCondicoes: ['Cliente', 'Negociacao', 'Excecao'],
  proibidas: ['Interno', 'Restrito'],
} as const;

/** Condições além da caixa marcada (o backend confere todas). */
export const CONDICOES_CLASSIFICACAO: Record<string, string> = {
  Cliente: 'também exige "Enviar conhecimento de cliente à IA" ligado, e vale só para o mesmo cliente no mesmo número.',
  Negociacao: 'só aprovada pelo administrador, com cliente ou atendimento definido e validade.',
  Excecao: 'só aprovada pelo administrador, com cliente ou atendimento definido e validade.',
};

// ------------------------------------------------------------------ QA Lote 01: validade máxima (QA-06)

/** Opções prontas de prazo máximo, em dias. "Outro" abre um campo numérico. */
export const PRAZOS_PRONTOS: { dias: number; rotulo: string }[] = [
  { dias: 7, rotulo: '7 dias' }, { dias: 30, rotulo: '30 dias' }, { dias: 90, rotulo: '90 dias' },
  { dias: 180, rotulo: '6 meses' }, { dias: 365, rotulo: '1 ano' }, { dias: 730, rotulo: '2 anos' },
];

/** Texto do prazo máximo para a tela. */
export function textoPrazo(dias: number | undefined): string {
  if (dias === undefined) return 'sem limite próprio';
  const pronto = PRAZOS_PRONTOS.find((p) => p.dias === dias);
  return pronto ? pronto.rotulo : `${dias} dias`;
}

/** Data máxima permitida (ISO) para um item aprovado hoje, dada a política; nulo = sem limite próprio. */
export function validadeMaximaPara(classificacoes: readonly string[], validadeMaximaDias: Record<string, number>, agora: Date = new Date()): Date | null {
  const prazos = classificacoes.map((c) => validadeMaximaDias[c]).filter((d): d is number => typeof d === 'number');
  if (prazos.length === 0) return null;
  return new Date(agora.getTime() + Math.min(...prazos) * 86_400_000);
}

// ------------------------------------------------------------------ QA Lote 01: assuntos como etiquetas (QA-02/03)

export type TratamentoAssunto = 'autonomo' | 'humano' | 'fora';

/** Tratamento de um assunto no rascunho ("exige humano" prevalece, como no backend). */
export function tratamentoDe(f: FormPolitica, nome: string): TratamentoAssunto {
  const k = chaveAssunto(nome);
  if (f.assuntosExigemHumano.some((x) => chaveAssunto(x) === k)) return 'humano';
  if (f.assuntosAutonomos.some((x) => chaveAssunto(x) === k)) return 'autonomo';
  return 'fora';
}

/** Muda o tratamento de vários assuntos no rascunho (sem publicar). "fora" tira das duas listas. */
export function definirTratamento(f: FormPolitica, nomes: readonly string[], t: TratamentoAssunto): FormPolitica {
  const ks = new Set(nomes.map(chaveAssunto));
  const sem = (l: string[]) => l.filter((x) => !ks.has(chaveAssunto(x)));
  const autonomos = sem(f.assuntosAutonomos);
  const humanos = sem(f.assuntosExigemHumano);
  if (t === 'autonomo') autonomos.push(...nomes);
  if (t === 'humano') humanos.push(...nomes);
  return { ...f, assuntosAutonomos: autonomos, assuntosExigemHumano: humanos };
}

/**
 * Situação de uso de um assunto para a seção "cadastrados em atendimento" (QA-03): calculada a partir do tratamento
 * no rascunho e dos avisos do backend sobre os itens. Só informa; quem decide é o backend.
 */
export type SituacaoAssunto = 'autorizado' | 'depende_autorizacao' | 'exige_humano' | 'inutilizavel';

export const TEXTO_SITUACAO_ASSUNTO: Record<SituacaoAssunto, string> = {
  autorizado: 'autorizado',
  depende_autorizacao: 'depende de autorização',
  exige_humano: 'requer humano',
  inutilizavel: 'não utilizável',
};

/** Avisos do item que não dependem do tratamento do assunto (validade, escopo, classificação...). */
const AVISOS_DO_ASSUNTO = new Set(['assunto_nao_autonomo', 'assunto_exige_humano']);

export function situacaoAssunto(t: TratamentoAssunto, itens: readonly { status: string; avisosUsoIa?: string[]; expirado?: boolean }[]): SituacaoAssunto {
  if (t === 'humano') return 'exige_humano';
  const aprovadosUsaveis = itens.filter((i) => i.status === 'Aprovado' && !i.expirado
    && (i.avisosUsoIa ?? []).every((a) => AVISOS_DO_ASSUNTO.has(a)));
  if (aprovadosUsaveis.length === 0) return 'inutilizavel';
  return t === 'autonomo' ? 'autorizado' : 'depende_autorizacao';
}

// ------------------------------------------------------------------ QA Lote 04: listas como etiquetas (QA-17)

/** Provedores de e-mail gratuito: e-mail institucional é da empresa (decisão 29); só aviso, o backend não comprova. */
export const PROVEDORES_GRATUITOS = new Set([
  'gmail.com', 'googlemail.com', 'hotmail.com', 'hotmail.com.br', 'outlook.com', 'outlook.com.br', 'live.com', 'msn.com',
  'yahoo.com', 'yahoo.com.br', 'icloud.com', 'me.com', 'uol.com.br', 'bol.com.br', 'terra.com.br', 'ig.com.br',
  'protonmail.com', 'proton.me', 'aol.com', 'gmx.com', 'zoho.com',
]);

/** Regras de cada lista da política (mesmos critérios e textos do backend, RegrasListasPolitica). */
export interface RegraLista {
  /** Forma gravada (como o backend compara). */
  normalizar: (v: string) => string;
  /** Chave de duplicidade dentro da categoria. */
  chave: (v: string) => string;
  /** Motivo da recusa, ou nulo. */
  problema: (v: string) => string | null;
  /** Alerta que não impede gravar. */
  aviso?: (v: string) => string | null;
  /** Forma de exibição. */
  exibir?: (v: string) => string;
}

const FORMATO_DOMINIO = /^(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))+$/;

export function problemaDominio(d: string, sufixos: readonly string[], infra: readonly string[] = []): string | null {
  if (!d.trim()) return 'domínio vazio';
  if (d.length > 253 || !FORMATO_DOMINIO.test(d)) {
    return 'use só o nome do site, como exemplo.com.br: letras minúsculas sem acento, dígitos, hífen e pontos (sem https://, caminho, porta ou *)';
  }
  if (d.split('.').some((r) => r.startsWith('xn--'))) return 'domínio internacionalizado (xn--) não é aceito';
  const chave = chaveAssunto(d).replace(/^\.+|\.+$/g, '');
  if (sufixos.includes(chave)) return 'sufixo público: liberaria qualquer site terminado nele';
  if (infra.some((p) => chave === p || chave.endsWith(`.${p}`))) {
    return 'endereço de infraestrutura compartilhada (armazenamento ou hospedagem de terceiros): liberaria conteúdo de qualquer pessoa';
  }
  return null;
}

export function regraDominio(sufixos: readonly string[], infra: readonly string[] = []): RegraLista {
  return {
    normalizar: (v) => v.trim().toLowerCase(),
    chave: (v) => v.trim().toLowerCase().replace(/^\.+|\.+$/g, ''),
    problema: (v) => problemaDominio(v, sufixos, infra),
  };
}

export const REGRA_CEP: RegraLista = {
  normalizar: (v) => v.replace(/[\s.-]/g, ''),
  chave: (v) => v.replace(/\D/g, ''),
  problema: (v) => (/^[0-9]{8}$/.test(v) ? null : 'o CEP precisa ter 8 dígitos'),
  exibir: (v) => (/^[0-9]{8}$/.test(v) ? `${v.slice(0, 5)}-${v.slice(5)}` : v),
};

export const REGRA_EMAIL: RegraLista = {
  normalizar: (v) => v.trim().toLowerCase(),
  chave: (v) => v.trim().toLowerCase(),
  problema: (v) => (/^[^\s@,;<>()]+@[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(v) ? null : 'informe um endereço de e-mail completo, como contato@empresa.com.br'),
  aviso: (v) => (PROVEDORES_GRATUITOS.has(v.split('@')[1] ?? '') ? 'provedor gratuito: confirme que o endereço é da empresa, não de uma pessoa (decisão 29)' : null),
};

export function regraTermo(padrao: readonly string[]): RegraLista {
  const p = new Set(padrao.map(chaveAssunto));
  return {
    normalizar: (v) => v.trim(),
    chave: chaveAssunto,
    problema: (v) => (chaveAssunto(v) ? null : 'termo vazio'),
    aviso: (v) => (p.has(chaveAssunto(v)) ? 'já é termo padrão: não precisa ser repetido' : null),
  };
}
