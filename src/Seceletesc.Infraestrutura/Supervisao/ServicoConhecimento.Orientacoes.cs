using Npgsql;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>Uma orientação de resposta como a tela a mostra (QA-25). Texto: o da última versão visível a quem consulta.</summary>
/// <param name="Situacao">em_uso, suspensa (não acompanha mais o conhecimento ou foi recusada pela política), em_revisao, rejeitada, revogada.</param>
public sealed record OrientacaoResposta(
    Guid Id, Guid ItemId, string Finalidade, string Texto, string Status, int VersaoVigente, int UltimaVersao, bool TemEdicaoPendente,
    string Situacao, IReadOnlyList<string> Motivos, string? PropostaPorNome, string? AprovadaPorNome, DateTimeOffset? AprovadaEm, DateTimeOffset CriadaEm);

/// <summary>
/// Orientações de resposta por conhecimento (QA Lote 05, QA-25, MEL-086; decisão 81 a). Cada orientação é um item de
/// conhecimento de natureza própria, ligado ao conhecimento factual (o "pai"), com versão, aprovação e auditoria do
/// fluxo canônico, sem registro paralelo. Regras:
/// <list type="bullet">
/// <item>só existe para conhecimento aprovado que quem age pode ver; orientação de quem não vê o pai "não existe";</item>
/// <item>qualquer papel sugere; aprova, rejeita e revoga quem pode aprovar o pai (supervisor para PUB, INT e TMP;
/// administrador para NEG, EXC, RES e CLI);</item>
/// <item>escopo, classificações e validade são copiados do pai na aprovação (o que a tela mandar é ignorado), e o banco
/// confere de novo;</item>
/// <item>o texto passa pelas recusas de <see cref="RegrasOrientacao"/> e de dado pessoal na sugestão, na edição e na
/// aprovação (e de novo no uso).</item>
/// </list>
/// </summary>
public sealed partial class ServicoConhecimento
{
    public const int MaximoRevogacaoEmLote = 50;

    /// <summary>Orientações de resposta do conhecimento, visíveis a quem consulta. Nulo se o conhecimento não é visível.</summary>
    public Task<IReadOnlyList<OrientacaoResposta>?> ListarOrientacoesAsync(UsuarioSupervisao usuario, Guid itemId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync<IReadOnlyList<OrientacaoResposta>?>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            if (await PaiVisivelAsync(c, tx, usuario, itemId, t).ConfigureAwait(false) is not { } pai)
            {
                return null;
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            var agora = relogio.GetUtcNow();
            await using var cmd = RepositorioNucleo.Cmd(c, tx, """
                select i.id, i.finalidade, i.status, i.versao_vigente, u.versao, i.criado_em,
                       ul.conteudo, vg.conteudo, ul.aprovada_por is not null,
                       exists (select 1 from rejeicoes_versao r where r.item_id = i.id and r.versao = u.versao),
                       nome_usuario_supervisao(v1.proposta_por), nome_usuario_supervisao(vg.aprovada_por), vg.aprovada_em, v1.proposta_por
                  from itens_conhecimento i
                  cross join lateral (select max(v.versao) as versao from versoes_conhecimento v where v.item_id = i.id) u
                  join versoes_conhecimento v1 on v1.item_id = i.id and v1.versao = 1
                  join versoes_conhecimento ul on ul.item_id = i.id and ul.versao = u.versao
                  left join versoes_conhecimento vg on vg.item_id = i.id and vg.versao = i.versao_vigente and vg.aprovada_por is not null
                 where i.natureza = 'orientacao_resposta' and i.item_pai_id = @pai and
                """ + FiltroVisivel + " order by i.criado_em, i.id");
            cmd.Parameters.AddWithValue("pai", itemId);
            AdicionarParametrosVisibilidade(cmd, usuario);
            var linhas = new List<(Guid Id, string Finalidade, string Status, int Vigente, int Ultima, DateTimeOffset Criada, string TextoUltima, string? TextoVigente,
                bool UltimaAprovada, bool UltimaRejeitada, string? Proposta, string? Aprovada, DateTimeOffset? AprovadaEm, Guid? PropostaPor)>();
            await using (var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false))
            {
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    linhas.Add((r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetFieldValue<DateTimeOffset>(5), r.GetString(6),
                        r.IsDBNull(7) ? null : r.GetString(7), r.GetBoolean(8), r.GetBoolean(9), r.IsDBNull(10) ? null : r.GetString(10),
                        r.IsDBNull(11) ? null : r.GetString(11), r.IsDBNull(12) ? null : r.GetFieldValue<DateTimeOffset>(12), r.IsDBNull(13) ? null : r.GetGuid(13)));
                }
            }

