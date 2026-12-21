using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Laboratorio.Motor;

/// <summary>
/// Situação do motor para o painel, verificada no máximo a cada <see cref="Validade"/> (o painel consulta com frequência).
/// Falha na verificação é "indisponível", nunca exceção para a tela.
/// </summary>
public sealed class SituacaoMotorCache(IVerificadorMotor verificador, TimeProvider relogio) : IDisposable
{
    public static readonly TimeSpan Validade = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _trava = new(1, 1);
    private SituacaoMotor? _ultima;

    public async Task<SituacaoMotor> ObterAsync(CancellationToken ct)
    {
        if (_ultima is { } u && relogio.GetUtcNow() - u.VerificadoEm < Validade)
        {
            return u;
        }

        await _trava.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_ultima is { } v && relogio.GetUtcNow() - v.VerificadoEm < Validade)
            {
                return v;
            }

            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(TimeSpan.FromSeconds(5));
                _ultima = await verificador.VerificarAsync(limite.Token).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // painel: qualquer falha da verificação é "indisponível"
            catch (Exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                _ultima = new SituacaoMotor(false, "desconhecido", "desconhecido", "não foi possível verificar o motor", relogio.GetUtcNow());
            }

            return _ultima;
        }
        finally
        {
            _trava.Release();
        }
    }

    public void Dispose() => _trava.Dispose();
}
