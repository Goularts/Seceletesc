using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Seceletesc.Infraestrutura.WhatsApp;

/// <summary>Evento do webhook da Cloud API, já separado por tipo (plano técnico, seção 4.8).</summary>
public abstract record EventoWhatsApp(string PhoneNumberId, string Wamid, DateTimeOffset Em)
{
    /// <summary>De onde o evento veio no webhook (para registrar recusas e falhas); nulo em testes que leem só os eventos.</summary>
    public OrigemWebhook? Origem { get; init; }
}

/// <summary>Mensagem de texto do cliente.</summary>
public sealed record MensagemTextoWhatsApp(string PhoneNumberId, string Wamid, DateTimeOffset Em, string WaIdCliente, string Texto)
    : EventoWhatsApp(PhoneNumberId, Wamid, Em);

/// <summary>Mensagem do cliente que não é texto (mídia, áudio, localização, reação, interativa...). Só o tipo é guardado.</summary>
public sealed record MensagemNaoTextoWhatsApp(string PhoneNumberId, string Wamid, DateTimeOffset Em, string WaIdCliente, string Tipo)
    : EventoWhatsApp(PhoneNumberId, Wamid, Em);

/// <summary>Status de uma mensagem enviada pelo número (sent, delivered, read, failed).</summary>
public sealed record StatusWhatsApp(string PhoneNumberId, string Wamid, DateTimeOffset Em, string Status, string? ErroCodigo)
    : EventoWhatsApp(PhoneNumberId, Wamid, Em);

/// <summary>Eco de mensagem enviada pelo WhatsApp Business App (coexistência): um humano respondeu pelo celular.</summary>
public sealed record EcoAppWhatsApp(string PhoneNumberId, string Wamid, DateTimeOffset Em, string WaIdCliente, string Tipo, string? Texto)
    : EventoWhatsApp(PhoneNumberId, Wamid, Em);

/// <summary>
/// Verificação do cabeçalho X-Hub-Signature-256: HMAC-SHA256 do corpo BRUTO com o App Secret, comparado em tempo
/// constante. Sem segredo configurado, nada é aceito (falha fechada).
/// </summary>
public static class AssinaturaWebhook
{
    private const string Prefixo = "sha256=";

    public static bool Valida(ReadOnlySpan<byte> corpo, string? cabecalho, string? appSecret)
    {
        if (string.IsNullOrEmpty(appSecret) || cabecalho is null || !cabecalho.StartsWith(Prefixo, StringComparison.Ordinal)
            || cabecalho.Length != Prefixo.Length + 64)
        {
            return false;
        }

        byte[] recebida;
        try
        {
            recebida = Convert.FromHexString(cabecalho.AsSpan(Prefixo.Length));
        }
        catch (FormatException)
        {
            return false;
        }

        var esperada = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpo);
        return CryptographicOperations.FixedTimeEquals(esperada, recebida);
    }

    /// <summary>Para testes e ferramentas: o cabeçalho que a Meta enviaria para este corpo.</summary>
    public static string Calcular(ReadOnlySpan<byte> corpo, string appSecret) =>
        Prefixo + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpo));
}

/// <summary>
/// Chave de idempotência dos registros do webhook (eventos recusados, ocorrências): HMAC-SHA256 com uma chave derivada
/// do App Secret (rótulo próprio, para o segredo não servir a dois propósitos com o mesmo valor). Só o hash é guardado;
/// o material (que pode ter telefone ou texto do cliente) nunca sai daqui.
/// </summary>
public sealed class ChaveIdempotenciaWebhook
{
    private readonly byte[] _chave;

    public ChaveIdempotenciaWebhook(string appSecret)
    {
        ArgumentException.ThrowIfNullOrEmpty(appSecret);
        _chave = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), "seceletesc:idempotencia-webhook:v1"u8);
    }

    public string Calcular(string material) => Convert.ToHexStringLower(HMACSHA256.HashData(_chave, Encoding.UTF8.GetBytes(material)));

    public string Calcular(ReadOnlySpan<byte> material) => Convert.ToHexStringLower(HMACSHA256.HashData(_chave, material));
}

