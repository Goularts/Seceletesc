using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Laboratorio.Simulador;

/// <summary>
/// Entrada simulada pelo caminho real: o servidor monta o lote no formato da Cloud API, assina com o App Secret do
/// laboratório (que nunca sai do processo) e posta no próprio /whatsapp/webhook em loopback. Assinatura, limite de taxa,
/// leitor, idempotência, marco de reativação e fila são os mesmos da produção.
/// </summary>
public sealed class EntradaSimulada(IHttpClientFactory fabrica, OpcoesWhatsApp opcoes, TransporteLaboratorio transporte, TimeProvider relogio)
{
    public const string ClienteHttp = "entrada-laboratorio";
    public const int TamanhoMaximoTexto = 1000;

    private long _sequencia;

    /// <summary>Endereço interno do próprio servidor (o primeiro endereço de escuta, sempre loopback).</summary>
    public Uri? Base { get; set; }

    public async Task<(int Status, string Wamid)> EnviarTextoAsync(NumeroLaboratorio numero, string waId, string texto, string origem, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(numero);
        var wamid = "wamid.lab." + origem + "." + Interlocked.Increment(ref _sequencia).ToString(CultureInfo.InvariantCulture) + "." + Guid.NewGuid().ToString("N")[..8];
        var agora = relogio.GetUtcNow();
        var corpo = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = numero.Waba,
                    changes = new[]
                    {
                        new
                        {
                            field = "messages",
                            value = new
                            {
                                messaging_product = "whatsapp",
                                metadata = new { phone_number_id = numero.Numero },
                                contacts = new[] { new { wa_id = waId, profile = new { name = "Cliente simulado" } } },
                                messages = new[]
                                {
                                    new { from = waId, id = wamid, timestamp = agora.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), type = "text", text = new { body = texto } },
                                },
                            },
                        },
                    },
                },
            },
        });
        transporte.RegistrarDoCliente(numero.Numero, waId, wamid, texto, agora);
        return (await PostarAsync(corpo, ct).ConfigureAwait(false), wamid);
    }

    /// <summary>Status de entrega (sent, delivered, read, failed) de uma mensagem que saiu pelo transporte do laboratório.</summary>
    public Task<int> EnviarStatusAsync(string waba, string numero, string waId, string wamid, string status, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        object item = status == "failed"
            ? new { id = wamid, status, timestamp = agora, recipient_id = waId, errors = new[] { new { code = 131026, title = "laboratório: falha de entrega programada" } } }
            : new { id = wamid, status, timestamp = agora, recipient_id = waId };
        var corpo = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[]
            {
                new
                {
                    id = waba,
                    changes = new[] { new { field = "messages", value = new { messaging_product = "whatsapp", metadata = new { phone_number_id = numero }, statuses = new[] { item } } } },
                },
            },
        });
        return PostarAsync(corpo, ct);
    }

    private async Task<int> PostarAsync(string corpo, CancellationToken ct)
    {
        var baseUri = Base ?? throw new InvalidOperationException("Servidor do laboratório ainda sem endereço de escuta.");
        var bytes = Encoding.UTF8.GetBytes(corpo);
        var assinatura = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(opcoes.AppSecret!), bytes));
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "/whatsapp/webhook")) { Content = new ByteArrayContent(bytes) };
        pedido.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        pedido.Headers.Add("X-Hub-Signature-256", assinatura);
        using var resposta = await fabrica.CreateClient(ClienteHttp).SendAsync(pedido, ct).ConfigureAwait(false);
        return (int)resposta.StatusCode;
    }
}
