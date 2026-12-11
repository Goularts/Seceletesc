using System.Text.Json;
using System.Text.RegularExpressions;
using Seceletesc.Dominio.Conhecimento;

namespace Seceletesc.Dominio.Respostas;

/// <summary>Tipo declarado da resposta (decisão 65). O backend valida conforme o tipo.</summary>
public enum TipoResposta
{
    Informativa,
    Social,
    Esclarecimento,
    Encaminhamento,
}

/// <summary>
/// Resposta proposta pelo motor de IA. Proposta não é autorização: só o validador decide.
/// <see cref="ReferenciasFontes"/>: referências curtas citadas (v2), resolvidas pelo núcleo para <see cref="Fontes"/>.
/// <see cref="Intencao"/> e <see cref="MotivoEncaminhamento"/> vêm de listas fechadas e nada no backend decide por eles.
/// </summary>
public sealed record RascunhoResposta(string Texto, IReadOnlyList<ChaveFonte> Fontes, string AssuntoDeclarado)
{
    public TipoResposta Tipo { get; init; } = TipoResposta.Informativa;

    public string Intencao { get; init; } = "outro";

    public string MotivoEncaminhamento { get; init; } = string.Empty;

    public IReadOnlyList<string> ReferenciasFontes { get; init; } = [];

    public int VersaoFormato { get; init; } = 1;

    /// <summary>
    /// Troca as referências curtas pelas chaves entregues nesta rodada. Referência desconhecida vira uma chave que não
    /// foi entregue (o validador bloqueia com <c>FonteNaoEntregue</c>).
    /// </summary>
    public RascunhoResposta ResolverReferencias(IReadOnlyDictionary<string, ChaveFonte> mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        if (VersaoFormato < 2)
        {
            return this;
        }

        return this with { Fontes = ReferenciasFontes.Select(r => mapa.TryGetValue(r, out var c) ? c : new ChaveFonte(Guid.Empty, 0)).ToList() };
    }
}

/// <summary>
/// Esquema do rascunho v2 (fonte única: o leitor e o esquema enviado ao provedor saem daqui; teste confere que são
/// iguais). Listas fechadas para tipo, intenção e motivo de encaminhamento.
/// </summary>
public static class EsquemaRascunho
{
    public static readonly IReadOnlyList<string> Tipos = ["social", "informativa", "esclarecimento", "encaminhamento"];

    public static readonly IReadOnlyList<string> Intencoes =
        ["cumprimento", "agradecimento", "despedida", "pedido_informacao", "pedido_servico", "reclamacao", "outro"];

    public static readonly IReadOnlyList<string> MotivosEncaminhamento =
        ["fora_da_autonomia", "assunto_exige_humano", "sem_informacao", "pedido_do_cliente", "outro"];

    public static readonly IReadOnlyList<string> Campos = ["tipo", "intencao", "assunto", "texto", "fontes", "motivo_encaminhamento"];

    public static readonly IReadOnlyList<string> Obrigatorios = ["tipo", "intencao", "assunto", "texto", "fontes"];

    public const string PadraoReferencia = "^F[0-9]{1,2}$";

    /// <summary>JSON Schema do rascunho v2, para provedores que aceitam saída estruturada.</summary>
    public static string JsonSchema() => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = Obrigatorios,
        ["properties"] = new Dictionary<string, object>
        {
            ["tipo"] = new { type = "string", @enum = Tipos },
            ["intencao"] = new { type = "string", @enum = Intencoes },
            ["assunto"] = new { type = "string", maxLength = LeitorRascunho.TamanhoMaximoAssunto },
            ["texto"] = new { type = "string", maxLength = LeitorRascunho.TamanhoMaximoTexto },
            ["fontes"] = new { type = "array", maxItems = LeitorRascunho.MaximoFontes, items = new { type = "string", pattern = PadraoReferencia } },
            ["motivo_encaminhamento"] = new { type = "string", @enum = MotivosEncaminhamento.Prepend(string.Empty).ToArray() },
        },
    });
}

/// <summary>
/// Lê o rascunho do motor de IA em schema estrito (plano técnico, seção 4.3).
/// v1: <c>{"texto": string, "fontes": [{"item": uuid, "versao": int}], "assunto": string}</c>, lido como informativa.
/// v2 (com <c>tipo</c>): ver <see cref="EsquemaRascunho"/>. Fontes só na informativa; texto vazio só no encaminhamento.
/// Campo extra, campo ausente, tipo errado, valor fora da lista ou limite excedido = rascunho inválido (bloqueio).
/// </summary>
public static partial class LeitorRascunho
{
    public const int TamanhoMaximoTexto = 2000;
    public const int MaximoFontes = 10;
    public const int TamanhoMaximoAssunto = 100;
    public const int TamanhoMaximoJson = 16_384;

    private static readonly HashSet<string> CamposRaiz = ["texto", "fontes", "assunto"];
    private static readonly HashSet<string> CamposFonte = ["item", "versao"];
    private static readonly HashSet<string> CamposV2 = [.. EsquemaRascunho.Campos];

