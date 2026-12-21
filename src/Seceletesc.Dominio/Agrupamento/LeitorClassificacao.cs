using System.Text.Json;
using System.Text.RegularExpressions;
using Seceletesc.Dominio.Comum;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.DadosProtegidos;

namespace Seceletesc.Dominio.Agrupamento;

/// <summary>Classificação lida e aceita pelo backend. Proposta do modelo, sem autoridade sobre nada.</summary>
/// <param name="EhPedido">Falso = cordialidade ou mensagem sem pedido: não entra em grupo.</param>
/// <param name="GrupoReferencia">Referência de um grupo oferecido (G1...), já conferida; nula = grupo provisório.</param>
/// <param name="Rotulo">Intenção em forma canônica curta (só quando não cita grupo).</param>
/// <param name="ChaveRotulo">Rótulo normalizado para comparação no backend.</param>
/// <param name="Assunto">Nome do assunto do catálogo, conferido contra a lista entregue; nulo se não houver.</param>
/// <param name="DoProprioCliente">A resposta depende de dados do próprio cliente: grupo só da conversa.</param>
public sealed record ClassificacaoLida(
    bool EhPedido, string? GrupoReferencia, string? Rotulo, string? ChaveRotulo, string? Descricao, string? Assunto, bool DoProprioCliente);

/// <summary>
/// Esquema e leitura estrita da classificação (QA Lote 04, QA-20). Fonte única: o esquema enviado ao provedor sai daqui.
/// O rótulo é obrigatório e recusado se trouxer dado protegido, telefone, link, e-mail, porcentagem, moeda, número de 2 ou
/// mais dígitos, quebra de linha ou caracteres fora da lista (a classificação falha, sem grupo). A descrição é opcional:
/// se não passar na mesma regra, é descartada. O grupo citado precisa estar entre os oferecidos e não pode ser mais
/// genérico que o rótulo do próprio modelo; assunto fora do catálogo é descartado (revisão preventiva, seguranca 3;
/// validação com o Ollama).
/// </summary>
public static partial class LeitorClassificacao
{
    public const int MaximoRotulo = 80;
    public const int MaximoPalavrasRotulo = 10;
    public const int MaximoDescricao = 200;

    public static string Esquema() => """
        {"type":"object","additionalProperties":false,
         "required":["pedido","grupo","rotulo","descricao","assunto","do_proprio_cliente"],
         "properties":{
          "pedido":{"type":"boolean"},
          "grupo":{"type":"string"},
          "rotulo":{"type":"string"},
          "descricao":{"type":"string"},
          "assunto":{"type":"string"},
          "do_proprio_cliente":{"type":"boolean"}}}
        """;

    private static readonly string[] Campos = ["pedido", "grupo", "rotulo", "descricao", "assunto", "do_proprio_cliente"];

    /// <summary>Lê o JSON bruto do modelo. Devolve o motivo da recusa (código curto) ou a classificação aceita.</summary>
    public static (ClassificacaoLida? Lida, string? Recusa) Ler(string? bruto, ContextoClassificacao contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (string.IsNullOrWhiteSpace(bruto) || bruto.Length > 4096)
        {
            return (null, "formato");
        }

        JsonElement raiz;
        try
        {
            using var doc = JsonDocument.Parse(bruto, new JsonDocumentOptions { MaxDepth = 4 });
            raiz = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, "formato");
        }

        if (raiz.ValueKind != JsonValueKind.Object || raiz.EnumerateObject().Count() != Campos.Length
            || Campos.Any(c => !raiz.TryGetProperty(c, out _))
            || raiz.GetProperty("pedido").ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || raiz.GetProperty("do_proprio_cliente").ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || Campos.Skip(1).Take(4).Any(c => raiz.GetProperty(c).ValueKind != JsonValueKind.String))
        {
            return (null, "formato");
        }

        var pedido = raiz.GetProperty("pedido").GetBoolean();
        var proprio = raiz.GetProperty("do_proprio_cliente").GetBoolean();
        var grupo = raiz.GetProperty("grupo").GetString()!.Trim();
        var rotulo = raiz.GetProperty("rotulo").GetString()!.Trim();
        var descricao = raiz.GetProperty("descricao").GetString()!.Trim();
        var assunto = raiz.GetProperty("assunto").GetString()!.Trim();

        if (!pedido)
        {
            return (new ClassificacaoLida(false, null, null, null, null, null, false), null);
        }

        // Assunto só do catálogo entregue (comparação como no uso); fora dele, descartado.
        var assuntoAceito = assunto.Length == 0 ? null
            : contexto.Assuntos.FirstOrDefault(a => Normalizacao.ParaComparacao(a) == Normalizacao.ParaComparacao(assunto));