            var vigentes = await RepositorioNucleo.ObterVigentesAsync(c, tx, [.. linhas.Where(l => l.Status == "Aprovado").Select(l => l.Id)], t).ConfigureAwait(false);
            var lista = new List<OrientacaoResposta>();
            foreach (var l in linhas)
            {
                var pendente = l.Status == "Aprovado" && l.Ultima > l.Vigente && !l.UltimaAprovada && !l.UltimaRejeitada;

                // O atendente vê a versão aprovada; a edição pendente de outra pessoa não (como no conhecimento, S6).
                var verPendente = usuario.PodeGerirAtendimento || l.PropostaPor == usuario.Id || l.Status == "Rev";
                var texto = l.TextoVigente is not null && (!verPendente || l.Status == "Aprovado") ? l.TextoVigente : l.TextoUltima;
                var (situacao, motivos) = SituacaoOrientacao(l.Status, vigentes.GetValueOrDefault(l.Id), pai, politica, agora);
                lista.Add(new OrientacaoResposta(l.Id, itemId, l.Finalidade, texto, l.Status, l.Vigente, l.Ultima, pendente && usuario.PodeGerirAtendimento,
                    situacao, motivos, l.Proposta, l.Aprovada, l.AprovadaEm, l.Criada));
            }

            return lista;
        }, ct);
    }

    /// <summary>
    /// Situação de uso da orientação, sem conversa: as mesmas regras de <see cref="ElegibilidadeConhecimento.AvaliarOrientacao"/>
    /// que não dependem do escopo da conversa, mais as recusas de conteúdo da política vigente.
    /// </summary>
    private static (string Situacao, IReadOnlyList<string> Motivos) SituacaoOrientacao(
        string status, FonteConhecimento? orientacao, FonteConhecimento pai, PoliticaTenant politica, DateTimeOffset agora)
    {
        switch (status)
        {
            case "Rev":
                return ("em_revisao", []);
            case "Rejeitado":
                return ("rejeitada", []);
            case "Revogado":
                return ("revogada", []);
        }

        var motivos = new List<string>();
        if (orientacao is null)
        {
            return ("suspensa", ["sem_versao_aprovada"]);
        }

        // A orientação só vai à IA junto com o conhecimento: se ele não está em uso (por qualquer motivo do estado
        // operacional, inclusive INT ou RES, classificação não liberada, validade acima da política, cliente
        // minimizado ou assunto não autorizado), ela também não está (revisão final do lote 05, guardião 1).
        if (pai.Status != StatusConhecimento.Aprovado || !pai.EhVersaoVigente || EstadoDoPai(pai, politica, agora).Uso != "em_uso")
        {
            motivos.Add("conhecimento_fora_de_uso");
        }

        if (!ElegibilidadeConhecimento.AcompanhaOConhecimento(orientacao.Escopo, orientacao.Classificacoes, orientacao.ValidoAte, pai.Escopo, pai.Classificacoes, pai.ValidoAte))
        {
            motivos.Add("nao_acompanha_o_conhecimento");
        }

        if (orientacao.ValidoAte is { } v && v <= agora)
        {
            motivos.Add("expirada");
        }

        if (RegrasOrientacao.Problema(orientacao.Conteudo, politica) is not null)
        {
            motivos.Add("recusada_pela_politica");
        }

        return motivos.Count == 0 ? ("em_uso", []) : ("suspensa", motivos);
    }

    /// <summary>Estado operacional do conhecimento pai, pelas mesmas regras da listagem do Conhecimento.</summary>
    internal static EstadoOperacional EstadoDoPai(FonteConhecimento pai, PoliticaTenant politica, DateTimeOffset agora)
    {
        var expirado = pai.ValidoAte is { } v && v <= agora;
        var status = pai.Status.ToString();
        var reavaliar = ElegibilidadeConhecimento.ExcedeValidadeDaPolitica(pai.Classificacoes, pai.ValidoAte, pai.AprovadaEm, politica);
        var clienteSemNumero = pai.Escopo.Tipo == TipoEscopo.Cliente && string.IsNullOrEmpty(pai.Escopo.NumeroEmpresa);
        var avisos = ElegibilidadeConhecimento.AvisosDeUso(status, pai.Assunto, pai.Classificacoes, pai.ValidoAte, pai.AprovadaEm,
            pai.Escopo.Tipo.ToString(), expirado, politica, clienteSemNumero);
        return EstadoOperacional.DoItem(status, pai.Assunto, pai.Classificacoes, expirado, reavaliar, avisos, politica);
    }

    /// <summary>Qualquer papel sugere, para conhecimento aprovado que pode ver. Nasce em revisão (Rev) e não vai à IA.</summary>
    public async Task<ResultadoOperacao> SugerirOrientacaoAsync(UsuarioSupervisao usuario, Guid itemId, string? finalidade, string? texto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!RegrasOrientacao.FinalidadeValida(finalidade))
        {
            return ResultadoOperacao.Invalida("finalidade obrigatória: perguntar, explicar, encaminhar ou outra");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            if (await PaiVisivelAsync(c, tx, usuario, itemId, t).ConfigureAwait(false) is not { } pai)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "conhecimento não encontrado" };
            }

            if (pai.Status != StatusConhecimento.Aprovado)
            {
                return ResultadoOperacao.Conflito("orientação só é registrada para conhecimento aprovado");
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (ConteudoInvalido(texto, politica) is { } invalido)
            {
                return invalido;
            }

            var id = Guid.NewGuid();
            await using (var item = RepositorioNucleo.Cmd(c, tx, """
                insert into itens_conhecimento (id, tenant_id, assunto, status, versao_vigente, natureza, item_pai_id, finalidade)
                values (@i, @t, @a, 'Rev', 1, 'orientacao_resposta', @p, @f)
                """))
            {
                // O banco troca o assunto pelo do conhecimento (nunca cadastra assunto novo).
                item.Parameters.AddWithValue("i", id);
                item.Parameters.AddWithValue("t", usuario.TenantId);
                item.Parameters.AddWithValue("a", pai.Assunto);
                item.Parameters.AddWithValue("p", itemId);
                item.Parameters.AddWithValue("f", finalidade!);
                await item.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            await InserirVersaoAsync(c, tx, usuario.TenantId, id, 1, texto!.Trim(), [.. pai.Classificacoes.Select(x => x.ToString())], pai.Escopo.Tipo.ToString(),
                pai.Escopo.ReferenciaId, pai.Escopo.NumeroEmpresa, pai.ValidoAte, $"orientacao_resposta:usuario:{usuario.Id}:item:{itemId}", aprovador: null, t, proponente: usuario.Id).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "orientacao_sugerida",
                new { usuario = usuario.Id, item = id, conhecimento = itemId, versao = 1, finalidade }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: 1, Id: id);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Nova versão proposta (texto). Supervisor ou administrador; a vigente continua valendo até a aprovação.</summary>
    public async Task<ResultadoOperacao> EditarOrientacaoAsync(UsuarioSupervisao usuario, Guid orientacaoId, int versaoBase, string? texto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("editar orientação exige supervisor ou administrador");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var (item, pai) = await LerOrientacaoComTravaAsync(c, tx, usuario, orientacaoId, t).ConfigureAwait(false);
            if (item is null || pai is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "orientação não encontrada" };
            }

            if (item.Value.Status is "Rejeitado" or "Revogado")
            {
                return ResultadoOperacao.Conflito($"orientação {item.Value.Status.ToLowerInvariant()} não é mais editada: registre uma nova", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaVersao != versaoBase)
            {
                return ResultadoOperacao.Conflito("a orientação mudou desde a última consulta", item.Value.UltimaVersao);
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (ConteudoInvalido(texto, politica) is { } invalido)
            {
                return invalido;
            }

            var nova = item.Value.UltimaVersao + 1;
            await InserirVersaoAsync(c, tx, usuario.TenantId, orientacaoId, nova, texto!.Trim(), [.. pai.Classificacoes.Select(x => x.ToString())], pai.Escopo.Tipo.ToString(),
                pai.Escopo.ReferenciaId, pai.Escopo.NumeroEmpresa, pai.ValidoAte, $"edicao:usuario:{usuario.Id}:base:{versaoBase}", aprovador: null, t, proponente: usuario.Id).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "orientacao_editada",
                new { usuario = usuario.Id, item = orientacaoId, conhecimento = pai.ItemId, versao = nova }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: nova, Id: orientacaoId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Aprova a última versão proposta com as permissões do conhecimento vigente (decisão 81 a: herda escopo e
    /// classificações; validade igual à dele). Quem não pode aprovar o conhecimento não aprova a orientação.
    /// </summary>
    public async Task<ResultadoOperacao> AprovarOrientacaoAsync(UsuarioSupervisao usuario, Guid orientacaoId, int versaoProposta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("aprovar orientação exige supervisor ou administrador");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var (item, pai) = await LerOrientacaoComTravaAsync(c, tx, usuario, orientacaoId, t).ConfigureAwait(false);
            if (item is null || pai is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "orientação não encontrada" };
            }

            if (PodeDecidir(usuario, pai) is { } proibida)
            {
                return proibida;
            }

            if (pai.Status != StatusConhecimento.Aprovado)
            {
                return ResultadoOperacao.Conflito("o conhecimento desta orientação não está aprovado", item.Value.UltimaVersao);
            }

            if (item.Value.Status is "Rejeitado" or "Revogado")
            {
                return ResultadoOperacao.Conflito($"orientação {item.Value.Status.ToLowerInvariant()} não pode ser aprovada", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaVersao != versaoProposta)
            {
                return ResultadoOperacao.Conflito("a orientação mudou desde a última consulta", item.Value.UltimaVersao);
            }

            if (item.Value.UltimaAprovada || item.Value.UltimaRejeitada)
            {
                return ResultadoOperacao.Conflito("não há versão proposta para aprovar", item.Value.UltimaVersao);
            }

            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            if (ConteudoInvalido(item.Value.ConteudoUltima, politica) is { } invalido)
            {
                return invalido;
            }

            var nova = versaoProposta + 1;
            var classificacoes = pai.Classificacoes.Select(x => x.ToString()).Order(StringComparer.Ordinal).ToList();
            await InserirVersaoAsync(c, tx, usuario.TenantId, orientacaoId, nova, item.Value.ConteudoUltima, classificacoes, pai.Escopo.Tipo.ToString(),
                pai.Escopo.ReferenciaId, pai.Escopo.NumeroEmpresa, pai.ValidoAte, $"aprovacao:usuario:{usuario.Id}:base:{versaoProposta}", aprovador: usuario.Id, t).ConfigureAwait(false);
            await AtualizarItemAsync(c, tx, orientacaoId, "Aprovado", nova, usuario.Id, t).ConfigureAwait(false);
            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "orientacao_aprovada",
                new { usuario = usuario.Id, item = orientacaoId, conhecimento = pai.ItemId, versao = nova, versaoConhecimento = pai.Versao }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: nova, Id: orientacaoId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Rejeita a versão proposta (sugestão: a orientação fica rejeitada; edição: a vigente continua).</summary>
    public async Task<ResultadoOperacao> RejeitarOrientacaoAsync(UsuarioSupervisao usuario, Guid orientacaoId, string? motivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("rejeitar orientação exige supervisor ou administrador");
        }

        if (MotivoInvalido(motivo))
        {
            return ResultadoOperacao.Invalida("motivo obrigatório, sem dado protegido, com até 500 caracteres");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var (item, pai) = await LerOrientacaoComTravaAsync(c, tx, usuario, orientacaoId, t).ConfigureAwait(false);
            if (item is null || pai is null)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "orientação não encontrada" };
            }

            if (PodeDecidir(usuario, pai) is { } proibida)
            {
                return proibida;
            }

            var i = item.Value;
            if (i.Status == "Rev")
            {
                await AtualizarItemAsync(c, tx, orientacaoId, "Rejeitado", i.VersaoVigente, usuario.Id, t).ConfigureAwait(false);
            }
            else if (i.Status == "Aprovado" && i.UltimaVersao > i.VersaoVigente && !i.UltimaAprovada && !i.UltimaRejeitada)
            {
                await using var cmd = RepositorioNucleo.Cmd(c, tx,
                    "insert into rejeicoes_versao (item_id, versao, tenant_id, rejeitada_por, motivo) values (@i, @v, @t, @u, @m)");
                cmd.Parameters.AddWithValue("i", orientacaoId);
                cmd.Parameters.AddWithValue("v", i.UltimaVersao);
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("u", usuario.Id);
                cmd.Parameters.AddWithValue("m", motivo!.Trim());
                await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }
            else
            {
                return ResultadoOperacao.Conflito("não há versão proposta para rejeitar", i.UltimaVersao);
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "orientacao_rejeitada",
                new { usuario = usuario.Id, item = orientacaoId, conhecimento = pai.ItemId, versao = i.UltimaVersao, motivo = motivo!.Trim() }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: i.UltimaVersao, Id: orientacaoId);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Revoga orientações aprovadas, uma a uma, numa transação só (tudo ou nada): se alguma não puder ser revogada por
    /// quem pede, nenhuma é (revisão preventiva do lote 05, segurança H2). Envio na fila que usou uma delas não sai.
    /// </summary>
    public async Task<ResultadoOperacao> RevogarOrientacoesAsync(UsuarioSupervisao usuario, IReadOnlyList<Guid> orientacoes, string? motivo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        ArgumentNullException.ThrowIfNull(orientacoes);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("revogar orientação exige supervisor ou administrador");
        }

        var ids = orientacoes.Distinct().ToList();
        if (ids.Count == 0 || ids.Count > MaximoRevogacaoEmLote)
        {
            return ResultadoOperacao.Invalida($"selecione de 1 a {MaximoRevogacaoEmLote} orientações");
        }

        if (MotivoInvalido(motivo))
        {
            return ResultadoOperacao.Invalida("motivo obrigatório, sem dado protegido, com até 500 caracteres");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            // Primeiro trava e confere todas (ordem estável: duas revogações em lote não se bloqueiam em ciclo); só
            // depois altera. Uma recusa no meio não deixa revogação parcial confirmada (tudo ou nada).
            var conferidas = new List<(Guid Id, int Vigente, Guid Pai)>();
            foreach (var id in ids.Order())
            {
                var (item, pai) = await LerOrientacaoComTravaAsync(c, tx, usuario, id, t).ConfigureAwait(false);
                if (item is null || pai is null)
                {
                    return ResultadoOperacao.NaoEncontrada with { Detalhe = "orientação não encontrada" };
                }

                if (PodeDecidir(usuario, pai) is { } proibida)
                {
                    return proibida;
                }

                if (item.Value.Status != "Aprovado")
                {
                    return ResultadoOperacao.Conflito($"orientação está {item.Value.Status}; só aprovada é revogada", item.Value.UltimaVersao);
                }

                conferidas.Add((id, item.Value.VersaoVigente, pai.ItemId));
            }

            foreach (var (id, vigente, paiId) in conferidas)
            {
                await AtualizarItemAsync(c, tx, id, "Revogado", vigente, usuario.Id, t).ConfigureAwait(false);
                await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "orientacao_revogada",
                    new { usuario = usuario.Id, item = id, conhecimento = paiId, motivo = motivo!.Trim() }, t).ConfigureAwait(false);
            }

            return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: ids.Count);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Todo o conhecimento factual visível a quem consulta, com o estado operacional (QA-22 e QA-23). Sem o limite da
    /// lista da tela: o estado de um assunto não depende de quais itens couberam nela.
    /// </summary>
    public Task<IReadOnlyList<ResumoConhecimento>> ListarParaAgrupamentoAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync<IReadOnlyList<ResumoConhecimento>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = RepositorioNucleo.Cmd(c, tx, SelectResumo + " where i.natureza = 'fato' and " + FiltroVisivel + " order by i.criado_em, i.id");
            AdicionarParametrosVisibilidade(cmd, usuario);
            var politica = await PoliticaAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            return await LerResumosAsync(cmd, politica, t, usuario).ConfigureAwait(false);
        }, ct);
    }

    /// <summary>O conhecimento factual existe e é visível a quem consulta (na transação dada).</summary>
    internal static async Task<bool> ItemFatoVisivelAsync(NpgsqlConnection c, NpgsqlTransaction tx, UsuarioSupervisao usuario, Guid itemId, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, "select 1 from itens_conhecimento i where i.id = @id and i.natureza = 'fato' and " + FiltroVisivel);
        cmd.Parameters.AddWithValue("id", itemId);
        AdicionarParametrosVisibilidade(cmd, usuario);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    /// <summary>Quem pode aprovar o conhecimento decide sobre a orientação dele (decisão 81 a).</summary>
    private static ResultadoOperacao? PodeDecidir(UsuarioSupervisao usuario, FonteConhecimento pai) =>
        pai.Classificacoes.Overlaps(AltoRisco) && !usuario.EhAdministrador
            ? ResultadoOperacao.Proibida("orientação de conhecimento NEG, EXC, RES ou CLI é decidida pelo administrador")
            : null;

    private static bool MotivoInvalido(string? motivo) =>
        string.IsNullOrWhiteSpace(motivo) || motivo.Length > 500 || DetectorDadosProtegidos.Mascarar(motivo).Ocorrencias.Count > 0;

    /// <summary>Recusas do texto: as de todo texto humano, as de dado pessoal em conhecimento e as próprias da orientação.</summary>
    private static ResultadoOperacao? ConteudoInvalido(string? texto, PoliticaTenant politica)
    {
        if (ServicoSupervisao.ValidarTextoHumano(texto) is { } invalido)
        {
            return invalido;
        }

        if (DadoPessoalEmConhecimento(texto!, politica) is { } pessoal)
        {
            return ResultadoOperacao.Invalida(pessoal);
        }

        return RegrasOrientacao.Problema(texto, politica) is { } problema ? ResultadoOperacao.Invalida(problema) : null;
    }

    /// <summary>Conhecimento factual visível a quem age, na versão vigente (aprovada ou a proposta inicial). Nulo: "não existe".</summary>
    private static async Task<FonteConhecimento?> PaiVisivelAsync(NpgsqlConnection c, NpgsqlTransaction tx, UsuarioSupervisao usuario, Guid itemId, CancellationToken ct)
    {
        await using (var visivel = RepositorioNucleo.Cmd(c, tx, "select 1 from itens_conhecimento i where i.id = @id and i.natureza = 'fato' and " + FiltroVisivel))
        {
            visivel.Parameters.AddWithValue("id", itemId);
            AdicionarParametrosVisibilidade(visivel, usuario);
            if (await visivel.ExecuteScalarAsync(ct).ConfigureAwait(false) is null)
            {
                return null;
            }
        }

        var vigentes = await RepositorioNucleo.ObterVigentesAsync(c, tx, [itemId], ct).ConfigureAwait(false);
        return vigentes.GetValueOrDefault(itemId);
    }

    /// <summary>Trava a orientação (visível, inclusive o pai) e lê o conhecimento vigente a que ela pertence.</summary>
    private static async Task<(ItemTravado? Item, FonteConhecimento? Pai)> LerOrientacaoComTravaAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, UsuarioSupervisao usuario, Guid orientacaoId, CancellationToken ct)
    {
        var item = await LerItemComTravaAsync(c, tx, usuario, orientacaoId, ct, natureza: "orientacao_resposta").ConfigureAwait(false);
        if (item is null)
        {
            return (null, null);
        }

        Guid paiId;
        await using (var cmd = RepositorioNucleo.Cmd(c, tx, "select item_pai_id from itens_conhecimento where id = @id and natureza = 'orientacao_resposta'"))
        {
            cmd.Parameters.AddWithValue("id", orientacaoId);
            paiId = (Guid)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        }

        return (item, await PaiVisivelAsync(c, tx, usuario, paiId, ct).ConfigureAwait(false));
    }
}
