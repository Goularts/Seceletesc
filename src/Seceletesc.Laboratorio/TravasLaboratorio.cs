using System.Net;
using Npgsql;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Laboratorio;

/// <summary>
/// Condições da delegação D-LAB-1 (decisão 55) conferidas pelo servidor do laboratório: na subida e de novo antes de
/// cada operação sensível do próprio servidor (execução do disparador). Qualquer condição ausente, inconsistente ou que
/// não se consegue comprovar recusa. Nenhum parâmetro de requisição entra aqui.
/// </summary>
public static class TravasLaboratorio
{
    private static readonly string[] Conexoes = ["Supervisao", "App", "Worker"];

    private static readonly string[] Segredos = ["WhatsApp:AppSecret", "WhatsApp:ChaveCredenciais", "DadosProtegidos:ChavePublicaPem"];

    /// <summary>Configuração: ambiente, conexões, segredos, escuta e motor. Sem acesso ao banco.</summary>
    /// <summary>Provedores aceitos no laboratório (decisão 67): o simulado e o Ollama local.</summary>
    public static readonly IReadOnlySet<string> ProvedoresMotor = new HashSet<string>(StringComparer.Ordinal) { "laboratorio", MotorIA.MotorOllama.Provedor };

    private static readonly string[] CamposMotor = ["Motor:Provedor", "Motor:Ollama:Endereco", "Motor:Ollama:Modelo"];

    /// <summary>
    /// Motor: só os provedores aceitos, com a configuração vinda só do arquivo do laboratório (nenhuma variável de
    /// ambiente ou argumento troca o motor ou o endereço); no Ollama, endereço de loopback literal e modelo aprovado.
    /// </summary>
    public static List<string> ConferirMotor(IConfiguration cfg, IReadOnlyDictionary<string, string?> arquivo)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(arquivo);
        var falhas = new List<string>();
        var provedor = Api.ComposicaoApi.ProvedorMotor(cfg);
        if (!ProvedoresMotor.Contains(provedor))
        {
            falhas.Add("Motor:Provedor diferente de laboratorio ou ollama");
            return falhas;
        }

        foreach (var campo in CamposMotor)
        {
            arquivo.TryGetValue(campo, out var doArquivo);
            if (!string.Equals(cfg[campo], doArquivo, StringComparison.Ordinal))
            {
                falhas.Add($"{campo} vindo de fora da configuração do laboratório");
            }
        }

        if (provedor == MotorIA.MotorOllama.Provedor)
        {
            try
            {
                MotorIA.OpcoesOllama.Criar(cfg["Motor:Ollama:Endereco"], cfg["Motor:Ollama:Modelo"]);
            }
            catch (ArgumentException e)
            {
                falhas.Add(e.Message.Split(" (", 2)[0]);
            }
        }