        // A descrição é opcional: se não passar na mesma leitura estrita, é descartada (nunca exibida nem gravada) e a
        // classificação segue pelo rótulo, que continua obrigatório e estrito (validação com o Ollama: o modelo às
        // vezes escreve a descrição em outro idioma).
        if (descricao.Length > 0 && ProblemaTexto(descricao, MaximoDescricao, int.MaxValue) is not null)
        {
            descricao = string.Empty;
        }

        // O rótulo do próprio modelo é sempre exigido e lido, mesmo quando ele cita um grupo.
        if (ProblemaTexto(rotulo, MaximoRotulo, MaximoPalavrasRotulo) is { } r)
        {
            return (null, "rotulo_" + r);
        }

        // Grupo citado: só referência oferecida nesta chamada, e nunca para um pedido que depende do próprio cliente.
        // Trava determinística contra juntar o que é diferente (QA-20, validação com o Ollama): se o rótulo do modelo
        // traz palavra significativa que o rótulo do grupo não tem (especialidade, exame, convênio...), a citação é
        // ignorada e a solicitação segue como rótulo próprio. Separar a mais é corrigível pelo humano; juntar a mais, não.
        if (grupo.Length > 0 && !proprio)
        {
            var oferecido = contexto.Grupos.FirstOrDefault(g => g.Referencia == grupo);
            if (oferecido is null)
            {
                return (null, "grupo_nao_oferecido");
            }

            if (!PalavrasAlemDoGrupo(rotulo, oferecido.Rotulo))
            {
                return (new ClassificacaoLida(true, grupo, rotulo, Chave(rotulo), descricao.Length > 0 ? descricao : null, assuntoAceito, false), null);
            }
        }

        return (new ClassificacaoLida(true, null, rotulo, Chave(rotulo), descricao.Length > 0 ? descricao : null, assuntoAceito, proprio), null);
    }

    /// <summary>Chave de comparação do rótulo provisório (o backend junta pela forma canônica, sem enviar rótulos ao modelo).</summary>
    public static string Chave(string rotulo) =>
        Pontuacao().Replace(Normalizacao.ParaComparacao(rotulo), " ").Trim() is var k && k.Length > 0 ? Espacos().Replace(k, " ") : k;

    private static readonly HashSet<string> PalavrasVazias = new(StringComparer.Ordinal)
    {
        "a", "o", "as", "os", "ao", "aos", "de", "do", "da", "dos", "das", "e", "em", "no", "na", "nos", "nas",
        "para", "por", "pelo", "pela", "com", "sem", "um", "uma", "sobre", "ou",
    };

    /// <summary>Verdadeiro se o rótulo tem palavra significativa (fora as vazias) ausente do rótulo do grupo.</summary>
    public static bool PalavrasAlemDoGrupo(string rotulo, string rotuloGrupo)
    {
        ArgumentNullException.ThrowIfNull(rotulo);
        ArgumentNullException.ThrowIfNull(rotuloGrupo);
        var doGrupo = Chave(rotuloGrupo).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return Chave(rotulo).Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(p => !PalavrasVazias.Contains(p) && !doGrupo.Contains(p));
    }

    /// <summary>Regra de texto aceito em rótulo ou descrição; também vale para o rótulo escrito por humano.</summary>
    public static string? ProblemaTexto(string texto, int maximo, int maximoPalavras)
    {
        ArgumentNullException.ThrowIfNull(texto);
        try
        {
            return Problema(texto, maximo, maximoPalavras);
        }
        catch (RegexMatchTimeoutException)
        {
            return "tempo_esgotado"; // falha fechada: na dúvida, o texto não é aceito (revisão final, seguranca 5)
        }
    }

    private static string? Problema(string texto, int maximo, int maximoPalavras)
    {
        if (texto.Length == 0)
        {
            return "vazio";
        }

        if (texto.Length > maximo || texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > maximoPalavras)
        {
            return "longo";
        }

        if (texto.Contains('\n', StringComparison.Ordinal) || texto.Contains('\r', StringComparison.Ordinal)
            || !Normalizacao.CaracteresPermitidos(texto, out _))
        {
            return "caracteres";
        }

        if (DetectorDadosProtegidos.Mascarar(texto).Ocorrencias.Count > 0)
        {
            return "dado_protegido";
        }

        if (Link().IsMatch(texto) || texto.IndexOfAny(['@', '%', '$', '€', '£']) >= 0 || Digitos().IsMatch(texto)
            || Normalizacao.ParaComparacao(texto).Length == 0)
        {
            return "conteudo";
        }

        return null;
    }

    [GeneratedRegex(@"https?:|www\.|\b[a-z0-9-]+\.(com|br|net|org|io|app|me)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    private static partial Regex Link();

    [GeneratedRegex(@"\d{2,}", RegexOptions.CultureInvariant, 200)]
    private static partial Regex Digitos();

    [GeneratedRegex(@"[^\p{L}\p{N} ]+", RegexOptions.CultureInvariant, 200)]
    private static partial Regex Pontuacao();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 200)]
    private static partial Regex Espacos();
}
