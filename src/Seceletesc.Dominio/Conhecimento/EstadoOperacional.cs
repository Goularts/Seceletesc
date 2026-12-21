using Seceletesc.Dominio.Comum;
using Seceletesc.Dominio.Politicas;

namespace Seceletesc.Dominio.Conhecimento;

/// <summary>
/// Estado operacional de um item ou assunto (QA Lote 05, QA-22, MEL-083): três dimensões separadas, calculadas só aqui,
/// a partir do status, dos avisos de <see cref="ElegibilidadeConhecimento.AvisosDeUso"/> e da política vigente. As telas
/// Políticas e Conhecimento mostram o que este cálculo devolve, sem regra própria (decisão 79).
/// Códigos estáveis (snake_case); o texto e a cor ficam na tela.
/// </summary>
/// <param name="Conhecimento">em_revisao, aprovado, rejeitado, revogado, expirado.</param>
/// <param name="Autonomia">ia_autorizada, aguardando_autorizacao, exige_humano, fora_dos_autorizados.</param>
/// <param name="Uso">em_uso, nao_usado, so_consulta_humana.</param>
/// <param name="Motivos">Por que não é usado (códigos dos avisos), vazio quando em uso.</param>
public sealed record EstadoOperacional(string Conhecimento, string Autonomia, string Uso, IReadOnlyList<string> Motivos)
{
    /// <summary>Classificações nunca enviadas automaticamente ao cliente (decisão 32).</summary>
    private static readonly HashSet<Classificacao> SoInterno = [Classificacao.Interno, Classificacao.Restrito];

    /// <summary>Avisos que dependem só do tratamento do assunto na política (não do item).</summary>
    private static readonly HashSet<string> AvisosDoAssunto = ["assunto_nao_autonomo", "assunto_exige_humano"];

    /// <summary>
    /// Estado de um item de conhecimento factual.
    /// </summary>
    /// <param name="classificacoes">Da versão vigente aprovada; nulo sem aprovada.</param>
    /// <param name="avisos">Os de <see cref="ElegibilidadeConhecimento.AvisosDeUso"/> para o item.</param>
    public static EstadoOperacional DoItem(
        string status, string assunto, IReadOnlySet<Classificacao>? classificacoes, bool expirado, bool precisaReavaliacao,
        IReadOnlyList<string> avisos, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(assunto);
        ArgumentNullException.ThrowIfNull(avisos);
        ArgumentNullException.ThrowIfNull(politica);
        var aprovado = status == nameof(StatusConhecimento.Aprovado);
        var conhecimento = status switch
        {
            nameof(StatusConhecimento.Rev) => "em_revisao",
            nameof(StatusConhecimento.Rejeitado) => "rejeitado",
            nameof(StatusConhecimento.Revogado) => "revogado",
            _ when aprovado && expirado => "expirado",
            _ when aprovado => "aprovado",
            _ => "em_revisao",
        };

        var tratamento = Tratamento(politica, assunto);
        var utilizavel = aprovado && !expirado && classificacoes is not null;

        // "Aguardando autorização" só quando autorizar o assunto levaria ao uso: INT e RES nunca vão ao cliente, e NEG,
        // EXC ou CLI sem a categoria liberada também não (revisão preventiva do lote 05, guardião B2, segurança M5).
        // Também só quando nenhum outro impedimento resta além do assunto (validade, cliente minimizado, cliente sem
        // número, proposta, reavaliação): revisão final do lote 05, guardião 2 e arquiteto 4.
        var autorizarLevariaAoUso = utilizavel
            && classificacoes!.Count > 0
            && !classificacoes.Overlaps(SoInterno)
            && classificacoes.All(politica.ClassificacoesPermitidasRespostaAutomatica.Contains)
            && !precisaReavaliacao
            && avisos.All(AvisoDoAssunto);
        var autonomia = tratamento switch
        {
            "humano" => "exige_humano",
            "autonomo" => "ia_autorizada",
            _ => autorizarLevariaAoUso ? "aguardando_autorizacao" : "fora_dos_autorizados",
        };

        var motivos = new List<string>(avisos);
        if (precisaReavaliacao && !motivos.Contains("validade_acima_da_politica"))
        {
            motivos.Add("precisa_reavaliacao");
        }

        string uso;
        if (utilizavel && (classificacoes!.Overlaps(SoInterno) || tratamento == "humano"))
        {
            uso = "so_consulta_humana";
        }
        else if (aprovado && motivos.Count == 0)
        {
            uso = "em_uso";
        }
        else
        {
            uso = "nao_usado";
        }

        return new EstadoOperacional(conhecimento, autonomia, uso, uso == "em_uso" ? [] : motivos);
    }

