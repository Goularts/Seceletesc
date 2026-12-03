namespace Seceletesc.Aplicacao.Envio;

public enum SituacaoEnvio
{
    /// <summary>O WhatsApp aceitou a mensagem.</summary>
    Enviada,

    /// <summary>
    /// Não foi submetida à Meta, com evidência produzida pelo próprio sistema: conexão não estabelecida, falha antes de
    /// qualquer chamada HTTP, ou situação do número mudou entre a validação e a leitura da credencial. Volta à fila para
    /// ser revalidada (decisão 48). Nunca é usada para resposta de erro da Meta.
    /// </summary>
    NaoEnviada,

    /// <summary>Rejeição que a documentação da Meta diz explicitamente não enviada (ou configuração local impossível). Não tenta de novo.</summary>
    FalhaDefinitiva,

    /// <summary>Não se sabe se saiu (qualquer outra resposta de erro da Meta, inclusive HTTP 429). Nunca tenta de novo.</summary>
    Incerta,
}

/// <summary>Escopo que deixa de receber chamadas por um tempo depois de um erro da Meta (controle preventivo, decisão 48).</summary>
public enum EscopoPausa
{
    App,
    Waba,
    Numero,
    Conversa,
}

public enum TipoPausa
{
    /// <summary>Limite de taxa: espera crescente.</summary>
    Limite,

    /// <summary>Erro de configuração (token, permissão, conta ou número restrito): espera fixa.</summary>
    Configuracao,
}

public sealed record PausaEnvio(EscopoPausa Escopo, TipoPausa Tipo);

/// <param name="CodigoErro">Código numérico do erro da Meta (nunca a mensagem de erro, que pode ter texto livre).</param>
/// <param name="Pausa">Escopo a pausar antes de novas chamadas, ou nulo.</param>
public sealed record ResultadoEnvio(SituacaoEnvio Situacao, string? Wamid, string? Detalhe, int? CodigoErro = null, PausaEnvio? Pausa = null);

/// <summary>
/// Único ponto que envia mensagens ao cliente (plano técnico, seção 4.4). Só existe envio de texto:
/// mensagens interativas (botões, listas) e templates não têm caminho no sistema (invariantes 1 e 24).
/// </summary>
public interface IGatewayWhatsApp
{
    /// <param name="tenantId">Empresa dona da conversa.</param>
    /// <param name="numeroOrigem">phone_number_id da conversa (decisão 35: uma conversa por número). Sem ele, nada sai.</param>
    /// <param name="criadaEm">Criação da mensagem: anterior ao marco de reativação do número, não sai (decisões 45 a 47).</param>
    Task<ResultadoEnvio> EnviarTextoAsync(Guid tenantId, string? numeroOrigem, string waIdDestino, string texto, DateTimeOffset criadaEm, CancellationToken ct);
}
