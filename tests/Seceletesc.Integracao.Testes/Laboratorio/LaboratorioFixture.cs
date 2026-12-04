using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Laboratorio;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Contêiner próprio do laboratório (Testcontainers, nunca o Docker local nem o servidor em 127.0.0.1:7443). No mesmo
/// contêiner: o banco padrão (como o <see cref="BancoFixture"/>) e um banco <c>seceletesc_lab</c> montado como a
/// ferramenta local monta (papéis, marca <c>app.ambiente</c>, migrações pelo dono, esquema <c>laboratorio</c> do
/// <c>laboratorio.cjs</c> como superusuário), com duas empresas fictícias, números <c>lab-</c> e usuários de cada papel.
/// Um contêiner separado do da coleção "banco": o esquema <c>laboratorio</c> não pode aparecer no banco que a API comum usa.
/// </summary>
public sealed class LaboratorioFixture : IAsyncLifetime
{
    public const string BancoLab = ConfiguracaoLaboratorio.BancoDoLaboratorio;
    public const string WabaA = "lab-a0a0a0a0";
    public const string NumeroA1 = "lab-a1a1a1a1";
    public const string NumeroA2 = "lab-a2a2a2a2";
    public const string WabaB = "lab-b0b0b0b0";
    public const string NumeroB1 = "lab-b1b1b1b1";
    public const string AppSecret = "lab-segredo-do-app-de-teste-0123456789";

    public static readonly Guid TenantA = Guid.Parse("1a000000-0000-0000-0000-00000000000a");
    public static readonly Guid TenantB = Guid.Parse("1b000000-0000-0000-0000-00000000000b");

    public BancoFixture Banco { get; } = new();

    public string Marcador { get; } = Guid.NewGuid().ToString();

    public string Pasta { get; } = Path.Combine(Path.GetTempPath(), "seceletesc-lab-testes-" + Guid.NewGuid().ToString("N")[..12]);

