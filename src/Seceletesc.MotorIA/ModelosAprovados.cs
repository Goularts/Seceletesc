namespace Seceletesc.MotorIA;

/// <summary>
/// Modelos locais aprovados para o motor real (decisão 67) e o digest esperado de cada um, versionados no código: a
/// configuração só escolhe o modelo desta lista e nunca informa o digest. Digest diferente do esperado é
/// <c>ModeloAlterado</c> (revisão preventiva, seguranca 9). Trocar ou acrescentar um modelo é mudança revisada no PR.
/// </summary>
public static class ModelosAprovados
{
    public static readonly IReadOnlyDictionary<string, string> Digests = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["qwen3:8b"] = "500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41",
        ["deepseek-r1:8b"] = "6995872bfe4c521a67b32da386cd21d5c6e819b6e0d62f79f64ec83be99f5763",
    };
}
