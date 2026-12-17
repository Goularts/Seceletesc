namespace Seceletesc.Dominio.Conhecimento;

/// <summary>Classificações de conteúdo (podem coexistir). governanca-conhecimento.md, seção 3.</summary>
public enum Classificacao
{
    /// <summary>PUB: informação pública.</summary>
    Publico,

    /// <summary>INT: informação interna.</summary>
    Interno,

    /// <summary>TMP: informação temporária.</summary>
    Temporario,

    /// <summary>CLI: informação específica do cliente.</summary>
    Cliente,

    /// <summary>NEG: negociação comercial.</summary>
    Negociacao,

    /// <summary>EXC: exceção autorizada.</summary>
    Excecao,

    /// <summary>RES: informação restrita.</summary>
    Restrito,
}

/// <summary>Status de revisão. REV é status, não classificação.</summary>
public enum StatusConhecimento
{
    Rev,
    Aprovado,
    Rejeitado,
    Revogado,
}

/// <summary>
/// Natureza do item (QA Lote 05, decisão 81 a). Só <see cref="Fato"/> é fonte. <see cref="Desconhecida"/> (valor padrão)
/// nunca é tratada como fato: falha fechada se alguma leitura esquecer de informar a natureza.
/// </summary>
public enum NaturezaConhecimento
{
    Desconhecida,
    Fato,
    OrientacaoResposta,
}

public enum TipoEscopo
{
    Empresa,
    Cliente,
    Proposta,
    Atendimento,
}

/// <summary>
/// Escopo de uso. <see cref="ReferenciaId"/> é o cliente, a proposta ou a conversa; nulo para Empresa.
/// <see cref="NumeroEmpresa"/>: no escopo de cliente, o número da empresa (phone_number_id) em que o conhecimento vale
/// (decisão 39: empresa, contato e número). Obrigatório nesse escopo e ausente nos demais.
/// </summary>
public sealed record EscopoConhecimento(TipoEscopo Tipo, Guid? ReferenciaId, string? NumeroEmpresa = null)
{
    public static EscopoConhecimento Empresa { get; } = new(TipoEscopo.Empresa, null);
}

/// <summary>
/// Uma versão de um item de conhecimento, com as propriedades independentes da invariante 19
/// (origem, classificação, escopo, validade, status, versão). É o que pode ir ao modelo e ser citado.
/// </summary>
public sealed record FonteConhecimento(
    Guid ItemId,
    int Versao,
    Guid TenantId,
    string Assunto,
    string Conteudo,
    StatusConhecimento Status,
    IReadOnlySet<Classificacao> Classificacoes,
    EscopoConhecimento Escopo,
    DateTimeOffset? ValidoAte,
    string Origem,
    bool EhVersaoVigente = true,
    DateTimeOffset? AprovadaEm = null)
{
    public ChaveFonte Chave => new(ItemId, Versao);

    /// <summary>Obrigatória em toda construção (sem padrão útil): só fato é fonte (revisão preventiva do lote 05, arquiteto A1).</summary>
    public required NaturezaConhecimento Natureza { get; init; }

    /// <summary>Conhecimento a que a orientação pertence; nulo nos fatos.</summary>
    public Guid? ItemPaiId { get; init; }

    /// <summary>Finalidade da orientação de resposta (perguntar, explicar, encaminhar, outra). Nula num fato.</summary>
    public string? Finalidade { get; init; }
}

/// <summary>Identifica uma versão específica de um item de conhecimento.</summary>
public readonly record struct ChaveFonte(Guid ItemId, int Versao);
