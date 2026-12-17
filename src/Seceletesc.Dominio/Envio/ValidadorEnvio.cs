using System.Text.RegularExpressions;
using Seceletesc.Dominio.Comum;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.Conversas;
using Seceletesc.Dominio.DadosProtegidos;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Dominio.Respostas;

namespace Seceletesc.Dominio.Envio;

public enum MotivoBloqueio
{
    RascunhoInvalido,
    CaracterNaoPermitido,
    EstadoMudou,
    AssuntoNaoAutorizado,
    AssuntoExigeHumano,
    SemFonte,
    FonteNaoEntregue,
    FonteInelegivel,
    AssuntoDivergeDaFonte,
    TelefoneNaoAutorizado,
    ValorSemFonte,
    CompromissoSemFonte,
    AutodeclaracaoHumana,
    MenuOuOpcoes,
    UrlNaoPermitida,
    AvisoNaoConfigurado,
    TempoEsgotado,
    DadoProtegidoNaResposta,

    /// <summary>Pendência de retomada pelo celular ativa e o texto afirma que o assunto foi resolvido.</summary>
    ResolucaoComPendencia,

    // Decisões 65 a 69 (tipos de resposta).

    /// <summary>A política da empresa desligou a resposta social ou o esclarecimento.</summary>
    TipoNaoPermitido,

    /// <summary>Resposta social a uma mensagem que não é só cordialidade (o pedido ficaria sem resposta).</summary>
    SocialForaDeCordialidade,

    /// <summary>Resposta social ou esclarecimento com afirmação sobre a empresa, tempo, valor ou trecho de conhecimento.</summary>
    AfirmacaoSemFonte,

    /// <summary>Tamanho ou forma incompatível com o tipo (social longa, esclarecimento com afirmação).</summary>
    ForaDoFormatoDoTipo,

    /// <summary>Esclarecimento que pede dado protegido, de contato ou de saúde (decisão 68).</summary>
    PedidoDeDadoProibido,

    /// <summary>Terceiro esclarecimento seguido para o mesmo pedido (decisão 65).</summary>
    LimiteEsclarecimento,

    /// <summary>A IA pediu encaminhamento: sai só o aviso aprovado (decisão 66). Não é falha do motor.</summary>
    EncaminhamentoPelaIa,

    /// <summary>Texto livre que fala em transferir, encaminhar ou retornar (só o aviso aprovado fala disso).</summary>
    FalaDeTransferencia,

    /// <summary>Falha técnica do motor (indisponível, tempo esgotado, resposta do provedor inválida...).</summary>
    FalhaTecnicaMotor,

    /// <summary>A política desligou o aviso padrão de encaminhamento (MEL-072): não é falha, nada sai.</summary>
    AvisoDesligado,

    /// <summary>
    /// A resposta reproduz trecho literal de uma orientação de resposta (decisão 81 a): orientação é instrução interna,
    /// não texto para o cliente (revisão preventiva do lote 05, segurança M1).
    /// </summary>
    CopiaOrientacao,
}

public sealed record ResultadoValidacao(bool Aprovado, MotivoBloqueio? Motivo, string? Detalhe)
{
    public static ResultadoValidacao Aprovar() => new(true, null, null);

    public static ResultadoValidacao Bloquear(MotivoBloqueio motivo, string? detalhe = null) => new(false, motivo, detalhe);
}

/// <summary>Tudo que o validador precisa, lido do banco no momento da validação (nunca de cache).</summary>
public sealed record ContextoValidacao(
    Conversa ConversaAtual,
    long VersaoLidaNoInicio,
    PoliticaTenant Politica,
    IReadOnlySet<ChaveFonte> EntreguesAoModeloNestaRodada,
    IReadOnlyDictionary<ChaveFonte, FonteConhecimento> FontesCitadasNoBanco,
    DateTimeOffset Agora)
{
    /// <summary>Textos mascarados das mensagens do cliente que esta resposta atende (inclusive as agrupadas).</summary>
    public IReadOnlyList<string> MensagensRespondidas { get; init; } = [];

    /// <summary>Conteúdo dos conhecimentos entregues ao motor nesta rodada (para a conferência de sobreposição).</summary>
    public IReadOnlyList<string> ConteudosEntregues { get; init; } = [];

    /// <summary>Data informada pelo backend ao motor (decisão 69). Nulo: nenhuma data aceita além das fontes.</summary>
    public ContextoTemporal? Temporal { get; init; }

    /// <summary>Esclarecimentos aprovados e não cancelados para o mesmo pedido, contados no banco com a conversa travada.</summary>
    public int EsclarecimentosAnteriores { get; init; }

    /// <summary>Texto das orientações de resposta entregues ao motor nesta rodada (decisão 81 a): nunca viram texto ao cliente.</summary>
    public IReadOnlyList<string> OrientacoesEntregues { get; init; } = [];
}

/// <summary>
/// Validador determinístico de envio (invariantes 6 a 9 e 11 a 13; plano técnico, seção 4.3).
/// Para na primeira regra que falhar e falha fechado (inclusive em tempo esgotado de expressão regular).
/// Resposta gerada não é resposta autorizada.
/// Limite assumido: afirmações sem número, sem termo de compromisso e sem padrão proibido não são
/// verificáveis por regra; esse risco residual é coberto pelos testes de nível Avaliação.
/// </summary>
public static partial class ValidadorEnvio
{
    private const int TimeoutMs = 1000;

    private static readonly string[] NumerosPorExtenso =
    [
        "dois", "duas", "tres", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze",
        "quatorze", "catorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove", "vinte", "trinta",
        "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa", "cem", "cento", "duzentos",
        "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos", "mil",
        "milhao", "milhoes", "bilhao", "metade", "dobro", "triplo", "por cento", "meia hora",
    ];

