using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Laboratorio.Motor;

namespace Seceletesc.Laboratorio.Analise;

public sealed record ItemLinhaDoTempo(DateTimeOffset Em, string Categoria, string Tipo, Guid? MensagemId, string Descricao);

public sealed record Indicador(string Id, string Nome, double? Valor, string Unidade, string Definicao, bool Disponivel, string? Motivo = null);

public sealed record PontoSerie(DateTimeOffset Minuto, int Entrada, int Saida);

public sealed record Contagem(string Chave, int Total);

public sealed record Indicadores(
    string Rotulo, DateTimeOffset De, DateTimeOffset Ate, IReadOnlyList<Indicador> Lista, IReadOnlyList<PontoSerie> Serie,
    IReadOnlyList<Contagem> BloqueiosPorMotivo, IReadOnlyList<Contagem> ConversasPorEstado);

/// <summary>
/// Linha do tempo e indicadores do laboratório. Visibilidade: a mesma da API de supervisão. A linha do tempo só existe
/// se o detalhe da conversa é permitido ao usuário (ObterConversaAsync); os indicadores contam só as conversas que a
/// listagem da supervisão mostra ao usuário (decisões 24, 27 e 53). Do histórico, só tipo, horário, id da mensagem e
/// motivo enumerado: nunca texto livre, rascunho, fonte, credencial ou raciocínio do modelo.
/// </summary>
/// <summary>Medições do motor de uma empresa, sem conteúdo.</summary>
public sealed record MedicoesMotorEmpresa(
    int Horas, int Chamadas, int Sucessos, IReadOnlyDictionary<string, int> FalhasPorTipo, double? LatenciaMediaMs, double? LatenciaP90Ms,
    double? TokensEntradaMedios, double? TokensSaidaMedios, string? Provedor, string? Modelo);

public sealed partial class ServicoAnalise(ServicoSupervisao supervisao, ExecutorTenant executor, TimeProvider relogio)
{
    public static readonly TimeSpan Cache = TimeSpan.FromSeconds(5);

    private static readonly Dictionary<string, (string Categoria, string Descricao)> Tipos = new(StringComparer.Ordinal)
    {
        ["mensagem_recebida"] = ("entrada", "mensagem do cliente registrada pelo webhook"),
        ["mensagem_agrupada"] = ("entrada", "mensagem agrupada às anteriores"),
        ["mensagem_fora_de_ordem"] = ("entrada", "mensagem fora de ordem reconciliada"),
        ["mensagem_atrasada"] = ("entrada", "mensagem esperou acima do limite de aviso"),
        ["reacao_registrada"] = ("entrada", "reação registrada, sem intervenção"),
        ["resposta_aprovada"] = ("validacao", "validador aprovou a resposta do motor"),
        ["resposta_bloqueada"] = ("validacao", "validador bloqueou a resposta do motor"),
        ["transferencia_iniciada"] = ("estado", "atendimento transferido para a supervisão"),
        ["mensagem_enviada"] = ("envio", "mensagem submetida e aceita pelo transporte"),
        ["mensagem_enviada_apos_incerta"] = ("envio", "envio confirmado depois de incerto"),
        ["envio_pausado"] = ("envio", "envio adiado por pausa (limite de taxa)"),
        ["envio_cancelado"] = ("envio", "envio cancelado pelo backend"),
        ["envio_incerto"] = ("envio", "envio com resultado incerto (nunca repetido)"),
        ["entrega_falhou"] = ("entrega", "falha de entrega informada pelo status"),
        ["retomada_humana_marcada"] = ("estado", "retomada humana marcada"),
        ["eco_app_humano"] = ("humano", "resposta humana pelo celular"),
    };

    private readonly ConcurrentDictionary<(Guid, int), (DateTimeOffset Em, Indicadores Valor)> _cache = new();

