using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>
/// Classificação, escopo e validade de uma versão. Na sugestão, são o que se propõe; na aprovação, o que vale.
/// <see cref="EscopoNumero"/>: no escopo de cliente, o número da empresa (phone_number_id) em que vale (decisão 39).
/// </summary>
public sealed record PermissoesConhecimento(IReadOnlyList<string>? Classificacoes, string? EscopoTipo, Guid? EscopoRef, DateTimeOffset? ValidoAte, string? EscopoNumero = null);

/// <param name="EscopoTipo">Abrangência da versão vigente aprovada; sem aprovada, a da proposta (v1). QA-02.</param>
/// <param name="Expirado">A versão vigente passou da validade: fora de uso (decisão 28).</param>
/// <param name="ConversaOrigem">Conversa de onde a sugestão nasceu. Para o atendente, só se a sugestão for dele.</param>
public sealed record ResumoConhecimento(
    Guid Id, string Assunto, string Status, int VersaoVigente, int UltimaVersao, bool TemEdicaoPendente, DateTimeOffset CriadoEm,
    bool PrecisaReavaliacao = false, string? EscopoTipo = null, Guid? EscopoRef = null, string? EscopoNumero = null, bool Expirado = false,
    Guid? ConversaOrigem = null)
{
    /// <summary>Por que a IA não vai usar o item (A6); vazio = pode ser usado nas conversas do escopo.</summary>
    public IReadOnlyList<string> AvisosUsoIa { get; init; } = [];

    /// <summary>Assunto no catálogo (MEL-012); nulo até a primeira aprovação.</summary>
    public Guid? AssuntoId { get; init; }

    /// <summary>Classificações da versão vigente aprovada; vazio sem aprovada.</summary>
    public IReadOnlyList<string> Classificacoes { get; init; } = [];

    /// <summary>Validade da versão vigente aprovada.</summary>
    public DateTimeOffset? ValidoAte { get; init; }

    /// <summary>A primeira versão veio de orientação interna num atendimento (QA-03, MEL-071).</summary>
    public bool NasceuEmAtendimento { get; init; }

    /// <summary>"fato" ou "orientacao_resposta" (decisão 81 a).</summary>
    public string Natureza { get; init; } = "fato";

    /// <summary>Na orientação de resposta, o conhecimento a que ela pertence.</summary>
    public Guid? ItemPaiId { get; init; }

    /// <summary>Na orientação de resposta: perguntar, explicar, encaminhar ou outra.</summary>
    public string? Finalidade { get; init; }

    /// <summary>Orientações de resposta aprovadas deste conhecimento (QA-25).</summary>
    public int OrientacoesAprovadas { get; init; }

    /// <summary>Estado operacional em três dimensões (QA-22), calculado só no domínio.</summary>
    public EstadoOperacional? Estado { get; init; }

    /// <summary>Título legível do assunto (QA-23): sem sufixos artificiais; o nome original continua em <see cref="Assunto"/>.</summary>
    public string? AssuntoTitulo { get; init; }
}

/// <param name="PropostaPorNome">Nomes só de usuários da mesma empresa (função do banco); nulo se não houver.</param>
/// <param name="RejeitadaPorNome">Rejeição da versão: só para supervisor e administrador (o atendente não vê rejeições, S6).</param>
public sealed record VersaoConhecimento(
    int Versao, string Conteudo, IReadOnlyList<string> Classificacoes, string EscopoTipo, Guid? EscopoRef, DateTimeOffset? ValidoAte,
    string Origem, Guid? AprovadaPor, DateTimeOffset? AprovadaEm, DateTimeOffset CriadaEm, string? EscopoNumero = null,
    Guid? PropostaPor = null, string? PropostaPorNome = null, string? AprovadaPorNome = null,
    string? RejeitadaPorNome = null, DateTimeOffset? RejeitadaEm = null, string? MotivoRejeicao = null);

public sealed record EventoConhecimento(string Tipo, JsonElement Dados, DateTimeOffset OcorridoEm);

public sealed record DetalheConhecimento(ResumoConhecimento Item, IReadOnlyList<VersaoConhecimento> Versoes, IReadOnlyList<EventoConhecimento> Auditoria);

/// <summary>
/// Governança do conhecimento reutilizável (F3; governanca-conhecimento.md). Fluxo:
/// sugestão (Rev, versão proposta) → revisão humana (editar gera nova versão proposta) → aprovar (gera nova versão
/// aprovada, com autor, data e permissões explícitas) ou rejeitar → revogar, se preciso. Nada é publicado sem um
/// humano autorizado. Só a versão aprovada e vigente chega ao agente. Tudo é registrado no histórico.
/// O banco confere de novo o papel de quem aprova e revoga (migração 0004).
/// </summary>
public sealed partial class ServicoConhecimento(NpgsqlDataSource dataSourceSupervisao, TimeProvider relogio)
{
    /// <summary>Classificações de maior risco: só o administrador aprova.</summary>
    public static readonly IReadOnlySet<Classificacao> AltoRisco = new HashSet<Classificacao>
    {
        Classificacao.Negociacao, Classificacao.Excecao, Classificacao.Restrito, Classificacao.Cliente,
    };

    /// <summary>Condições comerciais excepcionais: exigem cliente ou atendimento definidos e validade.</summary>
    public static readonly IReadOnlySet<Classificacao> Comerciais = new HashSet<Classificacao> { Classificacao.Negociacao, Classificacao.Excecao };

    private readonly ExecutorTenant _executor = new(dataSourceSupervisao);

