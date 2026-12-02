using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.WhatsApp;

namespace Seceletesc.Integracao.Testes.WhatsApp;

/// <summary>Leituras de credencial simuladas para testar o gateway sem o banco.</summary>
internal static class CredenciaisDeTeste
{
    /// <summary>Número liberado com esta credencial; nula = número sem envio liberado no momento do envio.</summary>
    public static ExecutarComCredencial<ResultadoEnvio> Fixa(CredencialEnvio? credencial, Action? aoLer = null) =>
        (_, _, _, acao, ct) =>
        {
            aoLer?.Invoke();
            return acao(new LeituraCredencial(credencial is not null, credencial), ct);
        };

    /// <summary>Número liberado, mas a credencial não decifra com a chave configurada.</summary>
    public static ExecutarComCredencial<ResultadoEnvio> Ilegivel() => (_, _, _, acao, ct) => acao(new LeituraCredencial(true, null), ct);

    public static ExecutarComCredencial<ResultadoEnvio> Falha(Exception erro) => (_, _, _, _, _) => throw erro;
}
