using System.Collections.Concurrent;
using System.Diagnostics;
using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Laboratorio.Motor;

/// <summary>Medição de uma chamada ao motor, sem conteúdo (nem mensagem, nem rascunho).</summary>
public sealed record MedicaoMotor(DateTimeOffset Em, long Milissegundos, string Resultado, string Modo);

/// <summary>
/// Decorador que mede o motor (latência e resultado), sem guardar conteúdo. Serve a qualquer motor, inclusive a um
/// provedor real futuro. Tokens e custo não existem no motor simulado e aparecem como indisponíveis.
/// </summary>
public sealed class MotorMedido(IMotorIA interno, TimeProvider relogio) : IMotorIA
{
    public const int MaximoMedicoes = 5000;

    private readonly ConcurrentQueue<MedicaoMotor> _medicoes = new();

    public IReadOnlyCollection<MedicaoMotor> Medicoes => _medicoes;

    public async Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var modo = MotorLaboratorio.ModoDa(contexto.MensagemAResponder ?? "");
        var inicio = Stopwatch.GetTimestamp();
        try
        {
            var r = await interno.GerarAsync(contexto, ct).ConfigureAwait(false);
            Registrar(r.Falha is { } falha ? "falha_" + falha.ToString().ToLowerInvariant() : "gerado", modo, inicio);
            return r;
        }
        catch (OperationCanceledException)
        {
            Registrar("tempo_esgotado", modo, inicio);
            throw;
        }
        catch
        {
            Registrar("falha", modo, inicio);
            throw;
        }
    }

    private void Registrar(string resultado, string modo, long inicio)
    {
        _medicoes.Enqueue(new MedicaoMotor(relogio.GetUtcNow(), (long)Stopwatch.GetElapsedTime(inicio).TotalMilliseconds, resultado, modo));
        while (_medicoes.Count > MaximoMedicoes && _medicoes.TryDequeue(out _))
        {
        }
    }
}
