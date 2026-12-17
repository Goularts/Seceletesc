import { chamar, type OpcoesChamada, type Resultado } from './http';
import { ehGuid, ehIdExecucao } from '../util/texto';
import type {
  Ambiente, AssuntoCatalogo, CadastroEmpresa, Cenario, DetalheConhecimento, DetalheConversa, EstadoAssunto, Execucao, Indicadores, LimitesDisparo,
  OrientacaoResposta, PainelAgrupamentoAssuntos,
  LinhaDoTempo, MedicoesMotor, SituacaoMotor, MensagemNaoEnviada, ModoMotor, NumeroLab, OcorrenciaWhatsApp, PedidoDisparo, PedidoFalha,
  PermissoesConhecimento, PisoPolitica, PoliticaPublicada, ResultadoAcao, ResumoConhecimento, ResumoConversa, SessaoCliente, SessaoUsuario, VersaoPoliticaResumo,
} from './tipos';


const ID_INVALIDO = <T>(): Promise<Resultado<T>> =>
  Promise.resolve({ ok: false, status: 0, mensagem: 'identificador inválido: pedido não enviado', indisponivel: false });

/** Sem autenticação: só diz que é o laboratório (base da faixa SANDBOX). */
export function obterAmbiente(): Promise<Resultado<Ambiente>> {
  return chamar<Ambiente>('/laboratorio/ambiente', {});
}

/**
 * Cliente operacional (`/supervisao/**`). A chave do usuário vai só no cabeçalho Authorization: nunca em URL, log ou
 * localStorage. Ids são validados como GUID antes de entrar na URL; parâmetros de consulta passam por URLSearchParams.
 */
export class ApiSupervisao {
  readonly #chave: string;

  constructor(chave: string) {
    this.#chave = chave;
  }

