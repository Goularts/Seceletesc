using Seceletesc.Dominio.Conversas;
using Seceletesc.Dominio.Politicas;

namespace Seceletesc.Dominio.Conhecimento;

public enum MotivoInelegivel
{
    OutroTenant,
    NaoAprovado,
    VersaoNaoVigente,
    SemValidade,
    Expirado,
    ForaDoEscopo,
    ClassificacaoNaoPermitida,
    ConhecimentoDeClienteMinimizado,

    /// <summary>Aprovado antes de a política reduzir o prazo de validade da classificação: aguarda reavaliação humana.</summary>
    ValidadeAcimaDaPolitica,

    /// <summary>Não é fato (orientação de resposta ou natureza desconhecida): nunca é fonte nem pode ser citada (decisão 81 a).</summary>
    NaoFactual,

    /// <summary>Orientação cujo escopo, classificações ou validade não acompanham mais o conhecimento a que pertence.</summary>
    OrientacaoDivergente,
}

/// <summary>
/// Decide se uma versão de conhecimento pode ir ao modelo e ser citada numa resposta automática
/// (invariantes 10, 11 e 20; CTX-007, CTX-012 a CTX-014). Usado pelo montador de contexto e,
/// de novo, pelo validador no momento do envio.
/// </summary>
public static class ElegibilidadeConhecimento
{
    public static MotivoInelegivel? Avaliar(FonteConhecimento fonte, PoliticaTenant politica, Conversa conversa, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(fonte);
        ArgumentNullException.ThrowIfNull(politica);
        ArgumentNullException.ThrowIfNull(conversa);

        if (fonte.TenantId != conversa.TenantId || politica.TenantId != conversa.TenantId)
        {
            return MotivoInelegivel.OutroTenant;
        }

        // Só fato é fonte (decisão 81 a). Natureza desconhecida conta como não fato (falha fechada).
        if (fonte.Natureza != NaturezaConhecimento.Fato)
        {
            return MotivoInelegivel.NaoFactual;
        }

        return RegrasComuns(fonte, politica, conversa, agora);
    }

    /// <summary>
    /// Orientação de resposta (decisão 81 a): só vale junto do conhecimento a que pertence, que precisa ser elegível nesta
    /// conversa. A orientação passa pelas mesmas regras (aprovada, vigente, validade, escopo, classificação) e precisa
    /// acompanhar o conhecimento: mesmo escopo, mesmas classificações e validade menor ou igual. Nunca vira fonte.
    /// </summary>
    public static MotivoInelegivel? AvaliarOrientacao(FonteConhecimento orientacao, FonteConhecimento pai, PoliticaTenant politica, Conversa conversa, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(orientacao);
        ArgumentNullException.ThrowIfNull(pai);
        ArgumentNullException.ThrowIfNull(politica);
        ArgumentNullException.ThrowIfNull(conversa);
        if (orientacao.TenantId != conversa.TenantId || pai.TenantId != conversa.TenantId || politica.TenantId != conversa.TenantId)
        {
            return MotivoInelegivel.OutroTenant;
        }

        if (orientacao.Natureza != NaturezaConhecimento.OrientacaoResposta)
        {
            return MotivoInelegivel.NaoFactual;
        }

        if (orientacao.ItemPaiId != pai.ItemId)
        {
            return MotivoInelegivel.OrientacaoDivergente;
        }

        if (Avaliar(pai, politica, conversa, agora) is { } doPai)
        {
            return doPai;
        }

        if (!AcompanhaOConhecimento(orientacao.Escopo, orientacao.Classificacoes, orientacao.ValidoAte, pai.Escopo, pai.Classificacoes, pai.ValidoAte))
        {
            return MotivoInelegivel.OrientacaoDivergente;
        }

        return RegrasComuns(orientacao, politica, conversa, agora);
    }

