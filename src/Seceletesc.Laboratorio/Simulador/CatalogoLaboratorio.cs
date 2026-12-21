using Npgsql;

namespace Seceletesc.Laboratorio.Simulador;

/// <summary>Número fictício do laboratório e a empresa dona (lido do banco do laboratório, nunca da requisição).</summary>
public sealed record NumeroLaboratorio(string Numero, Guid TenantId, string Waba, bool Operacional);

/// <summary>
/// Consulta do banco do laboratório pelas funções do esquema <c>laboratorio</c> (criadas pela ferramenta local só no
/// banco do laboratório). Usada para ligar um número à empresa do usuário e para o emissor de status.
/// </summary>
public sealed class CatalogoLaboratorio(NpgsqlDataSource worker)
{
    public async Task<IReadOnlyList<NumeroLaboratorio>> NumerosAsync(CancellationToken ct)
    {
        await using var c = await worker.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select numero, tenant_id, waba_id, operacional from laboratorio.numeros() order by numero", c);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var lista = new List<NumeroLaboratorio>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            lista.Add(new NumeroLaboratorio(r.GetString(0), r.GetGuid(1), r.GetString(2), r.GetBoolean(3)));
        }

        return lista;
    }

    public async Task<NumeroLaboratorio?> NumeroDaEmpresaAsync(Guid tenantId, string? numero, CancellationToken ct) =>
        numero is null ? null : (await NumerosAsync(ct).ConfigureAwait(false)).FirstOrDefault(n => n.Numero == numero && n.TenantId == tenantId);

    /// <summary>O envio deste wamid já está registrado (o status só é emitido depois do commit).</summary>
    public async Task<bool> EnvioRegistradoAsync(string wamid, CancellationToken ct)
    {
        await using var c = await worker.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("select laboratorio.envio_registrado(@w)", c);
        cmd.Parameters.AddWithValue("w", wamid);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
    }
}
