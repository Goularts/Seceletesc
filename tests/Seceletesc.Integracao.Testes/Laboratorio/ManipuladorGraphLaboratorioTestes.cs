using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Integracao.Testes.WhatsApp;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Transporte sem rede do laboratório (decisão 55): o manipulador primário da Graph. Sozinho (recusas antes de
/// transportar, formato de sucesso, falhas programadas) e atrás do <see cref="GatewayWhatsAppCloud"/> real, para provar
/// que a classificação da M2 (decisão 48) é a da produção.
/// </summary>
public sealed class ManipuladorGraphLaboratorioTestes
{
    private const string Numero = "lab-a1a1a1a1";
    private const string WaId = "55000123456";

    private readonly TransporteLaboratorio _transporte = new(null);

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("https://graph.facebook.com.evil.invalid/v27.0/lab-a1a1a1a1/messages")]
    [InlineData("https://api.whatsapp.com/v27.0/lab-a1a1a1a1/messages")]
    [InlineData("https://127.0.0.1/v27.0/lab-a1a1a1a1/messages")]
    [InlineData("http://graph.facebook.co/v27.0/lab-a1a1a1a1/messages")]
    public async Task Host_diferente_da_Graph_lanca_sem_transportar(string url)
    {
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => Enviar(url, Corpo()));

        Assert.Equal(HttpStatusCode.BadRequest, e.StatusCode);
        Assert.Equal(0, _transporte.EnviosTransportados);
        Assert.Empty(_transporte.Caixa(Numero, WaId, DateTimeOffset.MinValue));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("https://graph.facebook.com/v27.0/123456789012345/messages")]
    [InlineData("https://graph.facebook.com/v27.0/demo-abcd1234/messages")]
    [InlineData("https://graph.facebook.com/v27.0/lab-XYZ/messages")]
    [InlineData("https://graph.facebook.com/v27.0/lab-a1a1a1a1/outra")]
    [InlineData("https://graph.facebook.com/v27.0/x/lab-a1a1a1a1/messages")]
    public async Task Numero_sem_o_prefixo_lab_lanca_sem_transportar(string url)
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => Enviar(url, Corpo()));

        Assert.Equal(0, _transporte.EnviosTransportados);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Metodo_diferente_de_POST_lanca()
    {
        using var invoker = new HttpMessageInvoker(new ManipuladorGraphLaboratorio(_transporte, TimeProvider.System));
        using var pedido = new HttpRequestMessage(HttpMethod.Get, Url());

        await Assert.ThrowsAsync<HttpRequestException>(() => invoker.SendAsync(pedido, default));
        Assert.Equal(0, _transporte.EnviosTransportados);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Sucesso_devolve_o_formato_da_Cloud_API_e_poe_a_mensagem_na_caixa()
    {
        using var r = await Enviar(Url(), Corpo("Atendemos das 8h às 18h."));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("whatsapp", json.GetProperty("messaging_product").GetString());
        Assert.Equal(WaId, json.GetProperty("contacts")[0].GetProperty("wa_id").GetString());
        var wamid = json.GetProperty("messages")[0].GetProperty("id").GetString();
        Assert.StartsWith("wamid.lab.saida.", wamid, StringComparison.Ordinal);

        var item = Assert.Single(_transporte.Caixa(Numero, WaId, DateTimeOffset.MinValue));
        Assert.Equal((wamid, "empresa", "Atendemos das 8h às 18h.", "aceita"), (item.Id, item.Direcao, item.Texto, item.Status));
        Assert.True(_transporte.StatusPendentes.TryRead(out var status));
        Assert.Equal((wamid, false), (status!.Wamid, status.Falhar));
        // Outra caixa (outro waId, outro número) não recebe nada.
        Assert.Empty(_transporte.Caixa(Numero, "55000999999", DateTimeOffset.MinValue));
        Assert.Empty(_transporte.Caixa("lab-a2a2a2a2", WaId, DateTimeOffset.MinValue));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("{}")]
    [InlineData("{\"to\":\"55000123456\"}")]
    [InlineData("não é json")]
    public async Task Corpo_invalido_devolve_erro_da_Meta_sem_transportar(string corpo)
    {
        using var r = await Enviar(Url(), corpo);

        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal(0, _transporte.EnviosTransportados);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData(130429, 429)]
    [InlineData(131056, 429)]
    [InlineData(80007, 429)]
    [InlineData(131000, 400)]
    [InlineData(131049, 400)]
    public async Task Falha_programada_com_codigo_da_Meta_devolve_o_codigo_e_nao_entrega(int codigo, int status)
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("codigo-meta", codigo, 1));

        using var r = await Enviar(Url(), Corpo());

        Assert.Equal(status, (int)r.StatusCode);
        Assert.Equal(codigo, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetInt32());
        Assert.Empty(_transporte.Caixa(Numero, WaId, DateTimeOffset.MinValue));
        // Consumida: o envio seguinte sai normalmente.
        using var depois = await Enviar(Url(), Corpo());
        Assert.Equal(HttpStatusCode.OK, depois.StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Falha_programada_vale_so_para_o_numero_programado_e_pela_quantidade()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("codigo-meta", 131000, 2));

        Assert.Equal(HttpStatusCode.OK, (await Enviar("https://graph.facebook.com/v27.0/lab-a2a2a2a2/messages", Corpo())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(Url(), Corpo())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Enviar(Url(), Corpo())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Enviar(Url(), Corpo())).StatusCode);
    }

    // ------------------------------------------------------------------ atrás do gateway real

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Gateway_real_com_o_manipulador_envia_e_o_wamid_e_o_da_caixa()
    {
        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Enviada, r.Situacao);
        Assert.Equal(Assert.Single(_transporte.Caixa(Numero, WaId, DateTimeOffset.MinValue)).Id, r.Wamid);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Conexao_recusada_programada_vira_NaoEnviada()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("conexao-recusada", null, 1));

        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.NaoEnviada, r.Situacao);
        Assert.Null(r.Wamid);
        Assert.Empty(_transporte.Caixa(Numero, WaId, DateTimeOffset.MinValue));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Excecao_depois_de_submeter_vira_Incerta_sem_wamid()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("excecao", null, 1));

        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Incerta, r.Situacao);
        Assert.Null(r.Wamid);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Codigo_130429_vira_incerta_com_pausa_do_numero()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("codigo-meta", 130429, 1));

        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Incerta, r.Situacao);
        Assert.Equal(130429, r.CodigoErro);
        Assert.Equal(new PausaEnvio(EscopoPausa.Numero, TipoPausa.Limite), r.Pausa);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Rejeicao_documentada_vira_FalhaDefinitiva()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("codigo-meta", 131049, 1));

        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.FalhaDefinitiva, r.Situacao);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Falha_de_entrega_devolve_wamid_e_enfileira_status_failed()
    {
        _transporte.ProgramarFalha(Numero, new FalhaProgramada("falha-entrega", null, 1));

        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Enviada, r.Situacao);
        Assert.NotNull(r.Wamid);
        Assert.True(_transporte.StatusPendentes.TryRead(out var status));
        Assert.Equal((r.Wamid, Numero, WaId, true), (status!.Wamid, status.Numero, status.WaId, status.Falhar));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Numero_sem_lab_atras_do_gateway_fica_incerto_e_nada_e_transportado()
    {
        // A recusa do manipulador é uma exceção sem socket: o gateway, conservador, não a trata como "não submetida"
        // (decisão 48). No laboratório isso só acontece se a trava do banco (números lab-) falhar.
        var r = await Gateway().EnviarTextoAsync(Guid.NewGuid(), "123456789012345", WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Incerta, r.Situacao);
        Assert.Equal(0, _transporte.EnviosTransportados);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Interruptor_geral_desligado_nao_chega_ao_manipulador()
    {
        var gateway = new GatewayWhatsAppCloud(new HttpClient(new ManipuladorGraphLaboratorio(_transporte, TimeProvider.System)),
            new OpcoesWhatsApp { EnvioHabilitado = false }, CredenciaisDeTeste.Fixa(Credencial()));

        var r = await gateway.EnviarTextoAsync(Guid.NewGuid(), Numero, WaId, "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.FalhaDefinitiva, r.Situacao);
        Assert.Equal(0, _transporte.EnviosTransportados);
    }

    private static CredencialEnvio Credencial() => new("lab-a0a0a0a0", "lab-token-ficticio-0123456789abcdef0123456789abcdef");

    private GatewayWhatsAppCloud Gateway() =>
        new(new HttpClient(new ManipuladorGraphLaboratorio(_transporte, TimeProvider.System)), new OpcoesWhatsApp { EnvioHabilitado = true }, CredenciaisDeTeste.Fixa(Credencial()));

    private static string Url() => "https://graph.facebook.com/v27.0/" + Numero + "/messages";

    private static string Corpo(string texto = "Olá") =>
        JsonSerializer.Serialize(new { messaging_product = "whatsapp", recipient_type = "individual", to = WaId, type = "text", text = new { preview_url = false, body = texto } });

    private async Task<HttpResponseMessage> Enviar(string url, string corpo)
    {
        using var invoker = new HttpMessageInvoker(new ManipuladorGraphLaboratorio(_transporte, TimeProvider.System));
        using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json") };
        return await invoker.SendAsync(pedido, default);
    }
}