    /// <summary>Herança da orientação (decisão 81 a): mesmo escopo, mesmas classificações, validade menor ou igual.</summary>
    public static bool AcompanhaOConhecimento(
        EscopoConhecimento escopo, IReadOnlySet<Classificacao> classificacoes, DateTimeOffset? validoAte,
        EscopoConhecimento escopoPai, IReadOnlySet<Classificacao> classificacoesPai, DateTimeOffset? validoAtePai)
    {
        ArgumentNullException.ThrowIfNull(escopo);
        ArgumentNullException.ThrowIfNull(classificacoes);
        ArgumentNullException.ThrowIfNull(escopoPai);
        ArgumentNullException.ThrowIfNull(classificacoesPai);
        if (escopo != escopoPai || !classificacoes.SetEquals(classificacoesPai))
        {
            return false;
        }

        // A aprovação copia a validade do conhecimento. Se o conhecimento muda de validade (ampliada ou reduzida), a
        // orientação deixa de acompanhá-lo até nova aprovação (governanca-conhecimento.md; revisão final do lote 05,
        // guardião 5). Assim ela nunca vale além dele, e uma ampliação não a estende em silêncio.
        return validoAte == validoAtePai;
    }

    private static MotivoInelegivel? RegrasComuns(FonteConhecimento fonte, PoliticaTenant politica, Conversa conversa, DateTimeOffset agora)
    {
        if (fonte.Status != StatusConhecimento.Aprovado)
        {
            return MotivoInelegivel.NaoAprovado;
        }

        if (!fonte.EhVersaoVigente)
        {
            return MotivoInelegivel.VersaoNaoVigente;
        }

        // Só PUB pode ter validade indefinida (governanca-conhecimento.md, seção 3; CTX-006).
        if (fonte.ValidoAte is null && !(fonte.Classificacoes.Count > 0 && fonte.Classificacoes.All(c => c == Classificacao.Publico)))
        {
            return MotivoInelegivel.SemValidade;
        }

        if (fonte.ValidoAte is { } validoAte && validoAte <= agora)
        {
            return MotivoInelegivel.Expirado;
        }

        // Decisão do Victor (2026-11-25): a nova política de validade vale também para o que já foi aprovado. Não há
        // exclusão silenciosa: o item continua no histórico e na lista de reavaliação da supervisão, só não é usado.
        if (ExcedeValidadeDaPolitica(fonte.Classificacoes, fonte.ValidoAte, fonte.AprovadaEm, politica))
        {
            return MotivoInelegivel.ValidadeAcimaDaPolitica;
        }

        var noEscopo = fonte.Escopo.Tipo switch
        {
            TipoEscopo.Empresa => true,
            TipoEscopo.Cliente => DoContatoNoNumero(fonte.Escopo, conversa),
            TipoEscopo.Atendimento => fonte.Escopo.ReferenciaId == conversa.Id,
            // Propostas ainda não estão vinculadas a conversas: sem vínculo, não é elegível.
            TipoEscopo.Proposta => false,
            _ => false,
        };
        if (!noEscopo)
        {
            return MotivoInelegivel.ForaDoEscopo;
        }

        if (fonte.Classificacoes.Count == 0 || !fonte.Classificacoes.All(politica.ClassificacoesPermitidasRespostaAutomatica.Contains))
        {
            return MotivoInelegivel.ClassificacaoNaoPermitida;
        }

        // Condição comercial excepcional (NEG, EXC) só vale para um cliente ou atendimento definido e com validade
        // (decisão 22). Garantido na aprovação; reconferido no uso.
        if ((fonte.Classificacoes.Contains(Classificacao.Negociacao) || fonte.Classificacoes.Contains(Classificacao.Excecao))
            && (fonte.Escopo.Tipo is not (TipoEscopo.Cliente or TipoEscopo.Atendimento) || fonte.ValidoAte is null))
        {
            return MotivoInelegivel.ForaDoEscopo;
        }

        if (fonte.Classificacoes.Contains(Classificacao.Cliente))
        {
            if (!politica.EnviarConhecimentoClienteAoModelo)
            {
                return MotivoInelegivel.ConhecimentoDeClienteMinimizado;
            }

            // Informação de cliente só vale para aquele cliente ou aquele atendimento, nunca para a empresa toda.
            var doProprioCliente = (fonte.Escopo.Tipo == TipoEscopo.Cliente && DoContatoNoNumero(fonte.Escopo, conversa))
                || (fonte.Escopo.Tipo == TipoEscopo.Atendimento && fonte.Escopo.ReferenciaId == conversa.Id);
            if (!doProprioCliente)
            {
                return MotivoInelegivel.ForaDoEscopo;
            }
        }

        return null;
    }

