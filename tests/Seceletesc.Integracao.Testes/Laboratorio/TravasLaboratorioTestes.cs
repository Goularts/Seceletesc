using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Laboratorio;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Condições da delegação D-LAB-1 (decisão 55) conferidas pelo servidor do laboratório: cada condição recusa sozinha,
/// e a configuração correta passa (controle positivo, para a recusa não vir de outra condição).
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class TravasLaboratorioTestes(LaboratorioFixture f)
{
    private const string Ambiente = "Laboratorio";

    // ------------------------------------------------------------------ configuração

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Configuracao_gerada_pela_ferramenta_passa_em_todas_as_condicoes()
    {
        Assert.Empty(TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(), f.Lab));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("Development")]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("laboratorio")] // comparação exata: o host só aceita o nome reservado
    [InlineData("")]
    public void Ambiente_diferente_de_Laboratorio_recusa(string ambiente)
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(ambiente, f.Configuracao(), f.Lab);

        Assert.Contains(falhas, x => x.Contains("ambiente diferente de Laboratorio", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("Supervisao")]
    [InlineData("App")]
    [InlineData("Worker")]
    public void Conexao_vinda_de_fora_do_arquivo_recusa_mesmo_apontando_para_a_instancia(string nome)
    {
        // Mesmo banco, host e porta, só outro usuário: o valor efetivo difere do arquivo (variável de ambiente, argumento).
        var outra = f.ConexaoLab("seceletesc_dono");

        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { ["ConnectionStrings:" + nome] = outra }), f.Lab);

        Assert.Contains(falhas, x => x.Contains($"conexão {nome} ausente ou diferente", StringComparison.Ordinal));
    }

    public static TheoryData<string, string> ConexoesForaDaInstancia() => new()
    {
        { "host fora do loopback", "Host=10.1.2.3" },
        { "host público", "Host=db.exemplo.invalid" },
        { "porta diferente", "Port=1" },
        { "banco diferente", "Database=postgres" },
        { "banco de produção", "Database=seceletesc" },
    };

    [Theory]
    [Trait("Regra", "INV-6")]
    [MemberData(nameof(ConexoesForaDaInstancia))]
    public void Conexao_no_arquivo_fora_da_instancia_registrada_recusa(string caso, string troca)
    {
        // A conexão está no arquivo (igual à efetiva), mas aponta para fora da instância registrada.
        var pasta = PastaCom(cfg =>
        {
            var conexoes = (Dictionary<string, string>)cfg["ConnectionStrings"];
            var b = new NpgsqlConnectionStringBuilder(conexoes["Worker"]);
            var (chave, valor) = (troca.Split('=')[0], troca.Split('=')[1]);
            b[chave] = chave == "Port" ? int.Parse(valor, System.Globalization.CultureInfo.InvariantCulture) : valor;
            conexoes["Worker"] = b.ConnectionString;
        });
        var lab = ConfiguracaoLaboratorio.Carregar(pasta);
        var cfg = new ConfigurationBuilder().AddJsonFile(lab.CaminhoConfiguracao).Build();

        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, cfg, lab);

        Assert.True(falhas.Any(x => x.Contains("conexão Worker fora da instância registrada", StringComparison.Ordinal)), caso + ": " + string.Join("; ", falhas));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Conexao_com_chave_repetida_apontando_para_fora_recusa()
    {
        // "Host=<loopback>;...;Host=<outro>": quem lê por substring vê o loopback; o driver usa o último valor.
        var original = f.ConexaoLab("worker_teste");
        var pasta = PastaCom(cfg => ((Dictionary<string, string>)cfg["ConnectionStrings"])["Worker"] = original + ";Host=db.exemplo.invalid;Database=seceletesc");
        var lab = ConfiguracaoLaboratorio.Carregar(pasta);

        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, new ConfigurationBuilder().AddJsonFile(lab.CaminhoConfiguracao).Build(), lab);

        Assert.Contains(falhas, x => x.Contains("conexão Worker", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("WhatsApp:AppSecret")]
    [InlineData("WhatsApp:ChaveCredenciais")]
    [InlineData("DadosProtegidos:ChavePublicaPem")]
    public void Segredo_com_valor_efetivo_diferente_do_arquivo_recusa(string nome)
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { [nome] = "valor-real-vindo-de-fora" }), f.Lab);

        Assert.Contains(falhas, x => x.Contains(nome + " ausente ou vindo de fora", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("WhatsApp:AppSecret")]
    [InlineData("WhatsApp:ChaveCredenciais")]
    public void Segredo_ausente_do_arquivo_recusa_mesmo_vindo_de_fora(string nome)
    {
        var pasta = PastaCom(cfg => ((Dictionary<string, object>)cfg["WhatsApp"]).Remove(nome.Split(':')[1]));
        var lab = ConfiguracaoLaboratorio.Carregar(pasta);
        var cfg = new ConfigurationBuilder().AddJsonFile(lab.CaminhoConfiguracao).AddInMemoryCollection(new Dictionary<string, string?> { [nome] = "lab-de-fora" }).Build();

        Assert.Contains(TravasLaboratorio.ConferirConfiguracao(Ambiente, cfg, lab), x => x.Contains(nome, StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("https://0.0.0.0:7443")]
    [InlineData("https://*:7443")]
    [InlineData("https://+:7443")]
    [InlineData("https://192.168.0.10:7443")]
    [InlineData("https://exemplo.invalid:7443")]
    [InlineData("https://127.0.0.1:7443;https://0.0.0.0:7444")]
    [InlineData("")]
    public void Urls_fora_do_loopback_recusa(string urls)
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { ["Urls"] = urls }), f.Lab);

        Assert.Contains(falhas, x => x.Contains("fora do loopback", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("https://127.0.0.1:7443")]
    [InlineData("https://localhost:7443")]
    [InlineData("https://[::1]:7443")]
    public void Urls_de_loopback_passam(string urls)
    {
        Assert.Empty(TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { ["Urls"] = urls }), f.Lab));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Kestrel_Endpoints_recusa_mesmo_em_loopback()
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { ["Kestrel:Endpoints:Https:Url"] = "https://127.0.0.1:9999" }), f.Lab);

        Assert.Contains(falhas, x => x.Contains("Kestrel:Endpoints", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    [InlineData("indisponivel")]
    [InlineData("openai")]
    [InlineData("")]
    public void Motor_diferente_de_laboratorio_recusa(string motor)
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { ["Motor:Provedor"] = motor }), f.Lab);

        Assert.Contains(falhas, x => x.Contains("Motor:Provedor diferente de laboratorio", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("WhatsApp:EnvioHabilitado")]
    [InlineData("WhatsApp:ProcessamentoHabilitado")]
    public void Envio_ou_processamento_desligado_recusa(string chave)
    {
        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(new Dictionary<string, string?> { [chave] = "false" }), f.Lab);

        Assert.Contains(falhas, x => x.Contains("envio e processamento do laboratório", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("banco", "seceletesc")]
    [InlineData("host", "10.0.0.5")]
    [InlineData("marcador", "nao-e-guid")]
    [InlineData("conteiner", "")]
    public void Instancia_registrada_invalida_recusa(string campo, string valor)
    {
        var i = f.Lab.Instancia;
        var instancia = campo switch
        {
            "banco" => i with { Banco = valor },
            "host" => i with { Host = valor },
            "marcador" => i with { Marcador = valor },
            _ => i with { Conteiner = valor },
        };

        var falhas = TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(), new ConfiguracaoLaboratorio(f.Lab.Pasta, instancia));

        Assert.Contains(falhas, x => x.Contains("instância registrada inválida", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Porta_da_instancia_diferente_da_conexao_recusa()
    {
        var lab = new ConfiguracaoLaboratorio(f.Lab.Pasta, f.Lab.Instancia with { Porta = f.Lab.Instancia.Porta + 1 });

        Assert.Contains(TravasLaboratorio.ConferirConfiguracao(Ambiente, f.Configuracao(), lab), x => x.Contains("fora da instância registrada", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ escuta efetiva

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("https://0.0.0.0:7443")]
    [InlineData("https://+:7443")]
    [InlineData("https://*:7443")]
    [InlineData("http://[::]:7443")]
    [InlineData("https://192.168.1.20:7443")]
    [InlineData("https://203.0.113.9:7443")]
    public void Escuta_fora_do_loopback_recusa(string endereco)
    {
        Assert.NotEmpty(TravasLaboratorio.ConferirEscuta(["https://127.0.0.1:7443", endereco]));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Escuta_so_em_loopback_passa()
    {
        Assert.Empty(TravasLaboratorio.ConferirEscuta(["https://127.0.0.1:7443", "https://[::1]:7443", "https://localhost:7443"]));
    }

    // ------------------------------------------------------------------ banco

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-10")]
    public async Task Banco_do_laboratorio_marcado_passa()
    {
        Assert.Empty(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(), f.Lab, default));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Marcador_diferente_do_registrado_recusa()
    {
        var lab = new ConfiguracaoLaboratorio(f.Lab.Pasta, f.Lab.Instancia with { Marcador = Guid.NewGuid().ToString() });

        Assert.Contains(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(), lab, default), x => x.Contains("marcador do banco diferente", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Banco_sem_a_marca_app_ambiente_recusa()
    {
        var semPool = new Dictionary<string, string?> { ["ConnectionStrings:Worker"] = f.ConexaoLab("worker_teste", pooling: false) };
        await f.AdminAsync("postgres", $"alter database {LaboratorioFixture.BancoLab} reset app.ambiente");
        try
        {
            Assert.Contains(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(semPool), f.Lab, default), x => x.Contains("sem a marca app.ambiente", StringComparison.Ordinal));
        }
        finally
        {
            await f.AdminAsync("postgres", $"alter database {LaboratorioFixture.BancoLab} set app.ambiente = 'laboratorio'");
        }

        Assert.Empty(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(semPool), f.Lab, default));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Banco_que_nao_e_o_seceletesc_lab_recusa()
    {
        // O banco padrão do contêiner: sem esquema do laboratório, sem marca, outro nome.
        var outro = new Dictionary<string, string?> { ["ConnectionStrings:Worker"] = f.Banco.ConnectionString("worker_teste") };

        var falhas = await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(outro), f.Lab, default);

        Assert.NotEmpty(falhas);
        Assert.Contains(falhas, x => x.Contains("não foi possível comprovar o banco do laboratório", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Conta_sem_o_prefixo_lab_no_banco_recusa()
    {
        // Identificador aceito pela produção ("demo-"), mas não do laboratório.
        await f.AdminAsync(LaboratorioFixture.BancoLab, $"insert into contas_whatsapp (waba_id, tenant_id) values ('demo-abcdef12', '{LaboratorioFixture.TenantA}')");
        try
        {
            Assert.Contains(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(), f.Lab, default), x => x.Contains("sem o prefixo lab-", StringComparison.Ordinal));
        }
        finally
        {
            await f.AdminAsync(LaboratorioFixture.BancoLab, "delete from contas_whatsapp where waba_id = 'demo-abcdef12'");
        }
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Numero_sem_o_prefixo_lab_no_banco_recusa()
    {
        // Número de produção (numérico) no banco do laboratório: a função de conferência o conta por cima do RLS.
        await f.AdminAsync(LaboratorioFixture.BancoLab, $"insert into tenant_numeros_whatsapp (phone_number_id, tenant_id) values ('5511900001111', '{LaboratorioFixture.TenantA}')");
        try
        {
            Assert.Contains(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(), f.Lab, default), x => x.Contains("sem o prefixo lab-", StringComparison.Ordinal));
        }
        finally
        {
            // O trigger do número não deixa apagar; só o superusuário do contêiner de teste, sem triggers, desfaz.
            await f.AdminAsync(LaboratorioFixture.BancoLab, "set session_replication_role = replica; delete from tenant_numeros_whatsapp where phone_number_id = '5511900001111'; set session_replication_role = origin;");
        }

        Assert.Empty(await TravasLaboratorio.ConferirBancoAsync(f.Configuracao(), f.Lab, default));
    }

    // ------------------------------------------------------------------ transporte

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    public async Task No_host_composto_a_Graph_usa_o_manipulador_sem_rede_e_o_gateway_real()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        Assert.Empty(TravasLaboratorio.ConferirTransporte(host.App.Services));
        Assert.IsType<GatewayWhatsAppCloud>(host.Servico<IGatewayWhatsApp>());

        var cadeia = new List<HttpMessageHandler>();
        HttpMessageHandler? h = host.Servico<IHttpMessageHandlerFactory>().CreateHandler(nameof(GatewayWhatsAppCloud));
        while (h is not null)
        {
            cadeia.Add(h);
            h = (h as DelegatingHandler)?.InnerHandler;
        }

        Assert.IsType<ManipuladorGraphLaboratorio>(cadeia[^1]);
        Assert.DoesNotContain(cadeia, x => x is SocketsHttpHandler or HttpClientHandler);
        Assert.IsType<Seceletesc.Laboratorio.Motor.MotorMedido>(host.Servico<Dominio.Contratos.IMotorIA>());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Composicao_da_API_sem_a_troca_do_laboratorio_e_recusada_pela_trava_do_transporte()
    {
        // Controle negativo: a mesma configuração, mas só a composição da API (manipulador padrão, com socket).
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Ambiente, ContentRootPath = f.Pasta });
        builder.Configuration.AddJsonFile(f.Lab.CaminhoConfiguracao);
        builder.WebHost.UseTestServer();
        Api.ComposicaoApi.AdicionarServicos(builder);
        await using var app = builder.Build();

        Assert.Contains(TravasLaboratorio.ConferirTransporte(app.Services), x => x.Contains("manipulador sem rede", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Sem_o_gateway_real_a_trava_do_transporte_recusa()
    {
        // Envio desligado: nenhum gateway com credencial registrado (o laboratório precisa exercitar as travas da M2).
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Ambiente, ContentRootPath = f.Pasta });
        builder.Configuration.AddJsonFile(f.Lab.CaminhoConfiguracao);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["WhatsApp:EnvioHabilitado"] = "false" });
        builder.WebHost.UseTestServer();
        HostLaboratorio.Compor(builder, f.Lab);
        await using var app = builder.Build();

        Assert.Contains(TravasLaboratorio.ConferirTransporte(app.Services), x => x.Contains("gateway de envio", StringComparison.Ordinal));
    }

    private string PastaCom(Action<Dictionary<string, object>> ajuste)
    {
        var pasta = Path.Combine(f.Pasta, "variacao-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(pasta);
        File.Copy(Path.Combine(f.Pasta, ConfiguracaoLaboratorio.ArquivoInstancia), Path.Combine(pasta, ConfiguracaoLaboratorio.ArquivoInstancia));
        var cfg = f.ConfiguracaoArquivo();
        ajuste(cfg);
        File.WriteAllText(Path.Combine(pasta, ConfiguracaoLaboratorio.ArquivoConfiguracao), System.Text.Json.JsonSerializer.Serialize(cfg));
        return pasta;
    }
}
