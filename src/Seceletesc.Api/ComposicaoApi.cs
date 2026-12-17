using Npgsql;
using Seceletesc.Api.Supervisao;
using Seceletesc.Api.WhatsApp;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Api;

/// <summary>
/// Composição da API, compartilhada pelo host da API e pelo host do laboratório (F5), para o laboratório exercitar
/// exatamente os mesmos serviços, travas e rotas. O laboratório só troca o motor de IA e o transporte HTTP da Graph.
/// </summary>
public static class ComposicaoApi
{
    /// <summary>Ambiente reservado ao host do laboratório (decisão 55). A API comum recusa subir nele.</summary>
    public const string AmbienteLaboratorio = "Laboratorio";

    /// <summary>Motor padrão: indisponível (tudo vai para a supervisão). Outro valor exige um host que o registre.</summary>
    public const string MotorIndisponivel = "indisponivel";

    public static void AdicionarServicos(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton(TimeProvider.System);
        // Documento OpenAPI da API (só em desenvolvimento): /openapi/v1.json. Descreve as rotas; não expõe dados.
        builder.Services.AddOpenApi();
        // Conexão resolvida na primeira requisição: a API sobe sem banco (verificação de saúde) e os testes trocam a configuração.
        builder.Services.AddKeyedSingleton(EndpointsSupervisao.ChaveDataSource, (sp, _) =>
            NpgsqlDataSource.Create(sp.GetRequiredService<IConfiguration>().GetConnectionString("Supervisao")
                ?? throw new InvalidOperationException("ConnectionStrings:Supervisao não configurada (usuário no papel seceletesc_supervisao).")));
        builder.Services.AddSingleton(sp => new ServicoSupervisao(
            sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource), sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton(sp => new ServicoSinais(sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource)));
        builder.Services.AddSingleton(sp => new ServicoCadastro(sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource)));
        builder.AdicionarWhatsApp();
        builder.Services.AddSingleton(sp => new ServicoConhecimento(
            sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource), sp.GetRequiredService<TimeProvider>()));
        // Agrupamento de solicitações do lote 04 (QA-20): o classificador é sempre o indisponível, inclusive no laboratório
        // (decisão 81 b). As rotas dele não são mais expostas; os grupos já gravados ficam no banco, sem uso na tela.
        builder.Services.AddSingleton<Dominio.Contratos.IClassificadorSolicitacao, ClassificadorIndisponivel>();
        builder.Services.AddSingleton(sp => new ServicoAgrupamento(
            sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource),
            sp.GetRequiredService<Dominio.Contratos.IClassificadorSolicitacao>(), sp.GetRequiredService<TimeProvider>()));
        // Agrupamento contextual determinístico (QA-23, decisão 81 b e c).
        builder.Services.AddSingleton(sp => new ServicoAgrupamentoAssuntos(
            sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsSupervisao.ChaveDataSource), sp.GetRequiredService<ServicoConhecimento>()));

        // Atrás de um proxy que termina o TLS, só os proxies listados podem informar o esquema original (HTTPS).
        var proxies = builder.Configuration.GetValue<string>("Seguranca:ProxiesConfiaveis");
        if (!string.IsNullOrWhiteSpace(proxies))
        {
            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor;
                o.KnownIPNetworks.Clear();
                o.KnownProxies.Clear();
                foreach (var ip in proxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    o.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
                }
            });
        }
    }

    /// <summary>Provedor do motor configurado (Motor:Provedor), em minúsculas; ausente = indisponível.</summary>
    public static string ProvedorMotor(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var p = configuracao["Motor:Provedor"];
        return string.IsNullOrWhiteSpace(p) ? MotorIndisponivel : p.Trim().ToLowerInvariant();
    }

    public static void Mapear(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!string.IsNullOrWhiteSpace(app.Configuration.GetValue<string>("Seguranca:ProxiesConfiaveis")))
        {
            app.UseForwardedHeaders();
        }

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }
        else
        {
            app.MapOpenApi();
        }

        app.MapGet("/saude", () => Results.Ok(new { status = "ok" }));
        app.UseRateLimiter();
        app.MapSupervisao();
        app.MapWhatsApp();
    }

    /// <summary>
    /// Caminho inverso da decisão 55: a API comum recusa um banco marcado como do laboratório, em qualquer das três
    /// conexões (supervisão, aplicação e trabalhador). Sem banco acessível na subida, segue (a verificação de saúde não
    /// depende dele) e as rotas falham como antes; os comandos de operador ainda recusam identificador "lab-" fora do
    /// banco do laboratório (<see cref="ConexaoEhDoLaboratorioAsync"/>).
    /// </summary>
    public static async Task<bool> BancoEhDoLaboratorioAsync(IConfiguration configuracao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        foreach (var nome in (string[])["Supervisao", "App", "Worker"])
        {
            if (await ConexaoEhDoLaboratorioAsync(configuracao.GetConnectionString(nome), ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A conexão aponta para um banco com o esquema ou a marca do laboratório (falso se inacessível ou vazia).</summary>
    public static async Task<bool> ConexaoEhDoLaboratorioAsync(string? conexao, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(conexao))
        {
            return false;
        }

        try
        {
            await using var c = new NpgsqlConnection(conexao);
            await c.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = new NpgsqlCommand("select exists (select 1 from pg_namespace where nspname = 'laboratorio') or coalesce(current_setting('app.ambiente', true), '') = 'laboratorio'", c);
            return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
        }
        catch (NpgsqlException)
        {
            return false;
        }
    }
}
