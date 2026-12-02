using Seceletesc.Aplicacao.Envio;

namespace Seceletesc.Infraestrutura.WhatsApp;

/// <summary>
/// Classificação individual das respostas de erro da Cloud API (decisão 48). Fundamentação de cada linha, com a citação
/// da documentação da Meta lida em 2026-12-02: docs/desenvolvimento/classificacao-erros-meta.md.
/// <list type="bullet">
/// <item>A documentação manda tratar pelo código, não pelo status HTTP, e não diz para nenhum código com orientação de
/// "tente de novo" que a mensagem não saiu. Por isso nenhuma resposta de erro é repetida.</item>
/// <item><see cref="SituacaoEnvio.FalhaDefinitiva"/> só onde a documentação diz explicitamente "not sent"/"not
/// delivered" (130472, 131049). Todo o resto, inclusive HTTP 429 e códigos desconhecidos, é
/// <see cref="SituacaoEnvio.Incerta"/>: um humano confere.</item>
/// <item>A pausa é independente da situação: protege as mensagens ainda não submetidas do mesmo escopo.</item>
/// </list>
/// </summary>
public static class ClassificacaoErroMeta
{
    /// <summary>Documentação diz explicitamente que a mensagem não foi enviada ou entregue.</summary>
    private static readonly HashSet<int> RejeicaoDocumentada = [130472, 131049];

    private static readonly Dictionary<int, PausaEnvio> Pausas = new()
    {
        // Limite de taxa (orientação documentada de esperar e tentar de novo, sem dizer que não saiu).
        [4] = new(EscopoPausa.App, TipoPausa.Limite),            // limite de chamadas do app
        [80007] = new(EscopoPausa.Waba, TipoPausa.Limite),       // limite da WABA
        [130429] = new(EscopoPausa.Numero, TipoPausa.Limite),    // vazão do número
        [131056] = new(EscopoPausa.Conversa, TipoPausa.Limite),  // par número e destinatário
        [131048] = new(EscopoPausa.Numero, TipoPausa.Limite),    // restrição de quantidade do número

        // Instabilidade da Meta (revisão final da M2, S-M2): a mensagem é incerta, e as não submetidas da WABA esperam em
        // vez de virarem incertas uma a uma. WABA, e não o app: limita o alcance a quem recebeu o erro.
        [1] = new(EscopoPausa.Waba, TipoPausa.Limite),           // erro desconhecido da API
        [2] = new(EscopoPausa.Waba, TipoPausa.Limite),           // serviço temporariamente indisponível
        [131000] = new(EscopoPausa.Waba, TipoPausa.Limite),      // falha desconhecida no envio
        [131016] = new(EscopoPausa.Waba, TipoPausa.Limite),      // serviço temporariamente indisponível

        // Configuração: insistir não resolve até alguém corrigir.
        [0] = new(EscopoPausa.Waba, TipoPausa.Configuracao),     // autenticação
        [3] = new(EscopoPausa.Waba, TipoPausa.Configuracao),     // capacidade ou permissão
        [10] = new(EscopoPausa.Waba, TipoPausa.Configuracao),    // permissão
        [190] = new(EscopoPausa.Waba, TipoPausa.Configuracao),   // token vencido
        [368] = new(EscopoPausa.Waba, TipoPausa.Configuracao),   // WABA restrita por política
        [131031] = new(EscopoPausa.Waba, TipoPausa.Configuracao), // conta bloqueada
        [131042] = new(EscopoPausa.Waba, TipoPausa.Configuracao), // pagamento
        [33] = new(EscopoPausa.Numero, TipoPausa.Configuracao),  // número apagado
        [131045] = new(EscopoPausa.Numero, TipoPausa.Configuracao), // registro do número
        [131057] = new(EscopoPausa.Numero, TipoPausa.Configuracao), // manutenção
        [133010] = new(EscopoPausa.Numero, TipoPausa.Configuracao), // número não registrado
    };

    public static ResultadoEnvio Classificar(int statusHttp, int? codigo)
    {
        var detalhe = "erro da Meta (HTTP " + statusHttp + (codigo is { } cod ? ", código " + cod : ", sem código") + ")";
        var pausa = codigo switch
        {
            { } c when Pausas.TryGetValue(c, out var p) => p,
            { } c when c is >= 200 and <= 299 => new PausaEnvio(EscopoPausa.Waba, TipoPausa.Configuracao), // permissão
            _ when statusHttp == 429 => new PausaEnvio(EscopoPausa.Numero, TipoPausa.Limite),
            _ when statusHttp >= 500 => new PausaEnvio(EscopoPausa.Waba, TipoPausa.Limite),
            _ => null,
        };

        var situacao = codigo is { } d && RejeicaoDocumentada.Contains(d) ? SituacaoEnvio.FalhaDefinitiva : SituacaoEnvio.Incerta;
        return new ResultadoEnvio(situacao, null, detalhe, codigo, pausa);
    }
}
