using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Laboratorio.Simulador;
using Seceletesc.Laboratorio.TempoReal;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Perspectiva do cliente (decisão 57), no host do laboratório composto de verdade: o token da sessão de cliente não abre
/// nenhuma função interna, a chave do usuário não abre as rotas do cliente, e cada sessão só lê a própria caixa
/// (empresa, número e waId). Número de outra empresa: 404; waId fora da faixa fictícia: 400.
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class SessoesClienteTestes(LaboratorioFixture f)
{
    private const string WaId = "55000123456";

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Usuario_abre_sessao_num_numero_lab_da_propria_empresa()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        var r = await host.Cliente(f.AdminA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId = WaId });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(LaboratorioFixture.NumeroA1, json.GetProperty("numero").GetString());
        Assert.Equal(WaId, json.GetProperty("waId").GetString());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("token").GetString()));
    }

    [Theory]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    [InlineData("GET", "/supervisao/conversas")]
    [InlineData("GET", "/supervisao/laboratorio/sessao")]
    [InlineData("GET", "/supervisao/laboratorio/numeros")]
    [InlineData("POST", "/supervisao/laboratorio/simulador/sessoes")]
    [InlineData("POST", "/supervisao/laboratorio/tempo-real/ingresso")]
    [InlineData("POST", "/supervisao/laboratorio/transporte/falhas")]
    [InlineData("GET", "/supervisao/conhecimento")]
    [InlineData("GET", "/supervisao/whatsapp/ocorrencias")]
    public async Task Token_do_cliente_nao_autentica_em_supervisao(string metodo, string rota)
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, WaId);

        // Como Bearer e no cabeçalho da sessão: nenhum dos dois passa pelo perímetro da supervisão.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enviar(host.Cliente(bearer: token), metodo, rota)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enviar(host.Cliente(sessao: token), metodo, rota)).StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Token_do_cliente_nao_vale_como_ingresso_do_hub()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, WaId);

        Assert.Null(host.Servico<IngressosTempoReal>().Consumir(token));
        Assert.Null(host.Servico<IngressosTempoReal>().Consumir(f.AdminA.Chave));
    }

    [Theory]
    [Trait("Regra", "INV-26")]
    [InlineData("GET", "/laboratorio/cliente/mensagens")]
    [InlineData("POST", "/laboratorio/cliente/mensagens")]
    [InlineData("DELETE", "/laboratorio/cliente/sessao")]
    public async Task Chave_do_usuario_nao_autentica_nas_rotas_do_cliente(string metodo, string rota)
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Enviar(host.Cliente(bearer: f.AdminA.Chave), metodo, rota)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enviar(host.Cliente(sessao: f.AdminA.Chave), metodo, rota)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Enviar(host.Cliente(), metodo, rota)).StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-26")]
    public async Task Sessao_le_so_a_propria_caixa_nem_outro_waId_nem_outro_numero()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var transporte = host.Servico<TransporteLaboratorio>();
        const string outroWaId = "55000654321";
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, WaId);
        var agora = DateTimeOffset.UtcNow.AddSeconds(1);
        transporte.RegistrarDoCliente(LaboratorioFixture.NumeroA1, WaId, "wamid.lab.manual.1", "minha pergunta", agora);
        transporte.Entregar(LaboratorioFixture.NumeroA1, WaId, "minha resposta", agora);
        transporte.RegistrarDoCliente(LaboratorioFixture.NumeroA1, outroWaId, "wamid.lab.manual.2", "pergunta de outro cliente", agora);
        transporte.Entregar(LaboratorioFixture.NumeroA1, outroWaId, "resposta de outro cliente", agora);
        transporte.RegistrarDoCliente(LaboratorioFixture.NumeroA2, WaId, "wamid.lab.manual.3", "mesmo cliente em outro número", agora);
        transporte.Entregar(LaboratorioFixture.NumeroA2, WaId, "resposta pelo outro número", agora);

        // Parâmetros de consulta não mudam a caixa: ela vem só da sessão.
        var r = await host.Cliente(sessao: token).GetAsync(new Uri($"/laboratorio/cliente/mensagens?waId={outroWaId}&numero={LaboratorioFixture.NumeroA2}", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((LaboratorioFixture.NumeroA1, WaId), (json.GetProperty("numero").GetString(), json.GetProperty("waId").GetString()));
        var textos = json.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("texto").GetString()).ToList();
        Assert.Equal(["minha pergunta", "minha resposta"], textos);
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain("outro", corpo, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Caixa_do_cliente_so_tem_o_que_ele_escreveu_e_o_que_foi_entregue()
    {
        // Falha programada (não submetida) não aparece: a caixa é a perspectiva do cliente.
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var transporte = host.Servico<TransporteLaboratorio>();
        const string waId = "55000777777";
        transporte.ProgramarFalha(LaboratorioFixture.NumeroA1, new FalhaProgramada("conexao-recusada", null, 1));
        Assert.NotNull(transporte.Entregar(LaboratorioFixture.NumeroA1, waId, "não saiu", DateTimeOffset.UtcNow).Falha);
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, waId);

        var json = await (await host.Cliente(sessao: token).GetAsync(new Uri("/laboratorio/cliente/mensagens", UriKind.Relative))).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(0, json.GetProperty("itens").GetArrayLength());
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-23")]
    public async Task Apelido_do_cliente_nunca_aparece_na_perspectiva_do_cliente()
    {
        // Decisões 57 e 58: o apelido é só do painel. Definido pela supervisão, não sai pelas rotas do cliente simulado.
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f, comEntrada: true);
        const string waId = "55000424242";
        const string apelido = "Apelido Interno QA";
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, waId);
        var envio = await host.Cliente(sessao: token).PostAsJsonAsync("/laboratorio/cliente/mensagens", new { texto = "Qual o horário de atendimento?" });
        Assert.Equal(HttpStatusCode.OK, envio.StatusCode);
        await host.ProcessarFilaDaIaAsync();
        var lista = await host.Cliente(f.AdminA.Chave).GetFromJsonAsync<JsonElement>("/supervisao/conversas");
        var conversa = Assert.Single(lista.EnumerateArray(), c => c.GetProperty("waIdCliente").GetString() == waId).GetProperty("id").GetGuid();

        var definido = await host.Cliente(f.AdminA.Chave).PostAsJsonAsync($"/supervisao/conversas/{conversa}/apelido", new { apelido });
        Assert.Equal(HttpStatusCode.OK, definido.StatusCode);
        var outra = await host.Cliente(sessao: token).PostAsJsonAsync("/laboratorio/cliente/mensagens", new { texto = "E no sábado?" });
        await host.ProcessarFilaDaIaAsync();

        var caixa = await (await host.Cliente(sessao: token).GetAsync(new Uri("/laboratorio/cliente/mensagens", UriKind.Relative))).Content.ReadAsStringAsync();
        Assert.DoesNotContain(apelido, caixa, StringComparison.Ordinal);
        Assert.DoesNotContain(apelido, await outra.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData(LaboratorioFixture.NumeroB1)]
    [InlineData("lab-ffffffff")]
    [InlineData("123456789012345")]
    [InlineData(null)]
    public async Task Numero_de_outra_empresa_ou_inexistente_da_404(string? numero)
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        var r = await host.Cliente(f.AdminA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero, waId = WaId });

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Empresa_B_abre_no_proprio_numero_e_nao_no_da_A()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        Assert.Equal(HttpStatusCode.OK, (await host.Cliente(f.AdminB.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroB1, waId = WaId })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Cliente(f.AdminB.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId = WaId })).StatusCode);
    }

    [Theory]
    [Trait("Regra", "INV-23")]
    [InlineData("5511988887777")]   // celular brasileiro
    [InlineData("55000123")]        // curto demais
    [InlineData("55000123456789")]  // longo demais
    [InlineData("550001234a6")]
    [InlineData(" 55000123456")]
    [InlineData("")]
    [InlineData(null)]
    public async Task WaId_fora_da_faixa_ficticia_da_400(string? waId)
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        var r = await host.Cliente(f.AdminA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId });

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Sessao_encerrada_ou_vencida_nao_vale_mais()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, WaId);

        Assert.Equal(HttpStatusCode.NoContent, (await host.Cliente(sessao: token).DeleteAsync(new Uri("/laboratorio/cliente/sessao", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Cliente(sessao: token).GetAsync(new Uri("/laboratorio/cliente/mensagens", UriKind.Relative))).StatusCode);

        var relogio = new RelogioFalso(DateTimeOffset.UtcNow);
        var sessoes = new SessoesCliente(relogio);
        var s = sessoes.Abrir(LaboratorioFixture.TenantA, LaboratorioFixture.NumeroA1, WaId, f.AdminA.Usuario)!;
        relogio.Agora += SessoesCliente.Validade - TimeSpan.FromSeconds(1);
        Assert.NotNull(sessoes.Obter(s.Token));
        relogio.Agora += TimeSpan.FromSeconds(1);
        Assert.Null(sessoes.Obter(s.Token));
    }

    // Revisão final da F5 (segurança 3): o atendente não simula cliente (veria a caixa de cliente atribuído a outro).
    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_nao_abre_sessao_de_cliente()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        var r = await host.Cliente(f.AtendenteA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId = WaId });

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Cliente(f.SupervisorA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId = WaId })).StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Caixa_nao_mostra_o_que_aconteceu_antes_da_sessao()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var transporte = host.Servico<TransporteLaboratorio>();
        const string waId = "55000888888";
        transporte.RegistrarDoCliente(LaboratorioFixture.NumeroA1, waId, "wamid.lab.manual.9", "conversa anterior", DateTimeOffset.UtcNow.AddMinutes(-5));
        transporte.Entregar(LaboratorioFixture.NumeroA1, waId, "resposta humana anterior", DateTimeOffset.UtcNow.AddMinutes(-5));
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, waId);

        var corpo = await (await host.Cliente(sessao: token).GetAsync(new Uri("/laboratorio/cliente/mensagens", UriKind.Relative))).Content.ReadAsStringAsync();

        Assert.DoesNotContain("anterior", corpo, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Sessao_acaba_quando_quem_abriu_perde_o_papel()
    {
        var relogio = new RelogioFalso(DateTimeOffset.UtcNow);
        var sessoes = new SessoesCliente(relogio);
        var s = sessoes.Abrir(LaboratorioFixture.TenantA, LaboratorioFixture.NumeroA1, WaId, f.AdminA.Usuario)!;
        UsuarioSupervisao? atual = f.AdminA.Usuario;
        Task<UsuarioSupervisao?> Autenticar(string? _, CancellationToken __) => Task.FromResult<UsuarioSupervisao?>(atual);

        Assert.NotNull(await sessoes.ObterValidaAsync(s.Token, Autenticar, default));
        atual = f.AdminA.Usuario with { Papel = PapelSupervisao.Atendente };
        // Dentro do intervalo de revalidação, a sessão segue; depois dele, o papel novo encerra a sessão.
        Assert.NotNull(await sessoes.ObterValidaAsync(s.Token, Autenticar, default));
        relogio.Agora += SessoesCliente.Revalidacao;
        Assert.Null(await sessoes.ObterValidaAsync(s.Token, Autenticar, default));
        Assert.Null(sessoes.Obter(s.Token));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Rotas_do_cliente_exigem_HTTPS()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var token = await AbrirAsync(host, f.AdminA.Chave, LaboratorioFixture.NumeroA1, WaId);

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Cliente(sessao: token, https: false).GetAsync(new Uri("/laboratorio/cliente/mensagens", UriKind.Relative))).StatusCode);
    }

    private static async Task<string> AbrirAsync(HostLaboratorioDeTeste host, string chave, string numero, string waId)
    {
        var r = await host.Cliente(chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero, waId });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    private static Task<HttpResponseMessage> Enviar(HttpClient c, string metodo, string rota)
    {
        var pedido = new HttpRequestMessage(new HttpMethod(metodo), new Uri(rota, UriKind.Relative));
        if (metodo is "POST")
        {
            pedido.Content = JsonContent.Create(new { texto = "oi", numero = LaboratorioFixture.NumeroA1, waId = WaId });
        }

        return c.SendAsync(pedido);
    }
}
