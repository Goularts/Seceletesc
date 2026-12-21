using System.Net;

namespace Seceletesc.MotorIA;

/// <summary>
/// Configuração do motor Ollama local. Só aceita endereço <c>http</c> com host IP literal de loopback
/// (<c>127.0.0.1</c> ou <c>[::1]</c>), porta explícita, sem usuário, caminho, consulta ou fragmento, e só modelo da lista
/// aprovada (revisão preventiva, seguranca 8 e 11). Nada disso vem do usuário do painel.
/// </summary>
public sealed record OpcoesOllama
{
    /// <summary>Janela de contexto fixa pedida ao Ollama (tokens).</summary>
    public const int JanelaContexto = 8192;

    /// <summary>Teto da resposta HTTP lida do Ollama.</summary>
    public const int TetoResposta = 256 * 1024;

    private OpcoesOllama(Uri endereco, string modelo, string digest)
    {
        Endereco = endereco;
        Modelo = modelo;
        Digest = digest;
    }

    public Uri Endereco { get; }

    public string Modelo { get; }

    public string Digest { get; }

    /// <summary>Valida e cria. Lança <see cref="ArgumentException"/> com o motivo (a inicialização recusa).</summary>
    public static OpcoesOllama Criar(string? endereco, string? modelo)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Motor:Ollama:Endereco ausente ou inválido.", nameof(endereco));
        }

        if (uri.Scheme != Uri.UriSchemeHttp || uri.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6)
            || !IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) || !(ip.Equals(IPAddress.Loopback) || ip.Equals(IPAddress.IPv6Loopback))
            || !string.IsNullOrEmpty(uri.UserInfo) || uri.IsDefaultPort || uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0
            // O texto precisa trazer o IP literal: "127.1" e "2130706433" também viram 127.0.0.1 no Uri.
            || !(endereco!.StartsWith("http://127.0.0.1:", StringComparison.Ordinal) || endereco.StartsWith("http://[::1]:", StringComparison.Ordinal)))
        {
            throw new ArgumentException("Motor:Ollama:Endereco deve ser http://127.0.0.1:<porta> ou http://[::1]:<porta>, sem caminho nem usuário.", nameof(endereco));
        }

        if (modelo is null || !ModelosAprovados.Digests.TryGetValue(modelo, out var digest))
        {
            throw new ArgumentException("Motor:Ollama:Modelo fora da lista de modelos aprovados.", nameof(modelo));
        }

        return new OpcoesOllama(new Uri($"http://{uri.Authority}/"), modelo, digest);
    }
}
