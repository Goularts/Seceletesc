// Formatos do contrato (docs/laboratorio/contrato-api.md) e das rotas da supervisão (JSON em camelCase).

export type Papel = 'Atendente' | 'Supervisor' | 'Administrador' | string;

export interface Ambiente {
  laboratorio: boolean;
  motor: string;
  transporte: string;
  aviso: string;
}

export interface SessaoUsuario {
  usuario: string;
  empresa: string;
  papel: Papel;
  limitacoes: string[];
}

export interface NumeroLab {
  numero: string;
  operacional: boolean;
}

export interface ModoMotor {
  modo: string;
  descricao: string;
  marcador: string;
}

/** Medições do motor da própria empresa (execucoes_motor), sem conteúdo. Modelo só para o administrador. */
export interface MedicoesMotor {
  horas: number;
  chamadas: number;
  sucessos: number;
  falhasPorTipo: Record<string, number>;
  latenciaMediaMs: number | null;
  latenciaP90Ms: number | null;
  tokensEntradaMedios: number | null;
  tokensSaidaMedios: number | null;
  provedor: string | null;
  modelo: string | null;
}

/** Situação do motor para o painel (nunca decide nada no caminho da mensagem). */
export interface SituacaoMotor {
  disponivel: boolean;
  descricao: string;
  provedor: string;
  modelo: string | null;
  verificadoEm: string;
}

export interface SessaoCliente {
  token: string;
  numero: string;
  waId: string;
  expiraEm: string;
}

export type StatusSaida = null | 'aceita' | 'enviada' | 'entregue' | 'lida' | 'falhou';

export interface ItemCaixa {
  id: string;
  direcao: 'cliente' | 'empresa';
  texto: string;
  em: string;
  status: StatusSaida;
}

export interface CaixaCliente {
  versao: number;
  numero: string;
  waId: string;
  itens: ItemCaixa[];
}

export type EstadoConversa = 'Automatico' | 'TransferenciaPendente' | 'Humano';

export interface ResumoConversa {
  id: string;
  waIdCliente: string;
  estado: EstadoConversa | string;
  versaoEstado: number;
  ultimaMensagemClienteEm: string | null;
  dentroDaJanela24h: boolean;
  marcadaRetomadaHumana: boolean;
  retomadaEncerradaEm: string | null;
  retomadaMotivo: string | null;
  atribuidaA: string | null;
  numeroEmpresa: string | null;
  mensagensForaDeOperacao: number;
  ultimaForaDeOperacaoEm: string | null;
  sinaisPendentes: number;
  enviosCanceladosNaReativacao: number;
  enviosCanceladosNumeroInativo: number;
  temEnvioCanceladoNumeroInativo: boolean;
  temSinalPendente: boolean;
  temEnvioCanceladoNaReativacao: boolean;
  temMensagemForaDeOperacao: boolean;
  naFila: boolean;
  /** Nulos onde o telefone sai parcialmente oculto (decisão 53). */
  clienteId?: string | null;
  /** Apelido do cliente, só para o painel (decisão 58). */
  apelidoCliente?: string | null;
  /** Primeira mensagem do cliente ainda sem resposta (aviso de encaminhamento não conta); nulo sem pendência (QA Lote 02). */
  pendenteDesde?: string | null;
  /** QA-12: código da situação da pendência (só exibição; textos fixos na tela). */
  situacaoPendencia?: string | null;
  /** QA-12: quem responde pela conversa no quadro (`secretaria`, `aguardando_humano`, `humano`); não é permissão. */
  responsavel?: string | null;
}

export interface MensagemConversa {
  direcao: 'entrada' | 'saida' | string;
  texto: string;
  ocorridaEm: string;
  foraDeOperacao: boolean;
  id: string;
  vistaPor: string | null;
  vistaEm: string | null;
}

export interface DecisaoConversa {
  tipo: string;
  resultado: string;
  motivo: string | null;
  criadaEm: string;
}

export interface EnvioConversa {
  id: string;
  origem: string;
  status: string;
  motivo: string | null;
  criadaEm: string;
  motivoCodigo: string | null;
  autorId: string | null;
}

export interface DetalheConversa {
  conversa: ResumoConversa;
  mensagens: MensagemConversa[];
  decisoes: DecisaoConversa[];
  envios: EnvioConversa[];
}

export type CategoriaLinha = 'entrada' | 'ia' | 'validacao' | 'envio' | 'entrega' | 'humano' | 'estado' | 'sinal';

export interface ItemLinhaDoTempo {
  em: string;
  categoria: CategoriaLinha | string;
  tipo: string;
  mensagemId?: string | null;
  descricao: string;
}

export interface LinhaDoTempo {
  conversaId: string;
  itens: ItemLinhaDoTempo[];
}

export interface Indicador {
  id: string;
  nome: string;
  valor: number | null;
  unidade: string;
  definicao: string;
  disponivel: boolean;
  motivo?: string | null;
}

