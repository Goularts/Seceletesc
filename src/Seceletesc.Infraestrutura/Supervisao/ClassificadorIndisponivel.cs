using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>
/// Classificador quando não há motor configurado (API sem provedor). O agrupamento responde "indisponível" sem
/// reservar nem marcar nada; nunca há classificador substituto (decisão 67, revisão preventiva do lote 04, seguranca 9).
/// </summary>
public sealed class ClassificadorIndisponivel : IClassificadorSolicitacao
{
    public bool Disponivel => false;

    public Task<RespostaMotor> ClassificarAsync(ContextoClassificacao contexto, CancellationToken ct) =>
        Task.FromResult(RespostaMotor.Falhou(TipoFalhaMotor.Indisponivel, new MetadadosMotor("nenhum", "nenhum")));
}