    public string ChaveCredenciais { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public ConfiguracaoLaboratorio Lab { get; private set; } = null!;

    public (UsuarioSupervisao Usuario, string Chave) AdminA { get; private set; }

    public (UsuarioSupervisao Usuario, string Chave) SupervisorA { get; private set; }

    public (UsuarioSupervisao Usuario, string Chave) AtendenteA { get; private set; }

    public (UsuarioSupervisao Usuario, string Chave) AdminB { get; private set; }

    public string HostBanco => new NpgsqlConnectionStringBuilder(Banco.ConnectionStringAdmin).Host!;

    public int PortaBanco => new NpgsqlConnectionStringBuilder(Banco.ConnectionStringAdmin).Port;

    public async Task InitializeAsync()
    {
        await Banco.InitializeAsync();

        await AdminAsync("postgres", $"create database {BancoLab}");
        await AdminAsync(BancoLab, Provisionamento.ScriptPapeis());
        await AdminAsync("postgres", $"alter database {BancoLab} set app.ambiente = 'laboratorio'");
        await Migrador.AplicarAsync(ConexaoLab("seceletesc_dono"));
        await AdminAsync(BancoLab, EsquemaDaFerramenta(Marcador));

        await AdminAsync(BancoLab, $$"""
            insert into tenants (id, nome) values ('{{TenantA}}', 'Clínica fictícia A'), ('{{TenantB}}', 'Oficina fictícia B');
            insert into contas_whatsapp (waba_id, tenant_id) values ('{{WabaA}}', '{{TenantA}}'), ('{{WabaB}}', '{{TenantB}}');
            insert into credenciais_whatsapp (id, tenant_id, waba_id, token_cifrado, chave_id)
              values (gen_random_uuid(), '{{TenantA}}', '{{WabaA}}', decode(repeat('ab', 40), 'hex'), '0123456789abcdef'),
                     (gen_random_uuid(), '{{TenantB}}', '{{WabaB}}', decode(repeat('ab', 40), 'hex'), '0123456789abcdef');
            insert into tenant_numeros_whatsapp (phone_number_id, tenant_id, waba_id, operacao_autorizada_em, operacao_autorizada_por, operacao_motivo,
                                                 envio_habilitado, envio_alterado_em, envio_alterado_por, envio_motivo)
              values ('{{NumeroA1}}', '{{TenantA}}', '{{WabaA}}', now(), 'teste', 'teste', true, now(), 'teste', 'teste'),
                     ('{{NumeroA2}}', '{{TenantA}}', '{{WabaA}}', now(), 'teste', 'teste', true, now(), 'teste', 'teste'),
                     ('{{NumeroB1}}', '{{TenantB}}', '{{WabaB}}', now(), 'teste', 'teste', true, now(), 'teste', 'teste');
            """);

        AdminA = await UsuarioAsync(TenantA, PapelSupervisao.Administrador);
        SupervisorA = await UsuarioAsync(TenantA, PapelSupervisao.Supervisor);
        AtendenteA = await UsuarioAsync(TenantA, PapelSupervisao.Atendente);
        AdminB = await UsuarioAsync(TenantB, PapelSupervisao.Administrador);

        Directory.CreateDirectory(Pasta);
        await File.WriteAllTextAsync(Path.Combine(Pasta, ConfiguracaoLaboratorio.ArquivoInstancia), JsonSerializer.Serialize(new
        {
            marcador = Marcador, host = HostBanco, porta = PortaBanco, banco = BancoLab, conteiner = "conteiner-do-teste",
        }));
        await File.WriteAllTextAsync(Path.Combine(Pasta, ConfiguracaoLaboratorio.ArquivoConfiguracao), JsonSerializer.Serialize(ConfiguracaoArquivo()));
        Lab = ConfiguracaoLaboratorio.Carregar(Pasta);
    }

    public async Task DisposeAsync()
    {
        try
        {
            Directory.Delete(Pasta, recursive: true);
        }
        catch (IOException)
        {
            // Pasta temporária: o sistema limpa depois.
        }

        await Banco.DisposeAsync();
    }

    /// <summary>Conexão ao seceletesc_lab com o usuário de teste pedido (mesmo host e porta do contêiner).</summary>
    public string ConexaoLab(string usuario, bool pooling = true) =>
        new NpgsqlConnectionStringBuilder(Banco.ConnectionString(usuario)) { Database = BancoLab, Pooling = pooling }.ConnectionString;

    /// <summary>Conteúdo do configuracao.json do laboratório, no formato gerado pela ferramenta local.</summary>
    public Dictionary<string, object> ConfiguracaoArquivo() => new()
    {
        ["Urls"] = "https://127.0.0.1:7443",
        ["ConnectionStrings"] = new Dictionary<string, string>
        {
            ["Supervisao"] = ConexaoLab("supervisao_teste"),
            ["App"] = ConexaoLab("app_teste"),
            ["Worker"] = ConexaoLab("worker_teste"),
        },
        ["WhatsApp"] = new Dictionary<string, object>
        {
            ["EnvioHabilitado"] = true,
            ["ProcessamentoHabilitado"] = true,
            ["AppSecret"] = AppSecret,
            ["TokenVerificacao"] = "lab-verificacao-teste",
            ["ChaveCredenciais"] = ChaveCredenciais,
        },
        ["DadosProtegidos"] = new Dictionary<string, string> { ["ChavePublicaPem"] = AmbientePipeline.ChavePublicaPem },
        ["Motor"] = new Dictionary<string, string> { ["Provedor"] = "laboratorio" },
    };

    /// <summary>Configuração efetiva = arquivo do laboratório + o que o teste sobrepuser (simula variável de ambiente, argumento etc.).</summary>
    public IConfiguration Configuracao(IDictionary<string, string?>? sobrepor = null)
    {
        var b = new ConfigurationBuilder().AddJsonFile(Lab.CaminhoConfiguracao, optional: false, reloadOnChange: false);
        if (sobrepor is not null)
        {
            b.AddInMemoryCollection(sobrepor);
        }

        return b.Build();
    }

    public async Task AdminAsync(string banco, string sql)
    {
        await using var c = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Banco.ConnectionStringAdmin) { Database = banco, Pooling = false }.ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// O esquema <c>laboratorio</c> exatamente como a ferramenta local cria (lido de <c>ESQUEMA_LAB</c> em
    /// <c>ferramentas/laboratorio/laboratorio.cjs</c>): se a ferramenta mudar, o teste acompanha.
    /// </summary>
    public static string EsquemaDaFerramenta(string marcador)
    {
        var raiz = RaizDoRepositorio();
        var fonte = File.ReadAllText(Path.Combine(raiz, "ferramentas", "laboratorio", "laboratorio.cjs"));
        var m = Regex.Match(fonte, @"const ESQUEMA_LAB = \(marcador\) => `(?<sql>[\s\S]*?)`;");
        Assert.True(m.Success, "ESQUEMA_LAB não encontrado em laboratorio.cjs");
        return m.Groups["sql"].Value.Replace("${marcador}", marcador, StringComparison.Ordinal);
    }

    /// <summary>Raiz do repositório: a partir dos binários ou, se compilado fora dele (--artifacts-path), deste arquivo-fonte.</summary>
    public static string RaizDoRepositorio([System.Runtime.CompilerServices.CallerFilePath] string fonte = "")
    {
        foreach (var inicio in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(fonte) ?? "" })
        {
            for (var d = string.IsNullOrEmpty(inicio) ? null : new DirectoryInfo(inicio); d is not null; d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "Seceletesc.slnx")))
                {
                    return d.FullName;
                }
            }
        }

        throw new InvalidOperationException("Raiz do repositório não encontrada.");
    }

    private async Task<(UsuarioSupervisao, string)> UsuarioAsync(Guid tenant, PapelSupervisao papel)
    {
        var (id, chave) = await AdministracaoSupervisao.CriarSupervisorAsync(ConexaoLab("seceletesc_dono"), tenant, "Usuário fictício " + papel, papel);
        return (new UsuarioSupervisao(id, tenant, papel) { Credencial = chave }, chave);
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoLaboratorio : ICollectionFixture<LaboratorioFixture>
{
    public const string Nome = "laboratorio";
}

/// <summary>
/// O host do laboratório composto de verdade (<see cref="HostLaboratorio.Compor"/> e <see cref="HostLaboratorio.Mapear"/>),
/// em memória (TestServer, sem socket), sobre o seceletesc_lab do contêiner. Sem os serviços em segundo plano (vigia,
/// emissor de status, trabalhadores): os testes exercitam as rotas e o perímetro.
/// </summary>
internal sealed class HostLaboratorioDeTeste : IAsyncDisposable
{
    private HostLaboratorioDeTeste(WebApplication app) => App = app;

    public WebApplication App { get; }

    public static async Task<HostLaboratorioDeTeste> CriarAsync(LaboratorioFixture f, bool comEntrada = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Api.ComposicaoApi.AmbienteLaboratorio,
            ContentRootPath = f.Pasta,
        });
        builder.Configuration.AddJsonFile(f.Lab.CaminhoConfiguracao, optional: false, reloadOnChange: false);
        builder.WebHost.UseTestServer();
        HostLaboratorio.Compor(builder, f.Lab);
        builder.Services.RemoveAll<IHostedService>();
        if (comEntrada)
        {
            // Entrada simulada pelo caminho real (assinatura, /whatsapp/webhook, fila), mas em memória: o mesmo
            // TestServer no lugar do loopback. Só o manipulador primário muda; o resto é o do laboratório.
            builder.Services.AddHttpClient(global::Seceletesc.Laboratorio.Simulador.EntradaSimulada.ClienteHttp)
                .ConfigurePrimaryHttpMessageHandler(sp => ((TestServer)sp.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()).CreateHandler());
        }

        var app = builder.Build();
        HostLaboratorio.Mapear(app);
        await app.StartAsync();
        if (comEntrada)
        {
            app.Services.GetRequiredService<global::Seceletesc.Laboratorio.Simulador.EntradaSimulada>().Base = new Uri("https://localhost/");
        }

        return new HostLaboratorioDeTeste(app);
    }

    /// <summary>
    /// Roda o trabalhador real da fila da IA (o mesmo do serviço em segundo plano, com o motor do laboratório) até a
    /// fila esvaziar. Os serviços em segundo plano ficam desligados no host de teste; aqui o teste decide quando.
    /// </summary>
    public async Task<int> ProcessarFilaDaIaAsync(int maximo = 50)
    {
        var trabalhador = Servico<global::Seceletesc.Infraestrutura.Nucleo.TrabalhadorIa>();
        var n = 0;
        while (n < maximo && await trabalhador.ProcessarProximoAsync() is not null)
        {
            n++;
        }

        return n;
    }

    public T Servico<T>()
        where T : notnull => App.Services.GetRequiredService<T>();

    /// <summary>Cliente HTTPS (o perímetro recusa HTTP). Chave Bearer e token de sessão opcionais.</summary>
    public HttpClient Cliente(string? bearer = null, string? sessao = null, bool https = true)
    {
        var c = App.GetTestClient();
        c.BaseAddress = new Uri(https ? "https://localhost/" : "http://localhost/");
        if (bearer is not null)
        {
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (sessao is not null)
        {
            c.DefaultRequestHeaders.Add(EndpointsLaboratorio.CabecalhoSessao, sessao);
        }

        return c;
    }

    public async ValueTask DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
