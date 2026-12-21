using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.FileProviders;
using Npgsql;
using Seceletesc.Api;
using Seceletesc.Api.WhatsApp;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Laboratorio.Motor;
using Seceletesc.Laboratorio.Simulador;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Laboratorio;

/// <summary>
/// Host do Laboratório de Atendimento (F5). Mesma composição da API; troca só o motor (simulado) e o transporte da
/// Graph (sem rede). Recusa subir se qualquer condição da delegação D-LAB-1 falhar (decisão 55).
/// </summary>
public static class HostLaboratorio
{
    public static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            EnvironmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        });
        if (!builder.Environment.IsEnvironment(ComposicaoApi.AmbienteLaboratorio))
        {
            Console.Error.WriteLine("Laboratório recusado: o host só sobe com ASPNETCORE_ENVIRONMENT=Laboratorio.");
            return 2;
        }

        var lab = ConfiguracaoLaboratorio.Carregar(builder.Configuration["Laboratorio:Pasta"] ?? ConfiguracaoLaboratorio.PastaPadrao());
        // A configuração do laboratório entra por último: segredos e conexões vêm só dela (conferido abaixo).
        builder.Configuration.AddJsonFile(lab.CaminhoConfiguracao, optional: false, reloadOnChange: false);

        var falhas = TravasLaboratorio.ConferirConfiguracao(builder.Environment.EnvironmentName, builder.Configuration, lab);
        if (falhas.Count > 0)
        {
            return Recusar(falhas);
        }

        // Escuta fixada no loopback por código (revisão final da F5, segurança 9): nenhuma outra forma de ligação
        // (variável de ambiente, argumento) abre o servidor fora da máquina, nem por um instante antes da conferência.
        // As portas vêm das Urls já conferidas (https://127.0.0.1:porta).
        var portas = (builder.Configuration["Urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(u => new Uri(u).Port).Distinct().ToList();
        builder.WebHost.ConfigureKestrel(k =>
        {
            foreach (var porta in portas)
            {
                k.Listen(System.Net.IPAddress.Loopback, porta, l => l.UseHttps());
            }
        });

        Compor(builder, lab);
        var app = builder.Build();

        falhas = TravasLaboratorio.ConferirTransporte(app.Services);
        falhas.AddRange(await TravasLaboratorio.ConferirBancoAsync(app.Configuration, lab, CancellationToken.None).ConfigureAwait(false));
        if (falhas.Count > 0)
        {
            return Recusar(falhas);
        }

        Mapear(app);
        await app.StartAsync().ConfigureAwait(false);
        var enderecos = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? [];
        falhas = TravasLaboratorio.ConferirEscuta(enderecos);
        if (enderecos.Count == 0 || falhas.Count > 0)
        {
            await app.StopAsync().ConfigureAwait(false);
            return Recusar(falhas.Count > 0 ? falhas : ["sem endereço de escuta"]);
        }

        app.Services.GetRequiredService<EntradaSimulada>().Base = new Uri(enderecos.FirstOrDefault(e => e.StartsWith("https://", StringComparison.Ordinal)) ?? enderecos[0]);
        Console.WriteLine($"Laboratório no ar (motor {EndpointsLaboratorio.DescricaoMotor(app.Configuration)}, transporte sem rede): " + string.Join(", ", enderecos));
        await app.WaitForShutdownAsync().ConfigureAwait(false);
        return 0;
    }

    /// <summary>Serviços: composição da API + troca do motor e do transporte + serviços do laboratório.</summary>
    public static void Compor(WebApplicationBuilder builder, ConfiguracaoLaboratorio lab)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(lab);
        ComposicaoApi.AdicionarServicos(builder);

        builder.Services.AddSingleton(lab);
        builder.Services.AddSingleton(_ => new TransporteLaboratorio(lab.Pasta));
        // Motor escolhido explicitamente na configuração do laboratório (já conferida): o simulado ou o Ollama local.
        // Ollama indisponível nunca cai no simulado (decisão 67): vira falha técnica registrada e vai para um humano.
        if (ComposicaoApi.ProvedorMotor(builder.Configuration) == MotorIA.MotorOllama.Provedor)
        {
            var opcoes = MotorIA.OpcoesOllama.Criar(builder.Configuration["Motor:Ollama:Endereco"], builder.Configuration["Motor:Ollama:Modelo"]);
            builder.Services.AddSingleton(sp => new MotorIA.MotorOllama(opcoes, sp.GetRequiredService<TimeProvider>()));
            builder.Services.AddSingleton<IVerificadorMotor>(sp => sp.GetRequiredService<MotorIA.MotorOllama>());
            builder.Services.AddSingleton(sp => new MotorMedido(sp.GetRequiredService<MotorIA.MotorOllama>(), sp.GetRequiredService<TimeProvider>()));
            // Agrupamento (QA-20): a mesma instância do Ollama, fora do MotorMedido (as métricas são das respostas).
            builder.Services.AddSingleton<IClassificadorSolicitacao>(sp => sp.GetRequiredService<MotorIA.MotorOllama>());
        }
        else
        {
            builder.Services.AddSingleton<IVerificadorMotor>(sp => new VerificadorFixo(MotorLaboratorio.Metadados, sp.GetRequiredService<TimeProvider>()));
            builder.Services.AddSingleton(sp => new MotorMedido(new MotorLaboratorio(), sp.GetRequiredService<TimeProvider>()));
            builder.Services.AddSingleton<IClassificadorSolicitacao, ClassificadorLaboratorio>();
        }

        builder.Services.AddSingleton<IMotorIA>(sp => sp.GetRequiredService<MotorMedido>());
        builder.Services.AddSingleton(sp => new SituacaoMotorCache(sp.GetRequiredService<IVerificadorMotor>(), sp.GetRequiredService<TimeProvider>()));

        // Só o manipulador primário do HttpClient da Graph muda: o gateway real e a trava da credencial continuam.
        builder.Services.AddHttpClient(nameof(GatewayWhatsAppCloud))
            .ConfigurePrimaryHttpMessageHandler(sp => new ManipuladorGraphLaboratorio(sp.GetRequiredService<TransporteLaboratorio>(), sp.GetRequiredService<TimeProvider>()));

        // Entrada simulada: só para o próprio servidor, em loopback (certificado de desenvolvimento local).
        builder.Services.AddHttpClient(EntradaSimulada.ClienteHttp)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (msg, _, _, erros) =>
                    erros == System.Net.Security.SslPolicyErrors.None || TravasLaboratorio.Loopback(msg.RequestUri?.Host),
            });

        builder.Services.AddSingleton(sp => new CatalogoLaboratorio(sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsWhatsApp.ChaveDataSourceWorker)));
        builder.Services.AddSingleton(sp => new SessoesCliente(sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton(sp => new EntradaSimulada(
            sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<OpcoesWhatsApp>(), sp.GetRequiredService<TransporteLaboratorio>(), sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddHostedService<EmissorStatusLaboratorio>();

        // Tempo real: hub só empurra; nenhum detalhe de erro vai ao cliente.
        builder.Services.AddSignalR(o =>
        {
            o.EnableDetailedErrors = false;
            o.MaximumReceiveMessageSize = 4 * 1024;
        });
        builder.Services.AddSingleton(sp => new TempoReal.IngressosTempoReal(sp.GetRequiredService<TimeProvider>()));
        builder.Services.AddSingleton<TempoReal.ConexoesTempoReal>();
        builder.Services.AddSingleton(sp => new Infraestrutura.Banco.ExecutorTenant(sp.GetRequiredKeyedService<NpgsqlDataSource>(EndpointsWhatsApp.ChaveDataSourceWorker)));
        builder.Services.AddHostedService<TempoReal.VigiaEventos>();
        builder.Services.AddSingleton<Analise.ServicoAnalise>();
        builder.Services.AddSingleton(sp =>
        {
            var d = new Disparador.ServicoDisparador(sp.GetRequiredService<EntradaSimulada>(), sp.GetRequiredService<CatalogoLaboratorio>(),
                sp.GetRequiredService<TransporteLaboratorio>(), lab, sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<TimeProvider>());
            d.Carregar();
            return d;
        });
    }

    public static void Mapear(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UsarPerimetroCliente();
        ComposicaoApi.Mapear(app);
        app.MapLaboratorio();
        app.MapHub<TempoReal.HubTempoReal>(TempoReal.HubTempoReal.Rota);
        ServirInterface(app);
    }

    /// <summary>Interface compilada (src/Seceletesc.Web/dist), na mesma origem da API: sem CORS.</summary>
    private static void ServirInterface(WebApplication app)
    {
        var raiz = Path.GetFullPath(Path.Combine(app.Services.GetRequiredService<ConfiguracaoLaboratorio>().Pasta, "..", "..", "src", "Seceletesc.Web", "dist"));
        app.Use(async (h, next) =>
        {
            h.Response.Headers["X-Content-Type-Options"] = "nosniff";
            h.Response.Headers["Referrer-Policy"] = "no-referrer";
            h.Response.Headers["X-Frame-Options"] = "DENY";
            if (!h.Request.Path.StartsWithSegments("/supervisao", StringComparison.OrdinalIgnoreCase)
                && !h.Request.Path.StartsWithSegments("/whatsapp", StringComparison.OrdinalIgnoreCase))
            {
                h.Response.Headers.ContentSecurityPolicy =
                    "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self' wss://127.0.0.1:* wss://localhost:*; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            }

            await next(h);
        });
        if (!Directory.Exists(raiz))
        {
            return;
        }

        var arquivos = new PhysicalFileProvider(raiz);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = arquivos });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = arquivos });
        app.MapFallback(async h =>
        {
            if (h.Request.Path.StartsWithSegments("/supervisao", StringComparison.OrdinalIgnoreCase)
                || h.Request.Path.StartsWithSegments("/laboratorio", StringComparison.OrdinalIgnoreCase)
                || h.Request.Path.StartsWithSegments("/whatsapp", StringComparison.OrdinalIgnoreCase))
            {
                h.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            h.Response.ContentType = "text/html; charset=utf-8";
            await h.Response.SendFileAsync(arquivos.GetFileInfo("index.html"));
        });
    }

    private static int Recusar(IEnumerable<string> falhas)
    {
        Console.Error.WriteLine("Laboratório recusado (delegação D-LAB-1, decisão 55):");
        foreach (var f in falhas)
        {
            Console.Error.WriteLine(" - " + f);
        }

        return 3;
    }
}