    /// <summary>
    /// Conhecimento específico do cliente vale para a empresa, o contato e o número (decisão 39): nunca passa de um
    /// número para outro. Sem número (no conhecimento ou na conversa), não vale (falha fechada).
    /// </summary>
    private static bool DoContatoNoNumero(EscopoConhecimento escopo, Conversa conversa) =>
        escopo.ReferenciaId == conversa.ClienteId
        && escopo.NumeroEmpresa is { } numero
        && string.Equals(numero, conversa.NumeroEmpresa, StringComparison.Ordinal);

    /// <summary>
    /// Por que a IA não vai usar um item (critério A6 do marco mvp-secretaria-ia), sem depender de conversa: as mesmas
    /// regras da elegibilidade e da lista de assuntos da política. Vazio = pode ser usado (nas conversas do escopo).
    /// Só informa a tela; a decisão continua em <see cref="Avaliar"/> e no validador.
    /// </summary>
    /// <param name="classificacoes">Da versão vigente aprovada; nulo se ainda não houver.</param>
    public static IReadOnlyList<string> AvisosDeUso(
        string status, string assunto, IReadOnlySet<Classificacao>? classificacoes, DateTimeOffset? validoAte, DateTimeOffset? aprovadaEm,
        string? escopoTipo, bool expirado, PoliticaTenant politica, bool clienteSemNumero = false)
    {
        ArgumentNullException.ThrowIfNull(assunto);
        ArgumentNullException.ThrowIfNull(politica);
        var avisos = new List<string>();
        if (status != nameof(StatusConhecimento.Aprovado))
        {
            avisos.Add(status == "Rev" ? "aguarda_aprovacao" : "fora_de_uso");
        }

        var a = Comum.Normalizacao.ParaComparacao(assunto);
        if (politica.AssuntosExigemHumano.Any(x => Comum.Normalizacao.ParaComparacao(x) == a))
        {
            avisos.Add("assunto_exige_humano");
        }
        else if (!politica.AssuntosAutonomos.Any(x => Comum.Normalizacao.ParaComparacao(x) == a))
        {
            avisos.Add("assunto_nao_autonomo");
        }

        if (escopoTipo == nameof(TipoEscopo.Proposta))
        {
            avisos.Add("escopo_proposta");
        }

        if (status != nameof(StatusConhecimento.Aprovado) || classificacoes is null)
        {
            return avisos;
        }

        if (expirado)
        {
            avisos.Add("expirado");
        }
        else if (validoAte is null && !(classificacoes.Count > 0 && classificacoes.All(c => c == Classificacao.Publico)))
        {
            avisos.Add("sem_validade");
        }
        else if (ExcedeValidadeDaPolitica(classificacoes, validoAte, aprovadaEm, politica))
        {
            avisos.Add("validade_acima_da_politica");
        }

        if (classificacoes.Count == 0 || !classificacoes.All(politica.ClassificacoesPermitidasRespostaAutomatica.Contains))
        {
            avisos.Add("classificacao_nao_permitida");
        }

        // Escopo de cliente aprovado antes da decisão 39 (sem número): não é mais usado (revisão final, seguranca 11).
        if (clienteSemNumero)
        {
            avisos.Add("cliente_sem_numero");
        }

        if (classificacoes.Contains(Classificacao.Cliente) && !politica.EnviarConhecimentoClienteAoModelo)
        {
            avisos.Add("conhecimento_de_cliente_minimizado");
        }

        return avisos;
    }

    public static bool EhElegivel(FonteConhecimento fonte, PoliticaTenant politica, Conversa conversa, DateTimeOffset agora) =>
        Avaliar(fonte, politica, conversa, agora) is null;

    /// <summary>
    /// A validade aprovada passa do prazo máximo que a política atual define para alguma das classificações
    /// (contado da aprovação). Com prazo definido e sem data de aprovação conhecida, falha fechada (revisão da F4.5, S8).
    /// </summary>
    public static bool ExcedeValidadeDaPolitica(IReadOnlySet<Classificacao> classificacoes, DateTimeOffset? validoAte, DateTimeOffset? aprovadaEm, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(classificacoes);
        ArgumentNullException.ThrowIfNull(politica);
        var prazos = classificacoes.Where(politica.ValidadeMaximaDias.ContainsKey).Select(c => politica.ValidadeMaximaDias[c]).ToList();
        if (prazos.Count == 0)
        {
            return false;
        }

        return aprovadaEm is not { } aprovacao || validoAte is not { } v || v > aprovacao.AddDays(prazos.Min());
    }
}
