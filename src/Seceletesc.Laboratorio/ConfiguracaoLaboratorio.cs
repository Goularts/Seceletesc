using System.Text.Json;

namespace Seceletesc.Laboratorio;

/// <summary>
/// Instância do banco registrada pela ferramenta local como autorizada para o laboratório (decisão 55):
/// <c>.local/laboratorio/instancia.json</c>. O marcador é aleatório e também fica no próprio banco
/// (<c>laboratorio.marcador</c>): nome do banco sozinho não basta.
/// </summary>
public sealed record InstanciaLaboratorio(string Marcador, string Host, int Porta, string Banco, string Conteiner);

/// <summary>Pasta e arquivos do laboratório, gerados pela ferramenta local (fora do Git).</summary>
public sealed class ConfiguracaoLaboratorio
{
    public const string BancoDoLaboratorio = "seceletesc_lab";
    public const string ArquivoConfiguracao = "configuracao.json";
    public const string ArquivoInstancia = "instancia.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public ConfiguracaoLaboratorio(string pasta, InstanciaLaboratorio instancia)
    {
        Pasta = pasta;
        Instancia = instancia;
    }

    public string Pasta { get; }

    public InstanciaLaboratorio Instancia { get; }

    public string CaminhoConfiguracao => Path.Combine(Pasta, ArquivoConfiguracao);

    /// <summary>
    /// Pasta padrão: <c>.local/laboratorio</c> na raiz do repositório (onde está o Seceletesc.slnx). Pode ser trocada por
    /// <c>Laboratorio:Pasta</c> (testes): a pasta trocada continua tendo de casar com o marcador do banco.
    /// </summary>
    public static string PastaPadrao()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Seceletesc.slnx")))
            {
                return Path.Combine(d.FullName, ".local", "laboratorio");
            }
        }

        throw new InvalidOperationException("Raiz do repositório não encontrada: o laboratório só roda a partir do repositório.");
    }

    public static ConfiguracaoLaboratorio Carregar(string pasta)
    {
        var caminho = Path.Combine(pasta, ArquivoInstancia);
        if (!File.Exists(caminho) || !File.Exists(Path.Combine(pasta, ArquivoConfiguracao)))
        {
            throw new InvalidOperationException($"Laboratório não preparado: falta {ArquivoInstancia} ou {ArquivoConfiguracao} em {pasta}. Rode: node ferramentas\\laboratorio\\laboratorio.cjs preparar");
        }

        var instancia = JsonSerializer.Deserialize<InstanciaLaboratorio>(File.ReadAllText(caminho), Json)
            ?? throw new InvalidOperationException("instancia.json inválido.");
        return new ConfiguracaoLaboratorio(Path.GetFullPath(pasta), instancia);
    }

    /// <summary>Valores do arquivo de configuração do laboratório, lidos de novo do disco (para comparar com a configuração efetiva).</summary>
    public IReadOnlyDictionary<string, string?> ValoresDoArquivo()
    {
        var c = new ConfigurationBuilder().AddJsonFile(CaminhoConfiguracao, optional: false, reloadOnChange: false).Build();
        return c.AsEnumerable().ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }
}
