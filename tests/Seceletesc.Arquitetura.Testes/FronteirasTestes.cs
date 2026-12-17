using NetArchTest.Rules;
using Seceletesc.Aplicacao;
using Seceletesc.MotorIA;

namespace Seceletesc.Arquitetura.Testes;

/// <summary>Fronteiras entre projetos. Plano técnico, seção 3.</summary>
public sealed class FronteirasTestes
{
    [Fact]
    [Trait("Regra", "INV-14")]
    public void Dominio_nao_depende_de_infraestrutura_banco_ou_web()
    {
        var resultado = Types.InAssembly(typeof(Seceletesc.Dominio.Tenants.Tenant).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Seceletesc.Aplicacao",
                "Seceletesc.Infraestrutura",
                "Seceletesc.MotorIA",
                "Seceletesc.Api",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Motor_de_IA_nao_acessa_banco_nem_infraestrutura_de_envio()
    {
        var assembly = typeof(MarcadorMotorIA).Assembly;

        var resultado = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Seceletesc.Infraestrutura",
                "Seceletesc.Aplicacao",
                "Seceletesc.Api",
                "Microsoft.EntityFrameworkCore",
                "Npgsql")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Aplicacao_nao_depende_de_infraestrutura()
    {
        var resultado = Types.InAssembly(typeof(MarcadorAplicacao).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Seceletesc.Infraestrutura", "Seceletesc.Api", "Npgsql", "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    public void So_o_gateway_fala_com_a_Meta()
    {
        // Único componente com a credencial de envio (plano técnico, seção 4.4): nenhum outro tipo da infraestrutura
        // usa HTTP de saída. A API só recebe o webhook.
        var resultado = Types.InAssembly(typeof(Seceletesc.Infraestrutura.WhatsApp.GatewayWhatsAppCloud).Assembly)
            .That().DoNotHaveName(nameof(Seceletesc.Infraestrutura.WhatsApp.GatewayWhatsAppCloud))
            .ShouldNot().HaveDependencyOnAny("System.Net.Http.HttpClient", "System.Net.Http.HttpMessageInvoker")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Nucleo_nao_conhece_o_adaptador_do_motor()
    {
        // O núcleo fala só com IMotorIA (marco mvp-secretaria-ia, revisão preventiva ARQ): trocar de motor não toca nele.
        var resultado = Types.InAssembly(typeof(Seceletesc.Infraestrutura.Nucleo.ProcessadorMensagemRecebida).Assembly)
            .ShouldNot().HaveDependencyOnAny("Seceletesc.MotorIA")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Dominio_nao_faz_chamadas_de_rede()
    {
        var resultado = Types.InAssembly(typeof(Seceletesc.Dominio.Tenants.Tenant).Assembly)
            .ShouldNot().HaveDependencyOnAny("System.Net.Http", "System.Net.Sockets")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void No_motor_de_IA_so_o_adaptador_do_Ollama_usa_HTTP()
    {
        var resultado = Types.InAssembly(typeof(MarcadorMotorIA).Assembly)
            .That().DoNotHaveName(nameof(MotorOllama))
            .ShouldNot().HaveDependencyOnAny("System.Net.Http.HttpClient", "System.Net.Http.HttpMessageInvoker", "System.Net.Sockets")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Nucleo_do_atendimento_nao_conhece_o_agrupamento()
    {
        // QA-20: o agrupamento fica fora do caminho do atendimento (revisão preventiva do lote 04, arquiteto 18).
        var resultado = Types.InAssembly(typeof(Seceletesc.Infraestrutura.Nucleo.ProcessadorMensagemRecebida).Assembly)
            .That().ResideInNamespace("Seceletesc.Infraestrutura.Nucleo")
            .ShouldNot().HaveDependencyOnAny(
                "Seceletesc.Dominio.Agrupamento",
                "Seceletesc.Dominio.Contratos.IClassificadorSolicitacao",
                "Seceletesc.Infraestrutura.Supervisao.ServicoAgrupamento")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    [Fact]
    [Trait("Regra", "INV-16")]
    public void Agrupamento_nao_usa_motor_de_respostas_envio_nem_servico_de_conhecimento()
    {
        // O agrupamento só classifica e organiza para a revisão humana: não gera resposta, não envia, não publica.
        var resultado = Types.InAssembly(typeof(Seceletesc.Infraestrutura.Supervisao.ServicoAgrupamento).Assembly)
            .That().HaveNameStartingWith("ServicoAgrupamento")
            .ShouldNot().HaveDependencyOnAny(
                "Seceletesc.Dominio.Contratos.IMotorIA",
                "Seceletesc.Aplicacao.Envio",
                "Seceletesc.Infraestrutura.WhatsApp",
                "Seceletesc.Infraestrutura.Nucleo",
                "Seceletesc.Infraestrutura.Supervisao.ServicoConhecimento",
                "Seceletesc.Infraestrutura.Supervisao.ServicoSupervisao")
            .GetResult();

        Assert.True(resultado.IsSuccessful, Falhas(resultado));
    }

    private static string Falhas(TestResult resultado) =>
        "Dependências proibidas: " + string.Join(", ", resultado.FailingTypeNames ?? []);
}
