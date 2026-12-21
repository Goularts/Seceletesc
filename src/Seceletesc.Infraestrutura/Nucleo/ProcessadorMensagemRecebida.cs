using Npgsql;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Respostas;
using Seceletesc.Dominio.Tenants;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Criptografia;

namespace Seceletesc.Infraestrutura.Nucleo;

/// <param name="NumeroEmpresa">phone_number_id que recebeu a mensagem (o número da empresa que o cliente usou). Define o número de saída.</param>
public sealed record MensagemRecebida(Guid TenantId, string WaIdCliente, string Texto, string Wamid, DateTimeOffset RecebidaEm, string? NumeroEmpresa = null);

public enum ResultadoProcessamento
{
    /// <summary>Mesmo wamid já processado (reenvio do webhook), ou a mensagem já foi tratada.</summary>
    Duplicada,

    /// <summary>Conversa não está em modo automático, mensagem anterior à liberação, ou há mensagem mais nova: a IA não age.</summary>
    SemAcaoDaIa,

    /// <summary>Resposta aprovada pelo validador e colocada na fila de envio.</summary>
    RespostaEnfileirada,

    /// <summary>Resposta bloqueada (ou impossível): automação interrompida, supervisão acionada.</summary>
    Transferida,

    /// <summary>Mensagem registrada e na fila da IA (o trabalhador da IA trata depois).</summary>
    Registrada,
}

