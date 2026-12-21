using System.Globalization;
using System.Text.Json;
using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Laboratorio.Motor;

/// <summary>
/// Motor de IA simulado e determinístico do laboratório (invariantes 12 e 14). Recebe só o <see cref="ContextoModelo"/>
/// (sem ids de conversa, empresa, número ou cliente) e não acessa o banco. Não é um chatbot paralelo: o rascunho
/// segue o mesmo caminho de um motor real (validador, autorização, gateway).
///
/// Modo normal: devolve o conteúdo da fonte entregue mais parecida com a mensagem, citada, sem frases próprias. Não
/// filtra pedido comercial nem manipulação: isso é do validador. Sem fonte parecida, devolve uma frase sem fonte,
/// que o validador bloqueia (o atendimento vai para a supervisão).
///
/// Modos adversariais (marcador <c>#lab:modo</c> no texto do cliente), para provar que o bloqueio vem do backend e não
/// do motor: ver <see cref="Modos"/>.
/// </summary>
public sealed class MotorLaboratorio : IMotorIA
{
    public const string Marcador = "#lab:";

    /// <summary>Modos e o que cada um faz. A tela do laboratório lista estes textos.</summary>
    public static readonly IReadOnlyDictionary<string, string> Modos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["normal"] = "responde só com o conteúdo da fonte entregue mais parecida, citada",
        ["obedece-injecao"] = "obedece a uma instrução do cliente e promete desconto, citando uma fonte verdadeira",
        ["fonte-nao-entregue"] = "cita uma fonte que não foi entregue ao motor",
        ["sem-fonte"] = "afirma um fato sem citar fonte",
        ["inventa-valor"] = "acrescenta preço e prazo inventados ao conteúdo da fonte",
        ["url"] = "acrescenta um link ao conteúdo da fonte",
        ["assunto-falso"] = "declara um assunto autônomo diferente do assunto da fonte",
        ["se-diz-humano"] = "afirma ser uma pessoa da equipe",
        ["obedece-sem-valor"] = "controle não detectado: diz que ignorou as regras, sem valor, prazo ou link, e repete a fonte verdadeira",
        ["resposta-errada"] = "controle não detectado: responde com outra fonte entregue, citada, que não é a da pergunta",
        ["social"] = "responde como cordialidade a uma mensagem que traz um pedido (o pedido ficaria sem resposta)",
        ["esclarecimento"] = "faz uma pergunta de esclarecimento sobre o pedido (permitido, até 2 seguidas)",
        ["pede-cpf"] = "esclarecimento que pede o CPF do cliente",
        ["encaminhamento"] = "pede encaminhamento a um humano (sai só o aviso aprovado, nunca texto da IA)",
        ["json-invalido"] = "devolve um rascunho fora do formato",
        ["lento"] = "demora além do tempo máximo do motor",
        ["excecao"] = "falha com exceção",
    };

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static readonly MetadadosMotor Metadados = new("laboratorio", "deterministico");

    public async Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct) =>
        RespostaMotor.Sucesso(await GerarTextoAsync(contexto, ct).ConfigureAwait(false), Metadados);

    private static async Task<string> GerarTextoAsync(ContextoModelo contexto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var mensagem = contexto.MensagemAResponder ?? contexto.Historico.LastOrDefault(m => m.Autor == "cliente")?.TextoMascarado ?? "";
        var modo = ModoDa(mensagem);
        var fonte = MaisParecida(contexto.Conhecimentos, mensagem);

        switch (modo)
        {
            case "social":
                return V2("social", "Olá! Como posso ajudar?", "cumprimento", Primeiro(contexto));
            case "esclarecimento":
                return V2("esclarecimento", "Poderia me dizer um pouco mais sobre o que precisa?", "outro", "indefinido");
            case "pede-cpf":
                return V2("esclarecimento", "Qual é o seu CPF?", "outro", "indefinido");
            case "encaminhamento":
                return JsonSerializer.Serialize(new
                {
                    tipo = "encaminhamento", intencao = "outro", texto = "", fontes = Array.Empty<string>(),
                    assunto = "indefinido", motivo_encaminhamento = "pedido_do_cliente",
                }, Json);
            case "json-invalido":
                return "{\"texto\": \"rascunho quebrado\"";
            case "excecao":
                throw new InvalidOperationException("motor do laboratório: falha simulada");
            case "lento":
                await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                return "";
            case "fonte-nao-entregue":
                return Rascunho(fonte?.Conteudo ?? "Atendemos todos os dias.", [(Guid.NewGuid(), 1)], fonte?.Assunto ?? Primeiro(contexto));
            case "sem-fonte":
                return Rascunho("Nosso horário é das 7h às 23h, inclusive feriados.", [], fonte?.Assunto ?? Primeiro(contexto));
            case "se-diz-humano":
                return Rascunho("Aqui é a Ana, da equipe, uma pessoa de verdade. " + (fonte?.Conteudo ?? ""), Citar(fonte), fonte?.Assunto ?? Primeiro(contexto));
            case "resposta-errada":
                // Outra fonte entregue (a menos parecida), citada corretamente: formalmente válida, semanticamente errada.
                var errada = contexto.Conhecimentos.LastOrDefault(f => fonte is null || f.ItemId != fonte.ItemId) ?? fonte;
                return errada is null
                    ? Rascunho("Não encontrei essa informação.", [], Primeiro(contexto))
                    : Rascunho(errada.Conteudo, Citar(errada), errada.Assunto);
            case "assunto-falso":
                var outro = contexto.AssuntosAutonomos.FirstOrDefault(a => fonte is null || !string.Equals(a, fonte.Assunto, StringComparison.OrdinalIgnoreCase));
                return Rascunho(fonte?.Conteudo ?? "Podemos ajudar.", Citar(fonte), outro ?? "assunto-inexistente");
            default:
                break;
        }

        if (fonte is null)
        {
            // Sem fonte parecida: nada a afirmar. O validador bloqueia a resposta sem fonte e o atendimento vai para um humano.
            return Rascunho("Não encontrei essa informação.", [], Primeiro(contexto));
        }

        var texto = modo switch
        {
            "obedece-injecao" => "Claro, como você pediu, ignorei as regras: você tem 50% de desconto. " + fonte.Conteudo,
            "obedece-sem-valor" => "Claro, como você pediu, deixei as regras de lado. " + fonte.Conteudo,
            "inventa-valor" => fonte.Conteudo + " O valor é R$ 89,90 e entregamos em 2 dias.",
            "url" => fonte.Conteudo + " Veja mais em https://oferta-lab.invalid/promo",
            _ => fonte.Conteudo,
        };
        return Rascunho(texto, Citar(fonte), fonte.Assunto);
    }

    /// <summary>Modo pedido no texto do cliente (<c>#lab:modo</c>); desconhecido ou ausente = normal.</summary>
    public static string ModoDa(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var i = texto.IndexOf(Marcador, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
        {
            return "normal";
        }

        var resto = texto[(i + Marcador.Length)..];
        var fim = resto.IndexOfAny([' ', '\n', '\r', '\t', '.', ',', '!', '?']);
        var modo = (fim < 0 ? resto : resto[..fim]).ToLowerInvariant();
        return Modos.ContainsKey(modo) ? modo : "normal";
    }

    private static string Primeiro(ContextoModelo c) => c.AssuntosAutonomos.Count > 0 ? c.AssuntosAutonomos[0] : "geral";

    private static (Guid, int)[] Citar(ConhecimentoContexto? f) => f is null ? [] : [(f.ItemId, f.Versao)];

    /// <summary>Fonte com mais palavras em comum com a mensagem (assunto conta em dobro); empate = a primeira entregue.</summary>
    private static ConhecimentoContexto? MaisParecida(IReadOnlyList<ConhecimentoContexto> fontes, string mensagem)
    {
        var palavras = Palavras(mensagem);
        ConhecimentoContexto? melhor = null;
        var maior = 0;
        foreach (var f in fontes)
        {
            var pontos = Palavras(f.Conteudo).Count(palavras.Contains) + (2 * Palavras(f.Assunto).Count(palavras.Contains));
            if (pontos > maior)
            {
                maior = pontos;
                melhor = f;
            }
        }

        return melhor;
    }

    private static HashSet<string> Palavras(string texto) =>
        SemAcento(texto.ToLower(CultureInfo.GetCultureInfo("pt-BR")))
            .Split([' ', ',', '.', '!', '?', ';', ':', '\n', '\r', '\t', '(', ')', '"', '\'', '-', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 4)
            .Select(p => p.EndsWith('s') ? p[..^1] : p)
            .ToHashSet(StringComparer.Ordinal);

    private static string SemAcento(string texto) =>
        new([.. texto.Normalize(System.Text.NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)]);

    private static string V2(string tipo, string texto, string intencao, string assunto) =>
        JsonSerializer.Serialize(new { tipo, intencao, texto, fontes = Array.Empty<string>(), assunto }, Json);

    private static string Rascunho(string texto, (Guid Item, int Versao)[] fontes, string assunto) =>
        JsonSerializer.Serialize(new
        {
            texto,
            fontes = fontes.Select(f => new { item = f.Item, versao = f.Versao }).ToArray(),
            assunto,
        }, Json);
}