export interface Indicadores {
  rotulo: string;
  de: string;
  ate: string;
  indicadores: Indicador[];
  serie: { minuto: string; entrada: number; saida: number }[];
  bloqueiosPorMotivo: { motivo: string; total: number }[];
  conversasPorEstado: { estado: string; total: number }[];
}

export interface Cenario {
  id: string;
  nome: string;
  descricao: string;
}

export interface LimitesDisparo {
  numeros: number;
  clientes: number;
  mensagens: number;
  duracaoMaximaS: number;
  simultaneos: number;
  intervaloMinimoMs?: number;
}

export interface PedidoDisparo {
  cenario: string;
  numeros: string[];
  clientes: number;
  mensagensPorCliente: number;
  intervaloMs: number;
  semente: number;
  duracaoMaximaS: number;
}

export type SituacaoExecucao = 'agendada' | 'rodando' | 'pausada' | 'concluida' | 'interrompida' | string;

export interface Execucao {
  id: string;
  cenario: string;
  situacao: SituacaoExecucao;
  enviadas: number;
  total: number;
  respondidas: number;
  erros: number;
  inicio: string | null;
  fim: string | null;
  semente?: number;
  parametros: Partial<PedidoDisparo> | null;
  observacao?: string | null;
  iniciadaPor?: string | null;
}

export interface PedidoFalha {
  numero: string;
  tipo: 'codigo-meta' | 'conexao-recusada' | 'excecao' | 'falha-entrega';
  codigoMeta?: number;
  quantidade: number;
}

export interface MensagemNaoEnviada {
  id: string;
  conversaId: string;
  status: string;
  motivoCodigo: string | null;
  motivo: string | null;
  criadaEm: string;
  atualizadaEm: string;
}

export interface OcorrenciaWhatsApp {
  id: string;
  origem: string;
  wabaId: string | null;
  phoneNumberId: string | null;
  campo: string;
  evento: string;
  detalhe: string | null;
  recebidaEm: string;
}

export interface ResumoConhecimento {
  id: string;
  assunto: string;
  status: 'Rev' | 'Aprovado' | 'Rejeitado' | 'Revogado' | string;
  versaoVigente: number;
  ultimaVersao: number;
  temEdicaoPendente: boolean;
  criadoEm: string;
  precisaReavaliacao: boolean;
  /** Abrangência da vigente aprovada; sem aprovada, a da proposta (v1). */
  escopoTipo?: string | null;
  escopoRef?: string | null;
  escopoNumero?: string | null;
  /** Vigente passou da validade: fora de uso. */
  expirado?: boolean;
  /** Conversa de onde a sugestão nasceu (para o atendente, só nas sugestões dele). */
  conversaOrigem?: string | null;
  /** Por que a IA não vai usar o item (calculado pelo backend); vazio = pode ser usado nas conversas do escopo. */
  avisosUsoIa?: string[];
  /** Assunto do catálogo (QA Lote 01): gravado na aprovação; nulo enquanto o item nunca foi aprovado. */
  assuntoId?: string | null;
  /** Classificações da versão vigente aprovada. */
  classificacoes?: string[] | null;
  /** Validade da versão vigente aprovada. */
  validoAte?: string | null;
  /** A sugestão nasceu de uma orientação interna num atendimento. */
  nasceuEmAtendimento?: boolean;
  /** "fato" ou "orientacao_resposta" (decisão 81 a). */
  natureza?: string;
  /** Orientações de resposta aprovadas deste conhecimento (QA-25). */
  orientacoesAprovadas?: number;
  /** Estado operacional em três dimensões, calculado só pelo backend (QA-22). */
  estado?: EstadoOperacional | null;
  /** Título legível do assunto (QA-23), sem sufixos artificiais; o nome original continua em `assunto`. */
  assuntoTitulo?: string | null;
}

/** QA-22: conhecimento, autonomia e uso, separados. Códigos estáveis; texto e cor ficam na tela. */
export interface EstadoOperacional {
  conhecimento: 'em_revisao' | 'aprovado' | 'rejeitado' | 'revogado' | 'expirado' | 'sem_conhecimento' | string;
  autonomia: 'ia_autorizada' | 'aguardando_autorizacao' | 'exige_humano' | 'fora_dos_autorizados' | string;
  uso: 'em_uso' | 'nao_usado' | 'so_consulta_humana' | string;
  motivos: string[];
}

export interface EstadoAssunto { assunto: string; titulo: string; chave: string; estado: EstadoOperacional }

/** QA-25: orientação de resposta de um conhecimento. */
export interface OrientacaoResposta {
  id: string;
  itemId: string;
  finalidade: 'perguntar' | 'explicar' | 'encaminhar' | 'outra' | string;
  texto: string;
  status: string;
  versaoVigente: number;
  ultimaVersao: number;
  temEdicaoPendente: boolean;
  situacao: 'em_uso' | 'suspensa' | 'em_revisao' | 'rejeitada' | 'revogada' | string;
  motivos: string[];
  propostaPorNome: string | null;
  aprovadaPorNome: string | null;
  aprovadaEm: string | null;
  criadaEm: string;
}