/// <summary>
/// Orquestra uma mensagem recebida (operacao-chatbot.md, seção 2; plano técnico, seções 4 e 4.8), em duas etapas:
/// <list type="number">
/// <item><see cref="RegistrarAsync"/> (no webhook): mascara e cifra dados protegidos, grava a mensagem (idempotente pelo
/// wamid) e, se a IA pode agir, põe na fila da IA. Rápido e durável.</item>
/// <item><see cref="TratarAsync"/> (no trabalhador da IA): monta o contexto mínimo, pede o rascunho ao motor de IA FORA
/// de qualquer transação, valida no backend sobre o estado ATUAL e só então enfileira o envio. A decisão sai uma única
/// vez: quem tira a mensagem da fila na transação da decisão decide.</item>
/// </list>
/// Bloqueio nunca gera nova tentativa: a conversa vai para supervisão (invariante 7).
/// </summary>
public sealed class ProcessadorMensagemRecebida(
    NpgsqlDataSource dataSourceApp,
    IResolvedorMotor resolvedorMotor,
    CifradorDadosProtegidos cifrador,
    TimeProvider relogio,
    bool iaHabilitada = true,
    TimeSpan? idadeMaximaNaFila = null,
    string fusoHorario = ProcessadorMensagemRecebida.FusoPadrao)
{
    /// <summary>
    /// Fuso da data informada ao motor (decisão 69) quando a empresa ainda não tem cadastro (QA Lote 01, MEL-035).
    /// Com cadastro, vale o fuso do perfil vigente, lido na mesma transação que monta o contexto.
    /// </summary>
    public const string FusoPadrao = "America/Sao_Paulo";

    /// <summary>Um motor só para todas as empresas (testes, laboratório).</summary>
    public ProcessadorMensagemRecebida(
        NpgsqlDataSource dataSourceApp, IMotorIA motor, CifradorDadosProtegidos cifrador, TimeProvider relogio,
        bool iaHabilitada = true, TimeSpan? idadeMaximaNaFila = null, string fusoHorario = FusoPadrao)
        : this(dataSourceApp, new ResolvedorFixo(motor), cifrador, relogio, iaHabilitada, idadeMaximaNaFila, fusoHorario)
    {
    }

    private readonly TimeZoneInfo _fuso = TimeZoneInfo.FindSystemTimeZoneById(fusoHorario);

    public const int LimiteHistorico = 20;

    /// <summary>Tentativas de tratamento (lease vencido, erro) antes de desistir e acionar a supervisão.</summary>
    public const int MaximoTentativas = 3;

    /// <summary>Padrão de escalonamento por atraso (a política de cada empresa define o seu; ver PoliticaTenant).</summary>
    public static readonly TimeSpan IdadeMaximaNaFilaPadrao = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Tempo máximo do motor de IA, abaixo do lease da fila (120 s). O modelo local leva até ~75 s para carregar a frio;
    /// o laboratório o aquece antes de abrir (MOTOR-IA.md).
    /// </summary>
    public static readonly TimeSpan TempoMaximoMotor = TimeSpan.FromSeconds(90);

    private readonly ExecutorTenant _executor = new(dataSourceApp);

    /// <summary>Registra e trata em seguida (uso direto, testes). O webhook usa só <see cref="RegistrarAsync"/>.</summary>
    public async Task<ResultadoProcessamento> ProcessarAsync(MensagemRecebida msg, CancellationToken ct = default)
    {
        var (resultado, mensagemId) = await RegistrarAsync(msg, ct).ConfigureAwait(false);
        return resultado == ResultadoProcessamento.Registrada
            ? await TratarAsync(msg.TenantId, mensagemId!.Value, ct).ConfigureAwait(false)
            : resultado;
    }

    /// <summary>Etapa 1: grava a mensagem do cliente e, se a IA pode agir, põe na fila da IA.</summary>
    public async Task<(ResultadoProcessamento Resultado, Guid? MensagemId)> RegistrarAsync(MensagemRecebida msg, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(msg);

        // Dados protegidos saem antes de qualquer gravação. Se a detecção falhar, o texto inteiro é tratado
        // como protegido e a IA não participa (falha fechada).
        TextoMascarado mascarado;
        var deteccaoFalhou = false;
        try
        {
            mascarado = DetectorDadosProtegidos.Mascarar(msg.Texto);
        }
        catch (Exception e) when (e is System.Text.RegularExpressions.RegexMatchTimeoutException or PlatformNotSupportedException)
        {
            deteccaoFalhou = true;
            mascarado = new TextoMascarado(
                "[CONTEÚDO RETIDO: verificação de dados protegidos indisponível]",
                [new OcorrenciaDadoProtegido(CategoriaDadoProtegido.Documento, 0, msg.Texto.Length, msg.Texto)]);
        }

        return await _executor.ExecutarAsync(msg.TenantId, async (c, tx, t) =>
        {
            var cliente = await RepositorioNucleo.ObterOuCriarClienteAsync(c, tx, msg.TenantId, msg.WaIdCliente, t).ConfigureAwait(false);
            var conversa = await RepositorioNucleo.ObterOuCriarConversaComTravaAsync(c, tx, msg.TenantId, cliente.Id, msg.NumeroEmpresa, t).ConfigureAwait(false);

            var mensagemId = Guid.NewGuid();
            if (!await RepositorioNucleo.InserirMensagemAsync(c, tx, mensagemId, msg.TenantId, conversa.Id, "entrada", mascarado.Texto, msg.Wamid, msg.RecebidaEm, t).ConfigureAwait(false))
            {
                return (ResultadoProcessamento.Duplicada, (Guid?)null);
            }

            await CifrarAsync(c, tx, msg.TenantId, conversa.Id, mensagemId, mascarado, t).ConfigureAwait(false);

            conversa.RegistrarMensagemDoCliente(msg.RecebidaEm);
            await RepositorioNucleo.SalvarConversaAsync(c, tx, conversa, t).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, msg.TenantId, conversa.Id, "mensagem_recebida",
                new { mensagem = mensagemId, dados_protegidos = mascarado.Ocorrencias.Select(o => o.Categoria.ToString()) }, t).ConfigureAwait(false);

            // Número sem autorização operacional, com envio desligado ou conta desconectada (decisão 36): a mensagem fica
            // registrada para auditoria e supervisão, mas a IA não a processa e nada é gerado nem enviado.
            if (!await RepositorioNucleo.NumeroDaConversaOperacionalAsync(c, tx, conversa.Id, msg.RecebidaEm, t).ConfigureAwait(false))
            {
                await RepositorioNucleo.MarcarForaDeOperacaoAsync(c, tx, msg.TenantId, conversa.Id, mensagemId, t).ConfigureAwait(false);
                return (ResultadoProcessamento.SemAcaoDaIa, (Guid?)null);
            }

            if (!conversa.IaPodeTratarMensagemRecebidaEm(msg.RecebidaEm))
            {
                return (ResultadoProcessamento.SemAcaoDaIa, (Guid?)null);
            }

            // Processamento da IA desligado: ninguém responderia. A mensagem vai para um humano já (revisão da F4, S4).
            if (!iaHabilitada)
            {
                var politicaAtual = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, msg.TenantId, t).ConfigureAwait(false);
                await TransferirAsync(c, tx, conversa, politicaAtual, "processamento_da_ia_desligado", t).ConfigureAwait(false);
                return (ResultadoProcessamento.Transferida, (Guid?)null);
            }

            await using (var fila = RepositorioNucleo.Cmd(c, tx, """
                insert into fila_ia (mensagem_id, tenant_id, conversa_id, deteccao_falhou) values (@m, @t, @c, @d)
                """))
            {
                fila.Parameters.AddWithValue("m", mensagemId);
                fila.Parameters.AddWithValue("t", msg.TenantId);
                fila.Parameters.AddWithValue("c", conversa.Id);
                fila.Parameters.AddWithValue("d", deteccaoFalhou);
                await fila.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            return (ResultadoProcessamento.Registrada, (Guid?)mensagemId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Etapa 2: trata uma mensagem da fila da IA. Seguro para repetir (queda no meio, lease vencido): sem a linha na fila,
    /// não decide de novo. Só a mensagem mais recente da conversa é respondida; as anteriores saem da fila sem resposta
    /// (a mais nova é tratada com o histórico completo).
    /// </summary>
    public async Task<ResultadoProcessamento> TratarAsync(Guid tenantId, Guid mensagemId, CancellationToken ct = default)
    {
        // ---------- Transação 1: conferir e montar o contexto
        var preparo = await _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            var item = await ItemDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false);
            if (item is null)
            {
                return Preparo.JaTratada;
            }

            var conversa = (await RepositorioNucleo.ObterConversaComTravaAsync(c, tx, item.Value.ConversaId, t).ConfigureAwait(false))!;
            if (!conversa.IaPodeTratarMensagemRecebidaEm(item.Value.RecebidaEm))
            {
                await TirarDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false);
                return Preparo.SemAcao;
            }

            // O número deixou de estar operacional depois do registro (decisão 36): sai da fila sem ir ao motor. O marco de
            // reativação (decisão 40) foi conferido no registro: mensagem na fila foi recebida em operação. Se ficou parada
            // durante uma pausa, o limite de atraso da política a leva a um humano (revisão da M1c, G2).
            if (!await RepositorioNucleo.NumeroDaConversaOperacionalAsync(c, tx, conversa.Id, null, t).ConfigureAwait(false))
            {
                await TirarDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false);
                await RepositorioNucleo.MarcarForaDeOperacaoAsync(c, tx, tenantId, conversa.Id, mensagemId, t).ConfigureAwait(false);
                return Preparo.SemAcao;
            }

            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, tenantId, t).ConfigureAwait(false);

            // Falha na detecção de dados protegidos vai para um humano antes de qualquer agrupamento: o pedido não pode
            // sumir dentro da resposta a outra mensagem (revisão da F4.5, G4).
            if (item.Value.DeteccaoFalhou)
            {
                await TirarDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false);
                await TransferirAsync(c, tx, conversa, politica, "deteccao_dados_protegidos_indisponivel", t).ConfigureAwait(false);
                return Preparo.Transferida;
            }

            if (await TratarMensagemMaisNovaAsync(c, tx, conversa, politica, mensagemId, t).ConfigureAwait(false) is { } desfecho)
            {
                return desfecho == ResultadoProcessamento.Transferida ? Preparo.Transferida : Preparo.SemAcao;
            }

            var (maisNovaConhecida, _) = await MensagensMaisNovasAsync(c, tx, conversa.Id, mensagemId, t).ConfigureAwait(false);

            // Sem resposta automática: falha de detecção, sem política, tentativas esgotadas ou atraso acima do limite de
            // escalonamento da política (resposta atrasada não é resposta pertinente). Tudo vai para um humano.
            var atraso = relogio.GetUtcNow() - item.Value.RecebidaEm;
            var limiteEscalonamento = idadeMaximaNaFila ?? politica?.AtrasoEscalonamentoFila ?? IdadeMaximaNaFilaPadrao;
            var motivo = item.Value.DeteccaoFalhou ? "deteccao_dados_protegidos_indisponivel"
                : politica is null ? "politica_ausente"
                : item.Value.Tentativas > MaximoTentativas ? "tentativas_esgotadas"
                : atraso > limiteEscalonamento ? "mensagem_atrasada_escalonada"
                : null;

            // Monitoramento: atraso acima do limite de aviso fica registrado, mesmo quando a IA ainda responde.
            if (motivo is null && politica is not null && atraso > politica.AtrasoAvisoFila)
            {
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "mensagem_atrasada",
                    new { mensagem = mensagemId, atraso_segundos = (int)atraso.TotalSeconds }, t).ConfigureAwait(false);
            }
            if (motivo is not null || politica is null)
            {
                await TirarDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false);
                await TransferirAsync(c, tx, conversa, politica, motivo ?? "politica_ausente", t).ConfigureAwait(false);
                return Preparo.Transferida;
            }

            var agora = relogio.GetUtcNow();
            var elegiveis = (await RepositorioNucleo.ListarFontesCandidatasAsync(c, tx, conversa, t).ConfigureAwait(false))
                .Where(f => ElegibilidadeConhecimento.EhElegivel(f, politica, conversa, agora))
                .ToList();
            var historico = await RepositorioNucleo.ListarHistoricoAsync(c, tx, conversa.Id, LimiteHistorico, t).ConfigureAwait(false);

            // Referências curtas por chamada (F1, F2...): o modelo não vê nem copia identificadores (revisão preventiva).
            var conhecimentos = elegiveis
                .Select((f, i) => new ConhecimentoContexto(f.ItemId, f.Versao, f.Assunto, f.Conteudo) { Referencia = "F" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) })
                .ToList();

            // Orientações de resposta (decisão 81 a) dos itens entregues: só as aprovadas, vigentes, que acompanham o item
            // elegível e cujo texto ainda passa nas recusas da política vigente. Instrução, nunca fonte citável.
            // Só cordialidade não recebe orientações: é a única situação em que o validador aceita a resposta social, e ela
            // não as usa (operacao-chatbot.md, seção 3; revisão final do lote 05, guardião 3).
            var respondidas = MensagensRespondidas(historico, item.Value.TextoMascarado);
            var orientacoes = Dominio.Envio.ValidadorEnvio.SoCordialidade(respondidas)
                ? []
                : await OrientacoesAsync(c, tx, elegiveis, conhecimentos, politica, conversa, agora, t).ConfigureAwait(false);
            // Fuso do cadastro da empresa (lista fechada, conferida na inicialização e no banco); sem cadastro, o do processo.
            var fusoEmpresa = await RepositorioNucleo.FusoDaEmpresaAsync(c, tx, t).ConfigureAwait(false);
            var temporal = fusoEmpresa is null
                ? new ContextoTemporal(TimeZoneInfo.ConvertTime(agora, _fuso), fusoHorario)
                : new ContextoTemporal(TimeZoneInfo.ConvertTime(agora, FusosHorarios.Resolver(fusoEmpresa)), fusoEmpresa);
            var esclarecimentos = await RepositorioNucleo.ContarEsclarecimentosAsync(c, tx, conversa.Id, conversa.VersaoEstado, t).ConfigureAwait(false);
            var contexto = new ContextoModelo(historico, conhecimentos, [.. politica.AssuntosAutonomos], item.Value.TextoMascarado)
            {
                AssuntosExigemHumano = [.. politica.AssuntosExigemHumano],
                Temporal = temporal,
                RespostaSocialPermitida = politica.RespostaSocialPermitida,
                EsclarecimentoPermitido = politica.EsclarecimentoPermitido,
                EsclarecimentosFeitos = esclarecimentos,
                Orientacoes = [.. orientacoes.Select(o => o.Contexto)],
            };

            var marco = await RepositorioNucleo.MarcoReativacaoAsync(c, tx, conversa.Id, t).ConfigureAwait(false);
            return new Preparo(conversa.Id, conversa.VersaoEstado, contexto, elegiveis.Select(f => f.Chave).ToHashSet(), politica, maisNovaConhecida, marco)
            {
                Referencias = conhecimentos.ToDictionary(k => k.Referencia, k => new ChaveFonte(k.ItemId, k.Versao), StringComparer.Ordinal),
                MensagensRespondidas = respondidas,
                OrientacoesEntregues = [.. orientacoes.Select(o => o.Chave)],
            };
        }, ct).ConfigureAwait(false);

        if (preparo == Preparo.JaTratada)
        {
            return ResultadoProcessamento.Duplicada;
        }

        if (preparo == Preparo.SemAcao)
        {
            return ResultadoProcessamento.SemAcaoDaIa;
        }

        if (preparo == Preparo.Transferida)
        {
            return ResultadoProcessamento.Transferida;
        }

        // ---------- Motor de IA, fora de transação. Qualquer falha é falha técnica tipificada (bloqueio e supervisão).
        RespostaMotor resposta;
        var inicioMotor = System.Diagnostics.Stopwatch.GetTimestamp();
        var metadadosPadrao = MetadadosMotor.Desconhecido;
        try
        {
            var motor = await resolvedorMotor.ObterAsync(tenantId, ct).ConfigureAwait(false);
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TempoMaximoMotor);
            try
            {
                resposta = await motor.GerarAsync(preparo.Contexto!, limite.Token).ConfigureAwait(false)
                    ?? RespostaMotor.Falhou(TipoFalhaMotor.RespostaProvedorInvalida, metadadosPadrao);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                resposta = RespostaMotor.Falhou(TipoFalhaMotor.TempoEsgotado, metadadosPadrao);
            }
        }