  #chamar<T>(rota: string, op?: OpcoesChamada): Promise<Resultado<T>> {
    return chamar<T>(rota, { Authorization: `Bearer ${this.#chave}` }, op);
  }

  #conversa<T>(id: string, sufixo: string, op?: OpcoesChamada): Promise<Resultado<T>> {
    return ehGuid(id) ? this.#chamar<T>(`/supervisao/conversas/${id}${sufixo}`, op) : ID_INVALIDO<T>();
  }

  #conhecimento<T>(id: string, sufixo: string, op?: OpcoesChamada): Promise<Resultado<T>> {
    return ehGuid(id) ? this.#chamar<T>(`/supervisao/conhecimento/${id}${sufixo}`, op) : ID_INVALIDO<T>();
  }

  #disparo<T>(id: string, sufixo: string, op?: OpcoesChamada): Promise<Resultado<T>> {
    return ehIdExecucao(id) ? this.#chamar<T>(`/supervisao/laboratorio/disparos/${encodeURIComponent(id)}${sufixo}`, { podeNaoExistir: true, ...op }) : ID_INVALIDO<T>();
  }

  // ------------------------------------------------------------------ laboratório
  sessao() { return this.#chamar<SessaoUsuario>('/supervisao/laboratorio/sessao'); }
  numeros() { return this.#chamar<NumeroLab[]>('/supervisao/laboratorio/numeros', { podeNaoExistir: true }); }
  modosMotor() { return this.#chamar<ModoMotor[]>('/supervisao/laboratorio/motor/modos', { podeNaoExistir: true }); }
  medicoesMotor() { return this.#chamar<MedicoesMotor>('/supervisao/laboratorio/motor/medicoes', { podeNaoExistir: true }); }
  situacaoMotor() { return this.#chamar<SituacaoMotor>('/supervisao/laboratorio/motor/situacao', { podeNaoExistir: true }); }
  abrirSessaoCliente(numero: string, waId: string) {
    return this.#chamar<SessaoCliente>('/supervisao/laboratorio/simulador/sessoes', { metodo: 'POST', corpo: { numero, waId }, podeNaoExistir: true });
  }
  ingressoTempoReal() {
    return this.#chamar<{ ingresso: string; expiraEm: string }>('/supervisao/laboratorio/tempo-real/ingresso', { metodo: 'POST', podeNaoExistir: true });
  }
  indicadores(horas: number) {
    const h = Math.min(24, Math.max(1, Math.trunc(horas) || 1));
    return this.#chamar<Indicadores>(`/supervisao/laboratorio/indicadores?${new URLSearchParams({ horas: String(h) })}`, { podeNaoExistir: true });
  }
  linhaDoTempo(conversaId: string) {
    return ehGuid(conversaId)
      ? this.#chamar<LinhaDoTempo>(`/supervisao/laboratorio/conversas/${conversaId}/linha-do-tempo`, { podeNaoExistir: true })
      : ID_INVALIDO<LinhaDoTempo>();
  }
  programarFalha(p: PedidoFalha) {
    return this.#chamar<unknown>('/supervisao/laboratorio/transporte/falhas', { metodo: 'POST', corpo: p, podeNaoExistir: true });
  }
  cenarios() { return this.#chamar<Cenario[]>('/supervisao/laboratorio/disparos/cenarios', { podeNaoExistir: true }); }
  limites() { return this.#chamar<LimitesDisparo>('/supervisao/laboratorio/disparos/limites', { podeNaoExistir: true }); }
  execucoes() { return this.#chamar<Execucao[]>('/supervisao/laboratorio/disparos', { podeNaoExistir: true }); }
  execucao(id: string) { return this.#disparo<Execucao>(id, ''); }
  disparar(p: PedidoDisparo) {
    return this.#chamar<{ id: string }>('/supervisao/laboratorio/disparos', { metodo: 'POST', corpo: p, podeNaoExistir: true });
  }
  controlarExecucao(id: string, acao: 'pausar' | 'retomar' | 'interromper') {
    return this.#disparo<unknown>(id, `/${acao}`, { metodo: 'POST' });
  }

  // ------------------------------------------------------------------ supervisão (F2 a M2)
  conversas(filtro: { estado?: string; foraDeOperacao?: boolean; sinalPendente?: boolean } = {}) {
    const q = new URLSearchParams();
    if (filtro.estado) q.set('estado', filtro.estado);
    if (filtro.foraDeOperacao) q.set('foraDeOperacao', 'true');
    if (filtro.sinalPendente) q.set('sinalPendente', 'true');
    const s = q.toString();
    return this.#chamar<ResumoConversa[]>(`/supervisao/conversas${s ? `?${s}` : ''}`);
  }
  conversa(id: string) { return this.#conversa<DetalheConversa>(id, ''); }
  assumir(id: string) { return this.#conversa<ResultadoAcao>(id, '/assumir', { metodo: 'POST' }); }
  liberar(id: string, versaoEsperada: number) { return this.#conversa<ResultadoAcao>(id, '/liberar', { metodo: 'POST', corpo: { versaoEsperada } }); }
  responder(id: string, texto: string) { return this.#conversa<ResultadoAcao>(id, '/responder', { metodo: 'POST', corpo: { texto } }); }
  orientar(id: string, texto: string, assunto: string) { return this.#conversa<ResultadoAcao>(id, '/orientar', { metodo: 'POST', corpo: { texto, assunto } }); }
  atribuir(id: string, responsavel: string | null) {
    if (responsavel !== null && !ehGuid(responsavel)) return ID_INVALIDO<ResultadoAcao>();
    return this.#conversa<ResultadoAcao>(id, '/atribuir', { metodo: 'POST', corpo: { responsavel } });
  }
  marcarVisto(id: string, mensagens: string[]) {
    if (!mensagens.every(ehGuid)) return ID_INVALIDO<ResultadoAcao>();
    return this.#conversa<ResultadoAcao>(id, '/sinais/visto', { metodo: 'POST', corpo: { mensagens } });
  }
  /** Apelido do cliente da conversa (decisão 58); vazio remove. */
  definirApelido(id: string, apelido: string) { return this.#conversa<ResultadoAcao>(id, '/apelido', { metodo: 'POST', corpo: { apelido } }); }
  encerrarRetomada(id: string, motivo: string) { return this.#conversa<ResultadoAcao>(id, '/encerrar-retomada', { metodo: 'POST', corpo: { motivo } }); }
  minhasNaoEnviadas() { return this.#chamar<MensagemNaoEnviada[]>('/supervisao/minhas-mensagens-nao-enviadas'); }
  ocorrencias() { return this.#chamar<OcorrenciaWhatsApp[]>('/supervisao/whatsapp/ocorrencias'); }

  // ------------------------------------------------------------------ conhecimento (F3)
  conhecimentos(status?: string, reavaliacao?: boolean) {
    const q = new URLSearchParams();
    if (status) q.set('status', status);
    if (reavaliacao) q.set('reavaliacao', 'true');
    const s = q.toString();
    return this.#chamar<ResumoConhecimento[]>(`/supervisao/conhecimento${s ? `?${s}` : ''}`);
  }
  conhecimento(id: string) { return this.#conhecimento<DetalheConhecimento>(id, ''); }
  sugerir(assunto: string, conteudo: string, sugeridas: PermissoesConhecimento | null) {
    return this.#chamar<ResultadoAcao>('/supervisao/conhecimento', { metodo: 'POST', corpo: { assunto, conteudo, sugeridas } });
  }
  aprovar(id: string, versaoProposta: number, permissoes: PermissoesConhecimento) {
    return this.#conhecimento<ResultadoAcao>(id, '/aprovar', { metodo: 'POST', corpo: { versaoProposta, permissoes } });
  }
  /** Nova versão pendente; a vigente continua valendo até a aprovação. */
  editar(id: string, versaoBase: number, conteudo: string, permissoes: PermissoesConhecimento) {
    return this.#conhecimento<ResultadoAcao>(id, '/editar', { metodo: 'POST', corpo: { versaoBase, conteudo, permissoes } });
  }
  rejeitar(id: string, motivo: string) { return this.#conhecimento<ResultadoAcao>(id, '/rejeitar', { metodo: 'POST', corpo: { motivo } }); }
  revogar(id: string, motivo: string) { return this.#conhecimento<ResultadoAcao>(id, '/revogar', { metodo: 'POST', corpo: { motivo } }); }

  // ------------------------------------------------------------------ orientações de resposta (QA-25, decisão 81 a)
  orientacoes(id: string) { return this.#conhecimento<OrientacaoResposta[]>(id, '/orientacoes'); }
  sugerirOrientacao(id: string, finalidade: string, texto: string) {
    return this.#conhecimento<ResultadoAcao>(id, '/orientacoes', { metodo: 'POST', corpo: { finalidade, texto } });
  }
  editarOrientacao(id: string, versaoBase: number, texto: string) {
    return ehGuid(id) ? this.#chamar<ResultadoAcao>(`/supervisao/orientacoes/${id}/editar`, { metodo: 'POST', corpo: { versaoBase, texto } }) : ID_INVALIDO<ResultadoAcao>();
  }
  aprovarOrientacao(id: string, versaoProposta: number) {
    return ehGuid(id) ? this.#chamar<ResultadoAcao>(`/supervisao/orientacoes/${id}/aprovar`, { metodo: 'POST', corpo: { versaoProposta } }) : ID_INVALIDO<ResultadoAcao>();
  }
  rejeitarOrientacao(id: string, motivo: string) {
    return ehGuid(id) ? this.#chamar<ResultadoAcao>(`/supervisao/orientacoes/${id}/rejeitar`, { metodo: 'POST', corpo: { motivo } }) : ID_INVALIDO<ResultadoAcao>();
  }
  revogarOrientacoes(orientacoes: string[], motivo: string) {
    return orientacoes.every(ehGuid)
      ? this.#chamar<ResultadoAcao>('/supervisao/orientacoes/revogar', { metodo: 'POST', corpo: { orientacoes, motivo } })
      : ID_INVALIDO<ResultadoAcao>();
  }

  // ------------------------------------------------------------------ estado dos assuntos e agrupamento (QA-22, QA-23)
  estadoAssuntos() { return this.#chamar<EstadoAssunto[]>('/supervisao/politica/assuntos-estado'); }
  agrupamentoAssuntos() { return this.#chamar<PainelAgrupamentoAssuntos>('/supervisao/agrupamento-assuntos'); }
  ajustarAgrupamento(ajuste: { tipo: string; chaveOrigem?: string | null; chaveDestino?: string | null; alvoTipo?: string | null; alvoId?: string | null }) {
    if (ajuste.alvoId && !ehGuid(ajuste.alvoId)) return ID_INVALIDO<ResultadoAcao>();
    return this.#chamar<ResultadoAcao>('/supervisao/agrupamento-assuntos/ajustes', { metodo: 'POST', corpo: ajuste });
  }
  desfazerAjuste(id: string) {
    return ehGuid(id) ? this.#chamar<ResultadoAcao>(`/supervisao/agrupamento-assuntos/ajustes/${id}/desfazer`, { metodo: 'POST' }) : ID_INVALIDO<ResultadoAcao>();
  }

  politica() { return this.#chamar<PoliticaPublicada>('/supervisao/politica'); }
  pisoPolitica() { return this.#chamar<PisoPolitica>('/supervisao/politica/piso', { podeNaoExistir: true }); }
  /** Nova versão sobre a que o administrador viu; 409 com versaoAtual = a política mudou nesse meio-tempo. */
  publicarPolitica(versaoEsperada: number, conteudo: Record<string, unknown>) {
    return this.#chamar<ResultadoAcao>('/supervisao/politica', { metodo: 'PUT', corpo: { versaoEsperada, conteudo } });
  }
  /** Versões publicadas (histórico do tratamento dos assuntos); só administrador. */
  versoesPolitica() { return this.#chamar<VersaoPoliticaResumo[]>('/supervisao/politica/versoes'); }
  /** Catálogo de assuntos com identificação estável; só administrador. */
  assuntos() { return this.#chamar<AssuntoCatalogo[]>('/supervisao/assuntos'); }

  // ------------------------------------------------------------------ cadastro da empresa (QA-01)
  empresa() { return this.#chamar<CadastroEmpresa>('/supervisao/empresa'); }
  /** Nova versão sobre a que o administrador viu (0 = primeira); 409 = mudou nesse meio-tempo. */
  gravarEmpresa(versaoEsperada: number, nomeFantasia: string, fusoHorario: string) {
    return this.#chamar<ResultadoAcao>('/supervisao/empresa', { metodo: 'PUT', corpo: { versaoEsperada, nomeFantasia, fusoHorario } });
  }
}
