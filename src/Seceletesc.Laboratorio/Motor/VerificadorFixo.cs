using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Laboratorio.Motor;

/// <summary>Situação de um motor sempre disponível no processo (o simulado do laboratório).</summary>
public sealed class VerificadorFixo(MetadadosMotor metadados, TimeProvider relogio) : IVerificadorMotor
{
    public Task<SituacaoMotor> VerificarAsync(CancellationToken ct) =>
        Task.FromResult(new SituacaoMotor(true, metadados.Provedor, metadados.Modelo, "disponível (motor simulado)", relogio.GetUtcNow()));
}