    public async Task<IReadOnlyList<ItemLinhaDoTempo>?> LinhaDoTempoAsync(UsuarioSupervisao usuario, Guid conversaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (await supervisao.ObterConversaAsync(usuario, conversaId, ct).ConfigureAwait(false) is not { } d)
        {
            return null;
        }

        var itens = new List<ItemLinhaDoTempo>();
        itens.AddRange(d.Mensagens.Select(m => new ItemLinhaDoTempo(m.OcorridaEm, m.Direcao == "entrada" ? "entrada" : "envio", "mensagem_" + m.Direcao,
            m.Id == Guid.Empty ? null : m.Id, m.Direcao == "entrada" ? (m.ForaDeOperacao ? "mensagem recebida em número inativo (sinalizada)" : "mensagem do cliente") : "mensagem registrada como " + m.Direcao)));
        itens.AddRange(d.Decisoes.Select(x => new ItemLinhaDoTempo(x.CriadaEm, "validacao", "decisao_" + x.Tipo,
            null, $"decisão {x.Tipo}: {x.Resultado}{(x.Motivo is null ? "" : " (" + x.Motivo + ")")}")));
        itens.AddRange(d.Envios.Select(x => new ItemLinhaDoTempo(x.CriadaEm, x.Origem == "humana" ? "humano" : "envio", "envio_" + x.Status,
            null, $"envio {x.Origem}: {x.Status}{(x.MotivoCodigo is null ? "" : " (" + x.MotivoCodigo + ")")}")));

        var eventos = await executor.ExecutarAsync(usuario.TenantId, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand("""
                select tipo, ocorrido_em, dados->>'mensagem', dados->>'motivo' from eventos_historico
                where tenant_id = @t and conversa_id = @c order by id limit 2000
                """, c, tx);
            cmd.Parameters.AddWithValue("t", usuario.TenantId);
            cmd.Parameters.AddWithValue("c", conversaId);
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            var lista = new List<ItemLinhaDoTempo>();
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                var tipo = r.GetString(0);
                var (categoria, descricao) = Tipos.TryGetValue(tipo, out var x) ? x : ("estado", "evento registrado");
                var motivo = r.IsDBNull(3) ? null : r.GetString(3);
                lista.Add(new ItemLinhaDoTempo(r.GetFieldValue<DateTimeOffset>(1), categoria, Enumerado().IsMatch(tipo) ? tipo : "evento",
                    !r.IsDBNull(2) && Guid.TryParse(r.GetString(2), out var m) ? m : null,
                    motivo is not null && Enumerado().IsMatch(motivo) ? descricao + " (" + motivo + ")" : descricao));
            }

            return lista;
        }, ct).ConfigureAwait(false);
        itens.AddRange(eventos);
        return [.. itens.OrderBy(i => i.Em)];
    }

    /// <summary>
    /// Medições do motor da empresa (A8), a partir de <c>execucoes_motor</c>: só as conversas que o usuário vê (menor
    /// privilégio), sem conteúdo. Modelo só para o administrador; os demais veem o provedor.
    /// </summary>
    public async Task<MedicoesMotorEmpresa> MedicoesMotorAsync(UsuarioSupervisao usuario, int horas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        horas = Math.Clamp(horas, 1, 24);
        var de = relogio.GetUtcNow().AddHours(-horas);
        var ids = (await supervisao.ListarConversasAsync(usuario, null, ct).ConfigureAwait(false)).Select(c => c.Id).ToArray();
        return await executor.ExecutarAsync(usuario.TenantId, async (c, tx, t) =>
        {
            int total = 0, sucessos = 0;
            double? mediaMs = null, p90Ms = null, tokensEntrada = null, tokensSaida = null;
            string? provedor = null, modelo = null;
            await using (var cmd = new NpgsqlCommand("""
                select count(*)::int, count(*) filter (where resultado = 'sucesso')::int, avg(duracao_total_ms)::float8,
                       percentile_cont(0.9) within group (order by duracao_total_ms)::float8, avg(tokens_entrada)::float8, avg(tokens_saida)::float8,
                       (array_agg(provedor order by criada_em desc))[1], (array_agg(modelo order by criada_em desc))[1]
                  from execucoes_motor where tenant_id = @t and conversa_id = any(@ids) and criada_em >= @de
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("ids", ids);
                cmd.Parameters.AddWithValue("de", de);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                if (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    total = r.GetInt32(0);
                    sucessos = r.GetInt32(1);
                    double? D(int i) => r.IsDBNull(i) ? null : Math.Round(r.GetDouble(i), 1);
                    (mediaMs, p90Ms, tokensEntrada, tokensSaida) = (D(2), D(3), D(4), D(5));
                    provedor = r.IsDBNull(6) ? null : r.GetString(6);
                    modelo = r.IsDBNull(7) ? null : r.GetString(7);
                }
            }

            var falhas = new Dictionary<string, int>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand("""
                select falha, count(*)::int from execucoes_motor
                 where tenant_id = @t and conversa_id = any(@ids) and criada_em >= @de and falha is not null group by falha
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("ids", ids);
                cmd.Parameters.AddWithValue("de", de);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    falhas[r.GetString(0)] = r.GetInt32(1);
                }
            }

            return new MedicoesMotorEmpresa(horas, total, sucessos, falhas, mediaMs, p90Ms, tokensEntrada, tokensSaida, provedor,
                usuario.Papel == Infraestrutura.Supervisao.PapelSupervisao.Administrador ? modelo : null);
        }, ct).ConfigureAwait(false);
    }

    public async Task<Indicadores> IndicadoresAsync(UsuarioSupervisao usuario, int horas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        horas = Math.Clamp(horas, 1, 24);
        var agora = relogio.GetUtcNow();
        if (_cache.TryGetValue((usuario.Id, horas), out var c0) && agora - c0.Em < Cache)
        {
            return c0.Valor;
        }

        var de = agora.AddHours(-horas);
        var conversas = await supervisao.ListarConversasAsync(usuario, null, ct).ConfigureAwait(false);
        var ids = conversas.Select(c => c.Id).ToArray();

        var (eventos, envios) = await executor.ExecutarAsync(usuario.TenantId, async (c, tx, t) =>
        {
            var lista = new List<(string Tipo, DateTimeOffset Em, string? Motivo)>();
            await using (var cmd = new NpgsqlCommand("""
                select tipo, ocorrido_em, dados->>'motivo' from eventos_historico
                where tenant_id = @t and conversa_id = any(@ids) and ocorrido_em >= @de
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("ids", ids);
                cmd.Parameters.AddWithValue("de", de);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    lista.Add((r.GetString(0), r.GetFieldValue<DateTimeOffset>(1), r.IsDBNull(2) ? null : r.GetString(2)));
                }
            }

            var porOrigem = new Dictionary<string, int>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand("""
                select case when autor_id is null then 'automatica' else 'humana' end, count(*)::int from outbox
                where tenant_id = @t and conversa_id = any(@ids) and status = 'enviada' and criada_em >= @de group by 1
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("ids", ids);
                cmd.Parameters.AddWithValue("de", de);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    porOrigem[r.GetString(0)] = r.GetInt32(1);
                }
            }

            return (lista, porOrigem);
        }, ct).ConfigureAwait(false);

        int N(string tipo) => eventos.Count(e => e.Tipo == tipo);
        var aprovadas = N("resposta_aprovada");
        var bloqueadas = N("resposta_bloqueada");
        var lista = new List<Indicador>
        {
            new("conversas", "Conversas visíveis", conversas.Count, "conversas", "Conversas que a listagem da supervisão mostra ao seu papel agora (inclui a fila).", true),
            new("recebidas", "Mensagens recebidas", N("mensagem_recebida"), "mensagens", "Eventos mensagem_recebida no intervalo, nas conversas visíveis.", true),
            new("automaticas", "Respostas automáticas enviadas", envios.GetValueOrDefault("automatica"), "mensagens", "Itens do outbox sem autor humano (resposta do motor aprovada pelo validador) com status enviada.", true),
            new("humanas", "Respostas humanas enviadas", envios.GetValueOrDefault("humana"), "mensagens", "Itens do outbox com autor humano (resposta pela API de supervisão) com status enviada.", true),
            new("aprovacao", "Aprovação do validador", aprovadas + bloqueadas == 0 ? null : 100.0 * aprovadas / (aprovadas + bloqueadas), "%",
                "resposta_aprovada ÷ (resposta_aprovada + resposta_bloqueada). Mede a estrutura do atendimento, não a qualidade conversacional.", aprovadas + bloqueadas > 0,
                aprovadas + bloqueadas == 0 ? "sem respostas do motor no intervalo" : null),
            new("transferencias", "Transferências para a supervisão", N("transferencia_iniciada"), "conversas", "Eventos transferencia_iniciada no intervalo.", true),
            new("incertos", "Envios incertos", N("envio_incerto"), "envios", "Envios com resultado incerto (nunca repetidos; vão a um humano).", true),
            new("cancelados", "Envios cancelados", N("envio_cancelado"), "envios", "Envios cancelados pelo backend (estado, reativação, número inativo, desatualizada).", true),
            new("falhasEntrega", "Falhas de entrega", N("entrega_falhou"), "mensagens", "Status failed recebidos pelo webhook.", true),
            // Revisão final da F5 (segurança 8, guardião 5): o motor simulado é um só para todas as empresas e não recebe a
            // empresa (só o ContextoModelo); qualquer média dele revelaria a atividade das outras. Fica indisponível.
            new("latenciaMotor", "Latência do motor", null, "ms",
                "Tempo de resposta do motor de IA da empresa.", false,
                "indisponível neste painel: o motor do laboratório é compartilhado entre as empresas; a medição só desta empresa fica em Configurações, Medições do motor"),
            new("tokens", "Tokens do motor", null, "tokens", "Consumo de tokens do provedor de IA.", false, "indisponível neste painel: com a IA real local, veja Configurações, Medições do motor; o motor simulado não usa tokens"),
            new("custo", "Custo do motor", null, "R$", "Custo do provedor de IA.", false, "indisponível: o laboratório não usa serviço pago (motor simulado ou modelo local)"),
            new("satisfacao", "Satisfação do cliente", null, "%", "Avaliação do atendimento pelo cliente.", false, "indisponível: não é medida no MVP"),
        };

        var serie = eventos.Where(e => e.Tipo is "mensagem_recebida" or "mensagem_enviada")
            .GroupBy(e => new DateTimeOffset(e.Em.Year, e.Em.Month, e.Em.Day, e.Em.Hour, e.Em.Minute, 0, TimeSpan.Zero))
            .OrderBy(g => g.Key)
            .Select(g => new PontoSerie(g.Key, g.Count(e => e.Tipo == "mensagem_recebida"), g.Count(e => e.Tipo == "mensagem_enviada")))
            .ToList();
        var bloqueios = eventos.Where(e => e.Tipo == "resposta_bloqueada")
            .GroupBy(e => e.Motivo is not null && Enumerado().IsMatch(e.Motivo) ? e.Motivo : "outro")
            .Select(g => new Contagem(g.Key, g.Count())).OrderByDescending(x => x.Total).ToList();
        var estados = conversas.GroupBy(c => c.Estado).Select(g => new Contagem(g.Key, g.Count())).ToList();

        var resultado = new Indicadores("medido sobre tráfego simulado do laboratório", de, agora, lista, serie, bloqueios, estados);
        _cache[(usuario.Id, horas)] = (agora, resultado);
        return resultado;
    }

    [GeneratedRegex("^[A-Za-z_]{1,60}$")]
    private static partial Regex Enumerado();
}