/// <summary>Onde o evento de cliente veio no webhook: campo, entry.id (WABA informada) e chaves de idempotência.</summary>
/// <param name="ChaveRecusa">HMAC da mudança e do tipo: um registro por mudança e tipo quando o número é desconhecido.</param>
/// <param name="ChaveEvento">HMAC do evento: um registro por evento quando ele não entra na conversa.</param>
public sealed record OrigemWebhook(string Campo, string? WabaEntrada, string ChaveRecusa, string ChaveEvento);

/// <summary>Evento operacional da conta (decisão 51): só valores enumerados da Meta, sem texto livre.</summary>
public sealed record OcorrenciaConta(string WabaId, string Campo, string Evento, string? Detalhe, string Chave);

/// <summary>Evento recusado sem empresa: só metadados (plataforma).</summary>
public sealed record RecusaWebhook(string? Campo, string? Tipo, string? Identificador, string Motivo, string Chave);

public sealed record LoteWebhook(IReadOnlyList<EventoWhatsApp> Eventos, IReadOnlyList<OcorrenciaConta> Contas, IReadOnlyList<RecusaWebhook> Recusas)
{
    public int Total => Eventos.Count + Contas.Count + Recusas.Count;
}

/// <summary>
/// Lê o JSON do webhook (objeto whatsapp_business_account). Campos ausentes ou inesperados nunca fazem o leitor lançar
/// por conteúdo do cliente; só JSON inválido gera <see cref="JsonException"/>.
/// Assinados: "messages" (mensagens e status) e "smb_message_echoes" (coexistência). Da conta (M2, decisão 51):
/// "account_update", "phone_number_quality_update" e "account_alerts". Qualquer outro campo, ou mudança sem os dados
/// mínimos, vira recusa (registrada só com metadados na plataforma).
/// </summary>
public static class LeitorWebhookWhatsApp
{
    public const int TamanhoMaximoTexto = 4096 * 4;

    public static readonly IReadOnlySet<string> CamposDaConta = new HashSet<string>(StringComparer.Ordinal) { "account_update", "phone_number_quality_update", "account_alerts" };

    /// <summary>Evento com identificador fora do formato é descartado (revisão da F4, S6).</summary>
    private static bool WaIdValido(string? v) => v is { Length: >= 6 and <= 20 } && v.All(char.IsAsciiDigit);

    private static bool WamidValido(string? v) => v is { Length: > 0 and <= 128 } && v.All(ch => ch is > ' ' and < (char)127);

    /// <summary>Identificador da Meta (número, WABA) no formato aceito pelo banco.</summary>
    private static string? Identificador(string? v) => v is { Length: > 0 and <= 64 } && v.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-') ? v : null;

    private static string? CampoSeguro(string? v) => v is { Length: > 0 and <= 60 } && v.All(ch => ch is (>= 'a' and <= 'z') or '_') ? v : null;