    /// <summary>Qualquer papel sugere. A sugestão nasce pendente (Rev) e nunca é usada pelo agente.</summary>
    public async Task<ResultadoOperacao> SugerirAsync(
        UsuarioSupervisao usuario, string? assunto, string? conteudo, PermissoesConhecimento? sugeridas, Guid? conversaOrigem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (Dominio.Assuntos.NomeAssunto.Problema(assunto) is not null
            || DetectorDadosProtegidos.Mascarar(assunto!).Ocorrencias.Count > 0)
        {
            return ResultadoOperacao.Invalida($"assunto obrigatório, sem dado protegido, sem vírgula nem caracteres invisíveis, com até {ServicoSupervisao.TamanhoMaximoAssunto} caracteres");
        }

        if (ServicoSupervisao.ValidarTextoHumano(conteudo) is { } invalido)
        {
            return invalido;
        }

        var permissoes = sugeridas ?? new PermissoesConhecimento(null, null, null, null);
        if (ValidarPermissoes(permissoes, aprovacao: false) is { } erro)
        {
            return ResultadoOperacao.Invalida(erro);
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            // Atendente sugere a partir das conversas atribuídas a ele (decisão 27).
            if (conversaOrigem is { } conv && !await ServicoSupervisao.PodeAtuarNaConversaAsync(c, tx, usuario, conv, t).ConfigureAwait(false))
            {
                return ResultadoOperacao.NaoEncontrada;
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (DadoPessoalEmConhecimento(conteudo!, politica) is { } pessoal)
            {
                return ResultadoOperacao.Invalida(pessoal);
            }

            var escopoTipo = permissoes.EscopoTipo ?? (conversaOrigem is null ? nameof(TipoEscopo.Empresa) : nameof(TipoEscopo.Atendimento));
            var escopoRef = permissoes.EscopoTipo is null ? conversaOrigem : permissoes.EscopoRef;
            var escopoNumero = permissoes.EscopoTipo is null ? null : permissoes.EscopoNumero;
            if (conversaOrigem is { } conversaDaSugestao && !await EscopoDaConversaAsync(c, tx, conversaDaSugestao, escopoTipo, escopoRef, escopoNumero, t).ConfigureAwait(false))
            {
                return ResultadoOperacao.Invalida("sugestão ligada a uma conversa fica no escopo desse atendimento ou do cliente dele no mesmo número");
            }
            if (!await EscopoAtribuidoAoAtendenteAsync(c, tx, usuario, escopoTipo, escopoRef, escopoNumero, t).ConfigureAwait(false))
            {
                return ResultadoOperacao.Invalida("o atendente só sugere conhecimento de cliente ou atendimento das conversas atribuídas a ele");
            }
            if (await ConferirReferenciaAsync(c, tx, usuario.TenantId, escopoTipo, escopoRef, escopoNumero, t).ConfigureAwait(false) is { } refInvalida)
            {
                return ResultadoOperacao.Invalida(refInvalida);
            }

            var itemId = Guid.NewGuid();
            await using (var item = RepositorioNucleo.Cmd(c, tx, "insert into itens_conhecimento (id, tenant_id, assunto, status, versao_vigente) values (@i, @t, @a, 'Rev', 1)"))
            {
                item.Parameters.AddWithValue("i", itemId);
                item.Parameters.AddWithValue("t", usuario.TenantId);
                item.Parameters.AddWithValue("a", assunto!.Trim());
                await item.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            var origem = $"sugestao:usuario:{usuario.Id}" + (conversaOrigem is { } co ? $":conversa:{co}" : string.Empty);
            await InserirVersaoAsync(c, tx, usuario.TenantId, itemId, 1, conteudo!, permissoes.Classificacoes ?? [], escopoTipo, escopoRef, escopoNumero,
                permissoes.ValidoAte, origem, aprovador: null, t, proponente: usuario.Id).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, conversaOrigem, "conhecimento_sugerido",
                new { usuario = usuario.Id, item = itemId, versao = 1 }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: 1, Id: itemId);
        }, ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<ResumoConhecimento>> ListarAsync(UsuarioSupervisao usuario, string? status, CancellationToken ct = default) =>
        ListarAsync(usuario, status, false, ct);

    /// <summary>Lista o conhecimento visível ao usuário. Com <paramref name="soReavaliacao"/>, só o que aguarda reavaliação.</summary>
    public Task<IReadOnlyList<ResumoConhecimento>> ListarAsync(UsuarioSupervisao usuario, string? status, bool soReavaliacao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync<IReadOnlyList<ResumoConhecimento>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = RepositorioNucleo.Cmd(c, tx, SelectResumo + " where (@s::text is null or i.status = @s::text) and i.natureza = 'fato' and " + FiltroVisivel
                + " order by i.criado_em desc limit @limite");
            cmd.Parameters.AddWithValue("s", (object?)status ?? DBNull.Value);
            // A lista de reavaliação filtra antes de limitar (revisão da F4.5, G5): nenhum item antigo fica escondido.
            cmd.Parameters.AddWithValue("limite", soReavaliacao ? 100_000 : 500);
            AdicionarParametrosVisibilidade(cmd, usuario);
            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            var lista = await LerResumosAsync(cmd, politica, t, usuario).ConfigureAwait(false);
            return soReavaliacao ? lista.Where(i => i.PrecisaReavaliacao).ToList() : lista;
        }, ct);
    }