    /// <summary>
    /// Estado de um assunto a partir dos estados dos itens factuais que <b>quem consulta pode ver</b> (decisões 24 e 73:
    /// a leitura da política não amplia o acesso). Sem quantidades.
    /// </summary>
    public static EstadoOperacional DoAssunto(string assunto, IEnumerable<EstadoOperacional> itensVisiveis, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(assunto);
        ArgumentNullException.ThrowIfNull(itensVisiveis);
        ArgumentNullException.ThrowIfNull(politica);
        var itens = itensVisiveis.ToList();
        var tratamento = Tratamento(politica, assunto);
        var autonomia = tratamento switch
        {
            "humano" => "exige_humano",
            "autonomo" => "ia_autorizada",
            _ => itens.Any(i => i.Autonomia == "aguardando_autorizacao") ? "aguardando_autorizacao" : "fora_dos_autorizados",
        };

        string conhecimento;
        if (itens.Any(i => i.Conhecimento == "aprovado"))
        {
            conhecimento = "aprovado";
        }
        else if (itens.Any(i => i.Conhecimento == "em_revisao"))
        {
            conhecimento = "em_revisao";
        }
        else if (itens.Any(i => i.Conhecimento == "expirado"))
        {
            conhecimento = "expirado";
        }
        else
        {
            conhecimento = itens.Count == 0 ? "sem_conhecimento" : itens[0].Conhecimento;
        }

        string uso;
        IReadOnlyList<string> motivos;
        if (itens.Any(i => i.Uso == "em_uso"))
        {
            (uso, motivos) = ("em_uso", []);
        }
        else if (itens.Any(i => i.Uso == "so_consulta_humana"))
        {
            (uso, motivos) = ("so_consulta_humana", []);
        }
        else
        {
            uso = "nao_usado";
            var lista = itens.SelectMany(i => i.Motivos).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (itens.Count == 0)
            {
                lista.Add("sem_conhecimento_aprovado");
            }

            motivos = lista;
        }

        return new EstadoOperacional(conhecimento, autonomia, uso, motivos);
    }

    /// <summary>Dimensão em que os assuntos de um grupo divergem: a tela manda ver cada registro.</summary>
    public const string Misto = "misto";

    /// <summary>
    /// Estado de um conjunto de assuntos mostrado junto (grupo do agrupamento). Cada dimensão só é afirmada quando vale
    /// para todos; se divergem, é "misto". Assim o grupo nunca promete mais que o assunto mais restrito nem mostra um
    /// estado que contradiz o motivo (visto no navegador: "aprovado" com o motivo "ainda não aprovado").
    /// </summary>
    public static EstadoOperacional Combinar(IEnumerable<EstadoOperacional> estados)
    {
        ArgumentNullException.ThrowIfNull(estados);
        var lista = estados.ToList();
        if (lista.Count == 0)
        {
            return new EstadoOperacional("sem_conhecimento", "fora_dos_autorizados", "nao_usado", ["sem_conhecimento_aprovado"]);
        }

        if (lista.Count == 1)
        {
            return lista[0];
        }

        static string Comum(List<EstadoOperacional> l, Func<EstadoOperacional, string> dimensao) =>
            l.All(e => dimensao(e) == dimensao(l[0])) ? dimensao(l[0]) : Misto;

        var r = (Conhecimento: Comum(lista, e => e.Conhecimento), Autonomia: Comum(lista, e => e.Autonomia), Uso: Comum(lista, e => e.Uso));
        IReadOnlyList<string> motivos = r.Conhecimento == Misto || r.Autonomia == Misto || r.Uso == Misto
            ? ["situacoes_diferentes"]
            : [.. lista.SelectMany(e => e.Motivos).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return new EstadoOperacional(r.Conhecimento, r.Autonomia, r.Uso, motivos);
    }

    /// <summary>Tratamento na política vigente: "exige humano" prevalece, como no backend.</summary>
    public static string Tratamento(PoliticaTenant politica, string assunto)
    {
        ArgumentNullException.ThrowIfNull(politica);
        ArgumentNullException.ThrowIfNull(assunto);
        var a = Normalizacao.ParaComparacao(assunto);
        if (politica.AssuntosExigemHumano.Any(x => Normalizacao.ParaComparacao(x) == a))
        {
            return "humano";
        }

        return politica.AssuntosAutonomos.Any(x => Normalizacao.ParaComparacao(x) == a) ? "autonomo" : "fora";
    }

    /// <summary>Avisos que só dependem do assunto (para mostrar a autonomia separada do uso).</summary>
    public static bool AvisoDoAssunto(string aviso) => AvisosDoAssunto.Contains(aviso);
}
