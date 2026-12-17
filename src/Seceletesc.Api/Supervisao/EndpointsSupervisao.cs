using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Api.Supervisao;

public sealed record PedidoLiberar(long VersaoEsperada);

public sealed record PedidoResponder(string? Texto);

public sealed record PedidoOrientar(string? Texto, string? Assunto);

public sealed record PedidoPolitica(int VersaoEsperada, JsonElement Conteudo);

public sealed record PedidoMotivo(string? Motivo);

/// <summary>Orientação de resposta (QA-25): finalidade e texto. Escopo, classificações e validade vêm do conhecimento.</summary>
public sealed record PedidoOrientacao(string? Finalidade, string? Texto);

public sealed record PedidoEdicaoOrientacao(int VersaoBase, string? Texto);

public sealed record PedidoAprovacaoOrientacao(int VersaoProposta);

public sealed record PedidoRevogacaoOrientacoes(IReadOnlyList<Guid>? Orientacoes, string? Motivo);

/// <summary>Cadastro da empresa (MEL-035): nome fantasia e fuso, com a versão que o administrador viu (0 = primeira).</summary>
public sealed record PedidoCadastroEmpresa(int VersaoEsperada, string? NomeFantasia, string? FusoHorario);

public sealed record PedidoAtribuir(Guid? Responsavel);

/// <summary>Apelido do cliente da conversa (decisão 58). Vazio ou nulo remove.</summary>
public sealed record PedidoApelido(string? Apelido);

/// <summary>Mensagens sinalizadas que o painel exibiu e o usuário marca como vistas (decisões 43 e 52).</summary>
public sealed record PedidoVisto(Guid[]? Mensagens);

public sealed record PedidoPermissoes(string[]? Classificacoes, string? EscopoTipo, Guid? EscopoRef, DateTimeOffset? ValidoAte, string? EscopoNumero = null)
{
    public PermissoesConhecimento Converter() => new(Classificacoes, EscopoTipo, EscopoRef, ValidoAte, EscopoNumero);
}

public sealed record PedidoSugestao(string? Assunto, string? Conteudo, Guid? ConversaOrigem, PedidoPermissoes? Sugeridas);

public sealed record PedidoEdicao(int VersaoBase, string? Conteudo, PedidoPermissoes? Permissoes);

public sealed record PedidoAprovacao(int VersaoProposta, PedidoPermissoes? Permissoes);

/// <summary>
/// API de supervisão humana (plano técnico, seção 4.9). Todas as rotas exigem um usuário autenticado; o tenant vem
/// do usuário, nunca da requisição. Conversa de outra empresa responde 404, igual a uma que não existe.
/// </summary>
public static class EndpointsSupervisao
{
    public const string ChaveDataSource = "supervisao";

    /// <summary>Limite do corpo das requisições da supervisão (a maior é a política).</summary>
    public const long TamanhoMaximoCorpo = 64 * 1024;

    private const string ItemUsuario = "seceletesc.usuario";

    private static readonly Action<ILogger, string?, Exception?> LogSemHttps =
        LoggerMessage.Define<string?>(LogLevel.Warning, new EventId(1002, "SupervisaoSemHttps"),
            "Requisição à supervisão sem HTTPS recusada (ip {Ip})");

    private static readonly Action<ILogger, string, string?, Exception?> LogFalhaAutenticacao =
        LoggerMessage.Define<string, string?>(LogLevel.Warning, new EventId(1001, "FalhaAutenticacaoSupervisao"),
            "Falha de autenticação na supervisão: {Motivo} (ip {Ip})");

