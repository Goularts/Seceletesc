using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Infraestrutura.Nucleo;

/// <summary>
/// Motor de IA quando nenhum provedor está configurado: falha técnica "indisponível", registrada; a conversa vai
/// para supervisão (falha fechada). Nada é enviado ao cliente pela IA.
/// </summary>
public sealed class MotorIaIndisponivel : IMotorIA
{
    public static readonly MetadadosMotor Metadados = new("nenhum", "nenhum");

    public Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct) =>
        Task.FromResult(RespostaMotor.Falhou(TipoFalhaMotor.Indisponivel, Metadados));
}
