using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Conversas;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Criptografia;

namespace Seceletesc.Infraestrutura.Nucleo;

public enum ResultadoCiclo
{
    FilaVazia,
    Enviada,
    Cancelada,
    Incerta,
    DevolvidaParaFila,
    Ignorada,
}

/// <summary>
/// Worker de envio (plano técnico, seção 4.4). Para cada mensagem da fila, numa transação com a mesma trava
/// da tomada de controle humana (FOR UPDATE na conversa), revalida estado, versão, fontes, janela de 24h e
/// validade da mensagem. Marca "enviando" antes da chamada HTTP. Resultado ambíguo vira "incerta" e
/// NUNCA é repetido: preferimos o risco de não enviar ao de enviar duas vezes.
/// </summary>
/// <remarks>
/// Dado protegido no texto enviado (e-mail autorizado numa fonte ou escrito por um humano): o histórico guarda só o
/// texto mascarado e o valor cifrado (só a chave pública fica aqui); ao terminar, o texto da fila também é trocado
/// pela versão mascarada. O texto em claro existe só enquanto precisa ser enviado.
/// </remarks>
public sealed class ProcessadorEnvio(
    NpgsqlDataSource dataSourceWorker, IGatewayWhatsApp gateway, TimeProvider relogio, CifradorDadosProtegidos cifrador, TimeSpan? timeoutGateway = null)
{
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    /// <summary>Limite da chamada ao WhatsApp. Sempre menor que o lease, para o envio terminar antes de a reserva vencer.</summary>
    public static readonly TimeSpan TimeoutGatewayPadrao = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _timeoutGateway = timeoutGateway is { } t && t < Lease ? t : TimeoutGatewayPadrao;

    private readonly ExecutorTenant _executor = new(dataSourceWorker);

    /// <summary>Tentativas de uma mensagem não submetida (conexão não estabelecida, credencial) antes de cancelar e acionar a supervisão.</summary>
    public const int MaximoTentativasEnvio = 5;

    public async Task<ResultadoCiclo> ProcessarProximoAsync(CancellationToken ct = default)
    {
        var reserva = await ReservarAsync(ct).ConfigureAwait(false);
        if (reserva is null)
        {
            return ResultadoCiclo.FilaVazia;
        }

        var (outboxId, tenantId) = reserva.Value;

        var preparo = await _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            var item = await LerItemComTravaAsync(c, tx, outboxId, t).ConfigureAwait(false);
            if (item is null)
            {
                return (ResultadoCiclo.Ignorada, (Item?)null);
            }

            if (item.Status == "enviando")
            {
                // Reserva expirou durante um envio (queda do worker): não se sabe se saiu. Nunca reenviar.
                await AtualizarAsync(c, tx, outboxId, "incerta", "lease expirado durante o envio", null, null, false, t, textoMascarado: Mascarado(item.Texto), codigo: "lease_expirado").ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, item.ConversaId, "envio_incerto", new { outbox = outboxId, motivo = "lease expirado" }, t).ConfigureAwait(false);
                // Um humano precisa conferir se a mensagem chegou, como em todo envio incerto (invariante 3; REG-020).
                await TransferirParaSupervisaoAsync(c, tx, item.ConversaId, "envio incerto (reserva vencida durante o envio)", t).ConfigureAwait(false);
                return (ResultadoCiclo.Incerta, null);
            }

            if (item.Status != "pendente")
            {
                return (ResultadoCiclo.Ignorada, null);
            }

            var conversa = (await RepositorioNucleo.ObterConversaComTravaAsync(c, tx, item.ConversaId, t).ConfigureAwait(false))!;
            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, tenantId, t).ConfigureAwait(false);
            var agora = relogio.GetUtcNow();

            // Situação do número da conversa (decisões 36 e 45 a 47), na mesma transação que trava a conversa.
            var situacao = await SituacaoDoNumeroAsync(c, tx, conversa.Id, item.CriadaEm, t).ConfigureAwait(false);
            var cancelamento = situacao switch
            {
                // Decisão 54 (G-I2): resposta automática que encontra o número inativo no envio é cancelada, registrada e
                // sinalizada no painel, sem transferência, com o mesmo desfecho durante a pausa ou depois da reativação
                // (decisão 45). A decisão vale só para a mensagem automática: a humana mantém o encaminhamento (o humano
                // pode ter liberado a conversa logo depois de responder). Incerta e falha efetiva continuam transferindo.
                "numero_inativo" => new Cancelamento("número sem envio autorizado nesta empresa", "numero_inativo", Transferir: item.Tipo == TipoHumana),

                // Decisões 45 e 46: criada antes da reativação. Cancela, registra e sinaliza (painel), sem transferir.
                // Vale para resposta, aviso e mensagem humana; a humana aparece para o autor e para a supervisão.
                "anterior_a_reativacao" => new Cancelamento("mensagem criada antes da reativação do número", "anterior_a_reativacao", Transferir: false),
                _ => await MotivoParaCancelarAsync(c, tx, item, conversa, politica, agora, t).ConfigureAwait(false),
            };

            if (cancelamento is not null)
            {
                await AtualizarAsync(c, tx, outboxId, "cancelada", cancelamento.Motivo, null, null, false, t, textoMascarado: Mascarado(item.Texto), codigo: cancelamento.Codigo).ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "envio_cancelado",
                    new { outbox = outboxId, motivo = cancelamento.Motivo, codigo = cancelamento.Codigo, autor = item.AutorId }, t).ConfigureAwait(false);
                if (cancelamento.Codigo == CodigoForaDaJanela)
                {
                    await MarcarRetomadaHumanaAsync(c, tx, conversa.Id, t).ConfigureAwait(false);
                    await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "retomada_humana_marcada", new { motivo = cancelamento.Motivo }, t).ConfigureAwait(false);
                }

                // A resposta não sairá: a automação é interrompida e a supervisão acionada (invariantes 3 e 7), salvo
                // quando a decisão é não transferir (estado mudou, reativação, resposta desatualizada).
                if (cancelamento.Transferir)
                {
                    await TransferirParaSupervisaoAsync(c, tx, conversa.Id, "envio_cancelado: " + cancelamento.Motivo, t).ConfigureAwait(false);
                }

                return (ResultadoCiclo.Cancelada, null);
            }

            // Controle preventivo (decisão 48): o escopo foi pausado depois da reserva. Não submetida: espera a pausa,
            // sem gastar tentativa e sem virar incerta.
            if (situacao == "pausado")
            {
                await AdiarAsync(c, tx, outboxId, "pausa", t).ConfigureAwait(false);
                return (ResultadoCiclo.DevolvidaParaFila, null);
            }

            // Tentativas esgotadas só depois da revalidação completa acima (revisão final da M2, G-M1): o motivo certo
            // (reativação, número inativo, estado) prevalece. Não sairá: registro e supervisão (decisão 32).
            if (item.Tentativas >= MaximoTentativasEnvio)
            {
                await AtualizarAsync(c, tx, outboxId, "cancelada", "tentativas de envio esgotadas", null, null, false, t,
                    textoMascarado: Mascarado(item.Texto), codigo: "tentativas_esgotadas").ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, conversa.Id, "envio_cancelado",
                    new { outbox = outboxId, motivo = "tentativas de envio esgotadas", codigo = "tentativas_esgotadas", autor = item.AutorId }, t).ConfigureAwait(false);
                await TransferirParaSupervisaoAsync(c, tx, conversa.Id, "tentativas de envio esgotadas", t).ConfigureAwait(false);
                return (ResultadoCiclo.Cancelada, null);
            }

            await AtualizarAsync(c, tx, outboxId, "enviando", null, null, agora + Lease, true, t).ConfigureAwait(false);
            return (ResultadoCiclo.Enviada, item);
        }, ct).ConfigureAwait(false);

        if (preparo.Item2 is not { } envio)
        {
            return preparo.Item1;
        }

        ResultadoEnvio resultado;
        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_timeoutGateway);
            resultado = await gateway.EnviarTextoAsync(tenantId, envio.NumeroEmpresa, envio.WaIdCliente, envio.Texto, envio.CriadaEm, limite.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Qualquer erro após iniciar o envio é ambíguo: tratado como incerto, nunca repetido.
        catch (Exception)
#pragma warning restore CA1031
        {
            resultado = new ResultadoEnvio(SituacaoEnvio.Incerta, null, "exceção no gateway");
        }

        // O resultado é gravado mesmo durante o desligamento: sem ele, a mensagem ficaria "enviando" e viraria incerta.
        return await _executor.ExecutarAsync(tenantId, async (c, tx, t) =>
        {
            if (resultado.Pausa is { } pausa)
            {
                await PausarAsync(c, tx, outboxId, pausa, resultado.CodigoErro, t).ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, envio.ConversaId, "envio_pausado",
                    new { outbox = outboxId, escopo = pausa.Escopo.ToString(), tipo = pausa.Tipo.ToString(), codigo = resultado.CodigoErro }, t).ConfigureAwait(false);
            }

            switch (resultado.Situacao)
            {
                case SituacaoEnvio.Enviada:
                    // Se outra instância já marcou "incerta" (reserva vencida), o registro do envio ainda entra no histórico.
                    var confirmada = await AtualizarAsync(c, tx, outboxId, "enviada", null, resultado.Wamid, null, false, t,
                        exigirStatus: "enviando", textoMascarado: Mascarado(envio.Texto)).ConfigureAwait(false);
                    await RegistrarEnviadaAsync(c, tx, tenantId, envio.ConversaId, envio.Texto, resultado.Wamid, t).ConfigureAwait(false);
                    await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, envio.ConversaId, confirmada ? "mensagem_enviada" : "mensagem_enviada_apos_incerta",
                        new { outbox = outboxId, decisao = envio.DecisaoId, autor = envio.AutorId }, t).ConfigureAwait(false);
                    return ResultadoCiclo.Enviada;
                case SituacaoEnvio.NaoEnviada:
                    // Com certeza não foi submetida: volta a "pendente" com espera crescente e é revalidada por completo; a
                    // revalidação decide o motivo (inclusive tentativas esgotadas: registro e supervisão, sem aviso nem nova geração).
                    if (await AtualizarAsync(c, tx, outboxId, "pendente", resultado.Detalhe, null, null, false, t, exigirStatus: "enviando").ConfigureAwait(false))
                    {
                        await AdiarAsync(c, tx, outboxId, "nao_submetida", t).ConfigureAwait(false);
                    }

                    return ResultadoCiclo.DevolvidaParaFila;
                case SituacaoEnvio.FalhaDefinitiva:
                    await AtualizarAsync(c, tx, outboxId, "cancelada", "falha definitiva: " + resultado.Detalhe, null, null, false, t,
                        textoMascarado: Mascarado(envio.Texto), codigo: "rejeitada").ConfigureAwait(false);
                    await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, envio.ConversaId, "envio_cancelado",
                        new { outbox = outboxId, motivo = resultado.Detalhe, codigo = "rejeitada", erro = resultado.CodigoErro, autor = envio.AutorId }, t).ConfigureAwait(false);
                    await TransferirParaSupervisaoAsync(c, tx, envio.ConversaId, "falha definitiva no envio", t).ConfigureAwait(false);
                    return ResultadoCiclo.Cancelada;
                default:
                    await AtualizarAsync(c, tx, outboxId, "incerta", resultado.Detalhe, null, null, false, t, textoMascarado: Mascarado(envio.Texto), codigo: "resultado_incerto").ConfigureAwait(false);
                    await RepositorioNucleo.InserirEventoAsync(c, tx, tenantId, envio.ConversaId, "envio_incerto",
                        new { outbox = outboxId, motivo = resultado.Detalhe, erro = resultado.CodigoErro, autor = envio.AutorId }, t).ConfigureAwait(false);
                    // Um humano precisa conferir se a mensagem chegou.
                    await TransferirParaSupervisaoAsync(c, tx, envio.ConversaId, "envio incerto", t).ConfigureAwait(false);
                    return ResultadoCiclo.Incerta;
            }
        }, CancellationToken.None).ConfigureAwait(false);
    }

    private const string CodigoForaDaJanela = "fora_da_janela";
    private const string TipoHumana = "humana";

    private sealed record Cancelamento(string Motivo, string Codigo, bool Transferir);

    private static async Task<Cancelamento?> MotivoParaCancelarAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Item item, Conversa conversa, Dominio.Politicas.PoliticaTenant? politica, DateTimeOffset agora, CancellationToken ct)
    {
        // Falha fechado: mensagem automática cuja decisão não aparece não é tratada como humana nem enviada.
        if (item.Tipo is null)
        {
            return new("decisão da mensagem não encontrada", "decisao_ausente", Transferir: true);
        }

        if (agora >= item.ExpiraEm)
        {
            return item.Tipo == TipoHumana
                ? new("mensagem humana vencida", "vencida", Transferir: true)
                : new("mensagem automática vencida", "vencida", Transferir: true);
        }

        var foraDaJanela = new Cancelamento("fora da janela de 24h", CodigoForaDaJanela, Transferir: true);

        // Mensagem humana: escrita pela supervisão, que tem a palavra final. Sai mesmo que a conversa já tenha sido
        // liberada logo depois (responder e liberar). Só a janela de 24h e a validade da mensagem se aplicam.
        if (item.Tipo == TipoHumana)
        {
            // Autor desativado, ou atendente que perdeu a conversa, depois de enfileirar: não sai (revisão pós-F3, S8).
            await using (var autor = RepositorioNucleo.Cmd(c, tx, "select autor_ainda_pode_enviar(@t, @c, @a)"))
            {
                autor.Parameters.AddWithValue("t", conversa.TenantId);
                autor.Parameters.AddWithValue("c", conversa.Id);
                autor.Parameters.AddWithValue("a", item.AutorId!.Value);
                if (await autor.ExecuteScalarAsync(ct).ConfigureAwait(false) is not true)
                {
                    return new("autor da mensagem humana sem permissão no envio", "autor_sem_permissao", Transferir: true);
                }
            }

            return conversa.DentroDaJanela24h(agora) ? null : foraDaJanela;
        }

        if (politica is null)
        {
            return new("política ausente", "politica_ausente", Transferir: true);
        }

        var estadoMudou = new Cancelamento("estado da conversa mudou", "estado_mudou", Transferir: false);
        if (item.Tipo == "resposta")
        {
            if (conversa.Estado != EstadoConversa.Automatico || conversa.VersaoEstado != item.VersaoDecisao)
            {
                return estadoMudou;
            }

            // Decisão 49: o cliente escreveu de novo depois desta resposta. Ela não sai; a nova mensagem recebe a própria
            // resposta, gerada com todas as mensagens elegíveis (inclusive a que originou esta). Sem transferência.
            if (await HaMensagemMaisNovaDoClienteAsync(c, tx, conversa.Id, item.CriadaEm, ct).ConfigureAwait(false))
            {
                return new("resposta desatualizada: nova mensagem do cliente", "resposta_desatualizada", Transferir: false);
            }

            // Trava compartilhada por item citado: uma revogação em andamento termina antes desta leitura (ou espera o fim
            // desta transação). Ver ServicoConhecimento.LerItemComTravaAsync.
            // Entram também os conhecimentos a que as orientações pertencem (item_pai_id é imutável), mesmo os não citados
            // (revisão final do lote 05, arquiteto 1 e segurança 6).
            await using (var trava = RepositorioNucleo.Cmd(c, tx, """
                select count(pg_advisory_xact_lock_shared(hashtextextended(x::text, 0)))
                  from (select unnest(@ids) as x
                        union
                        -- natureza: só orientações têm item_pai_id
                        select i.item_pai_id from itens_conhecimento i where i.natureza = 'orientacao_resposta' and i.id = any(@ids)) t
                """))
            {
                trava.Parameters.Add(new NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid)
                {
                    Value = item.FontesCitadas.Concat(item.Orientacoes).Select(k => k.ItemId).Distinct().ToArray(),
                });
                await trava.ExecuteScalarAsync(ct).ConfigureAwait(false);
            }

            // Orientações de resposta entregues ao motor (decisão 81 a; revisão preventiva do lote 05, segurança H3): em
            // todos os tipos, a resposta não sai se alguma foi revogada, editada, deixou de acompanhar o conhecimento ou
            // passou a ser recusada pela política vigente. A conversa vai para um humano, sem regenerar.
            if (item.Orientacoes.Count > 0 && !await OrientacoesAindaValemAsync(c, tx, item.Orientacoes, politica, conversa, agora, ct).ConfigureAwait(false))
            {
                return new("orientação de resposta deixou de valer", "orientacao_inelegivel", Transferir: true);
            }

            // Social e esclarecimento (decisão 65) não citam fonte; saem só se o tipo continua permitido pela política
            // vigente no envio. Sem esse ramo, toda resposta sem fonte era cancelada aqui (revisão final; REG-033).
            if (item.TipoResposta is "social" or "esclarecimento")
            {
                var permitido = item.TipoResposta == "social" ? politica.RespostaSocialPermitida : politica.EsclarecimentoPermitido;

                // Assunto que exige humano não é esclarecido (operacao-chatbot, seção 3): se o assunto gravado na decisão
                // passou a exigir humano depois dela, a pergunta não sai (revisão final do QA Lote 01, guardiao 3).
                if (permitido && item.TipoResposta == "esclarecimento" && item.DecisaoId is { } decisao)
                {
                    await using var assunto = RepositorioNucleo.Cmd(c, tx,
                        "select a.nome from decisoes_envio d join assuntos a on a.tenant_id = d.tenant_id and a.id = d.assunto_id where d.id = @d");
                    assunto.Parameters.AddWithValue("d", decisao);
                    if (await assunto.ExecuteScalarAsync(ct).ConfigureAwait(false) is string nome
                        && politica.AssuntosExigemHumano.Any(x => Dominio.Assuntos.NomeAssunto.Chave(x) == Dominio.Assuntos.NomeAssunto.Chave(nome)))
                    {
                        return new("assunto do esclarecimento passou a exigir humano", "assunto_exige_humano", Transferir: true);
                    }
                }

                return item.FontesCitadas.Count == 0 && permitido
                    ? (conversa.DentroDaJanela24h(agora) ? null : foraDaJanela)
                    : new("tipo de resposta não permitido no envio", "tipo_nao_permitido", Transferir: true);
            }

            var fontes = await RepositorioNucleo.ObterFontesAsync(c, tx, item.FontesCitadas, ct).ConfigureAwait(false);
            if (item.FontesCitadas.Count == 0
                || item.FontesCitadas.Any(k => !fontes.TryGetValue(k, out var f) || !ElegibilidadeConhecimento.EhElegivel(f, politica, conversa, agora)))
            {
                return new("fonte citada deixou de ser elegível", "fonte_inelegivel", Transferir: true);
            }

            // O assunto da fonte saiu de "responde sozinha" ou passou a exigir humano depois da decisão (QA Lote 01,
            // guardiao 4): a resposta ainda não submetida não sai e a conversa vai para um humano (invariante 6).
            if (item.FontesCitadas.Any(k => !AssuntoAindaAutonomo(fontes[k].Assunto, politica)))
            {
                return new("assunto da fonte deixou de ser autorizado na política", "assunto_nao_autorizado", Transferir: true);
            }
        }
        else if (conversa.Estado != EstadoConversa.TransferenciaPendente || conversa.VersaoEstado != item.VersaoDecisao)
        {
            return estadoMudou;
        }
        else if (!politica.EnviarAvisoTransferencia)
        {
            // A empresa desligou o aviso depois de ele entrar na fila (MEL-072): não sai, sem nova transferência.
            return new("aviso de encaminhamento desligado na política", "aviso_desligado", Transferir: false);
        }
        else if (!string.Equals(item.Texto, politica.TextoAvisoTransferencia, StringComparison.Ordinal))
        {
            return new("texto do aviso diferente do configurado na política", "aviso_divergente", Transferir: true);
        }

        return conversa.DentroDaJanela24h(agora) ? null : foraDaJanela;
    }

    private static async Task<bool> OrientacoesAindaValemAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyList<ChaveFonte> chaves, Dominio.Politicas.PoliticaTenant politica, Conversa conversa,
        DateTimeOffset agora, CancellationToken ct)
    {
        var orientacoes = await RepositorioNucleo.ObterFontesAsync(c, tx, chaves, ct).ConfigureAwait(false);
        if (chaves.Any(k => !orientacoes.ContainsKey(k)))
        {
            return false;
        }

        var pais = await RepositorioNucleo.ObterVigentesAsync(c, tx, orientacoes.Values.Select(o => o.ItemPaiId ?? Guid.Empty).Distinct().ToList(), ct).ConfigureAwait(false);
        return orientacoes.Values.All(o =>
            o.ItemPaiId is { } pai && pais.TryGetValue(pai, out var p)
            && ElegibilidadeConhecimento.AvaliarOrientacao(o, p, politica, conversa, agora) is null
            && RegrasOrientacao.Problema(o.Conteudo, politica) is null);
    }

    /// <summary>Assunto na lista "responde sozinha" e fora de "exige humano" da política vigente (mesma chave do validador).</summary>
    private static bool AssuntoAindaAutonomo(string assunto, Dominio.Politicas.PoliticaTenant politica)
    {
        var chave = Dominio.Assuntos.NomeAssunto.Chave(assunto);
        return politica.AssuntosAutonomos.Any(a => Dominio.Assuntos.NomeAssunto.Chave(a) == chave)
            && !politica.AssuntosExigemHumano.Any(a => Dominio.Assuntos.NomeAssunto.Chave(a) == chave);
    }

    /// <summary>
    /// Mensagem do cliente inserida depois desta resposta (instante da inserção, tomado com a conversa travada). Reações,
    /// mensagens sinalizadas (fora de operação) e mensagens anteriores à liberação não contam: não vão à IA.
    /// </summary>
    internal static async Task<bool> HaMensagemMaisNovaDoClienteAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, DateTimeOffset criadaEm, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select exists (select 1 from mensagens m join conversas cv on cv.id = m.conversa_id
                            where m.conversa_id = @c and m.direcao = 'entrada' and m.criada_em > @em and m.texto_mascarado <> @reacao
                              -- Só conta mensagem que a IA trata (posterior à liberação): sem nova resposta, nada é cancelado (G-I1).
                              and (cv.liberada_em is null or m.ocorrida_em > cv.liberada_em)
                              and not exists (select 1 from mensagens_fora_de_operacao f where f.mensagem_id = m.id and f.tenant_id = m.tenant_id))
            """);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("em", criadaEm);
        cmd.Parameters.AddWithValue("reacao", ProcessadorMensagemRecebida.TextoReacao);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
    }

    private static async Task<string> SituacaoDoNumeroAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, DateTimeOffset criadaEm, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select situacao_envio_conversa(@c, @em)");
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("em", criadaEm);
        return (string)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    private static async Task AdiarAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid outboxId, string motivo, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select adiar_envio(@o, @m)");
        cmd.Parameters.AddWithValue("o", outboxId);
        cmd.Parameters.AddWithValue("m", motivo);
        await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    private static async Task PausarAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid outboxId, PausaEnvio pausa, int? codigo, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select pausar_envio(@o, @e, @t, @c)");
        cmd.Parameters.AddWithValue("o", outboxId);
        cmd.Parameters.AddWithValue("e", pausa.Escopo switch { EscopoPausa.App => "app", EscopoPausa.Waba => "waba", EscopoPausa.Numero => "numero", _ => "conversa" });
        cmd.Parameters.AddWithValue("t", pausa.Tipo == TipoPausa.Limite ? "limite" : "configuracao");
        cmd.Parameters.Add(new NpgsqlParameter("c", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)codigo ?? DBNull.Value });
        await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    private async Task<(Guid OutboxId, Guid TenantId)?> ReservarAsync(CancellationToken ct)
    {
        await using var c = await dataSourceWorker.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select outbox_id, tenant_id from reservar_envio(@s)", c);
        cmd.Parameters.AddWithValue("s", (int)Lease.TotalSeconds);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? (r.GetGuid(0), r.GetGuid(1)) : null;
    }

    private static async Task<Item?> LerItemComTravaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid outboxId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select o.conversa_id, o.decisao_id, o.texto, o.status, o.expira_em,
                   case when o.decisao_id is null and o.autor_id is not null then 'humana' else d.tipo end,
                   coalesce(d.versao_estado, 0),
                   coalesce(d.fontes_citadas::text, '[]'), cl.wa_id, o.autor_id, cv.numero_empresa, o.criada_em, o.tentativas, d.tipo_resposta,
                   coalesce(d.orientacoes_entregues::text, '[]')
              from outbox o
              left join decisoes_envio d on d.id = o.decisao_id
              join conversas cv on cv.id = o.conversa_id
              join clientes cl on cl.id = cv.cliente_id
             where o.id = @id
             for update of o
            """);
        cmd.Parameters.AddWithValue("id", outboxId);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        return new Item(r.GetGuid(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetFieldValue<DateTimeOffset>(4),
            r.IsDBNull(5) ? null : r.GetString(5), r.GetInt64(6), RepositorioNucleo.LerChavesJson(r.GetString(7)), r.GetString(8), r.IsDBNull(9) ? null : r.GetGuid(9),
            r.IsDBNull(10) ? null : r.GetString(10), r.GetFieldValue<DateTimeOffset>(11), r.GetInt32(12), r.IsDBNull(13) ? null : r.GetString(13))
        {
            Orientacoes = RepositorioNucleo.LerChavesJson(r.GetString(14)),
        };
    }

    private static async Task<bool> AtualizarAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid id, string status, string? motivo, string? wamid, DateTimeOffset? leaseAte, bool incrementar,
        CancellationToken ct, string? exigirStatus = null, string? textoMascarado = null, string? codigo = null)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            update outbox set status = @s, motivo = coalesce(@m, motivo), motivo_codigo = coalesce(@cod::text, motivo_codigo), wamid = coalesce(@w, wamid), lease_ate = @l,
                   tentativas = tentativas + case when @inc then 1 else 0 end,
                   texto = coalesce(@tm::text, texto), texto_mascarado = texto_mascarado or @tm::text is not null
             where id = @id and (@exigir::text is null or status = @exigir::text)
            """);
        cmd.Parameters.AddWithValue("tm", (object?)textoMascarado ?? DBNull.Value);
        cmd.Parameters.AddWithValue("cod", (object?)codigo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("exigir", (object?)exigirStatus ?? DBNull.Value);
        cmd.Parameters.AddWithValue("s", status);
        cmd.Parameters.AddWithValue("m", (object?)motivo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("w", (object?)wamid ?? DBNull.Value);
        cmd.Parameters.AddWithValue("l", (object?)leaseAte ?? DBNull.Value);
        cmd.Parameters.AddWithValue("inc", incrementar);
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    /// <summary>Versão mascarada do texto, ou nulo se ele não tem dado protegido (o texto fica como está).</summary>
    private static string? Mascarado(string texto)
    {
        var m = DetectorDadosProtegidos.Mascarar(texto);
        return m.Ocorrencias.Count > 0 ? m.Texto : null;
    }

    /// <summary>Histórico do envio: texto mascarado e cada dado protegido cifrado, amarrado a esta mensagem.</summary>
    private async Task RegistrarEnviadaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid conversaId, string texto, string? wamid, CancellationToken ct)
    {
        var mascarado = DetectorDadosProtegidos.Mascarar(texto);
        var mensagemId = Guid.NewGuid();
        await RepositorioNucleo.InserirMensagemAsync(c, tx, mensagemId, tenantId, conversaId, "saida",
            mascarado.Ocorrencias.Count > 0 ? mascarado.Texto : texto, wamid, relogio.GetUtcNow(), ct).ConfigureAwait(false);
        foreach (var ocorrencia in mascarado.Ocorrencias)
        {
            var dadoId = Guid.NewGuid();
            var categoria = ocorrencia.Categoria.ToString();
            var cifrado = cifrador.Cifrar(ocorrencia.Valor, new ContextoCifragem(tenantId, dadoId, conversaId, mensagemId, categoria));
            await RepositorioNucleo.InserirDadoProtegidoAsync(c, tx, dadoId, tenantId, conversaId, mensagemId, categoria, cifrado, ct).ConfigureAwait(false);
        }
    }

    private static async Task TransferirParaSupervisaoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, string motivo, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select transferir_para_supervisao(@c, @m)");
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("m", motivo);
        await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    private static async Task MarcarRetomadaHumanaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "update conversas set marcada_retomada_humana = true where id = @id");
        cmd.Parameters.AddWithValue("id", conversaId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private sealed record Item(
        Guid ConversaId, Guid? DecisaoId, string Texto, string Status, DateTimeOffset ExpiraEm,
        string? Tipo, long VersaoDecisao, List<ChaveFonte> FontesCitadas, string WaIdCliente, Guid? AutorId, string? NumeroEmpresa,
        DateTimeOffset CriadaEm, int Tentativas, string? TipoResposta)
    {
        /// <summary>Orientações de resposta entregues ao motor na decisão (decisão 81 a).</summary>
        public List<ChaveFonte> Orientacoes { get; init; } = [];
    }
}
