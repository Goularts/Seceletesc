using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Laboratorio.Simulador;

/// <summary>
/// Emite os status de entrega (sent, delivered, read ou failed) das mensagens que saíram pelo transporte do
/// laboratório, pelo webhook real e assinados, só depois de o envio aparecer registrado no banco: sem corrida com o
/// commit do trabalhador de envio (um "failed" antes do registro não acharia a conversa para transferir).
/// </summary>
public sealed partial class EmissorStatusLaboratorio(
    TransporteLaboratorio transporte, CatalogoLaboratorio catalogo, EntradaSimulada entrada, TimeProvider relogio,
    ILogger<EmissorStatusLaboratorio> logger) : BackgroundService
{
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var s in transporte.StatusPendentes.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await TratarAsync(s, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // O laço não pode morrer: o status perdido só deixa a caixa do cliente em "aceita".
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogFalha(logger, e.GetType().Name);
            }
        }
    }

    private async Task TratarAsync(StatusPendente s, CancellationToken ct)
    {
        if (!await catalogo.EnvioRegistradoAsync(s.Wamid, ct).ConfigureAwait(false))
        {
            if (relogio.GetUtcNow() - s.CriadoEm < EsperaMaxima)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), ct).ConfigureAwait(false);
                transporte.Reenfileirar(s);
            }

            return;
        }

        var numero = (await catalogo.NumerosAsync(ct).ConfigureAwait(false)).FirstOrDefault(n => n.Numero == s.Numero);
        if (numero is null)
        {
            return;
        }

        foreach (var status in s.Falhar ? ["failed"] : new[] { "sent", "delivered", "read" })
        {
            await entrada.EnviarStatusAsync(numero.Waba, s.Numero, s.WaId, s.Wamid, status, ct).ConfigureAwait(false);
            transporte.AtualizarStatus(s.Numero, s.WaId, s.Wamid, status switch { "sent" => "enviada", "delivered" => "entregue", "read" => "lida", _ => "falhou" });
        }
    }

    [LoggerMessage(5001, LogLevel.Warning, "Laboratório: falha ao emitir status ({Tipo})")]
    private static partial void LogFalha(ILogger logger, string tipo);
}
