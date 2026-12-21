using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Laboratorio.TempoReal;

/// <summary>
/// Vigia de mudanças do tempo real (decisões 24, 27, 50, 51 e 53). De 1 em 1 s, para cada empresa com alguém
/// conectado, lê os eventos novos do histórico sob o RLS da empresa (ExecutorTenant), com sobreposição de 30 s e
/// memória dos já avisados (o id não segue a ordem de commit). Só lê tipo, conversa e horário: nunca o conteúdo.
/// - Gestão (supervisor e administrador): avisos das conversas da própria empresa e eventos sem conversa.
/// - Atendente: aviso da conversa só se a API de supervisão a lista para ele naquele momento; senão, só "fila mudou".
/// Eventos da plataforma (fora de eventos_historico da empresa) nunca chegam. A cada 60 s, cada conexão é
/// reautenticada com a chave do usuário; usuário desativado ou com papel mudado é desconectado.
/// </summary>
public sealed partial class VigiaEventos(
    ConexoesTempoReal conexoes, IHubContext<HubTempoReal> hub, ExecutorTenant executor, ServicoSupervisao supervisao,
    TimeProvider relogio, ILogger<VigiaEventos> logger) : BackgroundService
{
    public static readonly TimeSpan Sobreposicao = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Revalidacao = TimeSpan.FromSeconds(60);

    private readonly Dictionary<long, DateTimeOffset> _avisados = [];
    private readonly Dictionary<Guid, long> _ultimoPorEmpresa = [];
    private DateTimeOffset _ultimaRevalidacao = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CicloAsync(stoppingToken).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // O vigia não pode morrer: a interface relê a cada 30 s de qualquer forma.
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogFalha(logger, e.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Um ciclo do vigia (público para os testes).</summary>
    public async Task CicloAsync(CancellationToken ct)
    {
        var todas = conexoes.Todas();
        var agora = relogio.GetUtcNow();
        if (agora - _ultimaRevalidacao >= Revalidacao)
        {
            _ultimaRevalidacao = agora;
            await RevalidarAsync(todas, ct).ConfigureAwait(false);
            todas = conexoes.Todas();
        }

        foreach (var antigos in _avisados.Where(kv => agora - kv.Value > Sobreposicao * 4).Select(kv => kv.Key).ToList())
        {
            _avisados.Remove(antigos);
        }

        foreach (var empresa in todas.GroupBy(x => x.Usuario.TenantId))
        {
            var eventos = await LerEventosAsync(empresa.Key, ct).ConfigureAwait(false);
            if (eventos.Count == 0)
            {
                continue;
            }

            var gestao = hub.Clients.Group(ConexoesTempoReal.GrupoGestao(empresa.Key));
            foreach (var e in eventos.Where(x => x.ConversaId is not null))
            {
                await gestao.SendAsync(HubTempoReal.Metodo, new Aviso("conversa", e.ConversaId, e.Tipo, e.Em), ct).ConfigureAwait(false);
            }

            // Evento sem conversa (conta, cadastro, conhecimento): só o administrador (decisão 51, menor privilégio).
            foreach (var admin in empresa.Where(x => x.Usuario.EhAdministrador).Select(x => x.Usuario.Id).Distinct())
            {
                foreach (var e in eventos.Where(x => x.ConversaId is null))
                {
                    await hub.Clients.Group(ConexoesTempoReal.GrupoUsuario(admin)).SendAsync(HubTempoReal.Metodo, new Aviso("empresa", null, e.Tipo, e.Em), ct).ConfigureAwait(false);
                }
            }

            foreach (var atendente in empresa.Where(x => !x.Usuario.PodeGerirAtendimento).GroupBy(x => x.Usuario.Id))
            {
                var usuario = atendente.First().Usuario;
                var visiveis = (await supervisao.ListarConversasAsync(usuario, null, ct).ConfigureAwait(false)).Select(c => c.Id).ToHashSet();
                var destino = hub.Clients.Group(ConexoesTempoReal.GrupoUsuario(usuario.Id));
                var filaMudou = false;
                foreach (var e in eventos.Where(x => x.ConversaId is not null))
                {
                    if (visiveis.Contains(e.ConversaId!.Value))
                    {
                        await destino.SendAsync(HubTempoReal.Metodo, new Aviso("conversa", e.ConversaId, e.Tipo, e.Em), ct).ConfigureAwait(false);
                    }
                    else
                    {
                        filaMudou = true;
                    }
                }

                if (filaMudou)
                {
                    await destino.SendAsync(HubTempoReal.Metodo, new Aviso("fila", null, "fila", agora), ct).ConfigureAwait(false);
                }
            }
        }
    }

    private sealed record EventoLido(long Id, Guid? ConversaId, string Tipo, DateTimeOffset Em);

    private async Task<List<EventoLido>> LerEventosAsync(Guid tenant, CancellationToken ct)
    {
        var primeiraVez = !_ultimoPorEmpresa.TryGetValue(tenant, out var ultimo);
        var lidos = await executor.ExecutarAsync(tenant, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand(primeiraVez
                ? "select coalesce(max(id), 0), null::uuid, '', now() from eventos_historico where tenant_id = @t"
                : """
                  select id, conversa_id, tipo, ocorrido_em from eventos_historico
                  where tenant_id = @t and (id > @u or ocorrido_em >= now() - @s::interval)
                  order by id limit 1000
                  """, c, tx);
            cmd.Parameters.AddWithValue("t", tenant);
            cmd.Parameters.AddWithValue("u", ultimo);
            cmd.Parameters.AddWithValue("s", Sobreposicao);
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            var lista = new List<EventoLido>();
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                lista.Add(new EventoLido(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetGuid(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3)));
            }

            return lista;
        }, ct).ConfigureAwait(false);

        if (primeiraVez)
        {
            _ultimoPorEmpresa[tenant] = lidos.Count > 0 ? lidos[0].Id : 0;
            return [];
        }

        var novos = new List<EventoLido>();
        foreach (var e in lidos)
        {
            _ultimoPorEmpresa[tenant] = Math.Max(_ultimoPorEmpresa[tenant], e.Id);
            if (_avisados.TryAdd(e.Id, relogio.GetUtcNow()))
            {
                novos.Add(e with { Tipo = TipoSeguro().IsMatch(e.Tipo) ? e.Tipo : "evento" });
            }
        }

        return novos;
    }

    private async Task RevalidarAsync(IReadOnlyList<(string Id, UsuarioSupervisao Usuario, HubCallerContext Contexto)> todas, CancellationToken ct)
    {
        foreach (var (id, usuario, contexto) in todas)
        {
            var atual = await supervisao.AutenticarAsync(usuario.Credencial, ct).ConfigureAwait(false);
            if (atual is null || atual.Id != usuario.Id || atual.Papel != usuario.Papel || atual.TenantId != usuario.TenantId)
            {
                conexoes.Remover(id);
                contexto.Abort();
            }
        }
    }

    [GeneratedRegex("^[a-z_]{1,40}$")]
    private static partial Regex TipoSeguro();

    [LoggerMessage(5101, LogLevel.Warning, "Laboratório: falha no vigia do tempo real ({Tipo})")]
    private static partial void LogFalha(ILogger logger, string tipo);
}