        return falhas;
    }

    public static List<string> ConferirConfiguracao(string ambiente, IConfiguration cfg, ConfiguracaoLaboratorio lab)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(lab);
        var falhas = new List<string>();
        if (!string.Equals(ambiente, Api.ComposicaoApi.AmbienteLaboratorio, StringComparison.Ordinal))
        {
            falhas.Add("ambiente diferente de Laboratorio");
        }

        if (lab.Instancia.Banco != ConfiguracaoLaboratorio.BancoDoLaboratorio || !Loopback(lab.Instancia.Host) || lab.Instancia.Porta <= 0
            || !Guid.TryParse(lab.Instancia.Marcador, out _) || string.IsNullOrWhiteSpace(lab.Instancia.Conteiner))
        {
            falhas.Add("instância registrada inválida (banco, host de loopback, porta, marcador ou contêiner)");
        }

        IReadOnlyDictionary<string, string?> arquivo;
        try
        {
            arquivo = lab.ValoresDoArquivo();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException)
        {
            falhas.Add("configuração do laboratório ilegível");
            return falhas;
        }

        foreach (var nome in Conexoes)
        {
            var efetiva = cfg.GetConnectionString(nome);
            if (string.IsNullOrWhiteSpace(efetiva) || !arquivo.TryGetValue("ConnectionStrings:" + nome, out var doArquivo) || efetiva != doArquivo)
            {
                falhas.Add($"conexão {nome} ausente ou diferente da configuração do laboratório");
                continue;
            }

            NpgsqlConnectionStringBuilder b;
            try
            {
                b = new NpgsqlConnectionStringBuilder(efetiva);
            }
            catch (ArgumentException)
            {
                falhas.Add($"conexão {nome} inválida");
                continue;
            }

            if (!Loopback(b.Host) || b.Host != lab.Instancia.Host || b.Port != lab.Instancia.Porta || b.Database != ConfiguracaoLaboratorio.BancoDoLaboratorio)
            {
                falhas.Add($"conexão {nome} fora da instância registrada do laboratório (host, porta ou banco)");
            }
        }

        foreach (var nome in Segredos)
        {
            if (string.IsNullOrEmpty(cfg[nome]) || !arquivo.TryGetValue(nome, out var doArquivo) || cfg[nome] != doArquivo)
            {
                falhas.Add($"{nome} ausente ou vindo de fora da configuração do laboratório");
            }
        }

        if (!cfg.GetValue("WhatsApp:EnvioHabilitado", false) || !cfg.GetValue("WhatsApp:ProcessamentoHabilitado", false))
        {
            falhas.Add("envio e processamento do laboratório precisam estar ligados pela configuração do laboratório");
        }

        falhas.AddRange(ConferirMotor(cfg, arquivo));

        var urls = (cfg["urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (urls.Length == 0 || !urls.All(u => Uri.TryCreate(u, UriKind.Absolute, out var x) && Loopback(x.Host)))
        {
            falhas.Add("endereço de escuta ausente ou fora do loopback");
        }

        if (cfg.GetSection("Kestrel:Endpoints").GetChildren().Any())
        {
            falhas.Add("Kestrel:Endpoints não é permitido no laboratório");
        }

        return falhas;
    }

    /// <summary>
    /// Banco: é o seceletesc_lab da instância registrada, com o marcador igual e todos os identificadores com "lab-".
    /// </summary>
    public static async Task<List<string>> ConferirBancoAsync(IConfiguration cfg, ConfiguracaoLaboratorio lab, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        ArgumentNullException.ThrowIfNull(lab);
        var falhas = new List<string>();
        try
        {
            await using var c = new NpgsqlConnection(cfg.GetConnectionString("Worker"));
            await c.OpenAsync(ct).ConfigureAwait(false);
            await using var cmd = new NpgsqlCommand("""
                select current_database(), coalesce(current_setting('app.ambiente', true), ''),
                       (select string_agg(instancia::text, ',') from laboratorio.marcador),
                       (select identificadores_fora from laboratorio.conferencia())
                """, c);
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (!await r.ReadAsync(ct).ConfigureAwait(false))
            {
                falhas.Add("banco sem resposta à conferência");
                return falhas;
            }

            if (r.GetString(0) != ConfiguracaoLaboratorio.BancoDoLaboratorio)
            {
                falhas.Add("banco conectado não é o seceletesc_lab");
            }

            if (r.GetString(1) != "laboratorio")
            {
                falhas.Add("banco sem a marca app.ambiente=laboratorio");
            }

            if (r.IsDBNull(2) || r.GetString(2) != lab.Instancia.Marcador)
            {
                falhas.Add("marcador do banco diferente do da instância registrada");
            }

            if (r.IsDBNull(3) || r.GetInt32(3) != 0)
            {
                falhas.Add("há contas ou números sem o prefixo lab- no banco");
            }
        }
        catch (Exception e) when (e is NpgsqlException or InvalidOperationException or ArgumentException)
        {
            falhas.Add("não foi possível comprovar o banco do laboratório (" + e.GetType().Name + ")");
        }

        return falhas;
    }

    /// <summary>O manipulador primário do HttpClient da Graph é o do laboratório (sem socket).</summary>
    public static List<string> ConferirTransporte(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        var falhas = new List<string>();
        if (sp.GetService<Aplicacao.Envio.IGatewayWhatsApp>() is not GatewayWhatsAppCloud)
        {
            falhas.Add("gateway de envio não é o gateway real com credencial (o laboratório precisa exercitar as travas)");
        }

        HttpMessageHandler? h = sp.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(GatewayWhatsAppCloud));
        while (h is DelegatingHandler d)
        {
            h = d.InnerHandler;
        }

        if (h is not ManipuladorGraphLaboratorio)
        {
            falhas.Add("transporte da Graph não é o manipulador sem rede do laboratório");
        }

        return falhas;
    }

    /// <summary>Endereços em que o servidor efetivamente escuta: todos de loopback.</summary>
    public static List<string> ConferirEscuta(IEnumerable<string> enderecos) =>
        enderecos.All(e => Uri.TryCreate(e.Replace("://+", "://plus", StringComparison.Ordinal).Replace("://*", "://star", StringComparison.Ordinal), UriKind.Absolute, out var u) && Loopback(u.Host))
            ? []
            : ["servidor escutando fora do loopback"];

    public static bool Loopback(string? host) =>
        host is not null && (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                             || (IPAddress.TryParse(host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip)));
}
