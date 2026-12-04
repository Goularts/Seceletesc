using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Laboratorio.Simulador;

/// <summary>Sessão de cliente simulado: vale só para uma empresa, um número "lab-" e um waId fictício.</summary>
public sealed record SessaoCliente(string Token, Guid TenantId, string Numero, string WaId, UsuarioSupervisao Criador, DateTimeOffset CriadaEm, DateTimeOffset ExpiraEm)
{
    public Guid CriadaPor => Criador.Id;
}

/// <summary>
/// Perspectiva do cliente (decisão 57). A janela de cliente não usa a chave de nenhum usuário: um supervisor ou
/// administrador do laboratório abre a sessão, e o token (aleatório, só em memória, com validade) só é aceito em
/// /laboratorio/cliente/*. O perímetro de /supervisao só aceita chave de usuário, e o hub operacional só aceita
/// ingresso: o token do cliente não abre nenhuma função interna.
///
/// Quem abriu a sessão é revalidado a cada <see cref="Revalidacao"/> (como no hub): usuário desativado, com papel
/// trocado ou de outra empresa encerra as janelas abertas por ele.
/// </summary>
public sealed partial class SessoesCliente(TimeProvider relogio)
{
    public const int MaximoSessoes = 1000;

    public const int MaximoPorEmpresa = 200;

    public static readonly TimeSpan Validade = TimeSpan.FromHours(12);

    public static readonly TimeSpan Revalidacao = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, SessaoCliente> _sessoes = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _validadas = new(StringComparer.Ordinal);

    /// <summary>Faixa fictícia de waId do laboratório: 55000 + 6 a 8 dígitos (nunca um telefone real brasileiro válido).</summary>
    public static bool WaIdFicticio(string? waId) => waId is not null && FaixaFicticia().IsMatch(waId);

    /// <summary>Só quem gere o atendimento da empresa simula clientes (o atendente não vê conversas de outros; decisão 53).</summary>
    public static bool PodeAbrir(UsuarioSupervisao u) => u?.PodeGerirAtendimento == true;

    public SessaoCliente? Abrir(Guid tenantId, string numero, string waId, UsuarioSupervisao criador)
    {
        ArgumentNullException.ThrowIfNull(criador);
        Limpar();
        // Teto global e por empresa (revisão final da F5, segurança 7): uma empresa não esgota a capacidade das outras.
        if (_sessoes.Count >= MaximoSessoes || _sessoes.Values.Count(s => s.TenantId == tenantId) >= MaximoPorEmpresa)
        {
            return null;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var agora = relogio.GetUtcNow();
        var s = new SessaoCliente(token, tenantId, numero, waId, criador, agora, agora + Validade);
        _sessoes[token] = s;
        _validadas[token] = agora;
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
            Encerrar(token);
            return null;
        }

        return s;
    }

    /// <summary>
    /// Sessão válida e com o criador ainda autorizado. A conferência do criador (mesma credencial, mesmo id, papel e
    /// empresa, ainda gerindo o atendimento) roda no máximo a cada <see cref="Revalidacao"/>; falhou, a sessão acaba.
    /// </summary>
    public async Task<SessaoCliente?> ObterValidaAsync(string? token, Func<string?, CancellationToken, Task<UsuarioSupervisao?>> autenticar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(autenticar);
        if (Obter(token) is not { } s)
        {
            return null;
        }

        var agora = relogio.GetUtcNow();
        if (_validadas.TryGetValue(s.Token, out var ultima) && agora - ultima < Revalidacao)
        {
            return s;
        }

        var atual = await autenticar(s.Criador.Credencial, ct).ConfigureAwait(false);
        if (atual is null || atual.Id != s.Criador.Id || atual.Papel != s.Criador.Papel || atual.TenantId != s.TenantId || !PodeAbrir(atual))
        {
            Encerrar(s.Token);
            return null;
        }

        _validadas[s.Token] = agora;
        return s;
    }

    public void Encerrar(string token)
    {
        _sessoes.TryRemove(token, out _);
        _validadas.TryRemove(token, out _);
    }

    private void Limpar()
    {
        var agora = relogio.GetUtcNow();
        foreach (var (k, v) in _sessoes)
        {
            if (v.ExpiraEm <= agora)
            {
                Encerrar(k);
            }
        }
    }

    [GeneratedRegex(@"^55000\d{6,8}$")]
    private static partial Regex FaixaFicticia();
}