    public static void MapSupervisao(this WebApplication app)
    {
        // Autentica ANTES do model binding: sem chave válida, o corpo nem é lido (nada de 400 que revele o formato).
        // HTTPS obrigatório fora do desenvolvimento (decisão 30): a chave vai no cabeçalho. Recusa sem redirecionar,
        // porque o redirecionamento chegaria tarde (a chave já teria trafegado em claro) e ensinaria o cliente a errar.
        // Fora do desenvolvimento não há como desligar (revisão pós-F3, S9); em desenvolvimento, dá para ligar.
        var exigirHttps = !app.Environment.IsDevelopment() || app.Configuration.GetValue("Seguranca:ExigirHttps", false);
        // O roteamento não diferencia maiúsculas: o perímetro também não pode (revisão pós-F3, S3).
        if (exigirHttps)
        {
            app.UseWhen(h => h.Request.Path.StartsWithSegments("/whatsapp", StringComparison.OrdinalIgnoreCase), b => b.Use(ExigirHttpsAsync));
        }

        app.UseWhen(h => h.Request.Path.StartsWithSegments("/supervisao", StringComparison.OrdinalIgnoreCase), b =>
        {
            if (exigirHttps)
            {
                b.Use(ExigirHttpsAsync);
            }

            b.Use(TraduzirRecusaDoBancoAsync);
            b.Use(AutenticarAsync);
        });

        var g = app.MapGroup("/supervisao");

        // foraDeOperacao=true: só as conversas com mensagem recebida em número inativo (decisão 41, sinal do painel).
        // sinalPendente=true: só as conversas com mensagem sinalizada ainda sem "visto" (decisão 52).
        g.MapGet("/conversas", async (HttpContext h, ServicoSupervisao s, string? estado, bool? foraDeOperacao, bool? sinalPendente, CancellationToken ct) =>
            estado is null or "Automatico" or "TransferenciaPendente" or "Humano"
                ? Results.Ok(await s.ListarConversasAsync(Usuario(h), estado, foraDeOperacao == true, sinalPendente == true, ct))
                : Results.Problem("estado inválido", statusCode: StatusCodes.Status400BadRequest));

        g.MapGet("/conversas/{id:guid}", async (HttpContext h, ServicoSupervisao s, Guid id, CancellationToken ct) =>
            await s.ObterConversaAsync(Usuario(h), id, ct) is { } d ? Results.Ok(d) : Results.NotFound());

        g.MapPost("/conversas/{id:guid}/assumir", async (HttpContext h, ServicoSupervisao s, Guid id, CancellationToken ct) =>
            Responder(await s.AssumirAsync(Usuario(h), id, ct)));

        g.MapPost("/conversas/{id:guid}/liberar", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoLiberar p, CancellationToken ct) =>
            Responder(await s.LiberarAsync(Usuario(h), id, p.VersaoEsperada, ct)));

