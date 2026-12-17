using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Api.Supervisao;

/// <summary>Ajuste humano do agrupamento (decisão 81 c): só apresentação.</summary>
public sealed record PedidoAjusteAgrupamento(string? Tipo, string? ChaveOrigem, string? ChaveDestino, string? AlvoTipo, Guid? AlvoId);

/// <summary>
/// Agrupamento contextual determinístico (QA Lote 05, QA-23; decisão 81 b e c). Só supervisor e administrador,
/// conferidos aqui, no serviço e pela RLS. Nenhuma rota muda conhecimento, assunto, conversa, fila, política ou envio.
/// As rotas do agrupamento pelo modelo (lote 04, QA-20) não são mais expostas: os grupos gravados ficam no banco.
/// </summary>
public static class EndpointsAgrupamento
{
    public static void MapAgrupamento(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var a = g.MapGroup("/agrupamento-assuntos");

        a.MapGet("", async (HttpContext h, ServicoAgrupamentoAssuntos s, CancellationToken ct) =>
            Autorizado(h) && await s.PainelAsync(EndpointsSupervisao.Usuario(h), ct) is { } p ? Results.Ok(p) : Recusa());

        a.MapPost("/ajustes", async (HttpContext h, ServicoAgrupamentoAssuntos s, PedidoAjusteAgrupamento p, CancellationToken ct) =>
            Autorizado(h)
                ? EndpointsSupervisao.Responder(await s.AjustarAsync(EndpointsSupervisao.Usuario(h), p.Tipo, p.ChaveOrigem, p.ChaveDestino, p.AlvoTipo, p.AlvoId, ct), StatusCodes.Status201Created)
                : Recusa());

        a.MapPost("/ajustes/{id:guid}/desfazer", async (HttpContext h, ServicoAgrupamentoAssuntos s, Guid id, CancellationToken ct) =>
            Autorizado(h) ? EndpointsSupervisao.Responder(await s.DesfazerAsync(EndpointsSupervisao.Usuario(h), id, ct)) : Recusa());
    }

    private static bool Autorizado(HttpContext h) => EndpointsSupervisao.Usuario(h).PodeGerirAtendimento;

    private static IResult Recusa() =>
        Results.Problem("agrupamento de assuntos: só supervisor e administrador", statusCode: StatusCodes.Status403Forbidden);
}
