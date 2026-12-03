using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Seceletesc.Aplicacao.Envio;

namespace Seceletesc.Infraestrutura.WhatsApp;

/// <summary>Configuração da integração com a Cloud API. Nada aqui vai para o Git (user-secrets ou variáveis de ambiente).</summary>
public sealed class OpcoesWhatsApp
{
    /// <summary>
    /// Interruptor geral, desligado por padrão: sem autorização do Victor, nada sai para a Meta (decisões 31 e 34). Mesmo
    /// ligado, cada número precisa da autorização operacional e do envio habilitado por um operador (decisão 34c).
    /// </summary>
    public bool EnvioHabilitado { get; set; }

    /// <summary>Liga o trabalhador da fila da IA. Até a F5, o motor é indisponível: tudo vai para supervisão.</summary>
    public bool ProcessamentoHabilitado { get; set; }

    /// <summary>App Secret do app da plataforma (um só para todos os clientes): confere a assinatura dos webhooks.</summary>
    public string? AppSecret { get; set; }

    public string? TokenVerificacao { get; set; }

    /// <summary>
    /// Chave (base64, 32 bytes) que cifra as credenciais de cada empresa no banco. Sem ela, nenhuma credencial é lida e o
    /// envio não é registrado. As credenciais (business tokens) ficam no banco, cifradas, uma por WABA.
    /// </summary>
    public string? ChaveCredenciais { get; set; }

    /// <summary>Versão da Graph API. Os exemplos atuais da documentação usam a v27.0; reconfirmar antes da M3.</summary>
    public string VersaoGraph { get; set; } = "v27.0";
}

/// <summary>
/// Gateway real (plano técnico, seções 4.4 e 4.13): único componente que chama a Meta para enviar. Só envia texto
/// simples, sem prévia de link, sem botões, listas ou templates (invariantes 1 e 24). Sai pelo número em que o cliente
/// escreveu, com a credencial da empresa dona desse número, e só se o banco confirmar as três etapas do número e que a
/// mensagem não é anterior ao marco de reativação. A chamada HTTP acontece dentro da transação que leu e travou a
/// credencial (decisão 47: sem janela entre a validação operacional e o envio).
/// Classificação conservadora (decisão 48): só é "não enviada" o que comprovadamente não foi submetido; qualquer
/// resposta de erro da Meta segue ClassificacaoErroMeta, e falha depois de iniciar a chamada é incerta (nunca repetida).
/// </summary>
public sealed class GatewayWhatsAppCloud(HttpClient http, OpcoesWhatsApp opcoes, ExecutarComCredencial<ResultadoEnvio> comCredencial) : IGatewayWhatsApp
{
    public async Task<ResultadoEnvio> EnviarTextoAsync(Guid tenantId, string? numeroOrigem, string waIdDestino, string texto, DateTimeOffset criadaEm, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(comCredencial);
        if (!opcoes.EnvioHabilitado || string.IsNullOrEmpty(numeroOrigem))
        {
            // Definitiva: a mensagem é cancelada e a supervisão é acionada; nada sai sem configuração completa.
            return new ResultadoEnvio(SituacaoEnvio.FalhaDefinitiva, null, "envio desabilitado ou conversa sem número de origem");
        }

        var submetida = false;
        ResultadoEnvio? obtido = null;
        try
        {
            return await comCredencial(tenantId, numeroOrigem, criadaEm, async (leitura, t) =>
            {
                // Número de outra empresa, sem autorização, com envio desligado, conta desconectada, credencial revogada ou
                // mensagem anterior ao marco: nada é submetido. A situação mudou depois da validação; a mensagem volta e é
                // revalidada (lá o motivo certo decide cancelar, sinalizar ou transferir).
                if (!leitura.NumeroLiberado)
                {
                    return new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "número sem envio liberado no momento do envio");
                }

                if (leitura.Credencial is not { } credencial)
                {
                    return new ResultadoEnvio(SituacaoEnvio.FalhaDefinitiva, null, "credencial do número não decifra com a chave configurada");
                }

                using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri("https://graph.facebook.com/" + opcoes.VersaoGraph + "/" + Uri.EscapeDataString(numeroOrigem) + "/messages"))
                {
                    Content = JsonContent.Create(new
                    {
                        messaging_product = "whatsapp",
                        recipient_type = "individual",
                        to = waIdDestino,
                        type = "text",
                        text = new { preview_url = false, body = texto },
                    }),
                };
                pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", credencial.Token);

                // Sem reaproveitar conexão (revisão final da M2, S-M1): o HttpClient repete sozinho um pedido que falha numa
                // conexão reaproveitada do pool, sem olhar o método; o POST poderia sair duas vezes, ou uma falha de
                // reconexão seria lida como "não submetida". Com conexão nova a cada envio e HTTP/1.1 exato, não há
                // repetição automática, e conexão não estabelecida prova que nada saiu.
                pedido.Version = System.Net.HttpVersion.Version11;
                pedido.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
                pedido.Headers.ConnectionClose = true;

                HttpResponseMessage resposta;
                submetida = true;
                try
                {
                    resposta = await http.SendAsync(pedido, t).ConfigureAwait(false);
                }
                catch (HttpRequestException e) when (e.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound or SocketError.NetworkUnreachable })
                {
                    // Conexão não estabelecida: nenhum byte do pedido saiu.
                    return new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "sem conexão com a Meta");
                }
                catch (HttpRequestException)
                {
                    return new ResultadoEnvio(SituacaoEnvio.Incerta, null, "falha de rede durante o envio");
                }

                using (resposta)
                {
                    if (resposta.IsSuccessStatusCode)
                    {
                        obtido = await WamidAsync(resposta, t).ConfigureAwait(false) is { } wamid
                            ? new ResultadoEnvio(SituacaoEnvio.Enviada, wamid, null)
                            : new ResultadoEnvio(SituacaoEnvio.Incerta, null, "resposta sem identificador da mensagem");
                        return obtido;
                    }

                    return ClassificacaoErroMeta.Classificar((int)resposta.StatusCode, await CodigoErroAsync(resposta, t).ConfigureAwait(false));
                }
            }, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Antes do HTTP: com certeza não saiu. Depois de iniciar o HTTP (inclusive no commit): incerta.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Envio já confirmado pela Meta (wamid) não vira incerto por falha no fim da transação que só travava.
            if (obtido is { Situacao: SituacaoEnvio.Enviada })
            {
                return obtido;
            }

            return submetida
                ? new ResultadoEnvio(SituacaoEnvio.Incerta, null, "falha depois de iniciar a chamada à Meta")
                : new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "falha ao ler a credencial do número");
        }
    }

    /// <summary>Só o código numérico de error.code; a mensagem de erro não é lida.</summary>
    private static async Task<int?> CodigoErroAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            await using var corpo = await resposta.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(corpo, cancellationToken: ct).ConfigureAwait(false);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.Object
                   && e.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var codigo)
                ? codigo
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<string?> WamidAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            await using var corpo = await resposta.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(corpo, cancellationToken: ct).ConfigureAwait(false);
            return doc.RootElement.TryGetProperty("messages", out var m) && m.ValueKind == JsonValueKind.Array && m.GetArrayLength() > 0
                   && m[0].TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
