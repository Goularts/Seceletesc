using System.Net;
using System.Text;
using System.Text.Json;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Laboratorio.Transporte;

/// <summary>
/// Manipulador primário do HttpClient da Graph no laboratório (decisão 55: transporte sem rede). Substitui só a peça
/// que abriria o socket: o <c>GatewayWhatsAppCloud</c> e a trava da credencial continuam os mesmos da produção.
/// Não abre conexão; recusa host diferente de graph.facebook.com e número sem o prefixo "lab-" (sem chegar a
/// "transportar"); devolve o formato de sucesso da Cloud API ou a falha programada (código da Meta, conexão recusada,
/// exceção depois de submeter).
/// </summary>
public sealed class ManipuladorGraphLaboratorio(TransporteLaboratorio transporte, TimeProvider relogio) : HttpMessageHandler
{
    public const string HostGraph = "graph.facebook.com";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = request.RequestUri;
        if (uri is null || !string.Equals(uri.Host, HostGraph, StringComparison.OrdinalIgnoreCase) || request.Method != HttpMethod.Post)
        {
            // Nunca vira chamada de rede: qualquer outro destino é recusado antes de "submeter".
            throw new HttpRequestException("laboratório: destino fora da Graph recusado", null, HttpStatusCode.BadRequest);
        }

        var segmentos = uri.AbsolutePath.Trim('/').Split('/');
        var numero = segmentos.Length == 3 && segmentos[2] == "messages" ? segmentos[1] : null;
        if (!OperacoesPlataforma.IdentificadorDoLaboratorio(numero))
        {
            throw new HttpRequestException("laboratório: número sem o prefixo lab- recusado", null, HttpStatusCode.BadRequest);
        }

        var corpo = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        string? waId;
        string? texto;
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            waId = doc.RootElement.GetProperty("to").GetString();
            texto = doc.RootElement.GetProperty("text").GetProperty("body").GetString();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Resposta(HttpStatusCode.BadRequest, """{"error":{"code":100,"message":"laboratório: corpo inválido"}}""");
        }

        if (string.IsNullOrEmpty(waId) || texto is null)
        {
            return Resposta(HttpStatusCode.BadRequest, """{"error":{"code":100,"message":"laboratório: corpo inválido"}}""");
        }

        var (wamid, falha) = transporte.Entregar(numero!, waId, texto, relogio.GetUtcNow());
        if (falha is not null)
        {
            return falha.Tipo switch
            {
                // Recusa antes de submeter: o gateway classifica como não submetida.
                "conexao-recusada" => throw new HttpRequestException("laboratório: conexão recusada (programada)", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused)),
                // Falha depois de submeter: incerta (nunca repetida, decisão 48).
                "excecao" => throw new HttpRequestException("laboratório: conexão interrompida depois de submeter (programada)"),
                _ => Resposta(falha.CodigoMeta is 130429 or 131056 or 80007 ? (HttpStatusCode)429 : HttpStatusCode.BadRequest,
                    "{\"error\":{\"code\":" + (falha.CodigoMeta ?? 131000).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"message\":\"laboratório: erro programado\"}}"),
            };
        }

        return Resposta(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            messaging_product = "whatsapp",
            contacts = new[] { new { input = waId, wa_id = waId } },
            messages = new[] { new { id = wamid } },
        }));
    }

    private static HttpResponseMessage Resposta(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
