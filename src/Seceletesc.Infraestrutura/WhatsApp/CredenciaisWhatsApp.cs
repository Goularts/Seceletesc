using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Criptografia;

namespace Seceletesc.Infraestrutura.WhatsApp;

/// <summary>Credencial de envio de um número já decifrada. Existe só durante o envio; nunca vai para log.</summary>
public sealed class CredencialEnvio(string wabaId, string token)
{
    public string WabaId { get; } = wabaId;

    public string Token { get; } = token;

    public override string ToString() => "CredencialEnvio { WabaId = " + WabaId + ", Token = *** }";
}

/// <summary>Resultado da leitura: o número está liberado para esta mensagem? E a credencial decifrou com a chave atual?</summary>
public sealed record LeituraCredencial(bool NumeroLiberado, CredencialEnvio? Credencial);

/// <summary>Executa o envio com a credencial do número, dentro da transação que a leu e travou (ver <see cref="RepositorioCredenciaisWhatsApp"/>).</summary>
public delegate Task<T> ExecutarComCredencial<T>(Guid tenantId, string phoneNumberId, DateTimeOffset criadaEm, Func<LeituraCredencial, CancellationToken, Task<T>> acao, CancellationToken ct);

/// <summary>
/// Credencial de envio de um número da empresa (plano técnico, seção 4.13). O banco só devolve a cifra quando as três
/// etapas estão cumpridas e a mensagem não é anterior ao marco de reativação (decisões 45 a 47); a decifragem é feita
/// aqui, com a chave da configuração. A leitura trava número, conta e credencial em modo compartilhado, e a ação (a
/// chamada HTTP) roda na mesma transação: desligar o envio ou revogar espera o envio em curso terminar.
/// </summary>
public sealed class RepositorioCredenciaisWhatsApp(NpgsqlDataSource dataSourceWorker, CifradorCredenciais cifrador)
{
    private readonly ExecutorTenant _executor = new(dataSourceWorker);

    /// <summary>Espera máxima por uma operação do operador que trava o número: depois disso, falha antes do HTTP (não submetida).</summary>
    public static readonly TimeSpan EsperaMaximaTrava = TimeSpan.FromSeconds(5);

    /// <remarks>
    /// A transação abre, trava e confirma com <see cref="CancellationToken.None"/>; só a ação recebe <paramref name="ct"/>
    /// (prazo do HTTP). Assim o fim do prazo nunca cancela o commit de uma transação que só travou (revisão final da M2, S-B3).
    /// </remarks>
    public Task<T> ExecutarComCredencialAsync<T>(Guid tenantId, string phoneNumberId, DateTimeOffset criadaEm, Func<LeituraCredencial, CancellationToken, Task<T>> acao, CancellationToken ct) =>
        _executor.ExecutarAsync(tenantId, async (c, tx, _) =>
        {
            var t = ct;
            await using (var espera = new NpgsqlCommand("select set_config('lock_timeout', @l, true)", c, tx))
            {
                espera.Parameters.AddWithValue("l", ((int)EsperaMaximaTrava.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms");
                await espera.ExecuteScalarAsync(t).ConfigureAwait(false);
            }

            LeituraCredencial leitura;
            await using (var cmd = new NpgsqlCommand("select waba_id, token_cifrado, chave_id from credencial_envio(@p, @c)", c, tx))
            {
                cmd.Parameters.AddWithValue("p", phoneNumberId);
                cmd.Parameters.AddWithValue("c", criadaEm);
                await using var r = await cmd.ExecuteReaderAsync(t).ConfigureAwait(false);
                if (!await r.ReadAsync(t).ConfigureAwait(false))
                {
                    leitura = new LeituraCredencial(false, null);
                }
                else
                {
                    var waba = r.GetString(0);
                    var cifrado = r.GetFieldValue<byte[]>(1);
                    var token = string.Equals(r.GetString(2), cifrador.ChaveId, StringComparison.Ordinal) ? cifrador.Decifrar(cifrado, tenantId, waba) : null;
                    leitura = new LeituraCredencial(true, token is null ? null : new CredencialEnvio(waba, token));
                }
            }

            return await acao(leitura, t).ConfigureAwait(false);
        }, CancellationToken.None);

    /// <summary>Só a leitura (testes e diagnóstico). Nulo quando o número não está liberado ou a credencial não decifra.</summary>
    public Task<CredencialEnvio?> ObterParaEnvioAsync(Guid tenantId, string phoneNumberId, DateTimeOffset criadaEm, CancellationToken ct) =>
        ExecutarComCredencialAsync(tenantId, phoneNumberId, criadaEm, (l, _) => Task.FromResult(l.Credencial), ct);
}

/// <summary>
/// Gateway usado quando o envio está ligado mas a chave das credenciais falta ou é inválida (revisão da M1, S2): recusa
/// tudo de forma definitiva, sem chamar a Meta, para que cada mensagem seja cancelada e vá para a supervisão.
/// </summary>
public sealed class GatewaySemCredenciais : Aplicacao.Envio.IGatewayWhatsApp
{
    public Task<Aplicacao.Envio.ResultadoEnvio> EnviarTextoAsync(Guid tenantId, string? numeroOrigem, string waIdDestino, string texto, DateTimeOffset criadaEm, CancellationToken ct) =>
        Task.FromResult(new Aplicacao.Envio.ResultadoEnvio(Aplicacao.Envio.SituacaoEnvio.FalhaDefinitiva, null, "chave das credenciais ausente ou inválida"));
}