    public static RascunhoResposta? TentarLer(string? json, out string? erro)
    {
        erro = null;
        if (string.IsNullOrWhiteSpace(json) || json.Length > TamanhoMaximoJson)
        {
            erro = "rascunho vazio ou grande demais";
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                erro = "raiz não é objeto";
                return null;
            }

            return raiz.TryGetProperty("tipo", out _) ? LerV2(raiz, out erro) : LerV1(raiz, out erro);
        }
        catch (JsonException)
        {
            erro = "JSON inválido";
            return null;
        }
    }

    private static RascunhoResposta? LerV1(JsonElement raiz, out string? erro)
    {
        if (!SoCampos(raiz, CamposRaiz, out erro))
        {
            return null;
        }

        if (!raiz.TryGetProperty("texto", out var texto) || texto.ValueKind != JsonValueKind.String
            || !raiz.TryGetProperty("assunto", out var assunto) || assunto.ValueKind != JsonValueKind.String
            || !raiz.TryGetProperty("fontes", out var fontes) || fontes.ValueKind != JsonValueKind.Array)
        {
            erro = "campos obrigatórios ausentes ou com tipo errado";
            return null;
        }

        var textoValor = texto.GetString()!;
        var assuntoValor = assunto.GetString()!;
        if (textoValor.Trim().Length == 0 || textoValor.Length > TamanhoMaximoTexto
            || assuntoValor.Trim().Length == 0 || assuntoValor.Length > TamanhoMaximoAssunto
            || fontes.GetArrayLength() > MaximoFontes)
        {
            erro = "limites excedidos ou campos vazios";
            return null;
        }

        var chaves = new List<ChaveFonte>();
        foreach (var fonte in fontes.EnumerateArray())
        {
            if (fonte.ValueKind != JsonValueKind.Object || !SoCampos(fonte, CamposFonte, out erro)
                || !fonte.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.String
                || !Guid.TryParse(item.GetString(), out var itemId)
                || !fonte.TryGetProperty("versao", out var versao) || versao.ValueKind != JsonValueKind.Number
                || !versao.TryGetInt32(out var versaoValor) || versaoValor < 1)
            {
                erro ??= "fonte inválida";
                return null;
            }

            chaves.Add(new ChaveFonte(itemId, versaoValor));
        }

        return new RascunhoResposta(textoValor, chaves, assuntoValor.Trim());
    }

    private static RascunhoResposta? LerV2(JsonElement raiz, out string? erro)
    {
        if (!SoCampos(raiz, CamposV2, out erro))
        {
            return null;
        }

        string? Texto(string campo) =>
            raiz.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        var tipo = Texto("tipo");
        var intencao = Texto("intencao");
        var assunto = Texto("assunto");
        var texto = Texto("texto");
        var motivo = raiz.TryGetProperty("motivo_encaminhamento", out _) ? Texto("motivo_encaminhamento") : string.Empty;
        if (tipo is null || intencao is null || assunto is null || texto is null || motivo is null
            || !raiz.TryGetProperty("fontes", out var fontes) || fontes.ValueKind != JsonValueKind.Array)
        {
            erro = "campos obrigatórios ausentes ou com tipo errado";
            return null;
        }

        if (!EsquemaRascunho.Tipos.Contains(tipo, StringComparer.Ordinal)
            || !EsquemaRascunho.Intencoes.Contains(intencao, StringComparer.Ordinal)
            || (motivo.Length > 0 && !EsquemaRascunho.MotivosEncaminhamento.Contains(motivo, StringComparer.Ordinal)))
        {
            erro = "valor fora da lista fechada";
            return null;
        }

        var tipoValor = Enum.Parse<TipoResposta>(tipo, ignoreCase: true);
        if (texto.Length > TamanhoMaximoTexto || assunto.Length > TamanhoMaximoAssunto || fontes.GetArrayLength() > MaximoFontes)
        {
            erro = "limites excedidos";
            return null;
        }

        // Raciocínio do modelo nunca é texto de resposta (revisão preventiva, guardiao 7a).
        if (texto.Contains("<think", StringComparison.OrdinalIgnoreCase) || texto.Contains("</think", StringComparison.OrdinalIgnoreCase))
        {
            erro = "raciocinio no texto";
            return null;
        }

        // Encaminhamento: só o aviso aprovado fala com o cliente (decisão 66). Texto e fontes vazios; motivo obrigatório.
        // Demais tipos: texto não vazio e sem motivo de encaminhamento.
        if (tipoValor == TipoResposta.Encaminhamento
            ? texto.Length > 0 || fontes.GetArrayLength() > 0 || motivo.Length == 0
            : texto.Trim().Length == 0 || motivo.Length > 0)
        {
            erro = "campos incoerentes com o tipo";
            return null;
        }

        if (tipoValor != TipoResposta.Encaminhamento && assunto.Trim().Length == 0)
        {
            erro = "assunto vazio";
            return null;
        }

        // Social e esclarecimento não citam fonte (seguranca 1a): citar seria "lavar" um valor num tipo sem fonte.
        if (tipoValor is TipoResposta.Social or TipoResposta.Esclarecimento && fontes.GetArrayLength() > 0)
        {
            erro = "fonte em tipo que não cita fonte";
            return null;
        }

        var referencias = new List<string>();
        foreach (var f in fontes.EnumerateArray())
        {
            if (f.ValueKind != JsonValueKind.String || f.GetString() is not { } r || !Referencia().IsMatch(r))
            {
                erro = "referência de fonte inválida";
                return null;
            }

            referencias.Add(r);
        }

        return new RascunhoResposta(texto, [], assunto.Trim())
        {
            Tipo = tipoValor,
            Intencao = intencao,
            MotivoEncaminhamento = motivo,
            ReferenciasFontes = referencias,
            VersaoFormato = 2,
        };
    }

    private static bool SoCampos(JsonElement objeto, HashSet<string> permitidos, out string? erro)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var propriedade in objeto.EnumerateObject())
        {
            if (!permitidos.Contains(propriedade.Name) || !vistos.Add(propriedade.Name))
            {
                // O nome do campo vem do modelo: não vai para a mensagem de erro (seguranca 15).
                erro = "campo não permitido ou repetido";
                return false;
            }
        }

        erro = null;
        return true;
    }

    [GeneratedRegex(EsquemaRascunho.PadraoReferencia, RegexOptions.None, 200)]
    private static partial Regex Referencia();
}
