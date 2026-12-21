using System.Text.Json;
using Npgsql;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Dominio.Tenants;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>Versão vigente do cadastro da empresa (MEL-035).</summary>
public sealed record PerfilEmpresaVigente(int Versao, string NomeFantasia, string FusoHorario, DateTimeOffset GravadoEm, string? GravadoPorNome);

/// <param name="EmpresaId">Identificação técnica da empresa em uso (não muda com o nome, decisão 60).</param>
/// <param name="NomeCadastroPlataforma">Nome dado pelo operador da plataforma ao criar a empresa (sugestão inicial).</param>
public sealed record CadastroEmpresa(Guid EmpresaId, string NomeCadastroPlataforma, PerfilEmpresaVigente? Perfil, IReadOnlyList<string> FusosPermitidos);

/// <summary>Assunto do catálogo (MEL-012): identidade estável; o tratamento fica na política e o conteúdo no conhecimento.</summary>
public sealed record AssuntoCatalogo(Guid Id, string Nome, string Origem, DateTimeOffset CriadoEm);

/// <summary>Uma versão publicada da política, só com o que o histórico de assuntos precisa.</summary>
public sealed record VersaoPoliticaResumo(
    int Versao, DateTimeOffset PublicadaEm, string? PublicadaPorNome, IReadOnlyList<string> AssuntosAutonomos, IReadOnlyList<string> AssuntosExigemHumano);

/// <summary>
/// Cadastro da empresa e catálogo de assuntos (QA Lote 01). O cadastro é gravado só pelo administrador da empresa, em
/// versões imutáveis, com a identidade conferida também pelo banco. Nada daqui vai ao motor de IA como conhecimento
/// (decisão 60); o fuso só define a data que o backend informa (decisão 69).
/// </summary>
public sealed class ServicoCadastro(NpgsqlDataSource dataSourceSupervisao)
{
    public const int TamanhoMaximoNome = 120;

    /// <summary>Mesma regra do nome de assunto: sem controle, formatação (bidi, largura zero) nem separadores de linha.</summary>
    private static bool InvisivelOuControle(char c) => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
        is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
        or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator;

    private readonly ExecutorTenant _executor = new(dataSourceSupervisao);

    /// <summary>Qualquer papel da empresa vê qual empresa está em uso e se o cadastro já foi feito.</summary>
    public Task<CadastroEmpresa> ObterAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            string nome;
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, "select nome from tenants where id = @t"))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                nome = (string)(await cmd.ExecuteScalarAsync(t).ConfigureAwait(false))!;
            }

            return new CadastroEmpresa(usuario.TenantId, nome, await PerfilVigenteAsync(c, tx, t).ConfigureAwait(false), FusosHorarios.Permitidos);
        }, ct);
    }

    /// <summary>Grava uma nova versão do cadastro (só administrador), conferindo a versão que ele viu (0 = primeira).</summary>
    public async Task<ResultadoOperacao> GravarAsync(UsuarioSupervisao usuario, int versaoEsperada, string? nomeFantasia, string? fuso, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.EhAdministrador)
        {
            return ResultadoOperacao.Proibida("o cadastro da empresa é gravado pelo administrador");
        }

        var nome = nomeFantasia?.Trim() ?? string.Empty;
        if (nome.Length is 0 or > TamanhoMaximoNome || nome.Any(InvisivelOuControle))
        {
            return ResultadoOperacao.Invalida($"nome fantasia obrigatório, com até {TamanhoMaximoNome} caracteres");
        }

        if (DetectorDadosProtegidos.Mascarar(nome).Ocorrencias.Count > 0)
        {
            return ResultadoOperacao.Invalida("o nome fantasia não pode conter dado protegido");
        }

        if (!FusosHorarios.EhPermitido(fuso))
        {
            return ResultadoOperacao.Invalida("fuso horário fora da lista permitida");
        }

        try
        {
            return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
            {
                await using (var atual = RepositorioNucleo.Cmd(c, tx, "select coalesce(max(versao), 0) from perfis_empresa"))
                {
                    var vigente = (int)(await atual.ExecuteScalarAsync(t).ConfigureAwait(false))!;
                    if (vigente != versaoEsperada)
                    {
                        return ResultadoOperacao.Conflito("o cadastro da empresa mudou desde a última consulta", vigente);
                    }
                }

                await using (var cmd = RepositorioNucleo.Cmd(c, tx,
                    "insert into perfis_empresa (tenant_id, versao, nome_fantasia, fuso_horario, gravado_por) values (@t, @v, @n, @f, @u)"))
                {
                    cmd.Parameters.AddWithValue("t", usuario.TenantId);
                    cmd.Parameters.AddWithValue("v", versaoEsperada + 1);
                    cmd.Parameters.AddWithValue("n", nome);
                    cmd.Parameters.AddWithValue("f", fuso!);
                    cmd.Parameters.AddWithValue("u", usuario.Id);
                    await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
                }

                await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "cadastro_empresa_gravado",
                    new { usuario = usuario.Id, versao = versaoEsperada + 1, fuso }, t).ConfigureAwait(false);
                return new ResultadoOperacao(SituacaoOperacao.Ok, Versao: versaoEsperada + 1);
            }, ct).ConfigureAwait(false);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return ResultadoOperacao.Conflito("o cadastro da empresa mudou desde a última consulta");
        }
    }

    /// <summary>Catálogo de assuntos da empresa (só administrador, como a página de Políticas).</summary>
    public async Task<IReadOnlyList<AssuntoCatalogo>?> ListarAssuntosAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.EhAdministrador)
        {
            return null;
        }

        return await _executor.ExecutarAutenticadoAsync<IReadOnlyList<AssuntoCatalogo>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var lista = new List<AssuntoCatalogo>();
            await using var cmd = RepositorioNucleo.Cmd(c, tx, "select id, nome, origem, criado_em from assuntos order by criado_em, id");
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                lista.Add(new AssuntoCatalogo(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3)));
            }

            return lista;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Histórico do tratamento dos assuntos nas versões da política (só administrador; as mais recentes primeiro).</summary>
    public async Task<IReadOnlyList<VersaoPoliticaResumo>?> HistoricoPoliticaAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.EhAdministrador)
        {
            return null;
        }

        return await _executor.ExecutarAutenticadoAsync<IReadOnlyList<VersaoPoliticaResumo>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var lista = new List<VersaoPoliticaResumo>();
            await using var cmd = RepositorioNucleo.Cmd(c, tx,
                "select versao, criada_em, nome_usuario_supervisao(publicada_por), conteudo::text from politicas_tenant order by versao desc limit 200");
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                using var doc = JsonDocument.Parse(r.GetString(3));
                lista.Add(new VersaoPoliticaResumo(r.GetInt32(0), r.GetFieldValue<DateTimeOffset>(1), r.IsDBNull(2) ? null : r.GetString(2),
                    Lista(doc.RootElement, "assuntosAutonomos"), Lista(doc.RootElement, "assuntosExigemHumano")));
            }

            return lista;
        }, ct).ConfigureAwait(false);
    }

    private static List<string> Lista(JsonElement raiz, string campo) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)]
            : [];

    private static async Task<PerfilEmpresaVigente?> PerfilVigenteAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx,
            "select versao, nome_fantasia, fuso_horario, gravado_em, nome_usuario_supervisao(gravado_por) from perfis_empresa order by versao desc limit 1");
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false)
            ? new PerfilEmpresaVigente(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3), r.IsDBNull(4) ? null : r.GetString(4))
            : null;
    }
}
