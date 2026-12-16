namespace Seceletesc.Dominio.Tenants;

/// <summary>
/// Fusos aceitos no cadastro da empresa (QA Lote 01, MEL-035): lista fechada de fusos IANA do Brasil, igual ao
/// <c>check</c> de <c>perfis_empresa</c>. <see cref="Resolver"/> é chamado na inicialização para todos: se o sistema
/// não conhecer algum, o processo não sobe (nunca troca silenciosa pelo fuso padrão).
/// </summary>
public static class FusosHorarios
{
    public static IReadOnlyList<string> Permitidos { get; } =
    [
        "America/Sao_Paulo", "America/Bahia", "America/Fortaleza", "America/Recife", "America/Maceio",
        "America/Belem", "America/Araguaina", "America/Santarem", "America/Manaus", "America/Cuiaba",
        "America/Campo_Grande", "America/Porto_Velho", "America/Boa_Vista", "America/Rio_Branco",
        "America/Eirunepe", "America/Noronha",
    ];

    public static bool EhPermitido(string? fuso) => fuso is not null && Permitidos.Contains(fuso, StringComparer.Ordinal);

    public static TimeZoneInfo Resolver(string fuso) =>
        EhPermitido(fuso) ? TimeZoneInfo.FindSystemTimeZoneById(fuso) : throw new ArgumentException($"Fuso não permitido: {fuso}", nameof(fuso));

    /// <summary>Confere que o sistema resolve todos os fusos da lista (chamado na inicialização).</summary>
    public static void ConferirTodos()
    {
        foreach (var f in Permitidos)
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(f);
        }
    }
}
