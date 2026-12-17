using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Seceletesc.Dominio.Comum;

namespace Seceletesc.Dominio.Assuntos;

/// <summary>
/// Agrupamento contextual determinístico (QA Lote 05, QA-23, MEL-084; decisão 81 b). Sem IA: o mesmo texto dá sempre a
/// mesma chave, com ou sem o Ollama. Agrupar é só apresentação: nada é mesclado, renomeado nem alterado.
/// <para>Técnica, nesta ordem (versão <see cref="Versao"/>):</para>
/// <list type="number">
/// <item>normalização (minúsculas, sem acento) e retirada só dos sufixos artificiais comprovados nos testes: o prefixo
/// "Teste e2e:", números com 10 ou mais dígitos e um último token de 8 letras impronunciável (q sem u, w, y ou k, ou
/// 4 consoantes seguidas);</item>
/// <item>palavras: plural reduzido ao singular por regras do português, palavras vazias e genéricas descartadas;</item>
/// <item>dicionário versionado: sinônimos e abreviações viram um conceito canônico; palavra fora do dicionário com
/// distância de edição 1 de um termo de 6 letras ou mais é tratada como erro de digitação desse termo (similaridade
/// lexical documentada);</item>
/// <item>implicações (sábado e feriado implicam horário) e qualificadores preservados (B12, T4, HbA1c, COVID-19...);</item>
/// <item>palavra desconhecida continua na chave como ela mesma: nome próprio e termo específico separam grupos, nunca
/// juntam (revisão preventiva do lote 05, guardião C2).</item>
/// </list>
/// A chave é o conjunto ordenado dos conceitos. Chaves com conceitos incompatíveis (por exemplo, retorno de solicitação
/// e resultado de exame) nunca se juntam, nem por ajuste humano.
/// </summary>
public static partial class AgrupadorAssuntos
{
    public const string Versao = "agrupamento-v1";

    private const int TimeoutMs = 200;

    /// <summary>Palavras sem conteúdo para o assunto.</summary>
    private static readonly HashSet<string> Vazias = new(StringComparer.Ordinal)
    {
        "a", "o", "as", "os", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "no", "na", "nos", "nas", "em",
        "ao", "aos", "a", "e", "ou", "para", "pra", "pro", "por", "pelo", "pela", "com", "sem", "sobre", "que", "qual",
        "quais", "como", "se", "me", "minha", "meu", "meus", "minhas", "seu", "sua", "voces", "voce", "vcs", "vc", "eu",
        "gostaria", "queria", "quero", "saber", "informar", "informe", "pode", "podem", "poderia", "favor", "ola", "oi",
        "bom", "boa", "dia", "tarde", "noite", "obrigado", "obrigada", "tem", "ter", "ha", "esta", "estao", "e", "sao",
        "ser", "fica", "ficam", "ficar", "vai", "vao", "la", "aqui", "ai", "isso", "esse", "essa", "este", "esta", "ja",
        "ainda", "quando", "quanto", "so", "mais", "muito", "tudo", "todo", "toda", "todos", "todas", "algum", "alguma", "nao", "sim",
        "atendimento", "atende", "atendem", "atender", "informacao", "duvida", "assunto", "geral", "sobre", "teste",
        "uma", "solicitacao", "pedido",
    };

    /// <summary>Sinônimos e abreviações → conceito canônico (dicionário versionado; mudou, muda <see cref="Versao"/>).</summary>
    private static readonly Dictionary<string, string> Sinonimos = new(StringComparer.Ordinal)
    {
        // horário de funcionamento
        ["horario"] = "horario", ["hora"] = "horario", ["hr"] = "horario", ["hrs"] = "horario", ["funcionamento"] = "horario",
        ["expediente"] = "horario", ["abre"] = "horario", ["abrem"] = "horario", ["aberto"] = "horario", ["aberta"] = "horario",
        ["fecha"] = "horario", ["fecham"] = "horario", ["fechado"] = "horario", ["funciona"] = "horario", ["funcionam"] = "horario",
        // dias
        ["sabado"] = "sabado", ["sab"] = "sabado", ["domingo"] = "domingo", ["dom"] = "domingo", ["feriado"] = "feriado",
        // prazo
        ["prazo"] = "prazo", ["demora"] = "prazo", ["demorar"] = "prazo", ["demoram"] = "prazo", ["tempo"] = "prazo",
        ["pronto"] = "prazo", ["pronta"] = "prazo",
        // retorno de solicitação
        ["retorno"] = "retorno", ["resposta"] = "retorno", ["retornar"] = "retorno", ["retornam"] = "retorno",
        // resultado de exame (um conceito só: "resultado do exame", "laudo" e "exame" pedem a mesma coisa)
        ["resultado"] = "exame", ["result"] = "exame", ["res"] = "exame", ["laudo"] = "exame",
        ["exame"] = "exame", ["exam"] = "exame",
        // outros conceitos frequentes no atendimento
        ["agendamento"] = "agendamento", ["agendar"] = "agendamento", ["agenda"] = "agendamento", ["marcar"] = "agendamento",
        ["cancelamento"] = "cancelamento", ["cancelar"] = "cancelamento", ["desmarcar"] = "cancelamento",
        ["marcacao"] = "agendamento", ["consulta"] = "consulta", ["convenio"] = "convenio", ["plano"] = "convenio",
        ["endereco"] = "endereco", ["localizacao"] = "endereco", ["onde"] = "endereco",
        ["processo"] = "processo", ["protocolo"] = "processo", ["andamento"] = "andamento", ["status"] = "andamento",
        ["servico"] = "servico", ["preco"] = "preco", ["valor"] = "preco", ["custa"] = "preco", ["custo"] = "preco",
        ["pagamento"] = "pagamento", ["pagar"] = "pagamento", ["documento"] = "documento", ["documentacao"] = "documento",
    };