/** QA-23: agrupamento determinístico (só apresentação). */
export interface RegistroConhecimentoGrupo {
  id: string; assuntoOriginal: string; titulo: string; status: string; estado: EstadoOperacional | null;
  escopoTipo: string | null; escopoNumero: string | null; classificacoes: string[]; validoAte: string | null; versao: number;
  associado: boolean; separado: boolean;
}

export interface SolicitacaoGrupo { mensagemId: string; conversaId: string; numeroEmpresa: string | null; texto: string; recebidaEm: string; associada: boolean }

export interface GrupoAssunto {
  chave: string; titulo: string; conceitos: string[]; variacoes: string[]; conhecimentos: RegistroConhecimentoGrupo[];
  assuntosNaPolitica: string[]; quantidadeSolicitacoes: number; solicitacoesRecentes: SolicitacaoGrupo[];
  solicitacoesPorNumero: Record<string, number>; origem: 'algoritmo' | 'ajuste_humano' | string; justificativa: string; estado: EstadoOperacional;
}

export interface AjusteAgrupamento {
  id: string; tipo: 'equivalencia' | 'associacao' | 'separacao' | string; chaveOrigem: string | null; chaveDestino: string | null;
  alvoTipo: string | null; alvoId: string | null; criadoPorNome: string | null; criadoEm: string; semEfeito: boolean;
}

export interface PainelAgrupamentoAssuntos {
  versao: string; grupos: GrupoAssunto[]; solicitacoesSemAssunto: number; solicitacoesConsideradas: number; ajustes: AjusteAgrupamento[];
}

export interface VersaoConhecimento {
  versao: number;
  conteudo: string;
  classificacoes: string[];
  escopoTipo: string;
  escopoRef: string | null;
  validoAte: string | null;
  origem: string;
  aprovadaPor: string | null;
  aprovadaEm: string | null;
  criadaEm: string;
  escopoNumero: string | null;
  propostaPor?: string | null;
  propostaPorNome?: string | null;
  aprovadaPorNome?: string | null;
  /** Só para supervisor e administrador. */
  rejeitadaPorNome?: string | null;
  rejeitadaEm?: string | null;
  motivoRejeicao?: string | null;
}

export interface DetalheConhecimento {
  item: ResumoConhecimento;
  versoes: VersaoConhecimento[];
  auditoria: { tipo: string; dados: unknown; ocorridoEm: string }[];
}

export interface PermissoesConhecimento {
  classificacoes: string[];
  escopoTipo: string | null;
  escopoRef: string | null;
  validoAte: string | null;
  escopoNumero?: string | null;
}

export interface ResultadoAcao {
  versao: number | null;
  id: string | null;
  detalhe: string | null;
}

export const CLASSIFICACOES = ['Publico', 'Interno', 'Temporario', 'Cliente', 'Negociacao', 'Excecao', 'Restrito'] as const;
/** Escopos em uso. `Proposta` fica fora (decisão 18). */
export const ESCOPOS = ['Empresa', 'Cliente', 'Atendimento'] as const;

export interface Aviso {
  tipo: string;
  conversaId: string | null;
  evento: string;
  em: string;
}

/** Política vigente (`GET /supervisao/politica`): versão imutável e o conteúdo como o backend gravou. */
export interface PoliticaPublicada {
  versao: number;
  conteudo: Record<string, unknown>;
}

/** Piso das políticas fundamentais (invariante 25), vindo do código do backend. */
export interface PisoPolitica {
  classificacoesNuncaAutomaticas: string[];
  termosCompromissoPadrao: string[];
  /** QA-17: sufixos públicos que não podem ser liberados (mesma lista do backend; ausente em servidor antigo). */
  sufixosPublicos?: string[];
  /** Recusados também com qualquer subdomínio (armazenamento e hospedagem de terceiros). */
  infraestruturaCompartilhada?: string[];
}

/** Cadastro da empresa (QA-01, decisão 60). Nada daqui vai à IA como conhecimento. */
export interface PerfilEmpresa {
  versao: number;
  nomeFantasia: string;
  fusoHorario: string;
  gravadoEm: string;
  gravadoPorNome: string | null;
}

export interface CadastroEmpresa {
  /** Identificação técnica da empresa em uso; não muda com o nome. */
  empresaId: string;
  /** Nome dado pelo operador da plataforma ao criar a empresa. */
  nomeCadastroPlataforma: string;
  /** Nulo = cadastro ainda não feito pelo administrador. */
  perfil: PerfilEmpresa | null;
  fusosPermitidos: string[];
}

/** Assunto do catálogo (MEL-012): identidade estável; o tratamento fica na política. */
export interface AssuntoCatalogo {
  id: string;
  nome: string;
  /** aprovacao | politica | migracao */
  origem: string;
  criadoEm: string;
}

export interface VersaoPoliticaResumo {
  versao: number;
  publicadaEm: string;
  publicadaPorNome: string | null;
  assuntosAutonomos: string[];
  assuntosExigemHumano: string[];
}
