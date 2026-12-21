using System.Text.RegularExpressions;

namespace Seceletesc.Arquitetura.Testes;

/// <summary>
/// Orientação de resposta não é fonte (decisão 81 a; revisão preventiva do lote 05, arquiteto A1). Toda consulta em
/// <c>src/</c> que lê <c>itens_conhecimento</c> precisa tratar a natureza (fato ou orientação) no mesmo texto SQL, ou
/// estar na lista de exceções justificadas abaixo. Consulta nova sem o filtro quebra o CI.
/// </summary>
public sealed partial class NaturezaConhecimentoTestes
{
    /// <summary>Trechos aceitos sem "natureza": operação por id já restrita antes pela natureza ou escrita sem leitura de conteúdo.</summary>
    private static readonly string[] Excecoes =
    [
        // Trava FOR UPDATE do item, depois da conferência de visibilidade com a natureza exigida (LerItemComTravaAsync).
        "select 1 from itens_conhecimento where id = @id for update",
        // Atualização de status pelo id já conferido (AtualizarItemAsync).
        "update itens_conhecimento set status",
        // Inserções: a natureza vem do padrão da coluna ('fato') ou é informada.
        "insert into itens_conhecimento",
    ];

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Toda_leitura_de_itens_de_conhecimento_trata_a_natureza()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "Seceletesc.slnx")))
        {
            raiz = raiz.Parent;
        }

        Assert.NotNull(raiz);
        var faltas = new List<string>();
        foreach (var arquivo in Directory.EnumerateFiles(Path.Combine(raiz.FullName, "src"), "*.cs", SearchOption.AllDirectories)
                     .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var texto = File.ReadAllText(arquivo);
            foreach (Match m in LeituraItens().Matches(texto))
            {
                // O texto SQL em volta: do início da instrução até o fim (aproximado por 700 caracteres de cada lado).
                var inicio = Math.Max(0, m.Index - 700);
                var janela = texto[inicio..Math.Min(texto.Length, m.Index + 700)];
                var linha = texto[..m.Index].Count(c => c == '\n') + 1;
                var trecho = texto.Substring(m.Index, Math.Min(80, texto.Length - m.Index));
                if (!janela.Contains("natureza", StringComparison.Ordinal) && !Excecoes.Any(e => trecho.Contains(e, StringComparison.Ordinal) || LinhaContem(texto, m.Index, e)))
                {
                    faltas.Add($"{Path.GetRelativePath(raiz.FullName, arquivo)}:{linha}");
                }
            }
        }

        Assert.True(faltas.Count == 0, "Leitura de itens_conhecimento sem tratar a natureza: " + string.Join(", ", faltas));
    }

    private static bool LinhaContem(string texto, int indice, string trecho)
    {
        var ini = texto.LastIndexOf('\n', indice) + 1;
        var fim = texto.IndexOf('\n', indice);
        return texto[ini..(fim < 0 ? texto.Length : fim)].Contains(trecho, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\b(from|join|update|into)\s+itens_conhecimento\b", RegexOptions.IgnoreCase)]
    private static partial Regex LeituraItens();
}