    /// <summary>Conceito que implica outro (o sábado é uma pergunta de horário).</summary>
    private static readonly Dictionary<string, string> Implica = new(StringComparer.Ordinal)
    {
        ["sabado"] = "horario", ["domingo"] = "horario", ["feriado"] = "horario",
    };

    /// <summary>Qualificadores com dígitos ou siglas que identificam algo específico e nunca são descartados.</summary>
    private static readonly HashSet<string> Qualificadores = new(StringComparer.Ordinal)
    {
        "b12", "t3", "t4", "hba1c", "covid-19", "covid", "h1n1", "tsh", "psa", "hiv", "hpv", "pcr", "rg", "cpf", "cnh",
    };

    /// <summary>Pares que nunca se juntam: o grupo do retorno de uma solicitação não é o do resultado de exame.</summary>
    private static readonly (string, string)[] Incompativeis =
    [
        ("retorno", "exame"), ("sabado", "domingo"), ("preco", "prazo"), ("agendamento", "cancelamento"),
    ];

    /// <summary>Termos usados na similaridade lexical (6 letras ou mais).</summary>
    private static readonly string[] TermosLongos = [.. Sinonimos.Keys.Where(k => k.Length >= 6).Order(StringComparer.Ordinal)];

    /// <summary>Chave canônica: conceitos ordenados e separados por "+"; vazia quando nada é reconhecível.</summary>
    public static string Chave(string texto) => string.Join('+', Conceitos(texto));

    /// <summary>
    /// Chave só com conceitos do dicionário e qualificadores (para mensagens de clientes): palavra desconhecida numa
    /// solicitação não cria grupo novo. Vazia quando a mensagem não tem termo reconhecível (por exemplo, "oi").
    /// </summary>
    public static string ChaveConhecida(string texto) => string.Join('+', Conceitos(texto, soConhecidos: true));

    /// <summary>Conceitos do texto, em ordem alfabética, sem repetição.</summary>
    public static IReadOnlyList<string> Conceitos(string texto) => Conceitos(texto, soConhecidos: false);