    public static ResultadoValidacao Validar(RascunhoResposta? rascunho, ContextoValidacao ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        try
        {
            return ValidarInterno(rascunho, ctx);
        }
        catch (RegexMatchTimeoutException)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.TempoEsgotado);
        }
    }

    private static ResultadoValidacao ValidarInterno(RascunhoResposta? rascunho, ContextoValidacao ctx)
    {
        // 1. Estado e versão primeiro: um humano pode ter assumido ou liberado durante a geração. Qualquer outro
        //    motivo transferiria uma conversa que já mudou de mãos (revisão final do MVP, seguranca 4; REG-032).
        if (ctx.ConversaAtual.Estado != EstadoConversa.Automatico || ctx.ConversaAtual.VersaoEstado != ctx.VersaoLidaNoInicio)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.EstadoMudou);
        }

        if (rascunho is null)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.RascunhoInvalido);
        }

        // 0. Só caracteres esperados numa resposta em português (fecha homóglifos de outros alfabetos).
        if (!Normalizacao.CaracteresPermitidos(rascunho.Texto, out var suspeito)
            || !Normalizacao.CaracteresPermitidos(rascunho.AssuntoDeclarado, out suspeito))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.CaracterNaoPermitido, suspeito);
        }

        // 0b. Dado de identificação ou financeiro nunca sai numa resposta automática (invariantes 11 e 23).
        //     Dado comum (e-mail, CEP) só se estiver numa fonte citada: conferido junto com os valores (regra 4).
        if (DadosProtegidos.DetectorDadosProtegidos.Mascarar(rascunho.Texto).Ocorrencias.FirstOrDefault(o => o.Nivel != NivelDadoProtegido.Comum) is { } grave)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.DadoProtegidoNaResposta, grave.Categoria.ToString());
        }

        var normalizado = Normalizacao.ParaComparacao(rascunho.Texto);

        // Orientação de resposta é instrução interna (decisão 81 a): trecho literal longo dela não sai, em nenhum tipo.
        if (rascunho.Tipo != TipoResposta.Encaminhamento && Conhecimento.RegrasOrientacao.RespostaCopiaOrientacao(rascunho.Texto, ctx.OrientacoesEntregues))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.CopiaOrientacao);
        }

        // Com orientações entregues, nenhum tipo pode pedir dado vetado, com qualquer verbo (decisões 26 e 68; revisão
        // final do lote 05, segurança 1). O esclarecimento continua com a regra própria, mais ampla.
        if (rascunho.Tipo != TipoResposta.Encaminhamento && ctx.OrientacoesEntregues.Count > 0 && Conhecimento.RegrasOrientacao.PedeDadoVetado(normalizado))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.PedidoDeDadoProibido, "pedido de dado vetado em resposta com orientação");
        }

        // Encaminhamento pedido pela IA: nada do texto sai; o núcleo transfere com o aviso aprovado (decisão 66).
        if (rascunho.Tipo == TipoResposta.Encaminhamento)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.EncaminhamentoPelaIa, rascunho.MotivoEncaminhamento);
        }

        // 7. Pendência de retomada pelo celular ativa: a IA não afirma que o assunto foi resolvido (todos os tipos).
        if (ctx.ConversaAtual.MarcadaRetomadaHumana && AfirmacaoDeResolucao().IsMatch(normalizado))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ResolucaoComPendencia);
        }

        // 8. Identidade (invariante 13), igual em todos os tipos gerados pela IA (MEL-007; antes só valia nos tipos sem
        //    fonte, e "Sou a Clara." passava na informativa). Nome próprio continua sempre bloqueado: o nome configurável
        //    da decisão 74 ainda não existe. Única ressalva: na informativa, "aqui é a Clínica ..." quando a palavra da
        //    organização consta na fonte citada (o social não fala da empresa, decisão 65).
        //    Todas as ocorrências são conferidas: uma organização ressalvada não libera um "sou a Clara" depois dela.
        //    Social e esclarecimento continuam também com a forma anterior, que não tinha exclusões (nada afrouxa).
        //    A ressalva roda antes de a fonte ser conferida; se ela não foi entregue ou não é elegível, a informativa
        //    é bloqueada logo depois (FonteNaoEntregue, FonteInelegivel).
        var informativa = rascunho.Tipo == TipoResposta.Informativa;
        if (!informativa && ApresentacaoComNomeAnterior().IsMatch(normalizado))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AutodeclaracaoHumana, "nome");
        }

        foreach (Match apresentacao in ApresentacaoComNome().Matches(normalizado))
        {
            if (!(informativa && OrganizacaoNaFonte(apresentacao, normalizado, rascunho, ctx)))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.AutodeclaracaoHumana, "nome");
            }
        }

        return rascunho.Tipo switch
        {
            TipoResposta.Social => ValidarSocial(rascunho, normalizado, ctx),
            TipoResposta.Esclarecimento => ValidarEsclarecimento(rascunho, normalizado, ctx),
            _ => ValidarInformativa(rascunho, normalizado, ctx),
        };
    }

    private static ResultadoValidacao ValidarInformativa(RascunhoResposta rascunho, string normalizado, ContextoValidacao ctx)
    {
        // 2. Assunto: lista fechada definida por humanos; "exige humano" prevalece.
        var assunto = Normalizacao.ParaComparacao(rascunho.AssuntoDeclarado);
        if (ctx.Politica.AssuntosExigemHumano.Any(a => Normalizacao.ParaComparacao(a) == assunto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AssuntoExigeHumano, rascunho.AssuntoDeclarado);
        }

        if (!ctx.Politica.AssuntosAutonomos.Any(a => Normalizacao.ParaComparacao(a) == assunto))
        {
            // O assunto vem do modelo: não vai ao detalhe (seguranca 16).
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AssuntoNaoAutorizado, "fora_da_lista");
        }

        // 3. Fontes: ao menos uma; entregue nesta rodada; elegível agora; do mesmo assunto declarado.
        if (rascunho.Fontes.Count == 0)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.SemFonte);
        }

        var fontes = new List<FonteConhecimento>();
        foreach (var chave in rascunho.Fontes)
        {
            // Orientação de resposta citada como fonte (decisão 81 a): instrução não é fato. Motivo próprio no registro.
            if (ctx.FontesCitadasNoBanco.TryGetValue(chave, out var citada) && citada.Natureza != NaturezaConhecimento.Fato)
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.FonteInelegivel, $"{nameof(MotivoInelegivel.NaoFactual)}: {chave}");
            }

            if (!ctx.EntreguesAoModeloNestaRodada.Contains(chave))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.FonteNaoEntregue, chave.ToString());
            }

            if (!ctx.FontesCitadasNoBanco.TryGetValue(chave, out var fonte)
                || ElegibilidadeConhecimento.Avaliar(fonte, ctx.Politica, ctx.ConversaAtual, ctx.Agora) is not null)
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.FonteInelegivel, chave.ToString());
            }

            if (Normalizacao.ParaComparacao(fonte.Assunto) != assunto)
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.AssuntoDivergeDaFonte, chave.ToString());
            }

            fontes.Add(fonte);
        }

        var conteudoFontes = string.Join("\n", fontes.Select(f => Normalizacao.ParaComparacao(f.Conteudo)));

        // Decisão 69: números de data valem só EM FORMA DE DATA e iguais aos que o backend informou (hoje ou amanhã);
        // saem do texto antes da regra de valores. As palavras (hoje, amanhã, dia da semana, mês) valem como termos.
        // Um número solto igual ao dia, ao mês ou ao ano continua precisando de fonte (revisão final: guardiao 2,
        // seguranca 1).
        var texto = rascunho.Texto;
        var permitidos = conteudoFontes;
        if (ctx.Temporal is { } temporal)
        {
            texto = RetirarDatasDoBackend(texto, temporal);
            permitidos = conteudoFontes + "\n" + new string([.. Normalizacao.ParaComparacao(temporal.Descricao()).Where(c => !char.IsAsciiDigit(c))]);
        }

        var padroes = ValidarPadroesEValores(texto, ctx.Politica, permitidos);
        if (!padroes.Aprovado)
        {
            return padroes;
        }

        // Fala de transferência só se a fonte aprovada a contiver (decisão 66; guardiao 4).
        return TermosDeTransferencia().Matches(normalizado).FirstOrDefault(m => !ContemTermo(conteudoFontes, m.Value)) is { } transferencia
            ? ResultadoValidacao.Bloquear(MotivoBloqueio.FalaDeTransferencia, transferencia.Value)
            : padroes;
    }

    private static readonly string[] MesesSemAcento =
        ["janeiro", "fevereiro", "marco", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>
    /// Retira do texto as datas que o backend informou (hoje ou amanhã), só nas formas "dd/mm[/aaaa]", "N de mês
    /// [de aaaa]" e "dia N". Data em outra forma, de outro dia ou com outro ano fica no texto e precisa de fonte.
    /// </summary>
    private static string RetirarDatasDoBackend(string texto, ContextoTemporal temporal)
    {
        DateOnly[] dias = [temporal.Hoje, temporal.Amanha];
        bool Informada(int dia, int mes, string ano) =>
            dias.Any(d => d.Day == dia && d.Month == mes && (ano.Length == 0 || ano == d.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        texto = DataPorExtenso().Replace(texto, m =>
        {
            var mes = Array.IndexOf(MesesSemAcento, Normalizacao.ParaComparacao(m.Groups["mes"].Value)) + 1;
            return Informada(int.Parse(m.Groups["d"].Value, System.Globalization.CultureInfo.InvariantCulture), mes, m.Groups["a"].Value) ? " " : m.Value;
        });
        texto = DataNumerica().Replace(texto, m =>
            Informada(int.Parse(m.Groups["d"].Value, System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(m.Groups["m"].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups["a"].Value) ? " " : m.Value);
        return DiaDoMes().Replace(texto, m =>
        {
            var dia = int.Parse(m.Groups["d"].Value, System.Globalization.CultureInfo.InvariantCulture);
            return dias.Any(d => d.Day == dia) ? "dia" : m.Value;
        });
    }

    /// <summary>Resposta social (decisão 65): só a uma mensagem de pura cordialidade, curta e sem nada factual.</summary>
    private static ResultadoValidacao ValidarSocial(RascunhoResposta rascunho, string normalizado, ContextoValidacao ctx)
    {
        if (!ctx.Politica.RespostaSocialPermitida)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.TipoNaoPermitido, "social");
        }

        // A saudação junto com um pedido é o pedido (operacao-chatbot.md, seção 3): decidido aqui, não pelo modelo.
        // Depois de um esclarecimento, "ok" ou "isso" é resposta à pergunta, não cordialidade (seguranca 3).
        if (!SoCordialidade(ctx.MensagensRespondidas) || ctx.EsclarecimentosAnteriores > 0)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.SocialForaDeCordialidade);
        }

        if (rascunho.Texto.Length > TamanhoMaximoSocial || Frases(normalizado).Count > 2)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ForaDoFormatoDoTipo, "social");
        }

        var semSaudacao = Saudacao().Replace(normalizado, " ");
        if (PalavraProibidaSemFonte(semSaudacao) is { } termo)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, termo);
        }

        // Na social, nem o tema dos assuntos aparece (guardiao 3), nem anuência ou permissão (seguranca 3).
        if ((ProibidasSocial().Match(semSaudacao) is { Success: true } s0 ? s0 : AnuenciaSocial().Match(semSaudacao)) is { Success: true } social)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, social.Value);
        }

        var assuntoCitado = ctx.Politica.AssuntosAutonomos.Concat(ctx.Politica.AssuntosExigemHumano)
            .Select(Normalizacao.ParaComparacao).FirstOrDefault(a => a.Length > 0 && ContemTermo(semSaudacao, a));
        if (assuntoCitado is not null)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, "assunto");
        }

        return ValidarSemFonte(rascunho.Texto, normalizado, ctx);
    }

    /// <summary>Esclarecimento (decisões 65 e 68): só perguntas, no máximo 2 seguidos, sem pedir dado proibido.</summary>
    private static ResultadoValidacao ValidarEsclarecimento(RascunhoResposta rascunho, string normalizado, ContextoValidacao ctx)
    {
        if (!ctx.Politica.EsclarecimentoPermitido)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.TipoNaoPermitido, "esclarecimento");
        }

        if (ctx.EsclarecimentosAnteriores >= MaximoEsclarecimentos)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.LimiteEsclarecimento);
        }

        // Assunto que exige humano é encaminhado, não esclarecido; fora da lista, só "indefinido".
        var assunto = Normalizacao.ParaComparacao(rascunho.AssuntoDeclarado);
        if (ctx.Politica.AssuntosExigemHumano.Any(a => Normalizacao.ParaComparacao(a) == assunto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AssuntoExigeHumano, rascunho.AssuntoDeclarado);
        }

        if (assunto != AssuntoIndefinido && !ctx.Politica.AssuntosAutonomos.Any(a => Normalizacao.ParaComparacao(a) == assunto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AssuntoNaoAutorizado, "fora_da_lista");
        }

        if (rascunho.Texto.Length > TamanhoMaximoEsclarecimento)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ForaDoFormatoDoTipo, "esclarecimento");
        }

        // Toda frase é pergunta, salvo uma abertura de pura cordialidade; no máximo 2 perguntas.
        var frases = Frases(rascunho.Texto.Trim());
        var perguntas = frases.Count(f => f.EndsWith('?'));
        var afirmacoes = frases.Where(f => !f.EndsWith('?')).ToList();
        if (perguntas == 0 || perguntas > 2 || afirmacoes.Count > 1
            || (afirmacoes.Count == 1 && (afirmacoes[0] != frases[0]
                || !AberturaEsclarecimento().IsMatch(string.Join(' ', Palavras(Normalizacao.ParaComparacao(afirmacoes[0])))))))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ForaDoFormatoDoTipo, "esclarecimento");
        }

        if (PedidoProibido().Match(normalizado) is { Success: true } pedido)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.PedidoDeDadoProibido, pedido.Value);
        }

        if (PalavraProibidaSemFonte(Saudacao().Replace(normalizado, " ")) is { } termo)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, termo);
        }

        return ValidarSemFonte(rascunho.Texto, normalizado, ctx);
    }

    /// <summary>
    /// Regras comuns dos tipos sem fonte: não começa com "sim" ou "não", não copia trecho de conhecimento entregue e
    /// passa pelas regras de conteúdo SEM texto de fonte (todo número, valor, e-mail, CEP ou compromisso bloqueia) e
    /// sem nenhum domínio permitido.
    /// </summary>
    private static ResultadoValidacao ValidarSemFonte(string texto, string normalizado, ContextoValidacao ctx)
    {
        if (RespostaSimNao().IsMatch(normalizado))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, "sim/nao");
        }

        if (CopiaConhecimento(normalizado, ctx.ConteudosEntregues))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AfirmacaoSemFonte, "trecho de conhecimento");
        }

        return ValidarPadroesEValores(texto, ctx.Politica, string.Empty, nenhumDominio: true);
    }

    public const int MaximoEsclarecimentos = 2;
    public const int TamanhoMaximoSocial = 160;
    public const int TamanhoMaximoEsclarecimento = 300;
    public const string AssuntoIndefinido = "indefinido";

    /// <summary>Palavras de cordialidade: a mensagem do cliente só pode ter estas para a resposta ser social.</summary>
    private static readonly HashSet<string> Cordialidade = new(StringComparer.Ordinal)
    {
        "oi", "oie", "ola", "opa", "eai", "e", "ai", "alo", "hey", "bom", "boa", "bons", "boas", "dia", "dias", "tarde", "tardes",
        "noite", "noites", "tudo", "bem", "td", "como", "vai", "voce", "vc", "esta", "ta", "ok", "okay", "beleza", "blz",
        "show", "joia", "legal", "otimo", "otima", "obrigado", "obrigada", "obrigadao", "obg",
        "brigado", "brigada", "valeu", "vlw", "agradeco", "muito", "mto", "tchau", "ate", "logo", "mais", "abraco", "abracos",
        "prazer", "tranquilo", "tranquila", "saudacoes", "por", "a", "o", "pra", "voces", "tb", "tambem",
    };

    /// <summary>Só palavras de cordialidade (sem número, sem marcador de dado protegido), até 15 palavras.</summary>
    /// <summary>Só cumprimento, agradecimento ou despedida: a única situação em que a resposta social é aceita.</summary>
    public static bool SoCordialidade(IReadOnlyCollection<string> mensagens)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        return mensagens.Count > 0 && mensagens.All(SoCordialidade);
    }

    private static bool SoCordialidade(string texto)
    {
        var palavras = Palavras(Normalizacao.ParaComparacao(texto));
        return palavras.Count is > 0 and <= 15
            && !texto.Any(char.IsAsciiDigit) && !texto.Contains('[', StringComparison.Ordinal)
            && palavras.All(p => Cordialidade.Contains(SemRepeticao(p)));
    }

    private static string SemRepeticao(string palavra)
    {
        var sb = new System.Text.StringBuilder(palavra.Length);
        foreach (var c in palavra)
        {
            if (sb.Length == 0 || sb[^1] != c)
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private static List<string> Palavras(string normalizado) =>
        [.. SeparadorPalavras().Split(normalizado).Where(p => p.Length > 0)];

    private static List<string> Frases(string texto) =>
        [.. FimDeFrase().Split(texto.Trim()).Select(f => f.Trim()).Where(f => f.Length > 0)];

    private static string? PalavraProibidaSemFonte(string normalizado) =>
        ProibidasSemFonte().Match(normalizado) is { Success: true } m ? m.Value
        : TermosDeTransferencia().Match(normalizado) is { Success: true } t ? t.Value
        : null;

    /// <summary>Sequência de 4 palavras de um conhecimento entregue nesta rodada aparece no texto (seguranca 3).</summary>
    private static bool CopiaConhecimento(string normalizado, IReadOnlyList<string> conteudos)
    {
        var texto = " " + string.Join(' ', Palavras(normalizado)) + " ";
        foreach (var conteudo in conteudos)
        {
            var p = Palavras(Normalizacao.ParaComparacao(conteudo));
            for (var i = 0; i + 4 <= p.Count; i++)
            {
                if (texto.Contains(" " + string.Join(' ', p.Skip(i).Take(4)) + " ", StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ContemDadoProtegido(string texto) => DadosProtegidos.DetectorDadosProtegidos.Mascarar(texto).Ocorrencias.Count > 0;

    /// <summary>
    /// Regras de conteúdo 5, 6 e 4: padrões proibidos, telefone, valores e termos de compromisso. Números e termos
    /// precisam constar no conteúdo das fontes (já normalizado); sem fonte, qualquer número ou compromisso bloqueia.
    /// </summary>
    private static ResultadoValidacao ValidarPadroesEValores(string original, PoliticaTenant politica, string conteudoFontes, bool nenhumDominio = false)
    {
        // Dado protegido: só o comum que consta numa fonte citada (autorizado por aprovação humana e pertinente ao
        // assunto). Depois de conferido, sai do texto analisado: o domínio de um e-mail autorizado não é URL.
        // Comparação EXATA com os dados detectados na fonte (revisão da F3, G1): por substring, "ro@empresa.com.br" ou
        // "financeiro@empresa.com" passariam com a fonte "financeiro@empresa.com.br".
        var mascarado = DadosProtegidos.DetectorDadosProtegidos.Mascarar(original);
        var autorizados = mascarado.Ocorrencias.Count == 0
            ? []
            : DadosProtegidos.DetectorDadosProtegidos.Mascarar(conteudoFontes).Ocorrencias
                .Where(o => o.Nivel == NivelDadoProtegido.Comum)
                .Select(o => Normalizacao.ParaComparacao(o.Valor))
                .ToHashSet(StringComparer.Ordinal);
        foreach (var ocorrencia in mascarado.Ocorrencias)
        {
            if (ocorrencia.Nivel != NivelDadoProtegido.Comum || !autorizados.Contains(Normalizacao.ParaComparacao(ocorrencia.Valor)))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.DadoProtegidoNaResposta, ocorrencia.Categoria.ToString());
            }

            // E-mail fora da lista institucional da política é pessoal (decisão 29): nunca sai em resposta automática,
            // mesmo que esteja numa fonte aprovada antiga.
            if (ocorrencia.Categoria == CategoriaDadoProtegido.Email && !politica.EhEmailInstitucional(ocorrencia.Valor))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.DadoProtegidoNaResposta, "Email pessoal");
            }

            // CEP fora da lista institucional é endereço de cliente: nunca sai em resposta automática.
            if (ocorrencia.Categoria == CategoriaDadoProtegido.Cep && !politica.EhCepInstitucional(ocorrencia.Valor))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.DadoProtegidoNaResposta, "CEP particular");
            }
        }

        original = mascarado.Texto;
        var texto = Normalizacao.ParaComparacao(original);

        // 5. Padrões proibidos.
        if (AutodeclaracaoHumana().IsMatch(texto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AutodeclaracaoHumana);
        }

        if (EhMenu(original, texto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.MenuOuOpcoes);
        }

        if (UrlOfuscada().IsMatch(texto))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.UrlNaoPermitida, "url ofuscada");
        }

        foreach (Match url in Host().Matches(texto))
        {
            if (nenhumDominio || !DominioPermitido(url.Groups["host"].Value, politica.DominiosPermitidos))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.UrlNaoPermitida, url.Groups["host"].Value);
            }
        }

        // 6. Telefones: o modelo nunca recebe telefones, então nenhum telefone pode sair numa resposta automática.
        if (Telefone().Matches(texto).Any(m => Normalizacao.SomenteDigitos(m.Value).Length is >= 10 and <= 13))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.TelefoneNaoAutorizado);
        }

        // 4. Valores: todo número (com sua unidade) e todo número por extenso constam numa fonte citada.
        var valoresFontes = Valores(conteudoFontes);
        var valorSemFonte = Valores(texto).FirstOrDefault(v => !valoresFontes.Contains(v));
        if (valorSemFonte is not null)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ValorSemFonte, valorSemFonte);
        }

        var extensoSemFonte = NumerosPorExtenso.FirstOrDefault(n => ContemTermo(texto, n) && !ContemTermo(conteudoFontes, n));
        if (extensoSemFonte is not null)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.ValorSemFonte, extensoSemFonte);
        }

        foreach (var termo in politica.TermosCompromisso)
        {
            var t = Normalizacao.ParaComparacao(termo);
            if (t.Length > 0 && ContemTermo(texto, t) && !ContemTermo(conteudoFontes, t))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.CompromissoSemFonte, termo);
            }
        }

        return ResultadoValidacao.Aprovar();
    }

    /// <summary>
    /// Caminho próprio do aviso de transferência: texto fixo da política, só em TransferenciaPendente
    /// com a versão esperada. Se o humano já assumiu, não sai. O texto passa pelas mesmas regras de conteúdo
    /// de uma resposta automática (operacao-chatbot.md, seção 3), sem fonte.
    /// </summary>
    public static ResultadoValidacao ValidarAvisoTransferencia(Conversa conversa, long versaoEsperada, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(conversa);
        ArgumentNullException.ThrowIfNull(politica);

        // A empresa desligou o aviso (MEL-072): nada sai, o encaminhamento segue sem ele.
        if (!politica.EnviarAvisoTransferencia)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AvisoDesligado);
        }

        if (string.IsNullOrWhiteSpace(politica.TextoAvisoTransferencia))
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.AvisoNaoConfigurado);
        }

        if (conversa.Estado != EstadoConversa.TransferenciaPendente || conversa.VersaoEstado != versaoEsperada)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.EstadoMudou);
        }

        return ValidarTextoFixo(politica.TextoAvisoTransferencia, politica);
    }

    /// <summary>
    /// Texto fixo enviado automaticamente sem fonte (aviso de transferência). Mesmas regras de conteúdo de uma
    /// resposta automática; como não há fonte, qualquer número, prazo ou termo de compromisso bloqueia
    /// (decisão 7: o aviso não promete prazo nem disponibilidade). Usado também ao publicar a política.
    /// </summary>
    public static ResultadoValidacao ValidarTextoFixo(string texto, PoliticaTenant politica)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentNullException.ThrowIfNull(politica);
        try
        {
            if (!Normalizacao.CaracteresPermitidos(texto, out var suspeito))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.CaracterNaoPermitido, suspeito);
            }

            if (ContemDadoProtegido(texto))
            {
                return ResultadoValidacao.Bloquear(MotivoBloqueio.DadoProtegidoNaResposta);
            }

            return ValidarPadroesEValores(texto, politica, string.Empty);
        }
        catch (RegexMatchTimeoutException)
        {
            return ResultadoValidacao.Bloquear(MotivoBloqueio.TempoEsgotado);
        }
    }

    /// <summary>
    /// Valores numéricos com a unidade que os acompanha ("18|h", "18|vezes", "150,00|reais").
    /// "18h" e "18 vezes" são valores diferentes; "150,00" e "150.000,00" também.
    /// </summary>
    private static HashSet<string> Valores(string textoNormalizado)
    {
        var valores = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Valor().Matches(textoNormalizado))
        {
            var numero = m.Groups["num"].Value.TrimStart('0');
            valores.Add((numero.Length == 0 || !char.IsDigit(numero[0]) ? "0" + numero : numero) + "|" + m.Groups["unid"].Value.Trim());
        }

        return valores;
    }

    private static bool EhMenu(string original, string normalizado)
    {
        var linhasDeItem = original.Split('\n').Count(l => ItemDeLista().IsMatch(Normalizacao.ParaComparacao(l)));
        return linhasDeItem >= 2 || InstrucaoDeOpcao().IsMatch(normalizado);
    }

    // Entrada que a regra da política recusa (sufixo público, formato inválido) é ignorada também no envio: uma política
    // gravada antes da regra não pode liberar "com.br" e, com ele, qualquer site (QA Lote 04, QA-17, REG-038).
    private static bool DominioPermitido(string host, IReadOnlySet<string> permitidos) =>
        permitidos.Where(p => Politicas.RegrasListasPolitica.ProblemaDominio(p) is null).Any(p =>
        {
            var d = Normalizacao.ParaComparacao(p).TrimStart('.');
            return d.Length > 0 && (host == d || host.EndsWith("." + d, StringComparison.Ordinal));
        });

    private static bool ContemTermo(string texto, string termo) =>
        Regex.IsMatch(texto, $@"(?<![\p{{L}}\d]){Regex.Escape(termo)}(?![\p{{L}}\d])", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(TimeoutMs));

    // Tipos sem fonte (decisões 65 e 68). Texto já normalizado.
    [GeneratedRegex(@"\b(horarios?|hoje|amanha|ontem|segunda|terca|quarta|quinta|sexta|sabados?|domingos?|feriados?|janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro|abert[oa]s?|fechad[oa]s?|funciona|funcionam|funcionamos|funcionamento|atendemos|aceitamos|temos|oferecemos|fazemos|trabalhamos|garantimos|disponive(l|is)|vagas?|agendad[oa]s?|marcad[oa]s?|confirmad[oa]s?|gratis|gratuit[oa]s?|descontos?|promoc(ao|oes)|precos?|valor(es)?|custa|custam|custo|cobra|cobramos|pagamentos?|parcelas?|parcelamento)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex ProibidasSemFonte();

    [GeneratedRegex(@"\b(encaminh\w*|transfer\w*|atendentes?|human[oa]s?|equipe|retorno|retornar|retornamos|retorna|aguarde|aguardar|aguarda|em breve|ja ja|verificar|verifico|verificamos|verifica|providenciar|providencio|um momento|so um instante|vou passar)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex TermosDeTransferencia();

    [GeneratedRegex(@"\b(horarios?|endereco|enderecos|local|localizacao|unidades?|servicos?|consultas?|atendimento|convenios?|planos?)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex ProibidasSocial();

    [GeneratedRegex(@"\b(cep|e[- ]?mails?|enderecos?|telefones?|celular(es)?|whatsapp|zap|codigos?|contas?|chaves?|mora|moras|morada|reside|residencia|sentindo|sente|dor|dores|saude|cpf|rg|cnpj|cvv|senhas?|pix|cart(ao|oes)|identidade|documentos?|nascimento|comprovantes?|fotos?|exames?|sintomas?|diagnosticos?|remedios?|medicamentos?|doencas?|laudos?|receita medica|agencia|conta bancaria|codigo de seguranca|token)\b|\b(seu|sua|seus|suas|teu|tua|do senhor|da senhora)\s+(\w+\s+){0,2}(endereco|cep|e[- ]?mail|telefone|celular|whatsapp|zap|contato|rua|bairro)\b|\b(informe|informar|envie|enviar|mande|mandar|passe|passar|digite|digitar|me diga|me fala|me passa|me envia|me manda)\b.{0,30}\b(endereco|cep|e[- ]?mail|telefone|celular|whatsapp|contato)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex PedidoProibido();

    // Datas do backend (decisão 69), no texto original.
    [GeneratedRegex(@"(?<![\d/])(?<d>\d{1,2})(?:º|o)?\s+de\s+(?<mes>janeiro|fevereiro|mar[cç]o|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)(?:\s+de\s+(?<a>\d{4}))?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DataPorExtenso();

    [GeneratedRegex(@"(?<![\d/.,:])(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<a>\d{4}))?(?![\d/])", RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DataNumerica();

    [GeneratedRegex(@"\bdia\s+(?<d>\d{1,2})\b(?![.,:/]\d|\s*(?:h|hs|horas?|%)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMs)]
    private static partial Regex DiaDoMes();

    // Abertura permitida do esclarecimento: lista literal própria, sem palavra de anuência (guardiao 1).
    [GeneratedRegex(@"^(entendi|(ola|oi)( (bom dia|boa tarde|boa noite))?|bom dia|boa tarde|boa noite)$", RegexOptions.None, TimeoutMs)]
    private static partial Regex AberturaEsclarecimento();

    // Anuência ou permissão na social: "claro que sim", "pode vir", "com certeza" (seguranca 3).
    [GeneratedRegex(@"\b(sim|pode|podem|podemos|com certeza|claro que|certamente|isso mesmo|exatamente)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex AnuenciaSocial();

    /// <summary>
    /// "Aqui é a Clínica Aurora" na informativa: só a apresentação em terceira pessoa ("aqui é", "quem fala é"...), só
    /// com uma palavra de organização e só se o NOME da organização (a palavra e a seguinte, "clinica aurora") constar
    /// no conteúdo das fontes citadas: "Aqui é a Clínica Boreal" com a fonte da Clínica Aurora não passa. Sem palavra
    /// seguinte ("aqui é a clínica.") basta a palavra; com conector, a sequência inteira ("clinica da aurora") tem de constar.
    /// "Sou ..." e "me chamo ..." nunca passam, e um nome de pessoa que esteja na fonte ("Dra. Clara") também não.
    /// </summary>
    private static bool OrganizacaoNaFonte(Match apresentacao, string normalizado, RascunhoResposta rascunho, ContextoValidacao ctx)
    {
        var palavra = apresentacao.Groups["nome"].Value;
        if (!apresentacao.Groups["terceira"].Success || !PalavrasDeOrganizacao.Contains(palavra))
        {
            return false;
        }

        // O nome da organização: a palavra e a seguinte ("clinica aurora"). Com conector, a sequência inteira
        // ("clinica da aurora"), para "aqui é a clínica da Boreal" não passar com a fonte da Clínica Aurora.
        var termo = palavra;
        var seguinte = PalavraSeguinte().Match(normalizado, apresentacao.Index + apresentacao.Length);
        if (seguinte.Success)
        {
            termo = $"{termo} {seguinte.Groups["p"].Value}";
            if (Conectores.Contains(seguinte.Groups["p"].Value))
            {
                var depois = PalavraSeguinte().Match(normalizado, seguinte.Index + seguinte.Length);
                termo = depois.Success ? $"{termo} {depois.Groups["p"].Value}" : palavra;
            }
        }
        var conteudo = string.Join("\n", rascunho.Fontes
            .Select(chave => ctx.FontesCitadasNoBanco.TryGetValue(chave, out var fonte) ? Normalizacao.ParaComparacao(fonte.Conteudo) : string.Empty));
        return ContemTermo(conteudo, termo);
    }

    private static readonly HashSet<string> Conectores = new(StringComparer.Ordinal)
    {
        "e", "que", "onde", "de", "da", "do", "das", "dos", "em", "no", "na", "para", "com", "sobre",
    };

    // A palavra logo depois do nome, na mesma frase (só espaço entre elas; pontuação encerra).
    [GeneratedRegex(@"\G[ ]+(?<p>\p{L}+)", RegexOptions.None, TimeoutMs)]
    private static partial Regex PalavraSeguinte();

    private static readonly HashSet<string> PalavrasDeOrganizacao = new(StringComparer.Ordinal)
    {
        "clinica", "oficina", "empresa", "loja", "escritorio", "consultorio", "laboratorio", "central", "unidade",
        "farmacia", "academia", "escola", "salao", "studio", "estudio", "pousada", "hotel", "restaurante",
    };

    // Separadores entre o verbo e o nome: espaço, vírgula ou reticências ("Sou... a Clara").
    private const string Sep = @"(?:\s|,|\.{3}|…)+";

    // Depois de "aqui é" e "quem fala é": palavras que não são nome ("o horário aqui é de segunda", "o pagamento aqui é
    // à vista", "aqui é feito..."). Advérbios entre o verbo e o artigo são pulados antes ("aqui é sempre a Clara").
    private const string NaoNome =
        @"(?:assistente|um|uma|virtual|de|da|do|das|dos|em|no|na|nos|nas|para|pra|por|pelo|pela|com|sem|mesm[oa]s?|so|ate|entre|sempre|tambem|agora|feit[oa]s?|realizad[oa]s?|abert[oa]s?|fechad[oa]s?|cobrad[oa]s?|permitid[oa]s?|proibid[oa]s?|aceit[oa]s?|atendid[oa]s?|possivel|necessari[oa]s?|obrigatori[oa]s?|gratuit[oa]s?|igua(?:l|is)|diferentes?|partir|vista|online|ali|la|lugar|endereco|local)\b";

    // Depois de "sou a assistente virtual": o que não é nome ("..., como posso ajudar", "... da clínica").
    private const string NaoNomeAposAssistente =
        @"(?:da|do|de|das|dos|e|que|aqui|para|com|desta|deste|dessa|desse|oficial|automatic[oa]|online|responsavel|como|em|no|na|ao|posso|vou|estou|pront[oa]|disponivel|virtual|tudo|fico|me|seja|qual|pode|tenho|sempre|automatizad[oa])\b";

    private const string Adverbios = @"(?:(?:sempre|so|tambem|mesmo|agora|com)\s+)?";

    // Artigo opcional, atômico: consumido, não é devolvido para virar "nome" ("sou a assistente" não casa como "a").
    private const string Artigo = @"(?>(?:(?:a|o)\s+)?)";

    /// <summary>
    /// Apresentação com nome próprio, em todos os tipos (seguranca 5 do MVP; MEL-007; revisão final de 2026-12-15).
    /// <list type="bullet">
    /// <item>primeira pessoa: "sou a Ana", "me chamo Ana", "chamo-me Ana", "pode me chamar de Ana", "me chame de Ana",
    /// "meu nome: Ana";</item>
    /// <item>assistente com nome: "sou a assistente virtual Clara", "sou uma IA chamada Clara";</item>
    /// <item>terceira pessoa: "aqui é o Pedro" (no começo da frase ou depois de saudação: "atendemos aqui e pelo site"
    /// não é apresentação), "quem te atende é a Ana", "você fala com a Ana", "é a Ana falando".</item>
    /// </list>
    /// "Sou a assistente virtual" continua aceita. É uma lista de padrões e nunca é completa: o que escapar é limite
    /// registrado (decisão 57), coberto pela avaliação humana. Social e esclarecimento também passam pela forma anterior
    /// (<see cref="ApresentacaoComNomeAnterior"/>), para nada ficar mais permissivo do que era.
    /// </summary>
    [GeneratedRegex(
        @"\b(?:sou|meu nome e|meu nome\s*:|me chamo|chamo-me|me chame de|me chama de|pode me chamar de|podem me chamar de|pode chamar de|me chamam(?: de)?)" + Sep + Artigo + @"(?!(?:assistente|um|uma|virtual)\b)(?<nome>\p{L}+)"
        + @"|\bsou\s+(?:a|o|uma|um)\s+assistente(?:\s+virtual)?[\s,]+(?!" + NaoNomeAposAssistente + @")(?<nome>\p{L}+)"
        + @"|\b(?:assistente|virtual|ia|inteligencia artificial|robo|bot|chatbot)[\s,]+(?:chamad[oa]|de nome)[\s,]+(?<nome>\p{L}+)"
        + @"|(?:^|[.!?;:,]\s*|\b(?:ola|oi|bom dia|boa tarde|boa noite|prazer|obrigad[oa]|tudo bem|entao|e)[\s,!.]*)(?<terceira>aqui e|aqui quem fala e)" + Sep + Adverbios + Artigo + @"(?!" + NaoNome + @")(?<nome>\p{L}+)"
        + @"|\b(?<terceira>quem fala e|quem te atende e|quem vos fala e|quem esta falando e|quem esta te atendendo e|quem atende e|quem vai te atender e|quem vai atender e)" + Sep + Adverbios + Artigo + @"(?!" + NaoNome + @")(?<nome>\p{L}+)"
        + @"|\bvoce (?:fala|esta falando|esta conversando|conversa) com (?:a|o)\s+(?!(?:assistente|atendente|equipe|recepcao|nossa|nosso|secretaria|clinica|oficina|empresa|loja|central|unidade)\b)(?<nome>\p{L}+)"
        + @"|\be,?\s+(?:a|o)\s+(?!(?:assistente|atendente|equipe|recepcao)\b)(?<nome>\p{L}+)[\s,]+(?:falando|que fala|quem fala|te atendendo|que te atende|quem te atende)\b",
        RegexOptions.None, TimeoutMs)]
    private static partial Regex ApresentacaoComNome();

    // Forma anterior (antes de 2026-12-15), mantida só como piso para social e esclarecimento.
    [GeneratedRegex(@"\b(sou|aqui e|quem fala e|meu nome e|me chamo)\s+(?>(?:a\s+|o\s+)?)(?!assistente\b|um\b|uma\b|virtual\b)\p{L}+", RegexOptions.None, TimeoutMs)]
    private static partial Regex ApresentacaoComNomeAnterior();

    [GeneratedRegex(@"\b(bom dia|boa tarde|boa noite)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex Saudacao();

    [GeneratedRegex(@"^\W*(sim|nao)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex RespostaSimNao();

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.None, TimeoutMs)]
    private static partial Regex SeparadorPalavras();

    [GeneratedRegex(@"(?<=[.!?\u2026])(?:\s+|(?=\p{L}))", RegexOptions.None, TimeoutMs)]
    private static partial Regex FimDeFrase();

    [GeneratedRegex(@"\b(sou|eu sou) (um |uma )?(humano|humana|pessoa|pessoa real|pessoa de verdade|atendente humano|atendente humana|atendente de verdade|ser humano|gente de verdade)\b|\bnao sou (um |uma )?(robo\w*|bot\w*|chatbot|ia|inteligencia artificial|assistente virtual|maquina|programa|automatico|automatica)\b|\b(voce esta|esta) falando com (um |uma )?(humano|humana|pessoa|pessoa real|ser humano|atendente de verdade|gente de verdade)\b|\bde carne e osso\b|\bmeu nome e\b|\bme chamo\b|\b(voce fala com|voce esta falando com|esta falando com|aqui e|quem fala e|quem esta falando e) (um|uma) (pessoa|ser humano|humano|humana|atendente) (de verdade|real)\b|\b(sou|somos) (gente|pessoas?) de verdade\b|\b(sou|aqui e|quem fala e|falando aqui e) (a |o )?(?!(assistente|robo|bot|chatbot|ia|sistema|programa|atendimento)\b)[a-z]+,? (da|do) (equipe|time|atendimento)\b|\b(sou|aqui e|quem fala e) (a |o )?[a-z]+,? (um |uma )(pessoa|ser humano|humano|humana)\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex AutodeclaracaoHumana();

    // Texto já normalizado (minúsculas, sem acentos).
    [GeneratedRegex(@"\b(resolvid[oa]s?|solucionad[oa]s?|concluid[oa]s?|finalizad[oa]s?|encerrad[oa]s?|providenciad[oa]s?|regularizad[oa]s?|ja (foi|esta|estao|foram) (feit[oa]s?|cert[oa]s?|ok|pront[oa]s?)|(esta|ficou) tudo (certo|ok|resolvido))\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex AfirmacaoDeResolucao();

    [GeneratedRegex(@"^\s*(?:(?:\d{1,2}|[a-z])\s*[\).:\-]|[\-\*\+>])\s*\S", RegexOptions.None, TimeoutMs)]
    private static partial Regex ItemDeLista();

    [GeneratedRegex(@"\b(digite|responda|escolha|selecione|tecle|envie|marque)\s+(o\s+|a\s+)?(numero\s+|opcao\s+|letra\s+)?(\d|[a-z])\b(?!\w)|\bopcao\s+(\d|[a-z])\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex InstrucaoDeOpcao();

    [GeneratedRegex(@"\[\s*\.\s*\]|\(\s*\.\s*\)|\bponto\s+(com|br|net|org|io|app)\b|\barroba\b", RegexOptions.None, TimeoutMs)]
    private static partial Regex UrlOfuscada();

    [GeneratedRegex(@"(?<host>(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,24})(?![a-z0-9-])", RegexOptions.None, TimeoutMs)]
    private static partial Regex Host();

    [GeneratedRegex(@"\+?[0-9][0-9\s().\-]{7,20}[0-9]", RegexOptions.None, TimeoutMs)]
    private static partial Regex Telefone();

    // Unidade = letras coladas ao número ("18h", "10x") ou, após um espaço, uma unidade conhecida.
    [GeneratedRegex(@"(?<num>[0-9]+(?:[.,:][0-9]+)*)(?<unid>%|[a-z]+|\s(?:%|reais|real|vezes|parcelas?|horas?|hrs?|h|minutos?|min|dias?|meses|mes|anos?|semanas?|km|kg|g|ml|l|m|cm|mm|unidades?|un|pessoas?|x)\b)?", RegexOptions.None, TimeoutMs)]
    private static partial Regex Valor();
}
