using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Seceletesc.Dominio.Agrupamento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Infraestrutura.Banco;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>Resultado de um pedido "Agrupar agora".</summary>
/// <param name="Situacao">concluido, continua (orçamento do pedido acabou), ocupado, fila_ia, teto, indisponivel.</param>
public sealed record ResultadoAgrupamento(string Situacao, int Classificadas, int Falhas, int Restantes);

public sealed record GrupoResumo(
    Guid Id, string NumeroEmpresa, bool Especifico, string Rotulo, string? Descricao, string? AssuntoSugerido,
    string Origem, string Situacao, int Solicitacoes, Guid? ItemConhecimentoId, DateTimeOffset CriadoEm, DateTimeOffset? UltimaEm);

public sealed record SolicitacaoAgrupada(Guid MensagemId, Guid ConversaId, string Texto, DateTimeOffset OcorridaEm);

public sealed record DetalheGrupo(GrupoResumo Grupo, IReadOnlyList<SolicitacaoAgrupada> Solicitacoes);

public sealed record PainelAgrupamento(IReadOnlyList<GrupoResumo> Grupos, int Pendentes, int Falhas, bool Disponivel);

/// <summary>
/// Agrupamento de solicitações semelhantes (QA Lote 04, QA-20, MEL-082). Uso interno da supervisão: o classificador
/// só propõe; o backend aceita pela leitura estrita, junta por empresa e ID controle e a revisão humana decide.
/// Não depende do motor de respostas, do gateway, do envio nem do serviço de conhecimento, e não muda conversa, fila,
/// decisão ou conhecimento (testes de arquitetura e de integração). Sob demanda, uma classificação por vez no
/// processo, cedendo à fila da IA, com orçamento por pedido, limite por chamada e teto diário por empresa.
/// </summary>
public sealed class ServicoAgrupamento(NpgsqlDataSource dataSource, IClassificadorSolicitacao classificador, TimeProvider relogio) : IDisposable
{
    public static readonly TimeSpan OrcamentoPedido = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan LimiteChamada = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan PrazoReserva = TimeSpan.FromMinutes(5);
    public const int TetoDiario = 500;
    public const int MaximoTentativas = 3;
    public const int MaximoGruposOferecidos = 40;
    public const int MaximoAssuntos = 60;

    private const string TextoNaoTextual = "[mensagem não textual:%";
    private const string TextoRetido = "[CONTEÚDO RETIDO%";

    private readonly ExecutorTenant _executor = new(dataSource);
    private readonly SemaphoreSlim _umaPorVez = new(1, 1);

    public bool Disponivel => classificador.Disponivel;

    public void Dispose() => _umaPorVez.Dispose();

    /// <summary>Filtro das solicitações elegíveis: entrada, de conversa com número, fora das exclusões do núcleo.</summary>
    private const string Elegivel = """
        m.direcao = 'entrada' and cv.numero_empresa is not null
        and m.texto_mascarado not like @naoTextual and m.texto_mascarado not like @retido
        and not exists (select 1 from mensagens_fora_de_operacao f where f.tenant_id = m.tenant_id and f.mensagem_id = m.id)
        """;

    public async Task<ResultadoAgrupamento> AgruparAsync(UsuarioSupervisao usuario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!classificador.Disponivel)
        {
            return new("indisponivel", 0, 0, 0);
        }

        if (!await _umaPorVez.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return new("ocupado", 0, 0, 0);
        }

