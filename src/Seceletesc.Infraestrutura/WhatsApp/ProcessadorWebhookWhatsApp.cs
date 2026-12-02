using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.WhatsApp;

/// <summary>Resultado do processamento de um webhook: quantos eventos foram registrados, repetidos, ignorados ou recusados.</summary>
public sealed record ResultadoWebhook(int Registrados, int Repetidos, int Ignorados, int Recusados = 0);

/// <summary>
/// Distribui os eventos de um webhook já autenticado (assinatura conferida). Só registra: a resposta da IA é do
/// trabalhador da IA (fila durável). Tudo é idempotente (wamid ou HMAC), então a Meta pode reenviar sem efeito duplicado.
/// <list type="bullet">
/// <item>Número desconhecido, WABA desconhecida, campo não suportado, carga inválida e divergência de WABA: registro na
/// plataforma, só com metadados (nenhuma empresa vê).</item>
/// <item>Eventos da conta: na empresa da WABA, visíveis ao administrador (decisão 51).</item>
/// <item>Evento de cliente de número cadastrado que não entra na conversa por erro de dado: metadados na empresa dona do
/// número, visíveis ao administrador (decisão 50).</item>
/// </list>
/// </summary>
public sealed class ProcessadorWebhookWhatsApp(NpgsqlDataSource dataSourceApp, ProcessadorMensagemRecebida processador)
{
    private readonly ExecutorTenant _executor = new(dataSourceApp);

    /// <summary>Só eventos de cliente, sem origem (testes): número desconhecido é ignorado sem registro.</summary>
    public Task<ResultadoWebhook> ProcessarAsync(IReadOnlyList<EventoWhatsApp> eventos, CancellationToken ct = default) =>
        ProcessarAsync(new LoteWebhook(eventos, [], []), ct);

    public async Task<ResultadoWebhook> ProcessarAsync(LoteWebhook lote, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lote);
        var tenants = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        var divergenciasConferidas = new HashSet<string>(StringComparer.Ordinal);
        int registrados = 0, repetidos = 0, ignorados = 0, recusados = 0;

        foreach (var recusa in lote.Recusas)
        {
            await RegistrarRecusaAsync(recusa, ct).ConfigureAwait(false);
            recusados++;
        }

        foreach (var conta in lote.Contas)
        {
            if (await RegistrarContaAsync(conta, ct).ConfigureAwait(false))
            {
                registrados++;
            }
            else
            {
                recusados++;
            }
        }

        // Ecos primeiro (revisão da F4, S1): a resposta humana pelo celular silencia a IA antes de qualquer outra coisa
        // do mesmo lote ser processada.
        foreach (var evento in lote.Eventos.OrderBy(e => e is EcoAppWhatsApp ? 0 : 1))
        {
            if (!tenants.TryGetValue(evento.PhoneNumberId, out var tenant))
            {
                tenant = await ResolverTenantAsync(evento.PhoneNumberId, ct).ConfigureAwait(false);
                tenants[evento.PhoneNumberId] = tenant;
            }

            var tipo = LeitorWebhookWhatsApp.TipoDoEvento(evento);
            if (tenant is not { } t)
            {
                // Número desconhecido, ainda que de WABA cadastrada: a associação não está comprovada (decisão 50).
                if (evento.Origem is { } origem)
                {
                    await RegistrarRecusaAsync(new RecusaWebhook(origem.Campo, tipo, Identificador(evento.PhoneNumberId), "numero_desconhecido", origem.ChaveRecusa), ct).ConfigureAwait(false);
                }

                ignorados++;
                continue;
            }

            // entry.id diferente da WABA cadastrada do número: registrado na plataforma, sem bloquear (revisão da M1, S1).
            if (evento.Origem is { WabaEntrada: { } wabaEntrada } o && divergenciasConferidas.Add(evento.PhoneNumberId + "|" + wabaEntrada)
                && await WabaDoNumeroAsync(evento.PhoneNumberId, ct).ConfigureAwait(false) is { } wabaCadastrada
                && !string.Equals(wabaCadastrada, wabaEntrada, StringComparison.Ordinal))
            {
                await RegistrarRecusaAsync(new RecusaWebhook(o.Campo, tipo, Identificador(evento.PhoneNumberId), "divergencia_waba", o.ChaveRecusa), ct).ConfigureAwait(false);
            }

            bool novo;
            try
            {
                novo = await RegistrarAsync(evento, t, ct).ConfigureAwait(false);
            }
            catch (PostgresException e) when (e.SqlState.StartsWith("22", StringComparison.Ordinal) || e.SqlState.StartsWith("23", StringComparison.Ordinal))
            {
                // Erro determinístico de dado (repetir não adianta): o evento é recusado e os demais seguem. A empresa dona
                // do número fica sabendo (decisão 50), só com metadados. Erro transitório (conexão, deadlock) sobe e o
                // webhook responde 500 para a Meta reenviar o lote todo.
                if (evento.Origem is { } origem)
                {
                    await RegistrarClienteNaoRegistradoAsync(t, evento, origem, tipo, e.SqlState, ct).ConfigureAwait(false);
                }

                recusados++;
                continue;
            }

            if (novo)
            {
                registrados++;
            }
            else
            {
                repetidos++;
            }
        }

