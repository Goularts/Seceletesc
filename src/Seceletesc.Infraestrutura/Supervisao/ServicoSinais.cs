using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>Mensagem do próprio usuário que não saiu (cancelada ou incerta), para ele saber que o cliente pode não ter recebido.</summary>
public sealed record MensagemNaoEnviada(Guid Id, Guid ConversaId, string Status, string? MotivoCodigo, string? Motivo, DateTimeOffset CriadaEm, DateTimeOffset AtualizadaEm);

/// <summary>Evento operacional da conta do WhatsApp ou evento de cliente que não entrou na conversa (decisões 50 e 51).</summary>
public sealed record OcorrenciaWhatsApp(Guid Id, string Origem, string? WabaId, string? PhoneNumberId, string Campo, string Evento, string? Detalhe, DateTimeOffset RecebidaEm);

/// <summary>
/// Sinais do painel da M2. Roda com o papel seceletesc_supervisao, numa transação autenticada pela credencial do usuário:
/// o banco confere a identidade e o papel (decisão 38; invariante 26).
/// </summary>
public sealed class ServicoSinais(NpgsqlDataSource dataSourceSupervisao)
{
    public const int MaximoMensagensPorVisto = 100;

    private readonly ExecutorTenant _executor = new(dataSourceSupervisao);

    /// <summary>
    /// "Visto" compartilhado (decisões 43 e 52): o cliente informa as mensagens sinalizadas que exibiu. Só quem pode ver o
    /// conteúdo marca (supervisor, administrador ou o atendente responsável); o banco grava autor e horário. Marcar como
    /// visto não assume, não resolve, não encerra e não muda a atribuição. Mensagem já vista fica como está.
    /// </summary>
    public async Task<ResultadoOperacao> MarcarVistoAsync(UsuarioSupervisao usuario, Guid conversaId, IReadOnlyList<Guid>? mensagens, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (mensagens is null || mensagens.Count == 0 || mensagens.Count > MaximoMensagensPorVisto)
        {
            return ResultadoOperacao.Invalida($"informe de 1 a {MaximoMensagensPorVisto} mensagens sinalizadas exibidas");
        }

        var ids = mensagens.Distinct().ToArray();
        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            // Atendente: só a conversa atribuída a ele (o resumo das não atribuídas não mostra o conteúdo).
            if (!await ServicoSupervisao.PodeAtuarNaConversaAsync(c, tx, usuario, conversaId, t).ConfigureAwait(false))
            {
                return ResultadoOperacao.NaoEncontrada;
            }

            await using (var conferir = RepositorioNucleo.Cmd(c, tx, """
                select count(*) from mensagens_fora_de_operacao where conversa_id = @c and mensagem_id = any(@ids)
                """))
            {
                conferir.Parameters.AddWithValue("c", conversaId);
                conferir.Parameters.AddWithValue("ids", ids);
                if ((long)(await conferir.ExecuteScalarAsync(t).ConfigureAwait(false))! != ids.Length)
                {
                    return ResultadoOperacao.Invalida("só mensagens sinalizadas desta conversa podem ser marcadas como vistas");
                }
            }

            int novas;
            await using (var cmd = RepositorioNucleo.Cmd(c, tx, """
                insert into visualizacoes_sinal (tenant_id, mensagem_id, conversa_id, usuario_id)
                select @t, x, @c, usuario_autenticado() from unnest(@ids) x
                on conflict (tenant_id, mensagem_id) do nothing
                """))
            {
                cmd.Parameters.AddWithValue("t", usuario.TenantId);
                cmd.Parameters.AddWithValue("c", conversaId);
                cmd.Parameters.AddWithValue("ids", ids);
                novas = await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }

            if (novas > 0)
            {
                await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, conversaId, "sinal_visto",
                    new { usuario = usuario.Id, mensagens = novas }, t).ConfigureAwait(false);
            }

            return new ResultadoOperacao(SituacaoOperacao.Ok, novas == 0 ? "mensagens já marcadas como vistas" : null);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Mensagens do próprio usuário que não saíram (decisão 46 e revisão preventiva da M2, S15): canceladas (inclusive
    /// por serem anteriores à reativação) ou incertas. Ele decide se escreve de novo.
    /// </summary>
    public Task<IReadOnlyList<MensagemNaoEnviada>> ListarMinhasNaoEnviadasAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return _executor.ExecutarAutenticadoAsync<IReadOnlyList<MensagemNaoEnviada>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = RepositorioNucleo.Cmd(c, tx, """
                select id, conversa_id, status, motivo_codigo, motivo, criada_em, atualizada_em
                  from outbox where autor_id = usuario_autenticado() and status in ('cancelada', 'incerta')
                 order by atualizada_em desc limit 50
                """);
            var lista = new List<MensagemNaoEnviada>();
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                lista.Add(new MensagemNaoEnviada(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.GetFieldValue<DateTimeOffset>(5), r.GetFieldValue<DateTimeOffset>(6)));
            }

            return lista;
        }, ct);
    }

    /// <summary>
    /// Eventos da conta do WhatsApp e eventos de cliente que não entraram na conversa (decisões 50 e 51). Só o
    /// administrador da empresa; o banco aplica a mesma regra (política de RLS).
    /// </summary>
    public async Task<(ResultadoOperacao Resultado, IReadOnlyList<OcorrenciaWhatsApp> Ocorrencias)> ListarOcorrenciasAsync(UsuarioSupervisao usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.EhAdministrador)
        {
            return (ResultadoOperacao.Proibida("eventos da conta do WhatsApp: só o administrador da empresa"), []);
        }

        var lista = await _executor.ExecutarAutenticadoAsync<IReadOnlyList<OcorrenciaWhatsApp>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = RepositorioNucleo.Cmd(c, tx, """
                select id, origem, waba_id, phone_number_id, campo, evento, detalhe, recebida_em
                  from ocorrencias_whatsapp order by recebida_em desc limit 200
                """);
            var itens = new List<OcorrenciaWhatsApp>();
            await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
            while (await r.ReadAsync(t).ConfigureAwait(false))
            {
                itens.Add(new OcorrenciaWhatsApp(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                    r.GetString(4), r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetFieldValue<DateTimeOffset>(7)));
            }

            return itens;
        }, ct).ConfigureAwait(false);
        return (new ResultadoOperacao(SituacaoOperacao.Ok), lista);
    }
}