        try
        {
            var inicio = relogio.GetUtcNow();
            var tentadas = new List<Guid>();
            var (classificadas, falhas) = (0, 0);
            while (true)
            {
                if (relogio.GetUtcNow() - inicio >= OrcamentoPedido)
                {
                    return new("continua", classificadas, falhas, await PendentesAsync(usuario, ct).ConfigureAwait(false));
                }

                var reserva = await ReservarAsync(usuario, tentadas, ct).ConfigureAwait(false);
                if (reserva.Parada is { } parada)
                {
                    return new(parada, classificadas, falhas, await PendentesAsync(usuario, ct).ConfigureAwait(false));
                }

                var r = reserva.Reserva!;
                tentadas.Add(r.MensagemId);
                if (r.Token == Guid.Empty)
                {
                    continue; // outra reserva venceu a corrida: nada é enviado ao modelo
                }

                // Mensagem retida na nova verificação de dados protegidos: nada vai ao modelo (revisão final, seguranca 6).
                var resposta = r.Contexto.Mensagem.Length == 0
                    ? RespostaMotor.Falhou(TipoFalhaMotor.Excecao, MetadadosMotor.Desconhecido)
                    : await ChamarAsync(r.Contexto, ct).ConfigureAwait(false);
                var ok = await GravarAsync(usuario, r, resposta, ct).ConfigureAwait(false);
                if (ok)
                {
                    classificadas++;
                }
                else
                {
                    falhas++;
                }
            }
        }
        finally
        {
            _umaPorVez.Release();
        }
    }

    private async Task<RespostaMotor> ChamarAsync(ContextoClassificacao contexto, CancellationToken ct)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(LimiteChamada);
        try
        {
            return await classificador.ClassificarAsync(contexto, limite.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.TempoEsgotado, MetadadosMotor.Desconhecido);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.Excecao, MetadadosMotor.Desconhecido);
        }
    }

    private sealed record Reservada(Guid MensagemId, Guid ConversaId, string NumeroEmpresa, Guid Token, ContextoClassificacao Contexto, IReadOnlyDictionary<string, Guid> Grupos);

    private sealed record ResultadoReserva(Reservada? Reserva, string? Parada);

    /// <summary>T1: confere a fila da IA e o teto, escolhe a próxima solicitação, reserva e monta o contexto.</summary>
    private Task<ResultadoReserva> ReservarAsync(UsuarioSupervisao usuario, IReadOnlyList<Guid> tentadas, CancellationToken ct) =>
        _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using (var fila = new NpgsqlCommand("select fila_ia_tem_pendente()", c, tx))
            {
                if ((bool)(await fila.ExecuteScalarAsync(t).ConfigureAwait(false))!)
                {
                    return new ResultadoReserva(null, "fila_ia");
                }
            }

            // Teto por chamadas (cada tentativa grava um evento), não por solicitações (revisão final, seguranca 4).
            await using (var teto = new NpgsqlCommand(
                "select count(*) from eventos_historico where tipo = 'agrupamento_classificacao' and ocorrido_em > now() - interval '24 hours'", c, tx))
            {
                if ((long)(await teto.ExecuteScalarAsync(t).ConfigureAwait(false))! >= TetoDiario)
                {
                    return new ResultadoReserva(null, "teto");
                }
            }

            Guid mensagemId, conversaId;
            string numero, texto;
            await using (var prox = new NpgsqlCommand($"""
                select m.id, m.conversa_id, cv.numero_empresa, m.texto_mascarado
                  from mensagens m
                  join conversas cv on cv.tenant_id = m.tenant_id and cv.id = m.conversa_id
                  left join classificacoes_solicitacao cs on cs.tenant_id = m.tenant_id and cs.mensagem_id = m.id
                 where {Elegivel}
                   and (cs.mensagem_id is null
                        or (cs.situacao = 'falhou' and cs.tentativas < @max)
                        or (cs.situacao = 'reservada' and cs.reservada_ate < now() and cs.tentativas < @max))
                   and m.id <> all(@tentadas)
                 order by m.criada_em, m.id
                 limit 1
                """, c, tx))
            {
                Parametros(prox);
                prox.Parameters.AddWithValue("max", MaximoTentativas);
                prox.Parameters.Add(new NpgsqlParameter("tentadas", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = tentadas.ToArray() });
                await using var r = await prox.ExecuteReaderAsync(t).ConfigureAwait(false);
                if (!await r.ReadAsync(t).ConfigureAwait(false))
                {
                    return new ResultadoReserva(null, "concluido");
                }

                (mensagemId, conversaId, numero, texto) = (r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3));
            }

            var token = Guid.NewGuid();
            await using (var res = new NpgsqlCommand("""
                insert into classificacoes_solicitacao (tenant_id, mensagem_id, conversa_id, numero_empresa, situacao, token, reservada_ate, tentativas, tentada_em)
                values (tenant_atual(), @m, @c, @n, 'reservada', @tk, now() + @prazo, 1, now())
                on conflict (tenant_id, mensagem_id) do update
                   set situacao = 'reservada', token = excluded.token, reservada_ate = excluded.reservada_ate,
                       tentativas = classificacoes_solicitacao.tentativas + 1, tentada_em = now(), falha = null
                 where classificacoes_solicitacao.tentativas < @max
                   and (classificacoes_solicitacao.situacao = 'falhou'
                        or (classificacoes_solicitacao.situacao = 'reservada' and classificacoes_solicitacao.reservada_ate < now()))
                returning 1
                """, c, tx))
            {
                res.Parameters.AddWithValue("m", mensagemId);
                res.Parameters.AddWithValue("c", conversaId);
                res.Parameters.AddWithValue("n", numero);
                res.Parameters.AddWithValue("tk", token);
                res.Parameters.AddWithValue("prazo", PrazoReserva);
                res.Parameters.AddWithValue("max", MaximoTentativas);
                if (await res.ExecuteScalarAsync(t).ConfigureAwait(false) is null)
                {
                    // Outra reserva venceu a corrida: a próxima volta escolhe outra solicitação.
                    return new ResultadoReserva(new Reservada(mensagemId, conversaId, numero, Guid.Empty, new("", [], [], []), new Dictionary<string, Guid>()), null);
                }
            }

            var anteriores = new List<string>();
            await using (var ant = new NpgsqlCommand($"""
                select m.texto_mascarado
                  from mensagens m
                  join conversas cv on cv.tenant_id = m.tenant_id and cv.id = m.conversa_id
                 where m.conversa_id = @c and {Elegivel}
                   and (m.criada_em, m.id) < (select criada_em, id from mensagens where id = @m)
                 order by m.criada_em desc, m.id desc
                 limit 2
                """, c, tx))
            {
                Parametros(ant);
                ant.Parameters.AddWithValue("c", conversaId);
                ant.Parameters.AddWithValue("m", mensagemId);
                await using var r = await ant.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    anteriores.Insert(0, r.GetString(0));
                }
            }

            var assuntos = new List<string>();
            await using (var a = new NpgsqlCommand("select nome from assuntos order by nome limit @lim", c, tx))
            {
                a.Parameters.AddWithValue("lim", MaximoAssuntos);
                await using var r = await a.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    assuntos.Add(r.GetString(0));
                }
            }

            // Só grupos gerais confirmados por humano, do mesmo ID controle. Rótulo provisório nunca vai ao modelo.
            var oferecidos = new List<GrupoOferecido>();
            var mapa = new Dictionary<string, Guid>(StringComparer.Ordinal);
            await using (var g = new NpgsqlCommand("""
                select id, rotulo from grupos_solicitacao
                 where numero_empresa = @n and conversa_id is null and situacao = 'confirmado'
                 order by confirmado_em desc, id
                 limit @lim
                """, c, tx))
            {
                g.Parameters.AddWithValue("n", numero);
                g.Parameters.AddWithValue("lim", MaximoGruposOferecidos);
                await using var r = await g.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    var referencia = $"G{oferecidos.Count + 1}";
                    oferecidos.Add(new GrupoOferecido(referencia, r.GetString(1)));
                    mapa[referencia] = r.GetGuid(0);
                }
            }

            // Defesa em profundidade: o texto já é mascarado; se a nova verificação falhar, nada do texto vai ao modelo.
            var contexto = new ContextoClassificacao(Remascarar(texto), anteriores.Select(Remascarar).Where(x => x.Length > 0).ToList(), assuntos, oferecidos);
            return new ResultadoReserva(new Reservada(mensagemId, conversaId, numero, token, contexto, mapa), null);
        }, ct);

    private static string Remascarar(string texto)
    {
        try
        {
            return DetectorDadosProtegidos.Mascarar(texto).Texto;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return string.Empty;
        }
    }

    /// <summary>T2: confere de novo a reserva e grava o resultado. Verdadeiro = classificada (agrupada ou não pedido).</summary>
    private Task<bool> GravarAsync(UsuarioSupervisao usuario, Reservada r, RespostaMotor resposta, CancellationToken ct)
    {
        var (lida, recusa) = resposta.Falha is null ? LeitorClassificacao.Ler(resposta.Rascunho, r.Contexto) : (null, null);
        if (r.Contexto.Mensagem.Length == 0)
        {
            (lida, recusa) = (null, "texto_retido");
        }

        var falha = r.Contexto.Mensagem.Length == 0 ? "texto_retido" : resposta.Falha?.ToString() ?? recusa;
        var motor = JsonSerializer.Serialize(Metadados(resposta.Metadados));

        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using (var trava = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended('agrupamento:' || tenant_atual()::text || ':' || @n, 0))", c, tx))
            {
                trava.Parameters.AddWithValue("n", r.NumeroEmpresa);
                await trava.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            // A reserva ainda é desta chamada (não foi removida, retomada nem vencida e tomada por outra).
            await using (var conf = new NpgsqlCommand(
                "select 1 from classificacoes_solicitacao where mensagem_id = @m and situacao = 'reservada' and token = @tk for update", c, tx))
            {
                conf.Parameters.AddWithValue("m", r.MensagemId);
                conf.Parameters.AddWithValue("tk", r.Token);
                if (await conf.ExecuteScalarAsync(t).ConfigureAwait(false) is null)
                {
                    return false;
                }
            }

            Guid? grupo = null;
            string situacao;
            if (lida is null)
            {
                situacao = "falhou";
            }
            else if (!lida.EhPedido)
            {
                situacao = "nao_pedido";
            }
            else if (lida.GrupoReferencia is { } referencia)
            {
                grupo = await GrupoConfirmadoAindaValidoAsync(c, tx, r.Grupos.TryGetValue(referencia, out var gid) ? gid : null, r.NumeroEmpresa, t).ConfigureAwait(false);
                (situacao, falha) = grupo is null ? ("falhou", "grupo_invalido") : ("agrupada", null);
            }
            else
            {
                grupo = await GrupoPorRotuloAsync(c, tx, r, lida, t).ConfigureAwait(false);
                situacao = "agrupada";
            }

            await using (var upd = new NpgsqlCommand("""
                update classificacoes_solicitacao
                   set situacao = @s, grupo_id = @g, token = null, reservada_ate = null, falha = @f, motor = @motor::jsonb,
                       classificada_em = case when @s = 'falhou' then classificada_em else now() end
                 where mensagem_id = @m
                """, c, tx))
            {
                upd.Parameters.AddWithValue("s", situacao);
                upd.Parameters.AddWithValue("g", (object?)grupo ?? DBNull.Value);
                upd.Parameters.AddWithValue("f", (object?)(situacao == "falhou" ? falha ?? "formato" : null) ?? DBNull.Value);
                upd.Parameters.AddWithValue("motor", motor);
                upd.Parameters.AddWithValue("m", r.MensagemId);
                await upd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            // Auditoria sem conversa, texto ou rótulo: só ids, situação e metadados saneados do motor.
            await EventoAsync(c, tx, "agrupamento_classificacao",
                new { mensagem = r.MensagemId, grupo, situacao, falha = situacao == "falhou" ? falha : null, motor = Metadados(resposta.Metadados) }, t).ConfigureAwait(false);
            return situacao != "falhou";
        }, ct);
    }

    private static object Metadados(MetadadosMotor m)
    {
        var s = m.Saneados();
        return new { provedor = s.Provedor, modelo = s.Modelo, digest = s.Digest, versao = s.VersaoInstrucao };
    }

    private static async Task<Guid?> GrupoConfirmadoAindaValidoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid? id, string numero, CancellationToken ct)
    {
        if (id is null)
        {
            return null;
        }

        await using var cmd = new NpgsqlCommand(
            "select id from grupos_solicitacao where id = @g and numero_empresa = @n and conversa_id is null and situacao = 'confirmado'", c, tx);
        cmd.Parameters.AddWithValue("g", id.Value);
        cmd.Parameters.AddWithValue("n", numero);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as Guid?;
    }

    /// <summary>Grupo pelo rótulo canônico no mesmo ID controle (ou na própria conversa, se depende do cliente).</summary>
    private static async Task<Guid> GrupoPorRotuloAsync(NpgsqlConnection c, NpgsqlTransaction tx, Reservada r, ClassificacaoLida lida, CancellationToken ct)
    {
        var especifico = lida.DoProprioCliente;
        await using (var busca = new NpgsqlCommand(especifico
            ? "select id from grupos_solicitacao where conversa_id = @c and chave = @k"
            : "select id from grupos_solicitacao where numero_empresa = @n and conversa_id is null and chave = @k", c, tx))
        {
            busca.Parameters.AddWithValue("c", r.ConversaId);
            busca.Parameters.AddWithValue("n", r.NumeroEmpresa);
            busca.Parameters.AddWithValue("k", lida.ChaveRotulo!);
            if (await busca.ExecuteScalarAsync(ct).ConfigureAwait(false) is Guid existente)
            {
                return existente;
            }
        }

        await using var ins = new NpgsqlCommand("""
            insert into grupos_solicitacao (tenant_id, numero_empresa, conversa_id, rotulo, chave, descricao, assunto_sugerido, origem, situacao)
            values (tenant_atual(), @n, @c, @r, @k, @d, @a, 'modelo', 'provisorio')
            returning id
            """, c, tx);
        ins.Parameters.AddWithValue("n", r.NumeroEmpresa);
        ins.Parameters.AddWithValue("c", especifico ? r.ConversaId : DBNull.Value);
        ins.Parameters.AddWithValue("r", lida.Rotulo!);
        ins.Parameters.AddWithValue("k", lida.ChaveRotulo!);
        ins.Parameters.AddWithValue("d", (object?)lida.Descricao ?? DBNull.Value);
        ins.Parameters.AddWithValue("a", (object?)lida.Assunto ?? DBNull.Value);
        return (Guid)(await ins.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    private Task<int> PendentesAsync(UsuarioSupervisao usuario, CancellationToken ct) =>
        _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, (c, tx, t) => ContarPendentesAsync(c, tx, t), ct);

    private static async Task<int> ContarPendentesAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"""
            select count(*)
              from mensagens m
              join conversas cv on cv.tenant_id = m.tenant_id and cv.id = m.conversa_id
              left join classificacoes_solicitacao cs on cs.tenant_id = m.tenant_id and cs.mensagem_id = m.id
             where {Elegivel}
               and (cs.mensagem_id is null or (cs.situacao in ('falhou', 'reservada') and cs.tentativas < @max))
            """, c, tx);
        Parametros(cmd);
        cmd.Parameters.AddWithValue("max", MaximoTentativas);
        return (int)(long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    private static void Parametros(NpgsqlCommand cmd)
    {
        cmd.Parameters.AddWithValue("naoTextual", TextoNaoTextual);
        cmd.Parameters.AddWithValue("retido", TextoRetido);
    }

    // ------------------------------------------------------------------ consulta

    private const string SelectGrupo = """
        select g.id, g.numero_empresa, g.conversa_id is not null, g.rotulo, g.descricao, g.assunto_sugerido, g.origem, g.situacao,
               (select count(*) from classificacoes_solicitacao cs where cs.tenant_id = g.tenant_id and cs.grupo_id = g.id and cs.situacao = 'agrupada'),
               g.item_conhecimento_id, g.criado_em,
               (select max(cs.classificada_em) from classificacoes_solicitacao cs where cs.tenant_id = g.tenant_id and cs.grupo_id = g.id and cs.situacao = 'agrupada')
          from grupos_solicitacao g
        """;

    private static GrupoResumo LerGrupo(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetString(1), r.GetBoolean(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
        r.GetString(6), r.GetString(7), (int)r.GetInt64(8), r.IsDBNull(9) ? null : r.GetGuid(9), r.GetFieldValue<DateTimeOffset>(10),
        r.IsDBNull(11) ? null : r.GetFieldValue<DateTimeOffset>(11));

    public Task<PainelAgrupamento> PainelAsync(UsuarioSupervisao usuario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var grupos = new List<GrupoResumo>();
            await using (var cmd = new NpgsqlCommand(SelectGrupo + " order by g.situacao = 'confirmado' desc, g.criado_em desc limit 500", c, tx))
            await using (var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false))
            {
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    var g = LerGrupo(r);
                    if (g.Solicitacoes > 0 || g.Situacao == "confirmado")
                    {
                        grupos.Add(g);
                    }
                }
            }

            var pendentes = await ContarPendentesAsync(c, tx, t).ConfigureAwait(false);
            // Reserva presa (pedido interrompido) na última tentativa também conta como sem classificação (seguranca 5).
            await using var f = new NpgsqlCommand(
                "select count(*) from classificacoes_solicitacao where tentativas >= @max and (situacao = 'falhou' or (situacao = 'reservada' and reservada_ate < now()))", c, tx);
            f.Parameters.AddWithValue("max", MaximoTentativas);
            var falhas = (int)(long)(await f.ExecuteScalarAsync(t).ConfigureAwait(false))!;
            return new PainelAgrupamento(grupos.OrderByDescending(g => g.Solicitacoes).ThenByDescending(g => g.UltimaEm).ToList(), pendentes, falhas, classificador.Disponivel);
        }, ct);
    }

    public Task<DetalheGrupo?> DetalheAsync(UsuarioSupervisao usuario, Guid grupoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            GrupoResumo? grupo = null;
            await using (var cmd = new NpgsqlCommand(SelectGrupo + " where g.id = @g", c, tx))
            {
                cmd.Parameters.AddWithValue("g", grupoId);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                if (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    grupo = LerGrupo(r);
                }
            }

            if (grupo is null)
            {
                return null;
            }

            var lista = new List<SolicitacaoAgrupada>();
            await using (var cmd = new NpgsqlCommand("""
                select m.id, m.conversa_id, m.texto_mascarado, m.ocorrida_em
                  from classificacoes_solicitacao cs
                  join mensagens m on m.tenant_id = cs.tenant_id and m.id = cs.mensagem_id
                 where cs.grupo_id = @g and cs.situacao = 'agrupada'
                 order by m.ocorrida_em desc
                 limit 200
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("g", grupoId);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    lista.Add(new SolicitacaoAgrupada(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3)));
                }
            }

            return new DetalheGrupo(grupo, lista);
        }, ct);
    }

    // ------------------------------------------------------------------ revisão humana

    /// <summary>Remove a solicitação do agrupamento. Ela nunca volta a ser agrupada automaticamente (gatilho do banco).</summary>
    public Task<ResultadoOperacao> RemoverAsync(UsuarioSupervisao usuario, Guid mensagemId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand("""
                update classificacoes_solicitacao
                   set situacao = 'removida', grupo_id = null, token = null, reservada_ate = null, removida_em = now(), removida_por = usuario_autenticado()
                 where mensagem_id = @m and situacao <> 'removida'
                """, c, tx);
            cmd.Parameters.AddWithValue("m", mensagemId);
            if (await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false) == 0)
            {
                return new ResultadoOperacao(SituacaoOperacao.NaoEncontrada, "solicitação não encontrada ou já removida");
            }

            await EventoAsync(c, tx, "agrupamento_removida", new { mensagem = mensagemId }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: mensagemId);
        }, ct);
    }

    /// <summary>
    /// Separa solicitações num grupo novo, com rótulo escrito pelo humano (já confirmado). Só do mesmo ID controle;
    /// solicitação de grupo de uma conversa só sai junto com as da mesma conversa, para outro grupo dessa conversa.
    /// </summary>
    public Task<ResultadoOperacao> SepararAsync(UsuarioSupervisao usuario, IReadOnlyList<Guid> mensagens, string? rotulo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        ArgumentNullException.ThrowIfNull(mensagens);
        var texto = (rotulo ?? string.Empty).Trim();
        if (LeitorClassificacao.ProblemaTexto(texto, LeitorClassificacao.MaximoRotulo, LeitorClassificacao.MaximoPalavrasRotulo) is { } problema)
        {
            return Task.FromResult(ResultadoOperacao.Invalida($"rótulo recusado: {Motivo(problema)}"));
        }

        var ids = mensagens.Distinct().ToArray();
        if (ids.Length is 0 or > 200)
        {
            return Task.FromResult(ResultadoOperacao.Invalida("informe de 1 a 200 solicitações"));
        }

        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var membros = new List<(string Numero, Guid Conversa, bool Especifico)>();
            await using (var cmd = new NpgsqlCommand("""
                select cs.numero_empresa, cs.conversa_id, g.conversa_id is not null
                  from classificacoes_solicitacao cs
                  join grupos_solicitacao g on g.tenant_id = cs.tenant_id and g.id = cs.grupo_id
                 where cs.mensagem_id = any(@ids) and cs.situacao = 'agrupada'
                 for update of cs
                """, c, tx))
            {
                cmd.Parameters.AddWithValue("ids", ids);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                while (await r.ReadAsync(t).ConfigureAwait(false))
                {
                    membros.Add((r.GetString(0), r.GetGuid(1), r.GetBoolean(2)));
                }
            }

            if (membros.Count != ids.Length)
            {
                return new ResultadoOperacao(SituacaoOperacao.NaoEncontrada, "solicitação não encontrada, removida ou ainda não agrupada");
            }

            if (membros.Select(m => m.Numero).Distinct().Count() > 1)
            {
                return ResultadoOperacao.Invalida("as solicitações são de números de atendimento diferentes");
            }

            var especifico = membros.Any(m => m.Especifico);
            if (especifico && membros.Select(m => m.Conversa).Distinct().Count() > 1)
            {
                return ResultadoOperacao.Invalida("solicitação que depende dos dados do próprio cliente só se agrupa com as da mesma conversa");
            }

            var chave = LeitorClassificacao.Chave(texto);
            Guid novo;
            try
            {
                await using var ins = new NpgsqlCommand("""
                    insert into grupos_solicitacao (tenant_id, numero_empresa, conversa_id, rotulo, chave, origem, situacao, confirmado_por, confirmado_em)
                    values (tenant_atual(), @n, @c, @r, @k, 'humano', 'confirmado', usuario_autenticado(), now())
                    returning id
                    """, c, tx);
                ins.Parameters.AddWithValue("n", membros[0].Numero);
                ins.Parameters.AddWithValue("c", especifico ? membros[0].Conversa : DBNull.Value);
                ins.Parameters.AddWithValue("r", texto);
                ins.Parameters.AddWithValue("k", chave);
                await tx.SaveAsync("separar", t).ConfigureAwait(false);
                novo = (Guid)(await ins.ExecuteScalarAsync(t).ConfigureAwait(false))!;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                await tx.RollbackAsync("separar", t).ConfigureAwait(false);
                return ResultadoOperacao.Conflito("já existe um grupo com esse rótulo neste número; use outro rótulo");
            }

            await using (var upd = new NpgsqlCommand("update classificacoes_solicitacao set grupo_id = @g where mensagem_id = any(@ids)", c, tx))
            {
                upd.Parameters.AddWithValue("g", novo);
                upd.Parameters.AddWithValue("ids", ids);
                await upd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            await EventoAsync(c, tx, "agrupamento_separado", new { grupo = novo, solicitacoes = ids.Length }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: novo);
        }, ct);
    }

    /// <summary>Confirma o grupo (o humano pode reescrever o rótulo). Só grupo geral confirmado é oferecido ao modelo.</summary>
    public Task<ResultadoOperacao> ConfirmarAsync(UsuarioSupervisao usuario, Guid grupoId, string? rotulo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var texto = rotulo?.Trim();
        if (texto is not null && LeitorClassificacao.ProblemaTexto(texto, LeitorClassificacao.MaximoRotulo, LeitorClassificacao.MaximoPalavrasRotulo) is { } problema)
        {
            return Task.FromResult(ResultadoOperacao.Invalida($"rótulo recusado: {Motivo(problema)}"));
        }

        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            int linhas;
            try
            {
                await using var cmd = new NpgsqlCommand("""
                    update grupos_solicitacao
                       set situacao = 'confirmado', rotulo = coalesce(@r, rotulo), chave = coalesce(@k, chave),
                           confirmado_por = coalesce(confirmado_por, usuario_autenticado()), confirmado_em = coalesce(confirmado_em, now())
                     where id = @g
                    """, c, tx);
                cmd.Parameters.AddWithValue("g", grupoId);
                cmd.Parameters.AddWithValue("r", (object?)texto ?? DBNull.Value);
                cmd.Parameters.AddWithValue("k", texto is null ? DBNull.Value : LeitorClassificacao.Chave(texto));
                await tx.SaveAsync("confirmar", t).ConfigureAwait(false);
                linhas = await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                await tx.RollbackAsync("confirmar", t).ConfigureAwait(false);
                return ResultadoOperacao.Conflito("já existe um grupo com esse rótulo neste número; use outro rótulo");
            }

            if (linhas == 0)
            {
                return new ResultadoOperacao(SituacaoOperacao.NaoEncontrada, "grupo não encontrado");
            }

            await EventoAsync(c, tx, "agrupamento_confirmado", new { grupo = grupoId, rotuloReescrito = texto is not null }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: grupoId);
        }, ct);
    }

    /// <summary>
    /// Vincula um item de conhecimento (criado pelo fluxo existente) ao grupo. Idempotente; mesma empresa (chave
    /// estrangeira composta); não muda o status do item nem o aprova.
    /// </summary>
    public Task<ResultadoOperacao> VincularConhecimentoAsync(UsuarioSupervisao usuario, Guid grupoId, Guid itemId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using (var item = new NpgsqlCommand("select 1 from itens_conhecimento where id = @i and natureza = 'fato'", c, tx))
            {
                item.Parameters.AddWithValue("i", itemId);
                if (await item.ExecuteScalarAsync(t).ConfigureAwait(false) is null)
                {
                    return new ResultadoOperacao(SituacaoOperacao.NaoEncontrada, "item de conhecimento não encontrado");
                }
            }

            await using var cmd = new NpgsqlCommand("update grupos_solicitacao set item_conhecimento_id = @i where id = @g", c, tx);
            cmd.Parameters.AddWithValue("g", grupoId);
            cmd.Parameters.AddWithValue("i", itemId);
            if (await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false) == 0)
            {
                return new ResultadoOperacao(SituacaoOperacao.NaoEncontrada, "grupo não encontrado");
            }

            await EventoAsync(c, tx, "agrupamento_vinculo_conhecimento", new { grupo = grupoId, item = itemId }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: grupoId);
        }, ct);
    }

    private static string Motivo(string problema) => problema switch
    {
        "vazio" => "informe um rótulo",
        "longo" => $"no máximo {LeitorClassificacao.MaximoRotulo} caracteres e {LeitorClassificacao.MaximoPalavrasRotulo} palavras",
        "caracteres" => "use uma linha só, com letras, números e pontuação comum",
        "dado_protegido" => "contém dado protegido",
        _ => "sem links, e-mails ou números longos",
    };

    private static async Task EventoAsync(NpgsqlConnection c, NpgsqlTransaction tx, string tipo, object dados, CancellationToken ct)
    {
        await using var ev = new NpgsqlCommand("insert into eventos_historico (tenant_id, tipo, dados) values (tenant_atual(), @tipo, jsonb_build_object('usuario', usuario_autenticado()::text) || @d::jsonb)", c, tx);
        ev.Parameters.AddWithValue("tipo", tipo);
        ev.Parameters.AddWithValue("d", JsonSerializer.Serialize(dados));
        await ev.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