        return new ResultadoWebhook(registrados, repetidos, ignorados, recusados);
    }

    /// <summary>Carga assinada que não é JSON: registrada na plataforma (responde 200 para a Meta não reenviar).</summary>
    public Task RegistrarCargaInvalidaAsync(string chave, CancellationToken ct = default) =>
        RegistrarRecusaAsync(new RecusaWebhook(null, null, null, "carga_invalida", chave), ct);

    private async Task<bool> RegistrarAsync(EventoWhatsApp evento, Guid t, CancellationToken ct) =>
            evento switch
            {
                MensagemTextoWhatsApp m => (await processador.RegistrarAsync(new MensagemRecebida(t, m.WaIdCliente, m.Texto, m.Wamid, m.Em, m.PhoneNumberId), ct).ConfigureAwait(false)).Resultado
                    != ResultadoProcessamento.Duplicada,
                MensagemNaoTextoWhatsApp m => await processador.RegistrarNaoTextoAsync(t, m.WaIdCliente, m.Tipo, m.Wamid, m.Em, m.PhoneNumberId, ct).ConfigureAwait(false)
                    != ResultadoProcessamento.Duplicada,
                EcoAppWhatsApp e => await processador.RegistrarEcoAsync(t, e.WaIdCliente, e.Texto, e.Tipo, e.Wamid, e.Em, e.PhoneNumberId, ct).ConfigureAwait(false)
                    != ResultadoProcessamento.Duplicada,
                StatusWhatsApp s => await processador.RegistrarStatusAsync(t, s.Wamid, s.Status, s.Em, s.ErroCodigo, ct).ConfigureAwait(false),
                _ => false,
            };

    private async Task<bool> RegistrarContaAsync(OcorrenciaConta conta, CancellationToken ct)
    {
        Guid? tenant;
        await using (var c = await dataSourceApp.OpenConnectionAsync(ct).ConfigureAwait(false))
        await using (var cmd = new NpgsqlCommand("select resolver_tenant_por_waba(@w)", c))
        {
            cmd.Parameters.AddWithValue("w", conta.WabaId);
            tenant = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is Guid g ? g : null;
        }

        if (tenant is not { } t)
        {
            await RegistrarRecusaAsync(new RecusaWebhook(conta.Campo, null, Identificador(conta.WabaId), "waba_desconhecida", conta.Chave), ct).ConfigureAwait(false);
            return false;
        }

        await InserirOcorrenciaAsync(t, "conta", conta.WabaId, null, conta.Campo, conta.Evento, conta.Detalhe, conta.Chave, ct).ConfigureAwait(false);
        return true;
    }

    private Task<int> RegistrarClienteNaoRegistradoAsync(Guid tenant, EventoWhatsApp evento, OrigemWebhook origem, string tipo, string sqlState, CancellationToken ct) =>
        InserirOcorrenciaAsync(tenant, "cliente_nao_registrado", null, Identificador(evento.PhoneNumberId), origem.Campo, tipo.ToUpperInvariant(),
            sqlState.All(char.IsAsciiLetterOrDigit) ? sqlState.ToUpperInvariant() : null, origem.ChaveEvento, ct);

    private Task<int> InserirOcorrenciaAsync(Guid tenant, string origem, string? waba, string? numero, string campo, string evento, string? detalhe, string chave, CancellationToken ct) =>
        _executor.ExecutarAsync(tenant, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand("""
                insert into ocorrencias_whatsapp (tenant_id, origem, waba_id, phone_number_id, campo, evento, detalhe, chave)
                values (@t, @o, @w, @n, @c, @e, @d, @k)
                on conflict do nothing
                """, c, tx);
            cmd.Parameters.AddWithValue("t", tenant);
            cmd.Parameters.AddWithValue("o", origem);
            cmd.Parameters.AddWithValue("w", (object?)waba ?? DBNull.Value);
            cmd.Parameters.AddWithValue("n", (object?)numero ?? DBNull.Value);
            cmd.Parameters.AddWithValue("c", campo);
            cmd.Parameters.AddWithValue("e", evento);
            cmd.Parameters.AddWithValue("d", (object?)detalhe ?? DBNull.Value);
            cmd.Parameters.AddWithValue("k", chave);
            // Sem alvo no "on conflict": com alvo, o Postgres exige SELECT, que a aplicação não tem (só grava). A única
            // restrição única além do id aleatório é (tenant_id, chave), então o efeito é o mesmo (REG-021).
            return await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
        }, ct);

    private async Task RegistrarRecusaAsync(RecusaWebhook recusa, CancellationToken ct)
    {
        await using var c = await dataSourceApp.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select registrar_evento_recusado(@c, @t, @i, @m, @k)", c);
        cmd.Parameters.AddWithValue("c", (object?)recusa.Campo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("t", (object?)recusa.Tipo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("i", (object?)recusa.Identificador ?? DBNull.Value);
        cmd.Parameters.AddWithValue("m", recusa.Motivo);
        cmd.Parameters.AddWithValue("k", recusa.Chave);
        await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    private async Task<Guid?> ResolverTenantAsync(string phoneNumberId, CancellationToken ct)
    {
        await using var c = await dataSourceApp.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select resolver_tenant_por_phone_number_id(@p)", c);
        cmd.Parameters.AddWithValue("p", phoneNumberId);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is Guid g ? g : null;
    }

    private async Task<string?> WabaDoNumeroAsync(string phoneNumberId, CancellationToken ct)
    {
        await using var c = await dataSourceApp.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select waba_do_numero(@p)", c);
        cmd.Parameters.AddWithValue("p", phoneNumberId);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }

    /// <summary>Identificador da Meta no formato aceito pelo registro; fora dele, não é guardado.</summary>
    private static string? Identificador(string? v) => v is { Length: > 0 and <= 64 } && v.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-') ? v : null;
}
