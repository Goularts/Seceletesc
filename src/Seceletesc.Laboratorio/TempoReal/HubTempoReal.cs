using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.SignalR;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Laboratorio.TempoReal;

/// <summary>Aviso de mudança: só tipo e ids. A interface relê pela API autorizada (nunca confia no aviso).</summary>
public sealed record Aviso(string Tipo, Guid? ConversaId, string Evento, DateTimeOffset Em);

/// <summary>
/// Ingressos de uso único para entrar no hub (a chave do usuário nunca vai em URL): emitidos por uma rota autenticada
/// pelo cabeçalho, valem 30 s, ficam só em memória e são consumidos na conexão.
/// </summary>
public sealed class IngressosTempoReal(TimeProvider relogio)
{
    public static readonly TimeSpan Validade = TimeSpan.FromSeconds(30);

    public const int MaximoPorUsuario = 10;

    private readonly ConcurrentDictionary<string, (UsuarioSupervisao Usuario, DateTimeOffset Expira)> _ingressos = new(StringComparer.Ordinal);

    public (string Ingresso, DateTimeOffset ExpiraEm) Emitir(UsuarioSupervisao usuario)
    {
        var agora = relogio.GetUtcNow();
        foreach (var (k, v) in _ingressos)
        {
            if (v.Expira <= agora)
            {
                _ingressos.TryRemove(k, out _);
            }
        }

        // Teto por usuário (revisão final da F5, segurança 7): um usuário não esgota a memória das outras empresas.
        // Acima dele, os ingressos pendentes mais antigos do próprio usuário são descartados.
        var doUsuario = _ingressos.Where(kv => kv.Value.Usuario.Id == usuario.Id).OrderBy(kv => kv.Value.Expira).ToList();
        foreach (var velho in doUsuario.Take(Math.Max(0, doUsuario.Count - (MaximoPorUsuario - 1))))
        {
            _ingressos.TryRemove(velho.Key, out _);
        }

        var ingresso = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        _ingressos[ingresso] = (usuario, agora + Validade);
        return (ingresso, agora + Validade);
    }

    /// <summary>Consome o ingresso (uso único). Nulo se não existe, já foi usado ou venceu.</summary>
    public UsuarioSupervisao? Consumir(string? ingresso) =>
        !string.IsNullOrEmpty(ingresso) && ingresso.Length <= 100 && _ingressos.TryRemove(ingresso, out var x) && x.Expira > relogio.GetUtcNow()
            ? x.Usuario
            : null;
}

/// <summary>Conexões ativas do hub e o usuário de cada uma (para o vigia filtrar e revalidar).</summary>
public sealed class ConexoesTempoReal
{
    private readonly ConcurrentDictionary<string, (UsuarioSupervisao Usuario, HubCallerContext Contexto)> _conexoes = new(StringComparer.Ordinal);

    public void Adicionar(HubCallerContext contexto, UsuarioSupervisao usuario) => _conexoes[contexto.ConnectionId] = (usuario, contexto);

    public void Remover(string id) => _conexoes.TryRemove(id, out _);

    public IReadOnlyList<(string Id, UsuarioSupervisao Usuario, HubCallerContext Contexto)> Todas() =>
        [.. _conexoes.Select(kv => (kv.Key, kv.Value.Usuario, kv.Value.Contexto))];

    public static string GrupoGestao(Guid tenant) => "gestao:" + tenant.ToString("N");

    public static string GrupoUsuario(Guid usuario) => "usuario:" + usuario.ToString("N");
}

/// <summary>
/// Hub do tempo real: só empurra avisos (nenhum método invocável pelo cliente). Entrada só com ingresso; grupos de
/// gestão por empresa (supervisor e administrador) e por usuário. O atendente nunca entra num grupo da empresa: recebe
/// só os avisos que o vigia confere, conversa a conversa, contra a mesma regra de visibilidade da API.
/// </summary>
public sealed class HubTempoReal(IngressosTempoReal ingressos, ConexoesTempoReal conexoes) : Hub
{
    public const string Rota = "/laboratorio/tempo-real/hub";
    public const string Metodo = "aviso";

    public override async Task OnConnectedAsync()
    {
        var h = Context.GetHttpContext();
        var usuario = ingressos.Consumir(h?.Request.Query["access_token"].ToString());
        if (usuario is null || h is null || !h.Request.IsHttps)
        {
            Context.Abort();
            return;
        }

        conexoes.Adicionar(Context, usuario);
        await Groups.AddToGroupAsync(Context.ConnectionId, ConexoesTempoReal.GrupoUsuario(usuario.Id)).ConfigureAwait(false);
        if (usuario.PodeGerirAtendimento)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, ConexoesTempoReal.GrupoGestao(usuario.TenantId)).ConfigureAwait(false);
        }

        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        conexoes.Remover(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
