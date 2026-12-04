using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Caminho inverso da decisão 55: a API comum não sobe no ambiente do laboratório, nem com o motor simulado, nem
/// sobre um banco do laboratório; e as rotas do laboratório não existem nela (404).
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class ApiComumSemLaboratorioTestes(LaboratorioFixture f)
{
    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    public void API_comum_recusa_subir_no_ambiente_Laboratorio()
    {
        using var api = new ApiComum(f.Banco.ConnectionString("supervisao_teste"), ambiente: "Laboratorio");

        var erro = Record.Exception(() => api.CreateClient());

        Assert.True(Contem(erro, "só roda no host src/Seceletesc.Laboratorio"), erro?.ToString());
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    [InlineData("laboratorio")]
    [InlineData("LABORATORIO")]
    [InlineData("openai")]
    public void API_comum_recusa_motor_diferente_de_indisponivel(string motor)
    {
        using var api = new ApiComum(f.Banco.ConnectionString("supervisao_teste"), motor: motor);

        var erro = Record.Exception(() => api.CreateClient());

        Assert.True(Contem(erro, "Motor:Provedor desconhecido"), erro?.ToString());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-10")]
    public void API_comum_recusa_banco_com_o_esquema_do_laboratorio()
    {
        using var api = new ApiComum(f.ConexaoLab("supervisao_teste"));

        var erro = Record.Exception(() => api.CreateClient());

        Assert.True(Contem(erro, "O banco configurado é do laboratório"), erro?.ToString());
    }

    // Revisão final da F5 (segurança 4): o banco do laboratório só na conexão do trabalhador também é recusado.
    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-10")]
    [InlineData("App")]
    [InlineData("Worker")]
    public async Task Conferencia_inversa_olha_as_tres_conexoes(string nome)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Supervisao"] = f.Banco.ConnectionString("supervisao_teste"),
            ["ConnectionStrings:" + nome] = f.ConexaoLab("supervisao_teste"),
        }).Build();

        Assert.True(await Seceletesc.Api.ComposicaoApi.BancoEhDoLaboratorioAsync(cfg));
        Assert.False(await Seceletesc.Api.ComposicaoApi.ConexaoEhDoLaboratorioAsync(f.Banco.ConnectionString("supervisao_teste")));
        Assert.True(await Seceletesc.Api.ComposicaoApi.ConexaoEhDoLaboratorioAsync(f.ConexaoLab("supervisao_teste")));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task API_comum_sobe_no_banco_comum_controle_positivo()
    {
        using var api = new ApiComum(f.Banco.ConnectionString("supervisao_teste"));

        var r = await api.CreateClient().GetAsync(new Uri("/saude", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-26")]
    [InlineData("GET", "/laboratorio/ambiente")]
    [InlineData("GET", "/laboratorio/cliente/mensagens")]
    [InlineData("POST", "/laboratorio/cliente/mensagens")]
    [InlineData("DELETE", "/laboratorio/cliente/sessao")]
    [InlineData("POST", "/laboratorio/tempo-real/hub/negotiate?negotiateVersion=1")]
    [InlineData("GET", "/supervisao/laboratorio/sessao")]
    [InlineData("GET", "/supervisao/laboratorio/numeros")]
    [InlineData("GET", "/supervisao/laboratorio/motor/modos")]
    [InlineData("POST", "/supervisao/laboratorio/simulador/sessoes")]
    [InlineData("POST", "/supervisao/laboratorio/transporte/falhas")]
    [InlineData("POST", "/supervisao/laboratorio/tempo-real/ingresso")]
    [InlineData("GET", "/supervisao/laboratorio/indicadores")]
    [InlineData("POST", "/supervisao/laboratorio/disparos")]
    public async Task Rotas_do_laboratorio_nao_existem_na_API_comum(string metodo, string rota)
    {
        // Usuário válido no banco comum: o perímetro de /supervisao deixa passar e a rota simplesmente não existe.
        var chave = ServicoSupervisao.GerarChave();
        var tenant = Guid.NewGuid();
        await using (var c = new Npgsql.NpgsqlConnection(f.Banco.ConnectionStringAdmin))
        {
            await c.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand("""
                insert into tenants (id, nome) values (@t, 'Empresa comum');
                insert into usuarios_supervisao (id, tenant_id, nome, chave_sha256, papel) values (gen_random_uuid(), @t, 'Administrador', @h, 'Administrador');
                """, c);
            cmd.Parameters.AddWithValue("t", tenant);
            cmd.Parameters.AddWithValue("h", ServicoSupervisao.HashChave(chave));
            await cmd.ExecuteNonQueryAsync();
        }

        using var api = new ApiComum(f.Banco.ConnectionString("supervisao_teste"));
        var cliente = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost/") });
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", chave);
        using var pedido = new HttpRequestMessage(new HttpMethod(metodo), new Uri(rota, UriKind.Relative));
        if (metodo != "GET")
        {
            pedido.Content = JsonContent.Create(new { });
        }

        var r = await cliente.SendAsync(pedido);

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync(new Uri("/supervisao/conversas", UriKind.Relative))).StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void API_comum_nao_registra_o_motor_do_laboratorio()
    {
        using var api = new ApiComum(f.Banco.ConnectionString("supervisao_teste"));
        _ = api.CreateClient();

        Assert.IsNotType<Seceletesc.Laboratorio.Motor.MotorMedido>(api.Services.GetRequiredService<Dominio.Contratos.IMotorIA>());
        Assert.Null(api.Services.GetService<Seceletesc.Laboratorio.Transporte.TransporteLaboratorio>());
    }

    private static bool Contem(Exception? e, string trecho)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e.Message.Contains(trecho, StringComparison.Ordinal))
            {
                return true;
            }

            if (e is AggregateException ag && ag.InnerExceptions.Any(x => Contem(x, trecho)))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class ApiComum(string conexaoSupervisao, string? ambiente = null, string? motor = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            if (ambiente is not null)
            {
                builder.UseEnvironment(ambiente);
            }

            if (motor is not null)
            {
                builder.UseSetting("Motor:Provedor", motor);
            }

            builder.UseSetting("ConnectionStrings:Supervisao", conexaoSupervisao);
            builder.UseSetting("WhatsApp:EnvioHabilitado", "false");
            builder.UseSetting("WhatsApp:ProcessamentoHabilitado", "false");
            builder.ConfigureServices(s => s.RemoveAll<IHostedService>());
        }
    }
}
