using System.Text.RegularExpressions;

namespace Seceletesc.Dominio.Contratos;

/// <summary>Uma mensagem do histórico desta conversa, já sem dados protegidos.</summary>
public sealed record MensagemContexto(string Autor, string TextoMascarado, DateTimeOffset Em);

/// <summary>
/// Um conhecimento que o modelo pode usar e citar. <see cref="Referencia"/> é a referência curta desta chamada
/// ("F1", "F2"), atribuída pelo núcleo: o modelo cita a referência e o núcleo a resolve para item e versão
/// (revisão preventiva do MVP de IA, ARQ-5). Vazia nos contextos montados à mão (testes antigos).
/// </summary>
public sealed record ConhecimentoContexto(Guid ItemId, int Versao, string Assunto, string Conteudo)
{
    public string Referencia { get; init; } = string.Empty;
}

/// <summary>
/// Orientação de resposta aprovada (decisão 81 a) de um conhecimento entregue nesta chamada. Vai ao modelo como
/// instrução de forma, dentro do item a que pertence (<see cref="ReferenciaFonte"/>), nunca como fato nem como fonte
/// citável. O texto já passou pelas recusas de conteúdo (<see cref="Conhecimento.RegrasOrientacao"/>).
/// </summary>
public sealed record OrientacaoContexto(string ReferenciaFonte, string Finalidade, string Texto);

/// <summary>
/// Data e hora locais informadas pelo backend (decisão 69). São a única fonte de "hoje", "amanhã", dia da semana e
/// números de data aceitos numa resposta informativa.
/// </summary>
public sealed record ContextoTemporal(DateTimeOffset AgoraLocal, string Fuso)
{
    private static readonly string[] Dias = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];
    private static readonly string[] Meses = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    public DateOnly Hoje => DateOnly.FromDateTime(AgoraLocal.DateTime);

    public DateOnly Amanha => Hoje.AddDays(1);

    public static string DiaDaSemana(DateOnly d) => Dias[(int)d.DayOfWeek];

    public static string Mes(DateOnly d) => Meses[d.Month - 1];

    /// <summary>Texto com tudo o que o backend afirma sobre a data: entra como "fonte" das datas na validação.</summary>
    public string Descricao() =>
        $"hoje {DiaDaSemana(Hoje)} {Hoje.Day} de {Mes(Hoje)} de {Hoje.Year} {Hoje:dd/MM/yyyy}; "
        + $"amanhã {DiaDaSemana(Amanha)} {Amanha.Day} de {Mes(Amanha)} de {Amanha.Year} {Amanha:dd/MM/yyyy}";
}

/// <summary>
/// Tudo o que o modelo recebe. Montado pelo backend: só esta conversa, só conhecimento elegível, sem telefone, sem
/// identificador de empresa, conversa ou cliente, sem apelido e sem dados protegidos (plano técnico, seção 4.2).
/// As permissões e a contagem de esclarecimentos aqui são só orientação ao modelo: o validador as relê do banco.
/// </summary>
/// <param name="MensagemAResponder">
/// Texto (já mascarado) da mensagem que esta resposta atende. Numa mensagem que chegou fora de ordem, ela não é a última
/// do histórico: o motor precisa saber qual responder.
/// </param>
public sealed record ContextoModelo(
    IReadOnlyList<MensagemContexto> Historico,
    IReadOnlyList<ConhecimentoContexto> Conhecimentos,
    IReadOnlyList<string> AssuntosAutonomos,
    string? MensagemAResponder = null)
{
    public IReadOnlyList<string> AssuntosExigemHumano { get; init; } = [];

    public ContextoTemporal? Temporal { get; init; }

    public bool RespostaSocialPermitida { get; init; }

    public bool EsclarecimentoPermitido { get; init; }

    public int EsclarecimentosFeitos { get; init; }

    /// <summary>Orientações de resposta dos conhecimentos entregues (no máximo 5 por item e 15 no total).</summary>
    public IReadOnlyList<OrientacaoContexto> Orientacoes { get; init; } = [];
}

/// <summary>Falhas técnicas do motor: distintas de um pedido que exige humano (pedido do Victor, 2026-12-10).</summary>
public enum TipoFalhaMotor
{
    Indisponivel,
    ModeloAusente,
    TempoEsgotado,
    Sobrecarga,
    RespostaProvedorInvalida,
    ContextoTruncado,
    ModeloAlterado,
    Excecao,
}