        g.MapPost("/conversas/{id:guid}/responder", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoResponder p, CancellationToken ct) =>
            Responder(await s.ResponderAsync(Usuario(h), id, p.Texto, ct), StatusCodes.Status202Accepted));

        g.MapPost("/conversas/{id:guid}/orientar", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoOrientar p, CancellationToken ct) =>
            Responder(await s.OrientarAsync(Usuario(h), id, p.Texto, p.Assunto, ct), StatusCodes.Status201Created));

        g.MapPost("/conversas/{id:guid}/atribuir", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoAtribuir p, CancellationToken ct) =>
            Responder(await s.AtribuirAsync(Usuario(h), id, p.Responsavel, ct)));

        // Apelido do cliente (decisão 58): só para o painel, por contato da empresa, com histórico.
        g.MapPost("/conversas/{id:guid}/apelido", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoApelido p, CancellationToken ct) =>
            Responder(await s.DefinirApelidoAsync(Usuario(h), id, p.Apelido, ct)));

        // Visto compartilhado (decisões 43 e 52): não assume, não resolve, não encerra.
        g.MapPost("/conversas/{id:guid}/sinais/visto", async (HttpContext h, ServicoSinais s, Guid id, PedidoVisto p, CancellationToken ct) =>
            Responder(await s.MarcarVistoAsync(Usuario(h), id, p.Mensagens, ct)));

        // Mensagens do próprio usuário que não saíram (canceladas ou incertas; decisão 46).
        g.MapGet("/minhas-mensagens-nao-enviadas", async (HttpContext h, ServicoSinais s, CancellationToken ct) =>
            Results.Ok(await s.ListarMinhasNaoEnviadasAsync(Usuario(h), ct)));

        // Eventos da conta do WhatsApp e eventos de cliente que não entraram na conversa: só o administrador (decisões 50 e 51).
        g.MapGet("/whatsapp/ocorrencias", async (HttpContext h, ServicoSinais s, CancellationToken ct) =>
            await s.ListarOcorrenciasAsync(Usuario(h), ct) is var (r, itens) && r.Situacao == SituacaoOperacao.Ok ? Results.Ok(itens) : Responder(r));

        g.MapPost("/conversas/{id:guid}/encerrar-retomada", async (HttpContext h, ServicoSupervisao s, Guid id, PedidoMotivo p, CancellationToken ct) =>
            Responder(await s.EncerrarRetomadaAsync(Usuario(h), id, p.Motivo, ct)));

        // ---------------------------------------------------------- conhecimento (F3)
        g.MapGet("/conhecimento", async (HttpContext h, ServicoConhecimento s, string? status, bool? reavaliacao, CancellationToken ct) =>
            status is null or "Rev" or "Aprovado" or "Rejeitado" or "Revogado"
                ? Results.Ok(await s.ListarAsync(Usuario(h), status, reavaliacao == true, ct))
                : Results.Problem("status inválido", statusCode: StatusCodes.Status400BadRequest));

        g.MapGet("/conhecimento/{id:guid}", async (HttpContext h, ServicoConhecimento s, Guid id, CancellationToken ct) =>
            await s.ObterAsync(Usuario(h), id, ct) is { } d ? Results.Ok(d) : Results.NotFound());

        g.MapPost("/conhecimento", async (HttpContext h, ServicoConhecimento s, PedidoSugestao p, CancellationToken ct) =>
            Responder(await s.SugerirAsync(Usuario(h), p.Assunto, p.Conteudo, p.Sugeridas?.Converter(), p.ConversaOrigem, ct), StatusCodes.Status201Created));

        g.MapPost("/conhecimento/{id:guid}/editar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoEdicao p, CancellationToken ct) =>
            Responder(await s.EditarAsync(Usuario(h), id, p.VersaoBase, p.Conteudo, p.Permissoes?.Converter(), ct)));

        g.MapPost("/conhecimento/{id:guid}/aprovar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoAprovacao p, CancellationToken ct) =>
            Responder(await s.AprovarAsync(Usuario(h), id, p.VersaoProposta, p.Permissoes?.Converter(), ct)));

        g.MapPost("/conhecimento/{id:guid}/rejeitar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoMotivo p, CancellationToken ct) =>
            Responder(await s.RejeitarAsync(Usuario(h), id, p.Motivo, ct)));

        g.MapPost("/conhecimento/{id:guid}/revogar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoMotivo p, CancellationToken ct) =>
            Responder(await s.RevogarAsync(Usuario(h), id, p.Motivo, ct)));

        // Orientações de resposta por conhecimento (QA-25, decisão 81 a).
        g.MapGet("/conhecimento/{id:guid}/orientacoes", async (HttpContext h, ServicoConhecimento s, Guid id, CancellationToken ct) =>
            await s.ListarOrientacoesAsync(Usuario(h), id, ct) is { } l ? Results.Ok(l) : Results.NotFound());

        g.MapPost("/conhecimento/{id:guid}/orientacoes", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoOrientacao p, CancellationToken ct) =>
            Responder(await s.SugerirOrientacaoAsync(Usuario(h), id, p.Finalidade, p.Texto, ct), StatusCodes.Status201Created));

        g.MapPost("/orientacoes/{id:guid}/editar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoEdicaoOrientacao p, CancellationToken ct) =>
            Responder(await s.EditarOrientacaoAsync(Usuario(h), id, p.VersaoBase, p.Texto, ct)));

        g.MapPost("/orientacoes/{id:guid}/aprovar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoAprovacaoOrientacao p, CancellationToken ct) =>
            Responder(await s.AprovarOrientacaoAsync(Usuario(h), id, p.VersaoProposta, ct)));

        g.MapPost("/orientacoes/{id:guid}/rejeitar", async (HttpContext h, ServicoConhecimento s, Guid id, PedidoMotivo p, CancellationToken ct) =>
            Responder(await s.RejeitarOrientacaoAsync(Usuario(h), id, p.Motivo, ct)));

        g.MapPost("/orientacoes/revogar", async (HttpContext h, ServicoConhecimento s, PedidoRevogacaoOrientacoes p, CancellationToken ct) =>
            Responder(await s.RevogarOrientacoesAsync(Usuario(h), p.Orientacoes ?? [], p.Motivo, ct)));

        // Estado dos assuntos (QA-22): mesmo cálculo da página de Conhecimento, só com o que quem consulta pode ver.
        g.MapGet("/politica/assuntos-estado", async (HttpContext h, ServicoAgrupamentoAssuntos s, CancellationToken ct) =>
            Results.Ok(await s.EstadoDosAssuntosAsync(Usuario(h), ct)));

        g.MapGet("/politica", async (HttpContext h, ServicoSupervisao s, CancellationToken ct) =>
            await s.ObterPoliticaAsync(Usuario(h), ct) is { } p ? Results.Ok(p) : Results.NotFound());

        // Piso das políticas fundamentais (invariante 25), direto do código: a tela mostra sem copiar a lista.
        g.MapGet("/politica/piso", (HttpContext h) =>
        {
            _ = Usuario(h);
            return Results.Ok(new
            {
                classificacoesNuncaAutomaticas = PoliticaTenant.ClassificacoesNuncaAutomaticas.Select(c => c.ToString()).Order(StringComparer.Ordinal),
                termosCompromissoPadrao = PoliticaTenant.TermosCompromissoPadrao,
                // QA-17: a tela confere os domínios com a mesma lista do backend (fonte única).
                sufixosPublicos = RegrasListasPolitica.SufixosPublicos.Order(StringComparer.Ordinal),
                infraestruturaCompartilhada = RegrasListasPolitica.InfraestruturaCompartilhada.Order(StringComparer.Ordinal),
            });
        });

        g.MapPut("/politica",async (HttpContext h, ServicoSupervisao s, PedidoPolitica p, CancellationToken ct) =>
            Responder(await s.PublicarPoliticaAsync(Usuario(h), p.VersaoEsperada, p.Conteudo.ValueKind == JsonValueKind.Object ? p.Conteudo.GetRawText() : null, ct)));

        // Histórico do tratamento dos assuntos (só administrador, como a página de Políticas).
        g.MapGet("/politica/versoes", async (HttpContext h, ServicoCadastro s, CancellationToken ct) =>
            await s.HistoricoPoliticaAsync(Usuario(h), ct) is { } l ? Results.Ok(l) : Results.Problem("o histórico da política é do administrador", statusCode: StatusCodes.Status403Forbidden));

        // Catálogo de assuntos (MEL-012), só administrador.
        g.MapGet("/assuntos", async (HttpContext h, ServicoCadastro s, CancellationToken ct) =>
            await s.ListarAssuntosAsync(Usuario(h), ct) is { } l ? Results.Ok(l) : Results.Problem("o catálogo de assuntos é do administrador", statusCode: StatusCodes.Status403Forbidden));

        // Cadastro da empresa (MEL-035): todos os papéis da empresa leem; só o administrador grava.
        g.MapGet("/empresa", async (HttpContext h, ServicoCadastro s, CancellationToken ct) => Results.Ok(await s.ObterAsync(Usuario(h), ct)));
        g.MapPut("/empresa", async (HttpContext h, ServicoCadastro s, PedidoCadastroEmpresa p, CancellationToken ct) =>
            Responder(await s.GravarAsync(Usuario(h), p.VersaoEsperada, p.NomeFantasia, p.FusoHorario, ct)));

        // Agrupamento contextual de assuntos (QA-23): rotas próprias, só supervisor e administrador.
        EndpointsAgrupamento.MapAgrupamento(g);
    }

    private static async Task ExigirHttpsAsync(HttpContext http, RequestDelegate next)
    {
        if (!http.Request.IsHttps)
        {
            var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Seceletesc.Supervisao");
            LogSemHttps(logger, http.Connection.RemoteIpAddress?.ToString(), null);
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            await http.Response.WriteAsJsonAsync(new { title = "A API de supervisão exige HTTPS." });
            return;
        }

        await next(http);
    }

    /// <summary>
    /// Uma trava do banco recusou a operação (ex.: o papel do usuário mudou entre a autenticação e a transação, ou a
    /// identidade não se comprovou no banco). Responde 403 ou 409 com mensagem genérica, sem SQL nem pilha.
    /// </summary>
    internal static async Task TraduzirRecusaDoBancoAsync(HttpContext http, RequestDelegate next)
    {
        try
        {
            await next(http);
        }
        catch (Npgsql.PostgresException e) when (!http.Response.HasStarted && e.SqlState is "P0001" or "42501" or "28000")
        {
            http.Response.Clear();
            http.Response.StatusCode = e.SqlState == "P0001" ? StatusCodes.Status409Conflict : StatusCodes.Status403Forbidden;
            await http.Response.WriteAsJsonAsync(new { title = "Operação recusada pelas regras do sistema." });
        }
    }

    private static async Task AutenticarAsync(HttpContext http, RequestDelegate next)
    {
        if (http.Request.ContentLength > TamanhoMaximoCorpo)
        {
            http.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
        {
            limite.MaxRequestBodySize = TamanhoMaximoCorpo;
        }

        var cabecalho = http.Request.Headers.Authorization.ToString();
        var chave = cabecalho.StartsWith("Bearer ", StringComparison.Ordinal) ? cabecalho["Bearer ".Length..].Trim() : null;
        var usuario = await http.RequestServices.GetRequiredService<ServicoSupervisao>().AutenticarAsync(chave, http.RequestAborted);
        if (usuario is null)
        {
            // Sem a chave no log: só o motivo e a origem, para detectar força bruta ou chave vazada.
            var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Seceletesc.Supervisao");
            LogFalhaAutenticacao(logger, chave is null ? "sem chave Bearer" : "chave desconhecida ou desativada", http.Connection.RemoteIpAddress?.ToString(), null);
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        http.Items[ItemUsuario] = usuario;
        await next(http);
    }

    /// <summary>Usuário autenticado pelo perímetro de /supervisao (também usado pelas rotas do laboratório sob /supervisao).</summary>
    public static UsuarioSupervisao Usuario(HttpContext h) =>
        h.Items[ItemUsuario] as UsuarioSupervisao ?? throw new InvalidOperationException("Rota de supervisão sem autenticação.");

    internal static IResult Responder(ResultadoOperacao r, int statusOk = StatusCodes.Status200OK) => r.Situacao switch
    {
        SituacaoOperacao.Ok => Results.Json(new { versao = r.Versao, id = r.Id, detalhe = r.Detalhe }, statusCode: statusOk),
        SituacaoOperacao.NaoEncontrada => Results.NotFound(),
        SituacaoOperacao.Proibida => Results.Problem(r.Detalhe, statusCode: StatusCodes.Status403Forbidden),
        SituacaoOperacao.Conflito => Results.Problem(r.Detalhe, statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["versaoAtual"] = r.Versao }),
        _ => Results.Problem(r.Detalhe, statusCode: StatusCodes.Status422UnprocessableEntity),
    };
}
