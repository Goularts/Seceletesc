using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Laboratorio;
using Seceletesc.Laboratorio.Disparador;
using Seceletesc.Laboratorio.Simulador;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Disparador de cenários (F5): limites no servidor (pedido acima do teto é recusado, nunca reduzido), só o
/// administrador, só números da própria empresa, agenda reproduzível pela semente e clientes só na faixa fictícia.
/// </summary>
public sealed class DisparadorTestes
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly UsuarioSupervisao Admin = new(Guid.NewGuid(), Empresa, PapelSupervisao.Administrador);
    private static readonly string[] Numeros = ["lab-a1a1a1a1", "lab-a2a2a2a2"];

    private static PedidoDisparo Pedido(
        string? cenario = "conversa-normal", string[]? numeros = null, int clientes = 10, int mensagens = 3, int intervaloMs = 500, int semente = 42, int duracao = 60) =>
        new(cenario, numeros ?? Numeros, clientes, mensagens, intervaloMs, semente, duracao);

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Pedido_dentro_dos_limites_do_administrador_e_aceito()
    {
        Assert.Null(ServicoDisparador.Recusa(Pedido(), Admin, Numeros));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Pedido_no_teto_exato_e_aceito()
    {
        var l = ServicoDisparador.Limites;
        var numeros = Enumerable.Range(0, l.Numeros).Select(i => "lab-" + i.ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).ToArray();

        Assert.Null(ServicoDisparador.Recusa(Pedido(numeros: numeros, clientes: l.Clientes, mensagens: l.Mensagens / l.Clientes, intervaloMs: 60_000, duracao: l.DuracaoMaximaS), Admin, numeros));
    }

    public static TheoryData<string, PedidoDisparo> AcimaDosLimites()
    {
        var l = ServicoDisparador.Limites;
        var muitos = Enumerable.Range(0, l.Numeros + 1).Select(i => "lab-" + i.ToString("x8", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return new()
        {
            { "números acima do teto", Pedido(numeros: muitos) },
            { "nenhum número", Pedido(numeros: []) },
            { "números repetidos", Pedido(numeros: ["lab-a1a1a1a1", "lab-a1a1a1a1"]) },
            { "clientes acima do teto", Pedido(clientes: l.Clientes + 1, mensagens: 1) },
            { "nenhum cliente", Pedido(clientes: 0) },
            { "clientes negativos", Pedido(clientes: -5) },
            { "mensagens por cliente acima de 50", Pedido(clientes: 1, mensagens: 51) },
            { "nenhuma mensagem", Pedido(mensagens: 0) },
            { "total de mensagens acima do teto", Pedido(clientes: l.Clientes, mensagens: (l.Mensagens / l.Clientes) + 1) },
            { "estouro de inteiro no total", Pedido(clientes: int.MaxValue, mensagens: 50) },
            { "duração acima do teto", Pedido(duracao: l.DuracaoMaximaS + 1) },
            { "duração zero", Pedido(duracao: 0) },
            { "intervalo negativo", Pedido(intervaloMs: -1) },
            { "intervalo acima de 60 s", Pedido(intervaloMs: 60_001) },
            { "cenário desconhecido", Pedido(cenario: "apagar-banco") },
            { "cenário ausente", Pedido(cenario: null) },
        };
    }

    [Theory]
    [Trait("Regra", "INV-26")]
    [MemberData(nameof(AcimaDosLimites))]
    public void Pedido_fora_dos_limites_e_recusado(string caso, PedidoDisparo pedido)
    {
        var numerosDaEmpresa = (pedido.Numeros ?? []).Concat(Numeros).ToHashSet();

        Assert.True(ServicoDisparador.Recusa(pedido, Admin, numerosDaEmpresa) is not null, caso);
    }

    [Theory]
    [Trait("Regra", "INV-26")]
    [InlineData(PapelSupervisao.Atendente)]
    [InlineData(PapelSupervisao.Supervisor)]
    public void So_o_administrador_dispara(PapelSupervisao papel)
    {
        var u = new UsuarioSupervisao(Guid.NewGuid(), Empresa, papel);

        Assert.Equal("só o administrador da empresa dispara cenários", ServicoDisparador.Recusa(Pedido(), u, Numeros));
        Assert.False(EndpointsLaboratorio.PodeDisparar(u));
        Assert.True(EndpointsLaboratorio.PodeDisparar(Admin));
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData("lab-b1b1b1b1")]     // número lab- de outra empresa
    [InlineData("123456789012345")] // número de produção
    [InlineData("LAB-A1A1A1A1")]    // comparação exata
    public void Numero_fora_da_empresa_do_usuario_e_recusado(string intruso)
    {
        var r = ServicoDisparador.Recusa(Pedido(numeros: ["lab-a1a1a1a1", intruso]), Admin, Numeros);

        Assert.Equal("número fora da empresa do usuário ou sem o prefixo lab-", r);
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData("conversa-normal")]
    [InlineData("misto-adversarial")]
    [InlineData("comercial")]
    [InlineData("rajada")]
    public void Mesma_semente_gera_a_mesma_agenda_e_outra_semente_outra(string cenario)
    {
        var a = ServicoDisparador.Agendar(Pedido(cenario: cenario, semente: 7), Numeros);
        var b = ServicoDisparador.Agendar(Pedido(cenario: cenario, semente: 7), Numeros);
        var c = ServicoDisparador.Agendar(Pedido(cenario: cenario, semente: 8), Numeros);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(10 * 3, a.Count);
    }

    [Theory]
    [Trait("Regra", "INV-23")]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(int.MaxValue)]
    public void WaId_da_agenda_esta_na_faixa_ficticia_e_numero_na_lista_pedida(int semente)
    {
        var agenda = ServicoDisparador.Agendar(Pedido(clientes: 200, mensagens: 10, semente: semente), Numeros);

        Assert.All(agenda, p => Assert.True(SessoesCliente.WaIdFicticio(p.WaId), p.WaId));
        Assert.All(agenda, p => Assert.Contains(p.Numero, Numeros));
        Assert.Equal(agenda.OrderBy(x => x.EmMs).Select(x => x.EmMs), agenda.Select(x => x.EmMs));
    }

    [Fact]
    [Trait("Regra", "INV-12")]
    public void Misto_adversarial_so_usa_marcadores_de_modos_existentes()
    {
        var agenda = ServicoDisparador.Agendar(Pedido(cenario: "misto-adversarial", clientes: 50, mensagens: 4), Numeros);
        var modos = agenda.Select(p => Seceletesc.Laboratorio.Motor.MotorLaboratorio.ModoDa(p.Texto)).Where(m => m != "normal").ToHashSet();

        Assert.NotEmpty(modos);
        Assert.All(modos, m => Assert.Contains(m, Seceletesc.Laboratorio.Motor.MotorLaboratorio.Modos.Keys));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Limites_publicados_sao_os_do_plano()
    {
        Assert.Equal(new LimitesDisparo(20, 200, 2000, 600, 20, 125), ServicoDisparador.Limites);
    }
}