/// <summary>
/// Metadados técnicos de uma chamada, com campos fixos e sem conteúdo (nem mensagem, nem rascunho, nem erro do
/// provedor). <see cref="Saneados"/> descarta o que não tiver o formato esperado antes de gravar.
/// </summary>
public sealed partial record MetadadosMotor(
    string Provedor,
    string Modelo,
    string? Digest = null,
    int? TokensEntrada = null,
    int? TokensSaida = null,
    long? DuracaoCargaMs = null,
    long? DuracaoGeracaoMs = null,
    string? VersaoInstrucao = null)
{
    public static MetadadosMotor Desconhecido { get; } = new("desconhecido", "desconhecido");

    public MetadadosMotor Saneados() => new(
        Identificador().IsMatch(Provedor) ? Provedor : "desconhecido",
        Identificador().IsMatch(Modelo) ? Modelo : "desconhecido",
        Digest is not null && DigestValido().IsMatch(Digest) ? Digest : null,
        TokensEntrada is >= 0 and <= 10_000_000 ? TokensEntrada : null,
        TokensSaida is >= 0 and <= 10_000_000 ? TokensSaida : null,
        DuracaoCargaMs is >= 0 and <= 86_400_000 ? DuracaoCargaMs : null,
        DuracaoGeracaoMs is >= 0 and <= 86_400_000 ? DuracaoGeracaoMs : null,
        VersaoInstrucao is not null && Identificador().IsMatch(VersaoInstrucao) ? VersaoInstrucao : null);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._:\-]{0,63}$", RegexOptions.None, 200)]
    private static partial Regex Identificador();

    [GeneratedRegex(@"^(sha256:)?[a-f0-9]{12,64}$", RegexOptions.None, 200)]
    private static partial Regex DigestValido();
}

/// <summary>
/// Resultado de uma chamada ao motor: o rascunho bruto (JSON, lido só pelo leitor estrito do backend) ou uma falha
/// técnica tipificada. Nunca as duas coisas.
/// </summary>
public sealed record RespostaMotor
{
    private RespostaMotor(string? rascunho, TipoFalhaMotor? falha, MetadadosMotor metadados)
    {
        Rascunho = rascunho;
        Falha = falha;
        Metadados = metadados;
    }

    public string? Rascunho { get; }

    public TipoFalhaMotor? Falha { get; }

    public MetadadosMotor Metadados { get; }

    public static RespostaMotor Sucesso(string rascunho, MetadadosMotor metadados) =>
        new(rascunho ?? throw new ArgumentNullException(nameof(rascunho)), null, metadados ?? throw new ArgumentNullException(nameof(metadados)));

    public static RespostaMotor Falhou(TipoFalhaMotor falha, MetadadosMotor metadados) =>
        new(null, falha, metadados ?? throw new ArgumentNullException(nameof(metadados)));
}

/// <summary>
/// Motor de IA (plug-in). Devolve uma proposta, nunca envia nada, não acessa banco e não muda estado. Não conhece a
/// empresa: o <see cref="IResolvedorMotor"/> escolhe o motor fora do contrato.
/// </summary>
public interface IMotorIA
{
    Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct);
}

/// <summary>
/// Escolhe o motor de uma empresa. Hoje é fixo (um motor por processo); é o encaixe para configuração por empresa.
/// Nunca cai em outro motor quando o configurado falha (decisão 67).
/// </summary>
public interface IResolvedorMotor
{
    ValueTask<IMotorIA> ObterAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>Resolvedor de um motor só, para todas as empresas.</summary>
public sealed class ResolvedorFixo(IMotorIA motor) : IResolvedorMotor
{
    public ValueTask<IMotorIA> ObterAsync(Guid tenantId, CancellationToken ct) => ValueTask.FromResult(motor);
}

/// <summary>Situação do motor para o painel. Nunca decide nada no caminho da mensagem (ARQ-7).</summary>
public sealed record SituacaoMotor(bool Disponivel, string Provedor, string Modelo, string Descricao, DateTimeOffset VerificadoEm);

/// <summary>Verificação periódica de disponibilidade, implementada pelos adaptadores que conseguem verificar.</summary>
public interface IVerificadorMotor
{
    Task<SituacaoMotor> VerificarAsync(CancellationToken ct);
}
