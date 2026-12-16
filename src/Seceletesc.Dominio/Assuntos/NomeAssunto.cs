using System.Globalization;
using Seceletesc.Dominio.Comum;

namespace Seceletesc.Dominio.Assuntos;

/// <summary>
/// Regras do nome de um assunto (QA Lote 01, MEL-012). O nome é texto de humanos que vai à tela, ao catálogo e, quando
/// o assunto está na política, ao contexto do modelo (lista separada por vírgula). A chave do catálogo é a mesma
/// comparação do validador (<see cref="Normalizacao.ParaComparacao"/>): uma fonte só para "é o mesmo assunto".
/// </summary>
public static class NomeAssunto
{
    public const int TamanhoMaximo = 100;

    /// <summary>Chave de comparação e do catálogo.</summary>
    public static string Chave(string nome) => Normalizacao.ParaComparacao(nome ?? throw new ArgumentNullException(nameof(nome)));

    /// <summary>
    /// Motivo de recusa, ou nulo se o nome é aceitável. Sem controle nem formatação invisível (largura zero, direção),
    /// sem vírgula, só caracteres do conjunto que o validador aceita, de 1 a 100 caracteres e com chave não vazia.
    /// Dado protegido é conferido à parte, pelo detector, em quem chama.
    /// </summary>
    public static string? Problema(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            return "assunto vazio";
        }

        var aparado = nome.Trim();
        if (aparado.Length > TamanhoMaximo)
        {
            return $"assunto com mais de {TamanhoMaximo} caracteres";
        }

        foreach (var c in aparado)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return "assunto com caractere invisível ou de controle";
            }
        }

        // A normalização (NFKC) pode alongar o nome ("ﬀ" vira "ff"): o catálogo guarda a chave com até 100 caracteres.
        if (Chave(aparado).Length > TamanhoMaximo)
        {
            return $"assunto com mais de {TamanhoMaximo} caracteres depois de normalizado";
        }

        if (aparado.Contains(',', StringComparison.Ordinal))
        {
            return "assunto não pode ter vírgula";
        }

        if (!Normalizacao.CaracteresPermitidos(aparado, out _))
        {
            return "assunto com caractere não permitido";
        }

        return Chave(aparado).Length == 0 ? "assunto vazio" : null;
    }
}