    public Task<DetalheConhecimento?> ObterAsync(UsuarioSupervisao usuario, Guid itemId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            ResumoConhecimento? resumo;
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, SelectResumo + " where i.id = @id and " + FiltroVisivel))
            {
                cmd.Parameters.AddWithValue("id", itemId);
                AdicionarParametrosVisibilidade(cmd, usuario);
                resumo = (await LerResumosAsync(cmd, await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false), t, usuario).ConfigureAwait(false)).SingleOrDefault();
            }

            if (resumo is null)
            {
                return null;
            }

            var versoes = new List<VersaoConhecimento>();
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, """
                select v.versao, v.conteudo, v.classificacoes, v.escopo_tipo, v.escopo_ref, v.valido_ate, v.origem, v.aprovada_por, v.aprovada_em, v.criada_em, v.escopo_numero,
                       v.proposta_por, nome_usuario_supervisao(v.proposta_por), nome_usuario_supervisao(v.aprovada_por),
                       case when @atendente then null else nome_usuario_supervisao(r.rejeitada_por) end,
                       case when @atendente then null else r.rejeitada_em end,
                       case when @atendente then null else r.motivo end
                  from versoes_conhecimento v
                  left join rejeicoes_versao r on r.item_id = v.item_id and r.versao = v.versao
                 where v.item_id = @id and (not @atendente or v.aprovada_por is not null or v.proposta_por = @u)
                 order by v.versao
                """))
            {
                // Atendente vê as versões aprovadas e as que ele mesmo propôs, não as edições pendentes de outros.
                // Nomes só das versões já filtradas; rejeições só para supervisor e administrador (QA-02, revisão preventiva).
                cmd.Parameters.AddWithValue("id", itemId);
                cmd.Parameters.AddWithValue("atendente", usuario.Papel == PapelSupervisao.Atendente);
                cmd.Parameters.AddWithValue("u", usuario.Id);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    versoes.Add(new VersaoConhecimento(r.GetInt32(0), r.GetString(1), r.GetFieldValue<string[]>(2), r.GetString(3),
                        r.IsDBNull(4) ? null : r.GetGuid(4), r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5), r.GetString(6),
                        r.IsDBNull(7) ? null : r.GetGuid(7), r.IsDBNull(8) ? null : r.GetFieldValue<DateTimeOffset>(8), r.GetFieldValue<DateTimeOffset>(9),
                        r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetGuid(11), r.IsDBNull(12) ? null : r.GetString(12),
                        r.IsDBNull(13) ? null : r.GetString(13), r.IsDBNull(14) ? null : r.GetString(14),
                        r.IsDBNull(15) ? null : r.GetFieldValue<DateTimeOffset>(15), r.IsDBNull(16) ? null : r.GetString(16)));
                }
            }

            var auditoria = new List<EventoConhecimento>();
            // Atendente: só os próprios eventos e os de aprovação, não os de edições e rejeições de outros (S6).
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, """
                select tipo, dados::text, ocorrido_em from eventos_historico
                 where dados->>'item' = @id
                   and (not @atendente or dados->>'usuario' = @u::text or tipo in ('conhecimento_aprovado', 'conhecimento_revogado'))
                 order by id
                """))
            {
                cmd.Parameters.AddWithValue("id", itemId.ToString());
                cmd.Parameters.AddWithValue("atendente", usuario.Papel == PapelSupervisao.Atendente);
                cmd.Parameters.AddWithValue("u", usuario.Id);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    using var doc = JsonDocument.Parse(r.GetString(1));
                    auditoria.Add(new EventoConhecimento(r.GetString(0), doc.RootElement.Clone(), r.GetFieldValue<DateTimeOffset>(2)));
                }
            }

            return new DetalheConhecimento(resumo, versoes, auditoria);
        }, ct);
    }

    /// <summary>
    /// Revisão: grava uma nova versão proposta (texto e permissões sugeridas). Não muda o que o agente usa: num item
    /// aprovado, a versão vigente continua valendo até a nova ser aprovada. Exige a última versão que o revisor viu.
    /// </summary>
    public async Task<ResultadoOperacao> EditarAsync(
        UsuarioSupervisao usuario, Guid itemId, int versaoBase, string? conteudo, PermissoesConhecimento? permissoes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("editar conhecimento exige supervisor ou administrador");
        }

        if (ServicoSupervisao.ValidarTextoHumano(conteudo) is { } invalido)
        {
            return invalido;
        }

        var p = permissoes ?? new PermissoesConhecimento(null, null, null, null);
        if (ValidarPermissoes(p, aprovacao: false) is { } erro)
        {
            return ResultadoOperacao.Invalida(erro);
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var item = await LerItemComTravaAsync(c, tx, usuario, itemId, t).ConfigureAwait(false);
            if (item is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "conhecimento não encontrado" };
            }

            if (item.Value.Status is "Rejeitado" or "Revogado")
            {
                return ResultadoOperacao.Conflito($"conhecimento {item.Value.Status.ToLowerInvariant()} não é mais editado: registre uma nova sugestão", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaVersao != versaoBase)
            {
                return ResultadoOperacao.Conflito("o conhecimento mudou desde a última consulta", item.Value.UltimaVersao);
            }

            var escopoTipo = p.EscopoTipo ?? item.Value.EscopoTipoUltima;
            var escopoRef = p.EscopoTipo is null ? item.Value.EscopoRefUltima : p.EscopoRef;
            var escopoNumero = p.EscopoTipo is null ? item.Value.EscopoNumeroUltima : p.EscopoNumero;
            if (await ConferirReferenciaAsync(c, tx, usuario.TenantId, escopoTipo, escopoRef, escopoNumero, t).ConfigureAwait(false) is { } refInvalida)
            {
                return ResultadoOperacao.Invalida(refInvalida);
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (DadoPessoalEmConhecimento(conteudo!, politica) is { } pessoal)
            {
                return ResultadoOperacao.Invalida(pessoal);
            }

            var nova = item.Value.UltimaVersao + 1;
            await InserirVersaoAsync(c, tx, usuario.TenantId, itemId, nova, conteudo!, p.Classificacoes ?? [], escopoTipo, escopoRef, escopoNumero, p.ValidoAte,
                $"edicao:usuario:{usuario.Id}:base:{versaoBase}", aprovador: null, t, proponente: usuario.Id).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "conhecimento_editado",
                new { usuario = usuario.Id, item = itemId, versao = nova }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: nova, Id: itemId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Aprovação: cria uma versão aprovada a partir da última proposta, com permissões explícitas definidas pelo
    /// revisor (nunca herdadas da sugestão da IA), autor e data. Supervisor aprova conhecimento comum; NEG, EXC, RES e
    /// CLI exigem administrador; NEG e EXC exigem cliente ou atendimento e validade.
    /// </summary>
    public async Task<ResultadoOperacao> AprovarAsync(
        UsuarioSupervisao usuario, Guid itemId, int versaoProposta, PermissoesConhecimento? permissoes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("aprovar conhecimento exige supervisor ou administrador");
        }

        if (permissoes is null)
        {
            return ResultadoOperacao.Invalida("permissões explícitas são obrigatórias na aprovação");
        }

        if (ValidarPermissoes(permissoes, aprovacao: true) is { } erro)
        {
            return ResultadoOperacao.Invalida(erro);
        }

        var classificacoes = permissoes.Classificacoes!.Select(Enum.Parse<Classificacao>).ToHashSet();
        if (classificacoes.Overlaps(AltoRisco) && !usuario.EhAdministrador)
        {
            return ResultadoOperacao.Proibida("conhecimento NEG, EXC, RES ou CLI só é aprovado por administrador");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var item = await LerItemComTravaAsync(c, tx, usuario, itemId, t).ConfigureAwait(false);
            if (item is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "conhecimento não encontrado" };
            }

            if (item.Value.Status is "Rejeitado" or "Revogado")
            {
                return ResultadoOperacao.Conflito($"conhecimento {item.Value.Status.ToLowerInvariant()} não pode ser aprovado", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaVersao != versaoProposta)
            {
                return ResultadoOperacao.Conflito("o conhecimento mudou desde a última consulta", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaAprovada)
            {
                return ResultadoOperacao.Conflito("a última versão já está aprovada: edite para propor mudanças", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaRejeitada)
            {
                return ResultadoOperacao.Conflito("a última versão foi rejeitada: edite para propor de novo", item.Value.UltimaVersao);
            }

            // Rebaixar conhecimento de maior risco (ex.: negociação individual virando condição geral) exige administrador.
            if (item.Value.VigenteAltoRisco && !usuario.EhAdministrador)
            {
                return ResultadoOperacao.Proibida("alterar conhecimento NEG, EXC, RES ou CLI aprovado exige administrador");
            }

            // Conhecimento que nasceu de um cliente ou atendimento: só o administrador amplia ou troca o escopo.
            if (!usuario.EhAdministrador
                && item.Value.OrigemEscopoTipo is nameof(TipoEscopo.Cliente) or nameof(TipoEscopo.Atendimento)
                && (permissoes.EscopoTipo != item.Value.OrigemEscopoTipo || permissoes.EscopoRef != item.Value.OrigemEscopoRef
                    || !string.Equals(permissoes.EscopoNumero, item.Value.OrigemEscopoNumero, StringComparison.Ordinal)))
            {
                return ResultadoOperacao.Proibida("ampliar ou trocar o escopo de conhecimento vindo de um cliente ou atendimento exige administrador");
            }

            if (ServicoSupervisao.ValidarTextoHumano(item.Value.ConteudoUltima) is { } conteudoInvalido)
            {
                return conteudoInvalido;
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (DadoPessoalEmConhecimento(item.Value.ConteudoUltima, politica) is { } pessoal)
            {
                return ResultadoOperacao.Invalida(pessoal);
            }

            // Mesma referência de tempo do uso: o prazo conta a partir da aprovação carimbada pelo banco (revisão da F4.5, G3).
            DateTimeOffset agoraDoBanco;
            await using (var agora = RepositorioNucleo.Cmd(c, tx, "select now()"))
            {
                var valor = await agora.ExecuteScalarAsync(t).ConfigureAwait(false);
                agoraDoBanco = valor is DateTimeOffset d ? d : new DateTimeOffset(DateTime.SpecifyKind((DateTime)valor!, DateTimeKind.Utc));
            }

            if (ValidadeForaDoPrazo(classificacoes, permissoes.ValidoAte, politica, agoraDoBanco) is { } prazo)
            {
                return ResultadoOperacao.Invalida(prazo);
            }

            if (await ConferirReferenciaAsync(c, tx, usuario.TenantId, permissoes.EscopoTipo!, permissoes.EscopoRef, permissoes.EscopoNumero, t).ConfigureAwait(false) is { } refInvalida)
            {
                return ResultadoOperacao.Invalida(refInvalida);
            }

            var nova = versaoProposta + 1;
            await InserirVersaoAsync(c, tx, usuario.TenantId, itemId, nova, item.Value.ConteudoUltima, permissoes.Classificacoes!, permissoes.EscopoTipo!,
                permissoes.EscopoRef, permissoes.EscopoNumero, permissoes.ValidoAte, $"aprovacao:usuario:{usuario.Id}:base:{versaoProposta}", aprovador: usuario.Id, t).ConfigureAwait(false);
            await AtualizarItemAsync(c, tx, itemId, "Aprovado", nova, usuario.Id, t).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "conhecimento_aprovado",
                new { usuario = usuario.Id, item = itemId, versao = nova, classificacoes = permissoes.Classificacoes, escopo = permissoes.EscopoTipo, numero = permissoes.EscopoNumero, validoAte = permissoes.ValidoAte }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: nova, Id: itemId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Rejeita a versão pendente. Numa sugestão (Rev), o item fica Rejeitado (final). Num conhecimento aprovado com
    /// edição pendente, só a edição é rejeitada: a versão vigente continua valendo e a rejeitada nunca é aprovada.
    /// </summary>
    public async Task<ResultadoOperacao> RejeitarAsync(UsuarioSupervisao usuario, Guid itemId, string? motivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("rejeitar conhecimento exige supervisor ou administrador");
        }

        if (string.IsNullOrWhiteSpace(motivo) || motivo.Length > 500 || DetectorDadosProtegidos.Mascarar(motivo).Ocorrencias.Count > 0)
        {
            return ResultadoOperacao.Invalida("motivo obrigatório, sem dado protegido, com até 500 caracteres");
        }

        var edicao = await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var item = await LerItemComTravaAsync(c, tx, usuario, itemId, t).ConfigureAwait(false);
            if (item is not { Status: "Aprovado" } i)
            {
                return (ResultadoOperacao?)null; // segue pelo caminho da sugestão (ou devolve não encontrada/conflito lá)
            }

            if (i.UltimaVersao == i.VersaoVigente || i.UltimaAprovada || i.UltimaRejeitada)
            {
                return ResultadoOperacao.Conflito("não há edição pendente para rejeitar", i.UltimaVersao);
            }

            await using (var cmd = RepositorioNucleo.Cmd(c, tx,
                "insert into rejeicoes_versao (item_id, versao, tenant_id, rejeitada_por, motivo) values (@i, @v, @t, @u, @m)"))
            {
                cmd.Parameters.AddWithValue("i", itemId);
                cmd.Parameters.AddWithValue("v", i.UltimaVersao);
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("u", usuario.Id);
                cmd.Parameters.AddWithValue("m", motivo.Trim());
                await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "edicao_rejeitada",
                new { usuario = usuario.Id, item = itemId, versao = i.UltimaVersao, motivo = motivo.Trim() }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: i.VersaoVigente, Id: itemId);
        }, ct).ConfigureAwait(false);

        return edicao ?? await EncerrarAsync(usuario, itemId, motivo, "Rejeitado", "Rev", permitido: true, string.Empty, "conhecimento_rejeitado", ct).ConfigureAwait(false);
    }

    /// <summary>Revoga conhecimento aprovado: a partir daqui, nenhuma resposta nova nem mensagem na fila o usa.</summary>
    public Task<ResultadoOperacao> RevogarAsync(UsuarioSupervisao usuario, Guid itemId, string? motivo, CancellationToken ct = default) =>
        EncerrarAsync(usuario, itemId, motivo, "Revogado", "Aprovado", usuario is { EhAdministrador: true }, "revogar conhecimento exige administrador", "conhecimento_revogado", ct);

    private async Task<ResultadoOperacao> EncerrarAsync(
        UsuarioSupervisao usuario, Guid itemId, string? motivo, string novoStatus, string statusExigido, bool permitido, string proibido, string evento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!permitido)
        {
            return ResultadoOperacao.Proibida(proibido);
        }

        if (string.IsNullOrWhiteSpace(motivo) || motivo.Length > 500 || DetectorDadosProtegidos.Mascarar(motivo).Ocorrencias.Count > 0)
        {
            return ResultadoOperacao.Invalida("motivo obrigatório, sem dado protegido, com até 500 caracteres");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var item = await LerItemComTravaAsync(c, tx, usuario, itemId, t).ConfigureAwait(false);
            if (item is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "conhecimento não encontrado" };
            }

            if (item.Value.Status != statusExigido)
            {
                return ResultadoOperacao.Conflito($"conhecimento está {item.Value.Status}; esperado {statusExigido}", item.Value.UltimaVersao);
            }

            await AtualizarItemAsync(c, tx, itemId, novoStatus, item.Value.VersaoVigente, usuario.Id, t).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, evento,
                new { usuario = usuario.Id, item = itemId, motivo = motivo.Trim() }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: item.Value.VersaoVigente, Id: itemId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Regras que não dependem do banco. Na aprovação, tudo é explícito e completo.</summary>
    private string? ValidarPermissoes(PermissoesConhecimento p, bool aprovacao)
    {
        var nomes = p.Classificacoes ?? [];
        if (nomes.Any(n => !Enum.GetNames<Classificacao>().Contains(n, StringComparer.Ordinal)))
        {
            return "classificação desconhecida (use o nome exato: " + string.Join(", ", Enum.GetNames<Classificacao>()) + ")";
        }

        if (p.EscopoTipo is not null && !Enum.GetNames<TipoEscopo>().Contains(p.EscopoTipo, StringComparer.Ordinal))
        {
            return "escopo desconhecido";
        }

        if (p.EscopoTipo == nameof(TipoEscopo.Proposta))
        {
            return "escopo de proposta está fora de uso (decisão 18: secretária de atendimento)";
        }

        if (p.ValidoAte is { } v && v <= relogio.GetUtcNow())
        {
            return "a validade precisa ser futura";
        }

        // Conhecimento específico do cliente vale para a empresa, o contato e o número (decisão 39).
        if (p.EscopoNumero is not null && p.EscopoTipo != nameof(TipoEscopo.Cliente))
        {
            return "só o escopo de cliente leva número";
        }

        if (p.EscopoTipo == nameof(TipoEscopo.Cliente) && string.IsNullOrWhiteSpace(p.EscopoNumero))
        {
            return "escopo de cliente exige o número da empresa (decisão 39)";
        }

        if (!aprovacao)
        {
            return null;
        }

        var classificacoes = nomes.Select(Enum.Parse<Classificacao>).ToHashSet();
        if (classificacoes.Count == 0)
        {
            return "a aprovação exige ao menos uma classificação";
        }

        if (p.EscopoTipo is null)
        {
            return "a aprovação exige o escopo";
        }

        // Só PUB pode ficar sem validade (governanca-conhecimento.md, seção 3).
        if (p.ValidoAte is null && classificacoes.Any(c => c != Classificacao.Publico))
        {
            return "só conhecimento exclusivamente PUB pode ficar sem validade";
        }

        if (classificacoes.Overlaps(Comerciais)
            && (p.EscopoTipo is not (nameof(TipoEscopo.Cliente) or nameof(TipoEscopo.Atendimento)) || p.EscopoRef is null || p.ValidoAte is null))
        {
            return "NEG e EXC exigem escopo de cliente ou atendimento e validade";
        }

        return null;
    }

    /// <summary>
    /// Dado pessoal não vira conhecimento (decisão 29; governanca-conhecimento.md, seção 3). Só e-mail institucional,
    /// listado na política, é aceito. Qualquer outro dado protegido (CEP/endereço, documentos, cartão) é recusado em
    /// todo conhecimento, qualquer que seja o escopo (revisão pós-F3, G1/S5). A mensagem cita só a categoria.
    /// </summary>
    internal static string? DadoPessoalEmConhecimento(string texto, PoliticaTenant politica)
    {
        foreach (var o in DetectorDadosProtegidos.Mascarar(texto).Ocorrencias)
        {
            if (o.Categoria == CategoriaDadoProtegido.Email)
            {
                if (!politica.EhEmailInstitucional(o.Valor))
                {
                    return "e-mail fora da lista institucional da política é dado pessoal e não entra em conhecimento";
                }
            }
            else if (o.Categoria == CategoriaDadoProtegido.Cep)
            {
                // Endereço institucional pode ser conhecimento público aprovado; endereço de cliente, não (decisão do Victor).
                if (!politica.EhCepInstitucional(o.Valor))
                {
                    return "CEP fora da lista institucional da política é endereço particular e não entra em conhecimento";
                }
            }
            else
            {
                return $"dado pessoal ({o.Categoria}) não entra em conhecimento";
            }
        }

        return null;
    }

    /// <summary>Prazo máximo de validade por classificação, definido na política (decisão 28).</summary>
    private static string? ValidadeForaDoPrazo(IReadOnlySet<Classificacao> classificacoes, DateTimeOffset? validoAte, PoliticaTenant politica, DateTimeOffset aprovacao)
    {
        var prazos = classificacoes.Where(politica.ValidadeMaximaDias.ContainsKey).Select(c => (c, dias: politica.ValidadeMaximaDias[c])).ToList();
        if (prazos.Count == 0)
        {
            return null;
        }

        var (classificacao, dias) = prazos.MinBy(x => x.dias);
        return validoAte is { } v && v <= aprovacao.AddDays(dias)
            ? null
            : $"a política limita a validade de {classificacao} a {dias} dias";
    }

    private static async Task<PoliticaTenant> PoliticaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, CancellationToken ct) =>
        await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, tenant, ct).ConfigureAwait(false)
        ?? new PoliticaTenant { TenantId = tenant, Versao = 0, AssuntosAutonomos = new HashSet<string>() };

    /// <summary>
    /// Menor privilégio (decisão 24; governanca-conhecimento.md, seção 3a). Vale a classificação APROVADA: um item
    /// aparece só se todas as versões aprovadas estão dentro do que o papel vê (a classificação sugerida numa proposta
    /// não esconde nem libera nada). Administrador: tudo. Supervisor: sem NEG, EXC e RES aprovados. Atendente: só PUB e
    /// TMP, de escopo da empresa ou de conversa atribuída a ele, e apenas itens já aprovados ou sugeridos por ele.
    /// </summary>
    private const string FiltroVisibilidade = """
        (@papel = 'Administrador'
         or (@papel = 'Supervisor' and not exists (
               select 1 from versoes_conhecimento x
                where x.item_id = i.id and x.aprovada_por is not null and x.classificacoes && array['Negociacao', 'Excecao', 'Restrito']))
         or (@papel = 'Atendente'
             and not exists (
               select 1 from versoes_conhecimento x
                where x.item_id = i.id
                  and ((x.aprovada_por is not null and x.classificacoes && array['Interno', 'Cliente', 'Negociacao', 'Excecao', 'Restrito'])
                       or (x.escopo_tipo = 'Atendimento' and not exists (select 1 from conversas cv where cv.id = x.escopo_ref and cv.atribuida_a = @u))
                       or (x.escopo_tipo = 'Cliente' and not exists (select 1 from conversas cv where cv.cliente_id = x.escopo_ref and cv.numero_empresa = x.escopo_numero and cv.atribuida_a = @u))
                       or x.escopo_tipo = 'Proposta'))
             and (i.status = 'Aprovado'
                  or (i.status = 'Rev' and exists (
                        select 1 from versoes_conhecimento x where x.item_id = i.id and x.versao = 1 and x.proposta_por = @u)))))
        """;

    /// <summary>
    /// Visibilidade com o conhecimento de origem: uma orientação de resposta só aparece a quem vê o conhecimento a que
    /// ela pertence (revisão preventiva do lote 05, segurança M3), mesmo antes de ter versão aprovada.
    /// </summary>
    private static readonly string FiltroVisivel = FiltroVisibilidade
        + " and (i.item_pai_id is null or exists (select 1 from itens_conhecimento p where p.id = i.item_pai_id and p.natureza = 'fato' and "
        + FiltroVisibilidade.Replace("i.id", "p.id", StringComparison.Ordinal).Replace("i.status", "p.status", StringComparison.Ordinal) + "))";

    private static void AdicionarParametrosVisibilidade(NpgsqlCommand cmd, UsuarioSupervisao usuario)
    {
        cmd.Parameters.AddWithValue("papel", usuario.Papel.ToString());
        cmd.Parameters.AddWithValue("u", usuario.Id);
    }

    private static async Task<string?> ConferirReferenciaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, string escopoTipo, Guid? escopoRef, string? escopoNumero, CancellationToken ct)
    {
        if (escopoNumero is not null && escopoTipo != nameof(TipoEscopo.Cliente))
        {
            return "só o escopo de cliente leva número";
        }

        switch (escopoTipo)
        {
            case nameof(TipoEscopo.Empresa):
                return escopoRef is null ? null : "escopo de empresa não leva referência";
            case nameof(TipoEscopo.Cliente):
                if (escopoRef is not { } cli || !await ExisteAsync(c, tx, "clientes", cli, ct).ConfigureAwait(false))
                {
                    return "cliente do escopo não encontrado";
                }

                if (escopoNumero is null || !await NumeroDaEmpresaAsync(c, tx, tenantId, escopoNumero, ct).ConfigureAwait(false))
                {
                    return "número do escopo não encontrado nesta empresa (decisão 39)";
                }

                // O conhecimento do cliente é do número em que ele conversa (decisão 39): nada de levá-lo a outro número
                // da empresa, nem a um número em que ele nunca falou (QA-02, revisão preventiva, seguranca 1).
                return await ClienteConversaNoNumeroAsync(c, tx, cli, escopoNumero, ct).ConfigureAwait(false)
                    ? null : "o cliente do escopo não tem conversa nesse número (decisão 39)";
            case nameof(TipoEscopo.Atendimento):
                return escopoRef is { } conv && await ExisteAsync(c, tx, "conversas", conv, ct).ConfigureAwait(false) ? null : "atendimento do escopo não encontrado";
            default:
                return "escopo inválido";
        }
    }

    private static async Task<bool> NumeroDaEmpresaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, string numero, CancellationToken ct)
    {
        // Só responde pela empresa da transação autenticada (revisão da M1c, S1); tenantId fica para a assinatura.
        _ = tenantId;
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select numero_da_empresa_atual(@n)");
        cmd.Parameters.AddWithValue("n", numero);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
    }

    /// <summary>Escopo da própria conversa de origem ou do cliente dela, no número dela (decisão 39).</summary>
    private static async Task<bool> EscopoDaConversaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversa, string escopoTipo, Guid? escopoRef, string? escopoNumero, CancellationToken ct)
    {
        if (escopoTipo == nameof(TipoEscopo.Atendimento))
        {
            return escopoRef == conversa;
        }

        if (escopoTipo != nameof(TipoEscopo.Cliente) || escopoRef is null)
        {
            return false;
        }

        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select 1 from conversas where id = @c and cliente_id = @cl and numero_empresa = @n");
        cmd.Parameters.AddWithValue("c", conversa);
        cmd.Parameters.AddWithValue("cl", escopoRef.Value);
        cmd.Parameters.Add(new NpgsqlParameter("n", NpgsqlDbType.Text) { Value = (object?)escopoNumero ?? DBNull.Value });
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    private static async Task<bool> ClienteConversaNoNumeroAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid cliente, string numero, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select 1 from conversas where cliente_id = @cl and numero_empresa = @n limit 1");
        cmd.Parameters.AddWithValue("cl", cliente);
        cmd.Parameters.AddWithValue("n", numero);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// Atendente só aponta conhecimento para cliente ou atendimento de conversa atribuída a ele (decisão 27; QA-02,
    /// revisão preventiva, seguranca 3). Mesma resposta para o que não existe e para o que é de outro: nada se revela.
    /// </summary>
    private static async Task<bool> EscopoAtribuidoAoAtendenteAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, UsuarioSupervisao usuario, string escopoTipo, Guid? escopoRef, string? escopoNumero, CancellationToken ct)
    {
        if (usuario.PodeGerirAtendimento || escopoTipo is not (nameof(TipoEscopo.Cliente) or nameof(TipoEscopo.Atendimento)))
        {
            return true;
        }

        if (escopoRef is null)
        {
            return false;
        }

        await using var cmd = RepositorioNucleo.Cmd(c, tx, escopoTipo == nameof(TipoEscopo.Atendimento)
            ? "select 1 from conversas where id = @r and atribuida_a = @u"
            : "select 1 from conversas where cliente_id = @r and numero_empresa = @n and atribuida_a = @u limit 1");
        cmd.Parameters.AddWithValue("r", escopoRef.Value);
        cmd.Parameters.AddWithValue("u", usuario.Id);
        cmd.Parameters.Add(new NpgsqlParameter("n", NpgsqlDbType.Text) { Value = (object?)escopoNumero ?? DBNull.Value });
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    // Tabela vem só de literais internos. Com RLS, registro de outra empresa "não existe".
    private static async Task<bool> ExisteAsync(NpgsqlConnection c, NpgsqlTransaction tx, string tabela, Guid id, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, $"select 1 from {tabela} where id = @id");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    private static async Task InserirVersaoAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid itemId, int versao, string conteudo, IReadOnlyList<string> classificacoes,
        string escopoTipo, Guid? escopoRef, string? escopoNumero, DateTimeOffset? validoAte, string origem, Guid? aprovador, CancellationToken ct, Guid? proponente = null)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            insert into versoes_conhecimento (item_id, versao, tenant_id, conteudo, classificacoes, escopo_tipo, escopo_ref, escopo_numero, valido_ate, origem, aprovada_por, aprovada_em, proposta_por)
            values (@i, @v, @t, @c, @cl, @e, @er, @en, @va, @o, @ap, case when @ap::uuid is null then null else now() end, @pp)
            """);
        cmd.Parameters.Add(new NpgsqlParameter("en", NpgsqlDbType.Text) { Value = (object?)escopoNumero ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("pp", NpgsqlDbType.Uuid) { Value = (object?)proponente ?? DBNull.Value });
        cmd.Parameters.AddWithValue("i", itemId);
        cmd.Parameters.AddWithValue("v", versao);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conteudo);
        cmd.Parameters.Add(new NpgsqlParameter("cl", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = classificacoes.Distinct(StringComparer.Ordinal).ToArray() });
        cmd.Parameters.AddWithValue("e", escopoTipo);
        cmd.Parameters.AddWithValue("er", (object?)escopoRef ?? DBNull.Value);
        cmd.Parameters.AddWithValue("va", (object?)validoAte ?? DBNull.Value);
        cmd.Parameters.AddWithValue("o", origem);
        cmd.Parameters.Add(new NpgsqlParameter("ap", NpgsqlDbType.Uuid) { Value = (object?)aprovador ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task AtualizarItemAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid itemId, string status, int versaoVigente, Guid usuario, CancellationToken ct)
    {
        // Catálogo (MEL-012): na aprovação, o assunto do item ganha identidade estável, no mesmo UPDATE do status (o
        // banco só aceita o vínculo junto com "Aprovado", uma vez).
        var assuntoId = status == "Aprovado" ? await AssuntoParaVincularAsync(c, tx, itemId, ct).ConfigureAwait(false) : null;
        await using var cmd = RepositorioNucleo.Cmd(c, tx,
            "update itens_conhecimento set status = @s, versao_vigente = @v, alterado_por = @u, assunto_id = coalesce(assunto_id, @a) where id = @id");
        cmd.Parameters.Add(new NpgsqlParameter("a", NpgsqlDbType.Uuid) { Value = (object?)assuntoId ?? DBNull.Value });
        cmd.Parameters.AddWithValue("s", status);
        cmd.Parameters.AddWithValue("v", versaoVigente);
        cmd.Parameters.AddWithValue("u", usuario);
        cmd.Parameters.AddWithValue("id", itemId);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Id do catálogo para o assunto de um item ainda sem vínculo, cadastrando-o se preciso (função do banco, que exige
    /// supervisor ou administrador comprovado). Sugestão, item pendente ou rejeitado nunca chega aqui. Nulo se já vinculado.
    /// </summary>
    private static async Task<Guid?> AssuntoParaVincularAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid itemId, CancellationToken ct)
    {
        // Orientação de resposta: o assunto do catálogo é o do conhecimento a que ela pertence, nunca um cadastro novo
        // (revisão preventiva do lote 05, segurança H5). O banco confere de novo.
        await using (var orientacao = RepositorioNucleo.Cmd(c, tx, """
            select p.assunto_id from itens_conhecimento i join itens_conhecimento p on p.id = i.item_pai_id
             where i.id = @id and i.assunto_id is null and i.natureza = 'orientacao_resposta'
            """))
        {
            orientacao.Parameters.AddWithValue("id", itemId);
            await using var r = await orientacao.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                return r.IsDBNull(0) ? null : r.GetGuid(0);
            }
        }

        string assunto;
        await using (var ler = RepositorioNucleo.Cmd(c, tx, "select assunto from itens_conhecimento where id = @id and assunto_id is null and natureza = 'fato'"))
        {
            ler.Parameters.AddWithValue("id", itemId);
            if (await ler.ExecuteScalarAsync(ct).ConfigureAwait(false) is not string a)
            {
                return null;
            }

            assunto = a;
        }

        // Nome antigo fora das regras atuais (vírgula, caractere invisível): aprova sem catálogo, como antes.
        if (Dominio.Assuntos.NomeAssunto.Problema(assunto) is not null)
        {
            return null;
        }

        await using var garantir = RepositorioNucleo.Cmd(c, tx, "select garantir_assunto(tenant_atual(), @n, @k, 'aprovacao')");
        garantir.Parameters.AddWithValue("n", assunto.Trim());
        garantir.Parameters.AddWithValue("k", Dominio.Assuntos.NomeAssunto.Chave(assunto));
        return (Guid?)await garantir.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    private readonly record struct ItemTravado(
        string Status, int VersaoVigente, int UltimaVersao, bool UltimaAprovada, string ConteudoUltima, string EscopoTipoUltima, Guid? EscopoRefUltima,
        bool UltimaRejeitada, bool VigenteAltoRisco, string OrigemEscopoTipo, Guid? OrigemEscopoRef, string? EscopoNumeroUltima, string? OrigemEscopoNumero);

    /// <summary>FOR UPDATE no item: aprovar, editar, rejeitar e revogar o mesmo item acontecem um de cada vez.</summary>
    /// <param name="natureza">
    /// Natureza exigida (decisão 81 a): as operações do conhecimento factual não alcançam orientações, e as das orientações
    /// não alcançam fatos. Item de outra natureza "não existe" para a operação.
    /// </param>
    private static async Task<ItemTravado?> LerItemComTravaAsync(NpgsqlConnection c, NpgsqlTransaction tx, UsuarioSupervisao usuario, Guid itemId, CancellationToken ct, string natureza = "fato")
    {
        // Só se opera sobre o que se vê (revisão pós-F3, S6): item fora da visibilidade do papel "não existe".
        await using (var visivel = RepositorioNucleo.Cmd(c, tx, "select 1 from itens_conhecimento i where i.id = @id and i.natureza = @natureza and " + FiltroVisivel))
        {
            visivel.Parameters.AddWithValue("id", itemId);
            visivel.Parameters.AddWithValue("natureza", natureza);
            AdicionarParametrosVisibilidade(visivel, usuario);
            if (await visivel.ExecuteScalarAsync(ct).ConfigureAwait(false) is null)
            {
                return null;
            }
        }

        // Trava consultiva exclusiva: o worker pega a compartilhada ao revalidar as fontes citadas, então revogar e
        // enviar não se cruzam (resta só a chamada HTTP já iniciada, como no resto do envio).
        await using (var consultiva = RepositorioNucleo.Cmd(c, tx, "select pg_advisory_xact_lock(hashtextextended(@id::text, 0))"))
        {
            consultiva.Parameters.AddWithValue("id", itemId);
            await consultiva.ExecuteScalarAsync(ct).ConfigureAwait(false);
        }

        await using (var trava = RepositorioNucleo.Cmd(c, tx, "select 1 from itens_conhecimento where id = @id for update"))
        {
            trava.Parameters.AddWithValue("id", itemId);
            if (await trava.ExecuteScalarAsync(ct).ConfigureAwait(false) is null)
            {
                return null;
            }
        }

        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select i.status, i.versao_vigente, v.versao, v.aprovada_por is not null, v.conteudo, v.escopo_tipo, v.escopo_ref,
                   exists (select 1 from rejeicoes_versao r where r.item_id = v.item_id and r.versao = v.versao),
                   exists (select 1 from versoes_conhecimento a
                            where a.item_id = i.id and a.versao = i.versao_vigente and a.aprovada_por is not null
                              and a.classificacoes && array['Negociacao', 'Excecao', 'Restrito', 'Cliente']),
                   o.escopo_tipo, o.escopo_ref, v.escopo_numero, o.escopo_numero
              from itens_conhecimento i
              join versoes_conhecimento o on o.item_id = i.id and o.versao = 1
              join versoes_conhecimento v on v.item_id = i.id
             where i.id = @id and i.natureza = @natureza
             order by v.versao desc limit 1
            """);
        cmd.Parameters.AddWithValue("id", itemId);
        cmd.Parameters.AddWithValue("natureza", natureza);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        return new ItemTravado(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetBoolean(3), r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetGuid(6),
            r.GetBoolean(7), r.GetBoolean(8), r.GetString(9), r.IsDBNull(10) ? null : r.GetGuid(10),
            r.IsDBNull(11) ? null : r.GetString(11), r.IsDBNull(12) ? null : r.GetString(12));
    }

    private const string SelectResumo = """
        select i.id, i.assunto, i.status, i.versao_vigente, u.versao, i.criado_em,
               exists (select 1 from rejeicoes_versao r where r.item_id = i.id and r.versao = u.versao),
               vg.classificacoes, vg.valido_ate, vg.aprovada_em,
               (vg.escopo_tipo = 'Cliente' and vg.escopo_numero is null) as cliente_sem_numero,
               case when vg.item_id is null then v1.escopo_tipo else vg.escopo_tipo end,
               case when vg.item_id is null then v1.escopo_ref else vg.escopo_ref end,
               case when vg.item_id is null then v1.escopo_numero else vg.escopo_numero end,
               (vg.valido_ate is not null and vg.valido_ate <= now()) as expirado,
               v1.origem, v1.proposta_por, v1.escopo_tipo, v1.escopo_ref, i.assunto_id,
               i.natureza, i.item_pai_id, i.finalidade,
               (select count(*)::int from itens_conhecimento o where o.item_pai_id = i.id and o.natureza = 'orientacao_resposta' and o.status = 'Aprovado')
          from itens_conhecimento i
          cross join lateral (select max(v.versao) as versao from versoes_conhecimento v where v.item_id = i.id) u
          join versoes_conhecimento v1 on v1.item_id = i.id and v1.versao = 1
          left join versoes_conhecimento vg on vg.item_id = i.id and vg.versao = i.versao_vigente and vg.aprovada_por is not null
        """;

    /// <summary>Itens aprovados cuja validade passa do prazo da política informada (para registrar a reavaliação).</summary>
    internal static async Task<List<Guid>> ItensParaReavaliarAsync(NpgsqlConnection c, NpgsqlTransaction tx, PoliticaTenant politica, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, SelectResumo + " where i.status = 'Aprovado' and i.natureza = 'fato'");
        return (await LerResumosAsync(cmd, politica, ct).ConfigureAwait(false)).Where(i => i.PrecisaReavaliacao).Select(i => i.Id).ToList();
    }

    /// <summary>
    /// Conversa de origem da v1: a sugestão ligada a conversa grava <c>...:conversa:&lt;guid&gt;</c>; a orientação
    /// interna nasce no escopo da própria conversa (<c>Atendimento</c>).
    /// </summary>
    internal static Guid? ConversaDaOrigem(string origem, string escopoTipoV1, Guid? escopoRefV1)
    {
        if (origem.StartsWith("orientacao_interna:", StringComparison.Ordinal) && escopoTipoV1 == nameof(TipoEscopo.Atendimento))
        {
            return escopoRefV1;
        }

        const string marca = ":conversa:";
        var i = origem.IndexOf(marca, StringComparison.Ordinal);
        if (i < 0)
        {
            return null;
        }

        var resto = origem[(i + marca.Length)..];
        var fim = resto.IndexOf(':', StringComparison.Ordinal);
        return Guid.TryParse(fim < 0 ? resto : resto[..fim], out var g) ? g : null;
    }

    /// <param name="usuario">
    /// Quem lê. Para o atendente, a conversa de origem só aparece na sugestão que ele mesmo fez: a v1 de um item
    /// aprovado não é visível a ele (revisão preventiva do QA-02, seguranca 10). Nulo: uso interno.
    /// </param>
    private static async Task<List<ResumoConhecimento>> LerResumosAsync(NpgsqlCommand cmd, PoliticaTenant politica, CancellationToken ct, UsuarioSupervisao? usuario = null)
    {
        var lista = new List<ResumoConhecimento>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var status = r.GetString(2);
            var vigente = r.GetInt32(3);
            var ultima = r.IsDBNull(4) ? vigente : r.GetInt32(4);
            // Escopo de cliente aprovado antes da decisão 39 (sem número) não é mais usado: fica na lista de reavaliação.
            var classificacoes = r.IsDBNull(7) ? null : new HashSet<Classificacao>(r.GetFieldValue<string[]>(7).Select(Enum.Parse<Classificacao>));
            var validoAte = r.IsDBNull(8) ? (DateTimeOffset?)null : r.GetFieldValue<DateTimeOffset>(8);
            var aprovadaEm = r.IsDBNull(9) ? (DateTimeOffset?)null : r.GetFieldValue<DateTimeOffset>(9);
            var reavaliar = status == "Aprovado" && classificacoes is not null
                && (r.GetFieldValue<bool?>(10) == true || ElegibilidadeConhecimento.ExcedeValidadeDaPolitica(classificacoes, validoAte, aprovadaEm, politica));
            var propostaPor = r.IsDBNull(16) ? (Guid?)null : r.GetGuid(16);
            var origemVisivel = usuario is null || usuario.PodeGerirAtendimento || propostaPor == usuario.Id;
            var avisos = ElegibilidadeConhecimento.AvisosDeUso(status, r.GetString(1), classificacoes, validoAte, aprovadaEm, r.GetString(11),
                r.GetBoolean(14), politica, r.GetFieldValue<bool?>(10) == true);
            lista.Add(new ResumoConhecimento(r.GetGuid(0), r.GetString(1), status, vigente, ultima,
                status == "Aprovado" && ultima > vigente && !r.GetBoolean(6), r.GetFieldValue<DateTimeOffset>(5), reavaliar,
                r.GetString(11), r.IsDBNull(12) ? null : r.GetGuid(12), r.IsDBNull(13) ? null : r.GetString(13), r.GetBoolean(14),
                origemVisivel ? ConversaDaOrigem(r.GetString(15), r.GetString(17), r.IsDBNull(18) ? null : r.GetGuid(18)) : null)
            {
                AvisosUsoIa = avisos,
                Natureza = r.GetString(20),
                ItemPaiId = r.IsDBNull(21) ? null : r.GetGuid(21),
                Finalidade = r.IsDBNull(22) ? null : r.GetString(22),
                OrientacoesAprovadas = r.GetInt32(23),
                Estado = EstadoOperacional.DoItem(status, r.GetString(1), classificacoes, r.GetBoolean(14), reavaliar, avisos, politica),
                AssuntoTitulo = Dominio.Assuntos.AgrupadorAssuntos.Titulo(r.GetString(1)),
                AssuntoId = r.IsDBNull(19) ? null : r.GetGuid(19),
                Classificacoes = classificacoes is null ? [] : [.. classificacoes.Select(x => x.ToString()).Order(StringComparer.Ordinal)],
                ValidoAte = validoAte,
                NasceuEmAtendimento = origemVisivel && r.GetString(15).StartsWith("orientacao_interna:", StringComparison.Ordinal),
            });
        }

        return lista;
    }
}
