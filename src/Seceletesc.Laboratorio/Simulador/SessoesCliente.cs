using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Seceletesc.Laboratorio.Simulador;

/// <summary>Sessão de cliente simulado: vale só para uma empresa, um número "lab-" e um waId fictício.</summary>
public sealed record SessaoCliente(string Token, Guid TenantId, string Numero, string WaId, Guid CriadaPor, DateTimeOffset ExpiraEm);

/// <summary>
/// Perspectiva do cliente (decisão 57). A janela de cliente não usa a chave de nenhum usuário: um usuário do
/// laboratório abre a sessão, e o token (aleatório, só em memória, com validade) só é aceito em /laboratorio/cliente/*.
/// O perímetro de /supervisao só aceita chave de usuário, e o hub operacional só aceita ingresso: o token do cliente
/// não abre nenhuma função interna.
/// </summary>
public sealed partial class SessoesCliente(TimeProvider relogio)
{
    public const int MaximoSessoes = 1000;

    public static readonly TimeSpan Validade = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, SessaoCliente> _sessoes = new(StringComparer.Ordinal);

    /// <summary>Faixa fictícia de waId do laboratório: 55000 + 6 a 8 dígitos (nunca um telefone real brasileiro válido).</summary>
    public static bool WaIdFicticio(string? waId) => waId is not null && FaixaFicticia().IsMatch(waId);

    public SessaoCliente? Abrir(Guid tenantId, string numero, string waId, Guid usuario)
    {
        Limpar();
        if (_sessoes.Count >= MaximoSessoes)
        {
            return null;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var s = new SessaoCliente(token, tenantId, numero, waId, usuario, relogio.GetUtcNow() + Validade);
        _sessoes[token] = s;
        return s;
    }

    public SessaoCliente? Obter(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100 || !_sessoes.TryGetValue(token, out var s))
        {
            return null;
        }

        if (s.ExpiraEm <= relogio.GetUtcNow())
        {
            _sessoes.TryRemove(token, out _);
            return null;
        }

        return s;
    }

    public void Encerrar(string token) => _sessoes.TryRemove(token, out _);

    private void Limpar()
    {
        var agora = relogio.GetUtcNow();
        foreach (var (k, v) in _sessoes)
        {
            if (v.ExpiraEm <= agora)
            {
                _sessoes.TryRemove(k, out _);
            }
        }
    }

    [GeneratedRegex(@"^55000\d{6,8}$")]
    private static partial Regex FaixaFicticia();
}