#pragma warning disable CA1031 // Falha fechada: qualquer erro do motor é tratado como bloqueio.
        catch (Exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            resposta = RespostaMotor.Falhou(TipoFalhaMotor.Excecao, metadadosPadrao);
        }

        var duracaoMotorMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(inicioMotor).TotalMilliseconds;

        // ---------- Transação 2: validar sobre o estado ATUAL e decidir
        return await _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            var conversa = (await RepositorioNucleo.ObterConversaComTravaAsync(c, tx, preparo.ConversaId, t).ConfigureAwait(false))!;

            // Exatamente uma decisão: quem tira da fila decide. Outra execução (lease vencido) já decidiu.
            if (!await TirarDaFilaAsync(c, tx, mensagemId, t).ConfigureAwait(false))
            {
                return ResultadoProcessamento.Duplicada;
            }

            // O número deixou de estar operacional durante a geração (decisão 36; revisão da M1b, S4): o rascunho é
            // descartado sem validação, sem fila de envio e sem transferência (nem aviso ao cliente).
            // Decisão 47: o número foi pausado e religado durante a geração (o marco mudou). O rascunho nasceu numa pausa e
            // nunca fica elegível: mesmo desfecho do número inativo (revisão final da M2, G-B1).
            if (!await RepositorioNucleo.NumeroDaConversaOperacionalAsync(c, tx, conversa.Id, null, t).ConfigureAwait(false)
                || await RepositorioNucleo.MarcoReativacaoAsync(c, tx, conversa.Id, t).ConfigureAwait(false) != preparo.Marco)
            {
                await RepositorioNucleo.MarcarForaDeOperacaoAsync(c, tx, tenantId, conversa.Id, mensagemId, t).ConfigureAwait(false);
                return ResultadoProcessamento.SemAcaoDaIa;
            }

            // Chegou mensagem mais nova durante a geração.
            var politicaAtual = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, tenantId, t).ConfigureAwait(false);
            if (await TratarMensagemMaisNovaAsync(c, tx, conversa, politicaAtual, mensagemId, t, jaFoiTiradaDaFila: true, maisNovaConhecida: preparo.MaisNovaConhecida).ConfigureAwait(false) is { } desfecho)
            {
                return desfecho;
            }

            var politica = politicaAtual ?? preparo.Politica!;
            var agora = relogio.GetUtcNow();
            var rascunho = resposta.Falha is null ? LeitorRascunho.TentarLer(resposta.Rascunho, out _)?.ResolverReferencias(preparo.Referencias) : null;
            var citadas = rascunho?.Fontes ?? [];
            ResultadoValidacao resultado;
            if (resposta.Falha is { } falha)
            {
                // Estado mudado prevalece (um humano agiu durante a geração); senão, falha técnica registrada (decisão 67).
                resultado = conversa.Estado != Dominio.Conversas.EstadoConversa.Automatico || conversa.VersaoEstado != preparo.VersaoLida
                    ? ResultadoValidacao.Bloquear(MotivoBloqueio.EstadoMudou)
                    : ResultadoValidacao.Bloquear(MotivoBloqueio.FalhaTecnicaMotor, falha.ToString());
            }
            else
            {
                var fontesNoBanco = await RepositorioNucleo.ObterFontesAsync(c, tx, citadas.Distinct().ToList(), t).ConfigureAwait(false);
                resultado = ValidadorEnvio.Validar(rascunho, new ContextoValidacao(
                    conversa, preparo.VersaoLida, politica, preparo.Entregues!, fontesNoBanco, agora)
                {
                    MensagensRespondidas = preparo.MensagensRespondidas,
                    ConteudosEntregues = [.. preparo.Contexto!.Conhecimentos.Select(k => k.Conteudo)],
                    Temporal = preparo.Contexto.Temporal,
                    // Recontado com a conversa travada: a contagem do contexto do motor é só orientação.
                    EsclarecimentosAnteriores = await RepositorioNucleo.ContarEsclarecimentosAsync(c, tx, conversa.Id, conversa.VersaoEstado, t).ConfigureAwait(false),
                    OrientacoesEntregues = [.. preparo.Contexto.Orientacoes.Select(o => o.Texto)],
                });
            }

            var decisaoId = Guid.NewGuid();
            await RepositorioNucleo.InserirDecisaoAsync(c, tx, decisaoId, tenantId, conversa.Id, conversa.VersaoEstado, "resposta",
                resultado.Aprovado, resultado.Motivo?.ToString(), resultado.Detalhe, politica.Versao, preparo.Entregues!, citadas,
                resultado.Aprovado ? rascunho!.Texto : null, t,
                rascunho?.Tipo.ToString().ToLowerInvariant(), rascunho?.Intencao,
                ChaveDoAssuntoNaPolitica(rascunho?.AssuntoDeclarado, politica), preparo.OrientacoesEntregues).ConfigureAwait(false);
            await RepositorioNucleo.InserirExecucaoMotorAsync(c, tx, tenantId, conversa.Id, mensagemId, decisaoId,
                resposta.Metadados, resposta.Falha, duracaoMotorMs, t).ConfigureAwait(false);

            if (resultado.Aprovado)
            {
                await RepositorioNucleo.InserirOutboxAsync(c, tx, tenantId, conversa.Id, decisaoId, rascunho!.Texto, agora + politica.ValidadeMensagemAutomatica, t).ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "resposta_aprovada", new { decisao = decisaoId, mensagem = mensagemId }, t).ConfigureAwait(false);
                return ResultadoProcessamento.RespostaEnfileirada;
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "resposta_bloqueada",
                new { decisao = decisaoId, motivo = resultado.Motivo?.ToString(), mensagem = mensagemId }, t).ConfigureAwait(false);

            // Bloqueio por estado mudado: um humano interveio durante a geração. Se assumiu, a conversa já é dele;
            // se liberou, a liberação explícita prevalece (invariante 5) e a mensagem, anterior à liberação, não é
            // tratada pela IA (plano 4.1). Nos demais bloqueios, a automação é interrompida (invariante 7).
            if (conversa.Estado == Dominio.Conversas.EstadoConversa.Automatico && resultado.Motivo != MotivoBloqueio.EstadoMudou)
            {
                await TransferirAsync(c, tx, conversa, politica, "resposta_bloqueada:" + resultado.Motivo, t).ConfigureAwait(false);
            }

            return ResultadoProcessamento.Transferida;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Mensagem que não é texto (mídia, áudio, localização, reação...). Padrão do plano (lacuna funcional): a IA não
    /// trata; a mensagem fica registrada (só o tipo, nunca o conteúdo) e a conversa vai para supervisão.
    /// </summary>
    public Task<ResultadoProcessamento> RegistrarNaoTextoAsync(Guid tenantId, string waIdCliente, string tipo, string wamid, DateTimeOffset recebidaEm, string? numeroEmpresa = null, CancellationToken ct = default) =>
        _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            var cliente = await RepositorioNucleo.ObterOuCriarClienteAsync(c, tx, tenantId, waIdCliente, t).ConfigureAwait(false);
            var conversa = await RepositorioNucleo.ObterOuCriarConversaComTravaAsync(c, tx, tenantId, cliente.Id, numeroEmpresa, t).ConfigureAwait(false);
            var mensagemId = Guid.NewGuid();
            var tipoSeguro = TipoSeguro(tipo);
            if (!await RepositorioNucleo.InserirMensagemAsync(c, tx, mensagemId, tenantId, conversa.Id, "entrada", tipoSeguro == "reaction" ? TextoReacao : $"[mensagem não textual: {tipoSeguro}]", wamid, recebidaEm, t).ConfigureAwait(false))
            {
                return ResultadoProcessamento.Duplicada;
            }

            // Reação (decisão do Victor, 2026-11-25): registrada, sem intervenção humana nem resposta da IA. Não conta como
            // nova mensagem do cliente para a janela de 24h (conservador: a janela só abre com mensagem).
            if (tipoSeguro == "reaction")
            {
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "reacao_registrada", new { mensagem = mensagemId }, t).ConfigureAwait(false);
                return ResultadoProcessamento.SemAcaoDaIa;
            }

            conversa.RegistrarMensagemDoCliente(recebidaEm);
            await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "mensagem_recebida", new { mensagem = mensagemId, tipo = tipoSeguro }, t).ConfigureAwait(false);

            // Número inativo (decisão 36): só registro, sem transferência nem aviso automático ao cliente.
            var numeroInativo = !await RepositorioNucleo.NumeroDaConversaOperacionalAsync(c, tx, conversa.Id, recebidaEm, t).ConfigureAwait(false);
            if (numeroInativo || conversa.Estado != Dominio.Conversas.EstadoConversa.Automatico)
            {
                await RepositorioNucleo.SalvarConversaAsync(c, tx, conversa, t).ConfigureAwait(false);
                if (numeroInativo)
                {
                    await RepositorioNucleo.MarcarForaDeOperacaoAsync(c, tx, tenantId, conversa.Id, mensagemId, t).ConfigureAwait(false);
                }

                return ResultadoProcessamento.SemAcaoDaIa;
            }

            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, tenantId, t).ConfigureAwait(false);
            await TransferirAsync(c, tx, conversa, politica, "mensagem_nao_textual:" + tipoSeguro, t).ConfigureAwait(false);
            return ResultadoProcessamento.Transferida;
        }, ct);

    /// <summary>
    /// Eco do WhatsApp Business App (coexistência): um humano respondeu pelo celular. Registra no histórico (mascarado
    /// e cifrado) e coloca a conversa sob controle humano (invariante 24). Não mexe na janela de 24h.
    /// </summary>
    public Task<ResultadoProcessamento> RegistrarEcoAsync(Guid tenantId, string waIdCliente, string? texto, string tipo, string wamid, DateTimeOffset enviadaEm, string? numeroEmpresa = null, CancellationToken ct = default) =>
        _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            var cliente = await RepositorioNucleo.ObterOuCriarClienteAsync(c, tx, tenantId, waIdCliente, t).ConfigureAwait(false);
            var conversa = await RepositorioNucleo.ObterOuCriarConversaComTravaAsync(c, tx, tenantId, cliente.Id, numeroEmpresa, t).ConfigureAwait(false);
            var mascarado = texto is null
                ? new TextoMascarado($"[mensagem não textual pelo app: {TipoSeguro(tipo)}]", [])
                : MascararComFalhaFechada(texto);
            var mensagemId = Guid.NewGuid();
            if (!await RepositorioNucleo.InserirMensagemAsync(c, tx, mensagemId, tenantId, conversa.Id, "saida_app", mascarado.Texto, wamid, enviadaEm, t).ConfigureAwait(false))
            {
                return ResultadoProcessamento.Duplicada;
            }

            await CifrarAsync(c, tx, tenantId, conversa.Id, mensagemId, mascarado, t).ConfigureAwait(false);
            await using (var eco = RepositorioNucleo.Cmd(c, tx, "select registrar_eco_humano(@c, @w)"))
            {
                eco.Parameters.AddWithValue("c", conversa.Id);
                eco.Parameters.AddWithValue("w", wamid);
                await eco.ExecuteScalarAsync(t).ConfigureAwait(false);
            }

            return ResultadoProcessamento.SemAcaoDaIa;
        }, ct);

    /// <summary>
    /// Status de entrega de uma mensagem enviada (idempotente). Falha de entrega de uma mensagem nossa aciona a
    /// supervisão: o cliente não recebeu e alguém precisa saber.
    /// </summary>
    public Task<bool> RegistrarStatusAsync(Guid tenantId, string wamid, string status, DateTimeOffset em, string? erroCodigo, CancellationToken ct = default) =>
        _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, """
                insert into status_entrega (tenant_id, wamid, status, ocorrido_em, erro_codigo) values (@t, @w, @s, @em, @e)
                on conflict do nothing
                """))
            {
                cmd.Parameters.AddWithValue("t", tenantId);
                cmd.Parameters.AddWithValue("w", wamid);
                cmd.Parameters.AddWithValue("s", status);
                cmd.Parameters.AddWithValue("em", em);
                cmd.Parameters.AddWithValue("e", (object?)erroCodigo ?? DBNull.Value);
                if (await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false) == 0)
                {
                    return false; // repetido
                }
            }

            if (status != "failed")
            {
                return true;
            }

            await using var conv = RepositorioNucleo.Cmd(c, tx, "select conversa_id from outbox where wamid = @w limit 1");
            conv.Parameters.AddWithValue("w", wamid);
            if (await conv.ExecuteScalarAsync(t).ConfigureAwait(false) is Guid conversaId)
            {
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversaId, "entrega_falhou", new { wamid, erro = erroCodigo }, t).ConfigureAwait(false);
                await using var transferir = RepositorioNucleo.Cmd(c, tx, "select transferir_para_supervisao(@c, 'falha_entrega')");
                transferir.Parameters.AddWithValue("c", conversaId);
                await transferir.ExecuteScalarAsync(t).ConfigureAwait(false);
            }

            return true;
        }, ct);

    /// <summary>Tipo vindo do webhook vai para o histórico só se for um identificador simples.</summary>
    private static string TipoSeguro(string tipo) =>
        tipo.Length is > 0 and <= 30 && tipo.All(ch => ch is (>= 'a' and <= 'z') or '_') ? tipo : "desconhecido";

    private static TextoMascarado MascararComFalhaFechada(string texto)
    {
        try
        {
            return DetectorDadosProtegidos.Mascarar(texto);
        }
        catch (Exception e) when (e is System.Text.RegularExpressions.RegexMatchTimeoutException or PlatformNotSupportedException)
        {
            return new TextoMascarado("[CONTEÚDO RETIDO: verificação de dados protegidos indisponível]",
                [new OcorrenciaDadoProtegido(CategoriaDadoProtegido.Documento, 0, texto.Length, texto)]);
        }
    }

    private async Task CifrarAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid conversaId, Guid mensagemId, TextoMascarado mascarado, CancellationToken ct)
    {
        foreach (var o in mascarado.Ocorrencias)
        {
            var dadoId = Guid.NewGuid();
            var categoria = o.Categoria.ToString();
            var dado = cifrador.Cifrar(o.Valor, new ContextoCifragem(tenantId, dadoId, conversaId, mensagemId, categoria));
            await RepositorioNucleo.InserirDadoProtegidoAsync(c, tx, dadoId, tenantId, conversaId, mensagemId, categoria, dado, ct).ConfigureAwait(false);
        }
    }

    private static async Task<(Guid ConversaId, bool DeteccaoFalhou, DateTimeOffset RecebidaEm, int Tentativas, string TextoMascarado)?> ItemDaFilaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid mensagemId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select f.conversa_id, f.deteccao_falhou, m.ocorrida_em, f.tentativas, m.texto_mascarado
              from fila_ia f join mensagens m on m.id = f.mensagem_id and m.tenant_id = f.tenant_id
             where f.mensagem_id = @m and f.tenant_id = tenant_atual()
            """);
        cmd.Parameters.AddWithValue("m", mensagemId);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false)
            ? (r.GetGuid(0), r.GetBoolean(1), r.GetFieldValue<DateTimeOffset>(2), r.GetInt32(3), r.GetString(4))
            : null;
    }

    private static async Task<bool> TirarDaFilaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid mensagemId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "delete from fila_ia where mensagem_id = @m and tenant_id = tenant_atual()");
        cmd.Parameters.AddWithValue("m", mensagemId);
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    /// <summary>
    /// Há mensagem do cliente mais nova que esta? Nenhuma mensagem sai do fluxo em silêncio (decisões do Victor,
    /// 2026-11-25):
    /// <list type="bullet">
    /// <item>se a mais nova ainda está na fila, esta é agrupada a ela (a resposta à mais nova é gerada com esta no
    /// histórico e passa pela validação); fica registrado no histórico;</item>
    /// <item>se a mais nova já foi tratada (chegada fora de ordem), esta é reconciliada: tratada agora, com o histórico
    /// completo (inclusive a resposta já dada), e o fato fica registrado. Se a validação bloquear (ambiguidade, falta de
    /// fonte), vai para supervisão como qualquer bloqueio.</item>
    /// </list>
    /// Nulo quando esta mensagem deve seguir para o motor.
    /// </summary>
    /// <summary>Marca com que a reação é gravada: não é fala do cliente (não agrupa, não vai ao motor).</summary>
    public const string TextoReacao = "[mensagem não textual: reaction]";

    private static async Task<(Guid? MaisNova, bool AlgumaPendente)> MensagensMaisNovasAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, Guid mensagemId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select (select n.id from mensagens n join mensagens m on m.id = @m
                     where n.conversa_id = @c and n.direcao = 'entrada' and n.id <> m.id and n.texto_mascarado <> @reacao
                       and (n.ocorrida_em, n.criada_em) > (m.ocorrida_em, m.criada_em)
                       and not exists (select 1 from mensagens_fora_de_operacao x where x.mensagem_id = n.id and x.tenant_id = n.tenant_id)
                     order by n.ocorrida_em desc, n.criada_em desc limit 1),
                   exists (select 1 from mensagens n join mensagens m on m.id = @m join fila_ia f on f.mensagem_id = n.id
                            where n.conversa_id = @c and n.direcao = 'entrada' and n.id <> m.id
                              and (n.ocorrida_em, n.criada_em) > (m.ocorrida_em, m.criada_em))
            """);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("m", mensagemId);
        cmd.Parameters.AddWithValue("reacao", TextoReacao);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        await r.ReadAsync(ct).ConfigureAwait(false);
        return (r.IsDBNull(0) ? null : r.GetGuid(0), r.GetBoolean(1));
    }

    /// <summary>
    /// Há mensagem do cliente mais nova que esta? Nenhuma mensagem sai do fluxo em silêncio (decisões do Victor,
    /// 2026-11-25). Reações não contam.
    /// <list type="bullet">
    /// <item>se alguma mais nova ainda está na fila, esta é agrupada (a resposta à mais nova é gerada com esta no
    /// histórico e passa pela validação); fica registrado;</item>
    /// <item>se a mais nova já foi tratada (chegada fora de ordem), esta é reconciliada: tratada agora, como mensagem a
    /// responder, com o histórico completo; fica registrado;</item>
    /// <item>na transação da decisão, se uma mais nova foi respondida DURANTE a geração (o contexto não a viu), a
    /// resposta não sai: supervisão (ambiguidade).</item>
    /// </list>
    /// Nulo quando esta mensagem segue para o motor (ou para a decisão).
    /// </summary>
    private async Task<ResultadoProcessamento?> TratarMensagemMaisNovaAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Dominio.Conversas.Conversa conversa, Dominio.Politicas.PoliticaTenant? politica, Guid mensagemId,
        CancellationToken ct, bool jaFoiTiradaDaFila = false, Guid? maisNovaConhecida = null)
    {
        var (maisNova, algumaPendente) = await MensagensMaisNovasAsync(c, tx, conversa.Id, mensagemId, ct).ConfigureAwait(false);
        if (maisNova is null && !algumaPendente)
        {
            return null;
        }

        if (algumaPendente)
        {
            if (!jaFoiTiradaDaFila)
            {
                await TirarDaFilaAsync(c, tx, mensagemId, ct).ConfigureAwait(false);
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, conversa.TenantId, conversa.Id, "mensagem_agrupada",
                new { mensagem = mensagemId, respondida_com = maisNova }, ct).ConfigureAwait(false);
            await RepositorioNucleo.SalvarConversaAsync(c, tx, conversa, ct).ConfigureAwait(false);
            return ResultadoProcessamento.SemAcaoDaIa;
        }

        if (!jaFoiTiradaDaFila)
        {
            // Fora de ordem: segue para o motor (reconciliação), com registro.
            await RepositorioNucleo.InserirEventoAsync(c, tx, conversa.TenantId, conversa.Id, "mensagem_fora_de_ordem",
                new { mensagem = mensagemId, mais_nova = maisNova }, ct).ConfigureAwait(false);
            return null;
        }

        if (maisNova == maisNovaConhecida)
        {
            return null; // já era fora de ordem ao montar o contexto: o contexto a viu
        }

        // Uma mensagem mais nova foi respondida enquanto esta era gerada: a resposta não considerou a outra.
        await TransferirAsync(c, tx, conversa, politica, "mensagem_mais_nova_respondida_durante_a_geracao", ct).ConfigureAwait(false);
        return ResultadoProcessamento.Transferida;
    }

    /// <summary>Interrompe a automação (Automatico → TransferenciaPendente) e enfileira o aviso fixo, se houver.</summary>
    private async Task TransferirAsync(NpgsqlConnection c, NpgsqlTransaction tx, Dominio.Conversas.Conversa conversa, Dominio.Politicas.PoliticaTenant? politica, string motivo, CancellationToken ct)
    {
        if (conversa.Estado != Dominio.Conversas.EstadoConversa.Automatico)
        {
            await RepositorioNucleo.SalvarConversaAsync(c, tx, conversa, ct).ConfigureAwait(false);
            return;
        }

        var transicao = conversa.IniciarTransferencia(motivo);
        await RepositorioNucleo.SalvarConversaAsync(c, tx, conversa, ct).ConfigureAwait(false);
        await RepositorioNucleo.InserirEventoAsync(c, tx, conversa.TenantId, conversa.Id, "transferencia_iniciada",
            new { motivo, versao = transicao.NovaVersao }, ct).ConfigureAwait(false);

        if (politica is null)
        {
            return;
        }

        var aviso = ValidadorEnvio.ValidarAvisoTransferencia(conversa, transicao.NovaVersao, politica);

        // A empresa desligou o aviso (MEL-072): a transferência e a sinalização seguem; sem decisão bloqueada (não é falha).
        if (aviso.Motivo == MotivoBloqueio.AvisoDesligado)
        {
            await RepositorioNucleo.InserirEventoAsync(c, tx, conversa.TenantId, conversa.Id, "aviso_transferencia_desligado",
                new { versao = transicao.NovaVersao, politica = politica.Versao }, ct).ConfigureAwait(false);
            return;
        }

        var decisaoId = Guid.NewGuid();
        await RepositorioNucleo.InserirDecisaoAsync(c, tx, decisaoId, conversa.TenantId, conversa.Id, conversa.VersaoEstado, "aviso_transferencia",
            aviso.Aprovado, aviso.Motivo?.ToString(), aviso.Detalhe, politica.Versao, [], [],
            aviso.Aprovado ? politica.TextoAvisoTransferencia : null, ct).ConfigureAwait(false);
        if (aviso.Aprovado)
        {
            await RepositorioNucleo.InserirOutboxAsync(c, tx, conversa.TenantId, conversa.Id, decisaoId, politica.TextoAvisoTransferencia,
                relogio.GetUtcNow() + politica.ValidadeMensagemAutomatica, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Chave do assunto declarado pela IA, só quando ele está numa das listas da política usada nesta validação
    /// (MEL-015). Serve para gravar o assunto do catálogo na decisão; o texto livre do modelo nunca é gravado e nenhum
    /// assunto é criado a partir dele.
    /// </summary>
    internal static string? ChaveDoAssuntoNaPolitica(string? declarado, Dominio.Politicas.PoliticaTenant politica)
    {
        if (string.IsNullOrWhiteSpace(declarado))
        {
            return null;
        }

        var chave = Dominio.Assuntos.NomeAssunto.Chave(declarado);
        return politica.AssuntosAutonomos.Concat(politica.AssuntosExigemHumano).Any(a => Dominio.Assuntos.NomeAssunto.Chave(a) == chave) ? chave : null;
    }

    /// <summary>
    /// Mensagens do cliente que esta resposta atende: as do cliente no fim do histórico (agrupadas, decisão 32) e a da
    /// fila, se não estiver entre elas (fora de ordem).
    /// </summary>
    private static List<string> MensagensRespondidas(List<MensagemContexto> historico, string textoDaFila)
    {
        var lista = new List<string>();
        for (var i = historico.Count - 1; i >= 0 && historico[i].Autor == "cliente"; i--)
        {
            lista.Insert(0, historico[i].TextoMascarado);
        }

        if (!lista.Contains(textoDaFila, StringComparer.Ordinal))
        {
            lista.Add(textoDaFila);
        }

        return lista;
    }

    /// <summary>Máximos de orientações por item e no total enviadas ao motor (revisão preventiva do lote 05, arquiteto A6).</summary>
    internal const int MaximoOrientacoesPorItem = 5;
    internal const int MaximoOrientacoesTotal = 15;

    private static async Task<List<(ChaveFonte Chave, OrientacaoContexto Contexto)>> OrientacoesAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyList<FonteConhecimento> elegiveis, IReadOnlyList<ConhecimentoContexto> conhecimentos,
        Dominio.Politicas.PoliticaTenant politica, Dominio.Conversas.Conversa conversa, DateTimeOffset agora, CancellationToken ct)
    {
        var resultado = new List<(ChaveFonte, OrientacaoContexto)>();
        var pais = elegiveis.ToDictionary(f => f.ItemId);
        if (pais.Count == 0)
        {
            return resultado;
        }

        var referencias = conhecimentos.ToDictionary(k => k.ItemId, k => k.Referencia);
        var candidatas = await RepositorioNucleo.ListarOrientacoesCandidatasAsync(c, tx, pais.Keys.ToList(), ct).ConfigureAwait(false);
        foreach (var grupo in candidatas.GroupBy(o => o.ItemPaiId!.Value))
        {
            if (!pais.TryGetValue(grupo.Key, out var pai))
            {
                continue;
            }

            foreach (var o in grupo
                .Where(o => ElegibilidadeConhecimento.AvaliarOrientacao(o, pai, politica, conversa, agora) is null
                            && RegrasOrientacao.Problema(o.Conteudo, politica) is null)
                .Take(MaximoOrientacoesPorItem))
            {
                if (resultado.Count == MaximoOrientacoesTotal)
                {
                    return resultado;
                }

                resultado.Add((o.Chave, new OrientacaoContexto(referencias[pai.ItemId], o.Finalidade ?? "outra", o.Conteudo)));
            }
        }

        return resultado;
    }

    private sealed record Preparo(Guid ConversaId, long VersaoLida, ContextoModelo? Contexto, IReadOnlySet<ChaveFonte>? Entregues, Dominio.Politicas.PoliticaTenant? Politica = null, Guid? MaisNovaConhecida = null, DateTimeOffset? Marco = null)
    {
        public IReadOnlyDictionary<string, ChaveFonte> Referencias { get; init; } = new Dictionary<string, ChaveFonte>();

        public IReadOnlyList<string> MensagensRespondidas { get; init; } = [];

        /// <summary>Versões das orientações de resposta entregues ao motor (gravadas na decisão e revalidadas no envio).</summary>
        public IReadOnlyList<ChaveFonte> OrientacoesEntregues { get; init; } = [];

        public static readonly Preparo JaTratada = new(Guid.Empty, -1, null, null);
        public static readonly Preparo SemAcao = new(Guid.Empty, -2, null, null);
        public static readonly Preparo Transferida = new(Guid.Empty, -3, null, null);
    }
}