    /// <summary>Valor enumerado da Meta (A-Z, 0-9, _). Texto livre não passa.</summary>
    private static string? Enumerado(string? v) => v is { Length: > 0 and <= 60 } && v.All(ch => ch is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_') ? v : null;

    /// <summary>Texto sem caracteres que o banco recusa (NUL) nem de controle, exceto quebras de linha e tabulação.</summary>
    private static string? Limpo(string? v) => v is null ? null : new string(v.Where(ch => !char.IsControl(ch) || ch is '\n' or '\r' or '\t').ToArray());

    /// <summary>Só os eventos de cliente (testes e ferramentas).</summary>
    public static IReadOnlyList<EventoWhatsApp> Ler(string json) => LerLote(json, null).Eventos;

    /// <param name="chaves">Sem chave (testes), os eventos saem sem origem e nada além deles é produzido.</param>
    public static LoteWebhook LerLote(string json, ChaveIdempotenciaWebhook? chaves)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var eventos = new List<EventoWhatsApp>();
        var contas = new List<OcorrenciaConta>();
        var recusas = new List<RecusaWebhook>();
        var lote = new LoteWebhook(eventos, contas, recusas);
        if (Texto(doc.RootElement, "object") != "whatsapp_business_account" || !Lista(doc.RootElement, "entry", out var entradas))
        {
            if (chaves is not null)
            {
                recusas.Add(new RecusaWebhook(null, null, null, "campo_nao_suportado", chaves.Calcular("objeto|" + json)));
            }

            return lote;
        }

        foreach (var entrada in entradas)
        {
            if (!Lista(entrada, "changes", out var mudancas))
            {
                continue;
            }

            var waba = Identificador(Texto(entrada, "id"));

            // A chave de idempotência inclui a entrada (entry.id e entry.time): o mesmo conteúdo de outra WABA, ou o mesmo
            // evento em outro momento, é outro registro; o reenvio da mesma entrega pela Meta continua idempotente (REG-022).
            var contexto = "entrada|" + (Texto(entrada, "id") ?? "") + "|" + (Prop(entrada, "time", out var instante) ? instante.GetRawText() : "") + "|";
            foreach (var mudanca in mudancas)
            {
                var bruto = contexto + mudanca.GetRawText();
                var campo = Texto(mudanca, "field");
                var valor = Prop(mudanca, "value", out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
                if (campo is "messages" or "smb_message_echoes")
                {
                    if (valor.ValueKind != JsonValueKind.Object || !Prop(valor, "metadata", out var meta) || Texto(meta, "phone_number_id") is not { } numero)
                    {
                        Recusar(chaves, recusas, campo, null, waba, "carga_invalida", bruto);
                        continue;
                    }

                    var inicio = eventos.Count;
                    if (campo == "messages")
                    {
                        LerMensagens(valor, numero, eventos);
                        LerStatus(valor, numero, eventos);
                    }
                    else
                    {
                        LerEcos(valor, numero, eventos);
                    }

                    if (chaves is not null)
                    {
                        for (var i = inicio; i < eventos.Count; i++)
                        {
                            var e = eventos[i];
                            var tipo = TipoDoEvento(e);
                            eventos[i] = e with
                            {
                                Origem = new OrigemWebhook(campo, waba, chaves.Calcular("mudanca|" + tipo + "|" + bruto),
                                    chaves.Calcular("evento|" + campo + "|" + tipo + "|" + e.Wamid + "|" + (e is StatusWhatsApp s ? s.Status : ""))),
                            };
                        }
                    }
                }
                else if (campo is not null && CamposDaConta.Contains(campo))
                {
                    if (LerConta(campo, valor) is not { } conta || waba is null)
                    {
                        Recusar(chaves, recusas, campo, null, waba, "carga_invalida", bruto);
                    }
                    else if (chaves is not null)
                    {
                        contas.Add(new OcorrenciaConta(waba, campo, conta.Evento, conta.Detalhe, chaves.Calcular("conta|" + bruto)));
                    }
                }
                else
                {
                    Recusar(chaves, recusas, CampoSeguro(campo), null, waba, "campo_nao_suportado", bruto);
                }
            }
        }

        return lote;
    }

    /// <summary>Tipo do evento para os registros (enumerado simples).</summary>
    public static string TipoDoEvento(EventoWhatsApp e) => e switch
    {
        MensagemTextoWhatsApp or MensagemNaoTextoWhatsApp => "mensagem",
        StatusWhatsApp => "status",
        EcoAppWhatsApp => "eco",
        _ => "desconhecido",
    };

    private static void Recusar(ChaveIdempotenciaWebhook? chaves, List<RecusaWebhook> recusas, string? campo, string? tipo, string? identificador, string motivo, string bruto)
    {
        if (chaves is not null)
        {
            recusas.Add(new RecusaWebhook(CampoSeguro(campo), tipo, identificador, motivo, chaves.Calcular("recusa|" + motivo + "|" + bruto)));
        }
    }

    /// <summary>
    /// Evento e detalhe enumerados de cada campo da conta. Descrição, nome, telefone e qualquer texto livre são ignorados.
    /// account_update: event e o estado de banimento ou o tipo de violação; phone_number_quality_update: event e o limite
    /// atual; account_alerts: tipo e severidade do alerta.
    /// </summary>
    private static (string Evento, string? Detalhe)? LerConta(string campo, JsonElement valor)
    {
        if (valor.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? evento, detalhe;
        switch (campo)
        {
            case "account_update":
                evento = Enumerado(Texto(valor, "event"));
                detalhe = Prop(valor, "ban_info", out var ban) ? Enumerado(Texto(ban, "waba_ban_state")) : null;
                detalhe ??= Prop(valor, "violation_info", out var violacao) ? Enumerado(Texto(violacao, "violation_type")) : null;
                break;
            case "phone_number_quality_update":
                evento = Enumerado(Texto(valor, "event"));
                detalhe = Enumerado(Texto(valor, "current_limit"));
                break;
            default:
                evento = Enumerado(Texto(valor, "alert_type"));
                detalhe = Enumerado(Texto(valor, "alert_severity"));
                break;
        }

        return evento is null ? null : (evento, detalhe);
    }

    private static void LerMensagens(JsonElement valor, string numero, List<EventoWhatsApp> eventos)
    {
        if (!Lista(valor, "messages", out var mensagens))
        {
            return;
        }

        foreach (var m in mensagens)
        {
            if (Texto(m, "id") is not { } wamid || !WamidValido(wamid) || Texto(m, "from") is not { } de || !WaIdValido(de) || Instante(m) is not { } em)
            {
                continue;
            }

            var tipo = Texto(m, "type") ?? "desconhecido";
            if (tipo == "text" && Prop(m, "text", out var t) && Limpo(Texto(t, "body")) is { Length: > 0 and <= TamanhoMaximoTexto } corpo)
            {
                eventos.Add(new MensagemTextoWhatsApp(numero, wamid, em, de, corpo));
            }
            else
            {
                eventos.Add(new MensagemNaoTextoWhatsApp(numero, wamid, em, de, tipo));
            }
        }
    }

    private static void LerStatus(JsonElement valor, string numero, List<EventoWhatsApp> eventos)
    {
        if (!Lista(valor, "statuses", out var status))
        {
            return;
        }

        foreach (var s in status)
        {
            if (Texto(s, "id") is not { } wamid || !WamidValido(wamid) || Texto(s, "status") is not ("sent" or "delivered" or "read" or "failed" or "deleted") || Instante(s) is not { } em)
            {
                continue;
            }

            string? erro = null;
            if (Lista(s, "errors", out var erros))
            {
                foreach (var e in erros)
                {
                    erro = Prop(e, "code", out var codigo) ? codigo.ToString() : null;
                    break;
                }
            }

            eventos.Add(new StatusWhatsApp(numero, wamid, em, Texto(s, "status")!, erro is { Length: <= 20 } ? erro : null));
        }
    }

    private static void LerEcos(JsonElement valor, string numero, List<EventoWhatsApp> eventos)
    {
        if (!Lista(valor, "message_echoes", out var ecos))
        {
            return;
        }

        foreach (var m in ecos)
        {
            // No eco, "to" é o cliente; "from" é o próprio número da empresa.
            if (Texto(m, "id") is not { } wamid || !WamidValido(wamid) || Texto(m, "to") is not { } para || !WaIdValido(para) || Instante(m) is not { } em)
            {
                continue;
            }

            var tipo = Texto(m, "type") ?? "desconhecido";
            var texto = tipo == "text" && Prop(m, "text", out var t) ? Limpo(Texto(t, "body")) : null;
            eventos.Add(new EcoAppWhatsApp(numero, wamid, em, para, tipo, texto is { Length: <= TamanhoMaximoTexto } ? texto : null));
        }
    }

    /// <summary>Propriedade de um objeto JSON; falso (sem lançar) se o elemento não é objeto (revisão final da M2, S-B1).</summary>
    private static bool Prop(JsonElement e, string nome, out JsonElement valor)
    {
        valor = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out valor);
    }

    /// <summary>
    /// Texto de uma propriedade, ou nulo. Escape inválido em UTF-16 (surrogate isolado, como "\ud800") faz o .NET lançar
    /// ao decodificar: o valor é tratado como ilegível (nulo), sem derrubar o lote (REG-023).
    /// </summary>
    private static string? Texto(JsonElement e, string nome)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nome, out var v) || v.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return v.GetString();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool Lista(JsonElement e, string nome, out JsonElement.ArrayEnumerator itens)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Array)
        {
            itens = v.EnumerateArray();
            return true;
        }

        itens = default;
        return false;
    }

    private static DateTimeOffset? Instante(JsonElement e) =>
        long.TryParse(Texto(e, "timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s is > 0 and < 32503680000
            ? DateTimeOffset.FromUnixTimeSeconds(s)
            : null;
}
