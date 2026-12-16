namespace Seceletesc.Dominio.Conversas;

/// <summary>Situação da primeira mensagem pendente da conversa (QA-12). Só leitura: nada aqui muda estado.</summary>
public enum SituacaoPendencia
{
    SemPendencia,
    AguardandoIa,
    EnvioNaFila,
    EnvioIncerto,
    Bloqueada,
    NumeroInativo,
    AnteriorALiberacao,
    SemTratamento,
}

/// <summary>Quem responde pela conversa no quadro de Atendimentos (QA-12).</summary>
public enum ResponsavelAtendimento
{
    Secretaria,
    AguardandoHumano,
    Humano,
}

/// <param name="PendenteDesde">Primeira mensagem do cliente sem resposta (nula: sem pendência).</param>
/// <param name="NaFilaIa">Há mensagem desta conversa na fila da IA.</param>
/// <param name="EnvioAberto">Há resposta (automática ou humana) aguardando envio.</param>
/// <param name="EnvioIncerto">Envio com resultado incerto depois da pendência.</param>
/// <param name="Bloqueada">Resposta bloqueada depois da pendência.</param>
/// <param name="ForaDeOperacao">Mensagem pendente recebida com o número inativo.</param>
/// <param name="LiberadaEm">Última liberação para a IA.</param>
public sealed record SinaisPendencia(
    DateTimeOffset? PendenteDesde, bool NaFilaIa, bool EnvioAberto, bool EnvioIncerto, bool Bloqueada, bool ForaDeOperacao, DateTimeOffset? LiberadaEm);

/// <summary>
/// Regra única do quadro de Atendimentos (QA Lote 03, QA-12): a coluna é de quem responde pela conversa. Conversa em
/// <see cref="EstadoConversa.Automatico"/> que a IA não vai tratar (número inativo, pendência anterior à liberação,
/// resposta bloqueada, envio incerto, retomada pelo celular) aguarda um humano. É só exibição: não transfere, não muda
/// estado, não notifica e não entra em permissão (decisões 41, 53 e 54; pendências MEL-032 e MEL-034).
/// </summary>
public static class ResponsabilidadeAtendimento
{
    /// <summary>
    /// Precedência (revisão preventiva, guardião 3 e seguranca B2): o que impede o tratamento automático vem antes do
    /// que indica tratamento em curso, para nada que a IA não vai tratar aparecer como "secretária".
    /// </summary>
    public static SituacaoPendencia Situacao(SinaisPendencia s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.PendenteDesde is not { } desde)
        {
            return SituacaoPendencia.SemPendencia;
        }

        if (s.EnvioIncerto)
        {
            return SituacaoPendencia.EnvioIncerto;
        }

        if (s.ForaDeOperacao)
        {
            return SituacaoPendencia.NumeroInativo;
        }

        if (s.EnvioAberto)
        {
            return SituacaoPendencia.EnvioNaFila;
        }

        if (s.NaFilaIa)
        {
            return SituacaoPendencia.AguardandoIa;
        }

        if (s.LiberadaEm is { } liberada && liberada > desde)
        {
            return SituacaoPendencia.AnteriorALiberacao;
        }

        return s.Bloqueada ? SituacaoPendencia.Bloqueada : SituacaoPendencia.SemTratamento;
    }

    public static ResponsavelAtendimento Responsavel(EstadoConversa estado, SituacaoPendencia situacao, bool retomadaAtiva) => estado switch
    {
        EstadoConversa.Humano => ResponsavelAtendimento.Humano,
        EstadoConversa.TransferenciaPendente => ResponsavelAtendimento.AguardandoHumano,
        _ when retomadaAtiva => ResponsavelAtendimento.AguardandoHumano,
        _ => situacao is SituacaoPendencia.SemPendencia or SituacaoPendencia.AguardandoIa or SituacaoPendencia.EnvioNaFila
            ? ResponsavelAtendimento.Secretaria
            : ResponsavelAtendimento.AguardandoHumano,
    };

    /// <summary>Código estável para a interface (só códigos; a tela mapeia para textos fixos).</summary>
    public static string Codigo(SituacaoPendencia s) => s switch
    {
        SituacaoPendencia.SemPendencia => "sem_pendencia",
        SituacaoPendencia.AguardandoIa => "aguardando_ia",
        SituacaoPendencia.EnvioNaFila => "envio_na_fila",
        SituacaoPendencia.EnvioIncerto => "envio_incerto",
        SituacaoPendencia.Bloqueada => "bloqueada",
        SituacaoPendencia.NumeroInativo => "numero_inativo",
        SituacaoPendencia.AnteriorALiberacao => "anterior_liberacao",
        SituacaoPendencia.SemTratamento => "sem_tratamento",
        _ => throw new ArgumentOutOfRangeException(nameof(s)),
    };

    public static string Codigo(ResponsavelAtendimento r) => r switch
    {
        ResponsavelAtendimento.Secretaria => "secretaria",
        ResponsavelAtendimento.AguardandoHumano => "aguardando_humano",
        ResponsavelAtendimento.Humano => "humano",
        _ => throw new ArgumentOutOfRangeException(nameof(r)),
    };
}
