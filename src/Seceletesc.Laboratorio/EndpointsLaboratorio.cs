using Seceletesc.Api.Supervisao;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Laboratorio.Motor;
using Seceletesc.Laboratorio.Simulador;
using Seceletesc.Laboratorio.Transporte;

namespace Seceletesc.Laboratorio;

public sealed record PedidoSessaoCliente(string? Numero, string? WaId);

public sealed record PedidoMensagemCliente(string? Texto);

public sealed record PedidoFalha(string? Numero, string? Tipo, int? CodigoMeta, int? Quantidade);

/// <summary>
/// Rotas do laboratório. Existem só neste host (fora dele, 404).
/// - Operacionais, sob /supervisao/laboratorio: passam pelo mesmo perímetro da supervisão (HTTPS, chave do usuário,
///   limite de corpo); a empresa vem do usuário, nunca da requisição.
/// - Do cliente simulado, sob /laboratorio/cliente: só com o token da sessão de cliente (decisão 57), que só enxerga a
///   própria caixa (o que ele escreveu e o que o transporte entregou).
/// </summary>
public static class EndpointsLaboratorio
{
    public const string CabecalhoSessao = "X-Sessao-Cliente";

    /// <summary>Limitações da sessão conforme o motor configurado (o texto do motor simulado não vale para o Ollama).</summary>
    public static string[] Limitacoes(IConfiguration cfg) => MotorReal(cfg)
        ?
        [
            "Operador da plataforma: sem login na interface (decisão 38); operações de operador só pela ferramenta local.",
            "Motor de IA real local (Ollama, só nesta máquina): a qualidade da conversa é avaliada por pessoas; o validador do backend continua decidindo o envio.",
            "Custo do motor: nenhum (modelo local, sem serviço pago). Tokens: em Medições do motor, só desta empresa.",
        ]
        :
        [
            "Operador da plataforma: sem login na interface (decisão 38); operações de operador só pela ferramenta local.",
            "Motor de IA simulado: mede a estrutura do atendimento, não a qualidade conversacional.",
            "Tokens e custo do motor: indisponíveis (motor simulado).",
        ];

    public static bool MotorReal(IConfiguration cfg) => Api.ComposicaoApi.ProvedorMotor(cfg) == MotorIA.MotorOllama.Provedor;

    public static string DescricaoMotor(IConfiguration cfg) => MotorReal(cfg) ? "IA real local (Ollama, só nesta máquina)" : "simulado (determinístico)";

    public static readonly string[] TiposFalha =["codigo-meta", "conexao-recusada", "excecao", "falha-entrega"];

    public static void MapLaboratorio(this WebApplication app)
    {
        // Sem autenticação: só diz que é o laboratório (nenhum dado, chave ou configuração).
        app.MapGet("/laboratorio/ambiente", (IConfiguration cfg) => Results.Ok(new
        {
            laboratorio = true,
            motor = DescricaoMotor(cfg),
            transporte = "simulado, sem rede",
            aviso = "Ambiente fictício: use só dados inventados. Nada sai para a Meta.",
        }));

        var g = app.MapGroup("/supervisao/laboratorio");

        g.MapGet("/sessao", (HttpContext h, IConfiguration cfg) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            return Results.Ok(new
            {
                usuario = u.Id,
                empresa = u.TenantId,
                papel = u.Papel.ToString(),
                limitacoes = Limitacoes(cfg),
            });
        });

        g.MapGet("/motor/modos", () => Results.Ok(MotorLaboratorio.Modos.Select(kv => new { modo = kv.Key, descricao = kv.Value, marcador = MotorLaboratorio.Marcador + kv.Key })));

