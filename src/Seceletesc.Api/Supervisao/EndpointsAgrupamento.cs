using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Api.Supervisao;

public sealed record PedidoSeparar(IReadOnlyList<Guid>? Solicitacoes, string? Rotulo);

public sealed record PedidoConfirmarGrupo(string? Rotulo);

public sealed record PedidoVinculoConhecimento(Guid Item);

/// <summary>
/// Rotas do agrupamento de solicitações (QA Lote 04, QA-20). Só supervisor e administrador, conferidos aqui e pela
/// RLS. Nenhuma rota muda conversa, fila, decisão ou conhecimento; "criar conhecimento" usa o fluxo existente
/// (POST /supervisao/conhecimento) e depois só grava o vínculo.
/// </summary>
public static class EndpointsAgrupamento
{
    public static void MapAgrupamento(RouteGroupBuilder g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var a = g.MapGroup("/agrupamento");

        a.MapGet("", async (HttpContext h, ServicoAgrupamento s, CancellationToken ct) =>
            Autorizado(h) ? Results.Ok(await s.PainelAsync(EndpointsSupervisao.Usuario(h), ct)) : Recusa());

        // Uma rodada com orçamento de tempo; a tela repete enquanto a situação for "continua" e o humano não parar.
        a.MapPost("/executar", async (HttpContext h, ServicoAgrupamento s, CancellationToken ct) =>
            Autorizado(h) ? Results.Ok(await s.AgruparAsync(EndpointsSupervisao.Usuario(h), ct)) : Recusa());

        a.MapGet("/grupos/{id:guid}", async (HttpContext h, ServicoAgrupamento s, Guid id, CancellationToken ct) =>
            !Autorizado(h) ? Recusa()
            : await s.DetalheAsync(EndpointsSupervisao.Usuario(h), id, ct) is { } d ? Results.Ok(d) : Results.NotFound());

        a.MapPost("/grupos/{id:guid}/confirmar", async (HttpContext h, ServicoAgrupamento s, Guid id, PedidoConfirmarGrupo p, CancellationToken ct) =>
            Autorizado(h) ? EndpointsSupervisao.Responder(await s.ConfirmarAsync(EndpointsSupervisao.Usuario(h), id, p.Rotulo, ct)) : Recusa());

        a.MapPost("/grupos/{id:guid}/conhecimento", async (HttpContext h, ServicoAgrupamento s, Guid id, PedidoVinculoConhecimento p, CancellationToken ct) =>
            Autorizado(h) ? EndpointsSupervisao.Responder(await s.VincularConhecimentoAsync(EndpointsSupervisao.Usuario(h), id, p.Item, ct)) : Recusa());

        a.MapPost("/separar", async (HttpContext h, ServicoAgrupamento s, PedidoSeparar p, CancellationToken ct) =>
            Autorizado(h) ? EndpointsSupervisao.Responder(await s.SepararAsync(EndpointsSupervisao.Usuario(h), p.Solicitacoes ?? [], p.Rotulo, ct), StatusCodes.Status201Created) : Recusa());

        a.MapPost("/solicitacoes/{mensagem:guid}/remover", async (HttpContext h, ServicoAgrupamento s, Guid mensagem, CancellationToken ct) =>
            Autorizado(h) ? EndpointsSupervisao.Responder(await s.RemoverAsync(EndpointsSupervisao.Usuario(h), mensagem, ct)) : Recusa());
    }

    private static bool Autorizado(HttpContext h) => EndpointsSupervisao.Usuario(h).PodeGerirAtendimento;

    private static IResult Recusa() =>
        Results.Problem("agrupamento de solicitações: só supervisor e administrador", statusCode: StatusCodes.Status403Forbidden);
}
