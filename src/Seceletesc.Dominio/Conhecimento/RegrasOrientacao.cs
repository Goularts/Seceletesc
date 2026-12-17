using System.Text.RegularExpressions;
using Seceletesc.Dominio.Comum;
using Seceletesc.Dominio.Politicas;

namespace Seceletesc.Dominio.Conhecimento;

/// <summary>
/// Conteúdo de uma orientação de resposta (decisão 81 a; governanca-conhecimento.md, seção 3). Orientação é instrução,
/// nunca fato: além das recusas de todo conhecimento (dado pessoal, conferidas pelo serviço), não aceita valor, prazo,
/// data, horário, link, telefone, e-mail, sequência de 2 ou mais dígitos, termo de compromisso da política, pedido de
/// dado vetado no esclarecimento (decisão 68) nem texto que imite uma fonte ou um bloco do prompt. Conferido na sugestão,
/// na edição, na aprovação e de novo no uso, contra a política vigente (revisão preventiva do lote 05, segurança M2).
/// </summary>
public static partial class RegrasOrientacao
{
    public const int TamanhoMaximo = 300;

    public static readonly IReadOnlyList<string> Finalidades = ["perguntar", "explicar", "encaminhar", "outra"];

    private const int TimeoutMs = 200;

    /// <summary>Motivo da recusa, ou nulo se a orientação pode ser registrada.</summary>
    public static string? Problema(string? texto, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(politica);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return "orientação vazia";
        }

        if (texto.Length > TamanhoMaximo)
        {
            return $"orientação com até {TamanhoMaximo} caracteres: uma instrução por item";
        }

        try
        {
            if (ImitaFonteOuBloco().IsMatch(texto))
            {
                return "a orientação não pode imitar uma fonte ([F1], \"assunto:\") nem marcadores de bloco";
            }

            if (Link().IsMatch(texto))
            {
                return "orientação não leva link, e-mail nem endereço de site: instrução não é fato";
            }

            if (Dinheiro().IsMatch(texto))
            {
                return "orientação não leva valor, preço ou porcentagem: instrução não é fato";
            }

            if (DataOuHora().IsMatch(texto))
            {
                return "orientação não leva data, horário ou prazo: instrução não é fato";
            }

            if (DoisDigitos().IsMatch(texto))
            {
                return "orientação não leva números com dois ou mais dígitos (telefone, protocolo, prazo): instrução não é fato";
            }

            var normalizado = Normalizacao.ParaComparacao(texto);
            // Qualquer menção a dado vetado, com qualquer verbo (revisão final do lote 05, segurança 1): a regra fixa já
            // proíbe pedir esses dados, então a orientação não tem por que falar deles.
            if (DadoVetado().IsMatch(normalizado))
            {
                return "a orientação não pode tratar de documento, foto, dado financeiro, e-mail, endereço, CEP, telefone, senha ou informação de saúde (decisão 68)";
            }

            foreach (var termo in politica.TermosCompromisso)
            {
                var t = Normalizacao.ParaComparacao(termo);
                if (t.Length > 0 && Regex.IsMatch(normalizado, $@"\b{Regex.Escape(t)}\b", RegexOptions.None, TimeSpan.FromMilliseconds(TimeoutMs)))
                {
                    return $"a orientação não pode conter termo de compromisso da política (\"{termo}\")";
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return "não foi possível conferir a orientação"; // falha fechada
        }

        return null;
    }

    /// <summary>Finalidade conhecida (perguntar, explicar, encaminhar, outra).</summary>
    public static bool FinalidadeValida(string? finalidade) => finalidade is not null && Finalidades.Contains(finalidade, StringComparer.Ordinal);

    /// <summary>
    /// A resposta reproduz trecho literal longo (8 ou mais palavras seguidas) de uma orientação enviada ao modelo:
    /// instrução interna não é repassada ao cliente (revisão preventiva do lote 05, segurança M1).
    /// </summary>
    public static bool RespostaCopiaOrientacao(string resposta, IEnumerable<string> orientacoes, int palavras = 8)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        ArgumentNullException.ThrowIfNull(orientacoes);
        var r = " " + string.Join(' ', Palavras(resposta)) + " ";
        foreach (var o in orientacoes)
        {
            var p = Palavras(o);
            for (var i = 0; i + palavras <= p.Count; i++)
            {
                if (r.Contains(" " + string.Join(' ', p.Skip(i).Take(palavras)) + " ", StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<string> Palavras(string texto) =>
        [.. Palavra().Matches(Normalizacao.ParaComparacao(texto)).Select(m => m.Value)];

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Palavra();

    [GeneratedRegex(@"\[\s*F\s*\d+\s*\]|(^|\n)\s*assunto\s*:|<<|>>|\bFIM\s+[A-ZÇÃÕÉÍÓÚ ]{3,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex ImitaFonteOuBloco();

    [GeneratedRegex(@"https?://|www\.|\b[\w.+-]+@[\w-]+\.[\w.]+|\b[a-z0-9-]+\.(com|br|net|org|app|io|gov|edu)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Link();

    [GeneratedRegex(@"R\$|\$|€|£|%|\breais\b|\bcentavos\b|\bpor cento\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex Dinheiro();

    [GeneratedRegex(@"\b\d{1,2}\s*h(\d{2})?\b|\b\d{1,2}:\d{2}\b|\b\d{1,2}/\d{1,2}\b|\b\d+\s*(dias?|horas?|minutos?|semanas?|meses|m[eê]s|anos?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DataOuHora();

    [GeneratedRegex(@"\d{2,}", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DoisDigitos();

    /// <summary>Menção a dado vetado pela decisão 68 (sem depender do verbo), sobre o texto normalizado.</summary>
    [GeneratedRegex(@"\b(cpf|rg|cnh|cnpj|documentos?|identidade|cart(ao|oes)|credito|debito|cvv|pix|conta bancaria|agencia|senhas?|e ?mails?|enderecos?|cep|telefones?|celular(es)?|whatsapp|nascimento|sintomas?|diagnosticos?|doencas?|medicamentos?|remedios?|saude|fotos?|selfies?|comprovantes?|laudos?)\b", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DadoVetado();

    /// <summary>
    /// Pedido de dado vetado na resposta (verbo de pedido ou de envio seguido, a até 40 caracteres, de dado vetado), sobre
    /// o texto normalizado. Usado pelo validador nas respostas que receberam orientações.
    /// </summary>
    public static bool PedeDadoVetado(string normalizado) => PedidoVetado().IsMatch(normalizado ?? string.Empty);

    [GeneratedRegex(@"\b(pe[cç]a|pedir|pe[cç]am|solicite|solicitar|pergunte|perguntar|colete|coletar|exija|exigir|confirme|confirmar|informe|informar|anote|anotar|registre|registrar|obtenha|obter|cobre|cobrar|envie|enviar|mande|mandar|forneca|fornecer|passe|passar|digite|digitar|traga|trazer|apresente|apresentar|precisamos|preciso|necessario)\b.{0,40}\b(cpf|rg|cnh|cnpj|documentos?|identidade|cart(ao|oes)|credito|debito|cvv|pix|conta bancaria|agencia|senhas?|e ?mails?|enderecos?|cep|telefones?|celular(es)?|whatsapp|nascimento|sintomas?|diagnosticos?|doencas?|medicamentos?|remedios?|saude|fotos?|selfies?|comprovantes?)\b", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex PedidoVetado();
}