        g.MapGet("/numeros", async (HttpContext h, CatalogoLaboratorio catalogo, CancellationToken ct) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            return Results.Ok((await catalogo.NumerosAsync(ct)).Where(n => n.TenantId == u.TenantId).Select(n => new { numero = n.Numero, operacional = n.Operacional }));
        });

        // Abre uma janela de cliente simulado num número "lab-" da empresa do usuário.
        g.MapPost("/simulador/sessoes", async (HttpContext h, PedidoSessaoCliente p, CatalogoLaboratorio catalogo, SessoesCliente sessoes, CancellationToken ct) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            if (!SessoesCliente.PodeAbrir(u))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!SessoesCliente.WaIdFicticio(p.WaId))
            {
                return Results.Problem("waId fora da faixa fictícia do laboratório (55000 seguido de 6 a 8 dígitos)", statusCode: StatusCodes.Status400BadRequest);
            }

            if (await catalogo.NumeroDaEmpresaAsync(u.TenantId, p.Numero, ct) is not { } numero)
            {
                return Results.NotFound();
            }

            return sessoes.Abrir(u.TenantId, numero.Numero, p.WaId!, u) is { } s
                ? Results.Ok(new { token = s.Token, numero = s.Numero, waId = s.WaId, expiraEm = s.ExpiraEm })
                : Results.Problem("limite de sessões de cliente", statusCode: StatusCodes.Status429TooManyRequests);
        });

        // Falha programada no transporte (cenários da M2): só o administrador, só em número da própria empresa.
        g.MapPost("/transporte/falhas", async (HttpContext h, PedidoFalha p, CatalogoLaboratorio catalogo, TransporteLaboratorio transporte, CancellationToken ct) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            if (!u.EhAdministrador)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (p.Tipo is null || !TiposFalha.Contains(p.Tipo) || p.Quantidade is not (>= 1 and <= 20) || (p.Tipo == "codigo-meta" && p.CodigoMeta is not (> 0 and < 10_000_000)))
            {
                return Results.Problem("tipo, código ou quantidade inválidos", statusCode: StatusCodes.Status400BadRequest);
            }

            if (await catalogo.NumeroDaEmpresaAsync(u.TenantId, p.Numero, ct) is not { } numero)
            {
                return Results.NotFound();
            }

            transporte.ProgramarFalha(numero.Numero, new FalhaProgramada(p.Tipo, p.CodigoMeta, p.Quantidade.Value));
            return Results.Ok(new { numero = numero.Numero, p.Tipo, p.CodigoMeta, p.Quantidade });
        });

        // Medições da própria empresa, gravadas pelo núcleo em execucoes_motor (A8). Sem conteúdo nem dados de outras empresas.
        g.MapGet("/motor/medicoes", async (HttpContext h, Analise.ServicoAnalise analise, CancellationToken ct) =>
            Results.Ok(await analise.MedicoesMotorAsync(EndpointsSupervisao.Usuario(h), 24, ct).ConfigureAwait(false)));

        // Situação do motor (disponível ou não), para o painel; nunca decide nada no caminho da mensagem.
        g.MapGet("/motor/situacao", async (HttpContext h, Motor.SituacaoMotorCache situacao, CancellationToken ct) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            var s = await situacao.ObterAsync(ct).ConfigureAwait(false);
            return Results.Ok(new
            {
                s.Disponivel,
                s.Descricao,
                provedor = s.Provedor == MotorIA.MotorOllama.Provedor ? "IA real local" : "simulado",
                modelo = u.Papel == Infraestrutura.Supervisao.PapelSupervisao.Administrador ? s.Modelo : null,
                s.VerificadoEm,
            });
        });

        // ---------------------------------------------------------------- tempo real, linha do tempo, indicadores
        g.MapPost("/tempo-real/ingresso", (HttpContext h, TempoReal.IngressosTempoReal ingressos) =>
        {
            var (ingresso, expira) = ingressos.Emitir(EndpointsSupervisao.Usuario(h));
            return Results.Ok(new { ingresso, expiraEm = expira });
        });

        g.MapGet("/conversas/{id:guid}/linha-do-tempo", async (HttpContext h, Guid id, Analise.ServicoAnalise analise, CancellationToken ct) =>
            await analise.LinhaDoTempoAsync(EndpointsSupervisao.Usuario(h), id, ct) is { } itens
                ? Results.Ok(new { conversaId = id, itens })
                : Results.NotFound());

        g.MapGet("/indicadores", async (HttpContext h, int? horas, Analise.ServicoAnalise analise, CancellationToken ct) =>
        {
            var i = await analise.IndicadoresAsync(EndpointsSupervisao.Usuario(h), horas ?? 1, ct);
            return Results.Ok(new
            {
                rotulo = i.Rotulo, de = i.De, ate = i.Ate, indicadores = i.Lista, serie = i.Serie,
                bloqueiosPorMotivo = i.BloqueiosPorMotivo.Select(x => new { motivo = x.Chave, total = x.Total }),
                conversasPorEstado = i.ConversasPorEstado.Select(x => new { estado = x.Chave, total = x.Total }),
            });
        });

        // ---------------------------------------------------------------- disparador
        g.MapGet("/disparos/cenarios", () => Results.Ok(Disparador.ServicoDisparador.Cenarios));
        g.MapGet("/disparos/limites", () => Results.Ok(Disparador.ServicoDisparador.Limites));
        g.MapGet("/disparos", (HttpContext h, Disparador.ServicoDisparador d) => Results.Ok(d.Listar(EndpointsSupervisao.Usuario(h).TenantId)));
        g.MapGet("/disparos/{id}", (HttpContext h, string id, Disparador.ServicoDisparador d) =>
            d.Obter(EndpointsSupervisao.Usuario(h).TenantId, id) is { } e ? Results.Ok(e) : Results.NotFound());
        g.MapPost("/disparos", async (HttpContext h, Disparador.PedidoDisparo p, Disparador.ServicoDisparador d, CancellationToken ct) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            if (!u.EhAdministrador)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var (e, recusa, status) = await d.IniciarAsync(u, p, ct);
            return e is not null ? Results.Ok(new { id = e.Id }) : Results.Problem(recusa, statusCode: status);
        });
        g.MapPost("/disparos/{id}/{acao}", (HttpContext h, string id, string acao, Disparador.ServicoDisparador d) =>
        {
            var u = EndpointsSupervisao.Usuario(h);
            if (!u.EhAdministrador)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            return d.Controlar(u.TenantId, id, acao) is { } situacao ? Results.Ok(new { situacao }) : Results.NotFound();
        });

        // ---------------------------------------------------------------- perspectiva do cliente (decisão 57)
        var cliente = app.MapGroup("/laboratorio/cliente");

        cliente.MapPost("/mensagens", async (HttpContext h, PedidoMensagemCliente p, SessoesCliente sessoes, ServicoSupervisao supervisao, CatalogoLaboratorio catalogo, EntradaSimulada entrada, CancellationToken ct) =>
        {
            if (await sessoes.ObterValidaAsync(h.Request.Headers[CabecalhoSessao], supervisao.AutenticarAsync, ct) is not { } s)
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(p.Texto) || p.Texto.Length > EntradaSimulada.TamanhoMaximoTexto)
            {
                return Results.Problem("texto vazio ou grande demais", statusCode: StatusCodes.Status400BadRequest);
            }

            // O número é relido a cada mensagem: um número que deixou de existir ou mudou de empresa não recebe mais.
            if (await catalogo.NumeroDaEmpresaAsync(s.TenantId, s.Numero, ct) is not { } numero)
            {
                return Results.NotFound();
            }

            var (status, wamid) = await entrada.EnviarTextoAsync(numero, s.WaId, p.Texto, "manual", ct);
            return status == StatusCodes.Status200OK ? Results.Ok(new { id = wamid }) : Results.Problem("webhook respondeu " + status, statusCode: StatusCodes.Status502BadGateway);
        });

        cliente.MapGet("/mensagens", async (HttpContext h, SessoesCliente sessoes, ServicoSupervisao supervisao, TransporteLaboratorio transporte, CancellationToken ct) =>
            await sessoes.ObterValidaAsync(h.Request.Headers[CabecalhoSessao], supervisao.AutenticarAsync, ct) is { } s
                ? Results.Ok(new { versao = transporte.Versao, numero = s.Numero, waId = s.WaId, itens = transporte.Caixa(s.Numero, s.WaId, s.CriadaEm) })
                : Results.Unauthorized());

        cliente.MapDelete("/sessao", (HttpContext h, SessoesCliente sessoes) =>
        {
            if (sessoes.Obter(h.Request.Headers[CabecalhoSessao]) is not { } s)
            {
                return Results.Unauthorized();
            }

            sessoes.Encerrar(s.Token);
            return Results.NoContent();
        });
    }

    /// <summary>Perímetro das rotas do cliente: só HTTPS e corpo pequeno (o resto é o token da sessão).</summary>
    public static void UsarPerimetroCliente(this WebApplication app) =>
        app.UseWhen(h => h.Request.Path.StartsWithSegments("/laboratorio", StringComparison.OrdinalIgnoreCase), b => b.Use(async (h, next) =>
        {
            if (!h.Request.IsHttps)
            {
                h.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (h.Request.ContentLength > 8 * 1024)
            {
                h.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }

            // Corpo sem Content-Length (chunked) também fica limitado (revisão final da F5, segurança 11).
            if (h.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
            {
                limite.MaxRequestBodySize = 8 * 1024;
            }

            await next(h);
        }));

    /// <summary>Papel do usuário com permissão para o disparador (só administrador, na própria empresa).</summary>
    public static bool PodeDisparar(UsuarioSupervisao u) => u?.EhAdministrador == true;
}