    private static IReadOnlyList<string> Conceitos(string texto, bool soConhecidos)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var conceitos = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var palavra in Palavras(SemArtificiais(texto)))
        {
            if (Qualificadores.Contains(palavra))
            {
                conceitos.Add(palavra);
                continue;
            }

            if (palavra.All(char.IsAsciiDigit))
            {
                continue; // número solto não identifica assunto (e números artificiais já saíram)
            }

            var singular = Singular(palavra);
            if (Vazias.Contains(palavra) || Vazias.Contains(singular))
            {
                continue;
            }

            var conceito = Sinonimos.GetValueOrDefault(palavra) ?? Sinonimos.GetValueOrDefault(singular) ?? Parecido(singular);
            if (conceito is not null || !soConhecidos)
            {
                conceitos.Add(conceito ?? singular);
            }
        }

        foreach (var c in conceitos.ToList())
        {
            if (Implica.TryGetValue(c, out var implicado))
            {
                conceitos.Add(implicado);
            }
        }

        return [.. conceitos];
    }

    /// <summary>Duas chaves podem se juntar (por equivalência humana): nenhum par de conceitos incompatíveis entre elas.</summary>
    public static bool Compativeis(string chaveA, string chaveB)
    {
        ArgumentNullException.ThrowIfNull(chaveA);
        ArgumentNullException.ThrowIfNull(chaveB);
        var a = chaveA.Split('+', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var b = chaveB.Split('+', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var todos = a.Union(b).ToHashSet(StringComparer.Ordinal);
        return !Incompativeis.Any(p => todos.Contains(p.Item1) && todos.Contains(p.Item2)
                                      && !(a.Contains(p.Item1) && a.Contains(p.Item2)) && !(b.Contains(p.Item1) && b.Contains(p.Item2)));
    }

    /// <summary>
    /// Título legível de um nome de assunto: sem o prefixo de teste e sem os sufixos artificiais comprovados, com a
    /// primeira letra maiúscula. Só apresentação: o nome original continua no registro e aparece quando há colisão.
    /// </summary>
    public static string Titulo(string nome)
    {
        ArgumentNullException.ThrowIfNull(nome);
        var limpo = SemArtificiais(nome).Trim();
        if (limpo.Length == 0)
        {
            return nome.Trim();
        }

        return char.ToUpper(limpo[0], CultureInfo.GetCultureInfo("pt-BR")) + limpo[1..];
    }

    /// <summary>
    /// Retira só o que os testes comprovadamente acrescentaram (revisão preventiva do lote 05, arquiteto B1): prefixo
    /// "Teste e2e:", números de 10 ou mais dígitos e um último token de 8 letras minúsculas impronunciável.
    /// </summary>
    internal static string SemArtificiais(string texto)
    {
        var t = PrefixoTeste().Replace(texto, string.Empty);
        t = NumeroLongo().Replace(t, " ");
        var m = UltimoToken().Match(t);
        if (m.Success && Impronunciavel(m.Groups[1].Value))
        {
            t = t[..m.Index];
        }

        return Espacos().Replace(t, " ").Trim();
    }

    /// <summary>q sem u, w, y ou k, ou 4 consoantes seguidas: improvável numa palavra do português.</summary>
    internal static bool Impronunciavel(string token)
    {
        if (token.IndexOfAny(['w', 'y', 'k']) >= 0)
        {
            return true;
        }

        for (var i = 0; i < token.Length; i++)
        {
            if (token[i] == 'q' && (i + 1 >= token.Length || token[i + 1] != 'u'))
            {
                return true;
            }
        }

        var seguidas = 0;
        foreach (var c in token)
        {
            seguidas = "aeiou".Contains(c, StringComparison.Ordinal) ? 0 : seguidas + 1;
            if (seguidas >= 4)
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> Palavras(string texto) =>
        Token().Matches(Normalizacao.ParaComparacao(texto)).Select(m => m.Value.Trim('-'));

    /// <summary>Plural regular do português para o singular (regras simples e documentadas).</summary>
    internal static string Singular(string p)
    {
        if (p.Length <= 3 || Qualificadores.Contains(p))
        {
            return p;
        }

        if (p.EndsWith("oes", StringComparison.Ordinal) || p.EndsWith("aes", StringComparison.Ordinal))
        {
            return p[..^3] + "ao";
        }

        if (p.EndsWith("ais", StringComparison.Ordinal))
        {
            return p[..^3] + "al";
        }

        if (p.EndsWith("eis", StringComparison.Ordinal))
        {
            return p[..^3] + "el";
        }

        if (p.EndsWith("res", StringComparison.Ordinal) || p.EndsWith("zes", StringComparison.Ordinal) || p.EndsWith("ses", StringComparison.Ordinal))
        {
            return p[..^2];
        }

        return p.EndsWith('s') ? p[..^1] : p;
    }

    /// <summary>Erro de digitação: distância de edição 1 de um único termo do dicionário com 6 letras ou mais.</summary>
    private static string? Parecido(string palavra)
    {
        if (palavra.Length < 5)
        {
            return null;
        }

        var achados = TermosLongos.Where(t => Math.Abs(t.Length - palavra.Length) <= 1 && DistanciaUm(t, palavra)).Select(t => Sinonimos[t]).Distinct().ToList();
        return achados.Count == 1 ? achados[0] : null;
    }

    private static bool DistanciaUm(string a, string b)
    {
        if (a == b)
        {
            return false;
        }

        if (a.Length == b.Length)
        {
            var diferencas = 0;
            for (var i = 0; i < a.Length && diferencas < 2; i++)
            {
                diferencas += a[i] == b[i] ? 0 : 1;
            }

            return diferencas == 1;
        }

        var (curta, longa) = a.Length < b.Length ? (a, b) : (b, a);
        for (var i = 0; i < longa.Length; i++)
        {
            if (string.Equals(longa.Remove(i, 1), curta, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Texto legível de uma chave (para o grupo sem título de registro).</summary>
    public static string TituloDaChave(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        var sb = new StringBuilder();
        foreach (var c in chave.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(Rotulos.GetValueOrDefault(c, c));
        }

        return sb.Length == 0 ? "Sem assunto reconhecido" : char.ToUpperInvariant(sb[0]) + sb.ToString(1, sb.Length - 1);
    }

    private static readonly Dictionary<string, string> Rotulos = new(StringComparer.Ordinal)
    {
        ["horario"] = "horário", ["sabado"] = "sábado", ["retorno"] = "retorno de solicitação", ["exame"] = "resultado de exame", ["convenio"] = "convênio", ["endereco"] = "endereço", ["servico"] = "serviço", ["preco"] = "preço",
    };

    [GeneratedRegex(@"^\s*teste\s+e2e\s*:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex PrefixoTeste();

    [GeneratedRegex(@"\b\d{10,}\b", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex NumeroLongo();

    [GeneratedRegex(@"\s([a-z]{8})\s*$", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex UltimoToken();

    [GeneratedRegex(@"[a-z0-9]+(?:-[a-z0-9]+)*", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Token();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Espacos();
}
