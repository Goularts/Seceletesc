namespace Seceletesc.Infraestrutura.Nucleo;

/// <summary>
/// Margem do marco de reativação (decisão 44; função margem_reativacao() da migração 0012). O horário da mensagem vem da
/// Meta em segundos inteiros, truncado (só antecipa a mensagem, o que é conservador), e o relógio da Meta pode estar
/// adiantado em relação ao do banco. Só é processável a mensagem recebida a partir de operacional_desde + margem; antes
/// disso é ambígua: registrada e sinalizada, sem IA. A margem só aumenta o que fica sinalizado.
/// </summary>
public static class MarcoReativacao
{
    public static readonly TimeSpan Margem = TimeSpan.FromSeconds(2);
}
