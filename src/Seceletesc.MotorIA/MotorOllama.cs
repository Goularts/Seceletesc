using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Seceletesc.Dominio.Contratos;

namespace Seceletesc.MotorIA;

/// <summary>
/// Adaptador do Ollama local (decisão 67). Só traduz: monta a requisição com o <see cref="MontadorPrompt"/>, chama
/// <c>/api/chat</c> sem estado (sem sessão nem <c>context</c> reaproveitado), com <c>think: false</c>, saída restrita ao
/// esquema e janela de contexto fixa, e devolve o JSON bruto (lido só pelo leitor estrito do backend) ou uma falha
/// tipificada. O raciocínio do modelo, se vier, é descartado sem ser lido nem guardado. Nunca tenta de novo nem troca
/// de motor. Não envia nada ao cliente, não acessa banco e não muda estado.
/// </summary>
public sealed class MotorOllama : IMotorIA, IClassificadorSolicitacao, IVerificadorMotor, IDisposable
{
    public const string Provedor = "ollama";

    /// <summary>Intervalo entre conferências do digest do modelo instalado.</summary>
    // Conferido a cada geração: a API local do Ollama não tem autenticação e aceita trocar o modelo (revisão final,
    // seguranca 10). Em loopback, /api/tags custa poucos milissegundos.
    public static readonly TimeSpan ValidadeConferencia = TimeSpan.Zero;

    private readonly HttpClient _http;
    private readonly bool _donoDoHttp;
    private readonly OpcoesOllama _opcoes;
    private readonly TimeProvider _relogio;
    private readonly SemaphoreSlim _conferencia = new(1, 1);
    private DateTimeOffset _conferidoAte = DateTimeOffset.MinValue;

    /// <summary>Cria com o manipulador seguro: sem proxy, sem redirecionamento, sem cookies.</summary>
    public MotorOllama(OpcoesOllama opcoes, TimeProvider? relogio = null)
        : this(opcoes, new HttpClient(ManipuladorSeguro(), disposeHandler: true), relogio, donoDoHttp: true)
    {
    }

    /// <summary>Para testes com servidor falso; o chamador fornece o cliente.</summary>
    public MotorOllama(OpcoesOllama opcoes, HttpClient http, TimeProvider? relogio = null)
        : this(opcoes, http, relogio, donoDoHttp: false)
    {
    }

    private MotorOllama(OpcoesOllama opcoes, HttpClient http, TimeProvider? relogio, bool donoDoHttp)
    {
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _donoDoHttp = donoDoHttp;
        _relogio = relogio ?? TimeProvider.System;
        _http.BaseAddress = opcoes.Endereco;
        _http.Timeout = Timeout.InfiniteTimeSpan; // o limite é o do processador (cancelamento fecha a conexão)
    }

    public static SocketsHttpHandler ManipuladorSeguro() => new()
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        MaxResponseHeadersLength = 64,
    };

    private MetadadosMotor Metadados(string versaoInstrucao) => new(Provedor, _opcoes.Modelo, _opcoes.Digest, VersaoInstrucao: versaoInstrucao);

    public Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        return ChamarAsync(MontadorPrompt.Sistema(contexto), MontadorPrompt.Dados(contexto), MontadorPrompt.Esquema(), MontadorPrompt.Versao, 0.2, ct);
    }

    public bool Disponivel => true;

    /// <summary>
    /// Classificação de solicitações (QA Lote 04, QA-20): mesma instância, mesmo modelo, mesmas proteções (digest
    /// conferido, manipulador seguro, sem estado, sem raciocínio), com instrução e esquema próprios. Temperatura zero.
    /// </summary>
    public Task<RespostaMotor> ClassificarAsync(ContextoClassificacao contexto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        return ChamarAsync(MontadorClassificacao.Sistema(), MontadorClassificacao.Dados(contexto),
            Dominio.Agrupamento.LeitorClassificacao.Esquema(), MontadorClassificacao.Versao, 0.0, ct);
    }

    private async Task<RespostaMotor> ChamarAsync(string sistema, string dados, string esquema, string versaoInstrucao, double temperatura, CancellationToken ct)
    {
        var metaBase = Metadados(versaoInstrucao);

        // Contexto que não cabe na janela é recusado antes da chamada (estimativa conservadora de ~3 caracteres por token).
        if ((sistema.Length + dados.Length) / 3 > OpcoesOllama.JanelaContexto - 1024)
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.ContextoTruncado, metaBase);
        }

        if (await ConferirModeloAsync(ct).ConfigureAwait(false) is { } falhaModelo)
        {
            return RespostaMotor.Falhou(falhaModelo, metaBase);
        }

        var corpo = new JsonObject
        {
            ["model"] = _opcoes.Modelo,
            ["stream"] = false,
            ["think"] = false,
            ["keep_alive"] = "30m",
            ["format"] = JsonNode.Parse(esquema),
            ["options"] = new JsonObject { ["num_ctx"] = OpcoesOllama.JanelaContexto, ["temperature"] = temperatura },
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = sistema },
                new JsonObject { ["role"] = "user", ["content"] = dados },
            },
        };

        var (status, json) = await EnviarAsync(HttpMethod.Post, "api/chat", corpo.ToJsonString(), ct).ConfigureAwait(false);
        if (status is null)
        {
            return RespostaMotor.Falhou(json is null ? TipoFalhaMotor.Indisponivel : TipoFalhaMotor.RespostaProvedorInvalida, metaBase);
        }

        if (status != HttpStatusCode.OK)
        {
            return RespostaMotor.Falhou(status switch
            {
                HttpStatusCode.NotFound => TipoFalhaMotor.ModeloAusente,
                HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.InternalServerError => TipoFalhaMotor.Sobrecarga,
                _ => TipoFalhaMotor.RespostaProvedorInvalida,
            }, metaBase);
        }

        return Interpretar(json!.Value, metaBase);
    }

    /// <summary>Lê o envelope do Ollama: só os campos esperados; o conteúdo segue bruto para o leitor estrito.</summary>
    private RespostaMotor Interpretar(JsonElement raiz, MetadadosMotor metaBase)
    {
        if (raiz.ValueKind != JsonValueKind.Object
            || !raiz.TryGetProperty("model", out var modelo) || modelo.ValueKind != JsonValueKind.String || modelo.GetString() != _opcoes.Modelo
            || !raiz.TryGetProperty("done", out var done) || done.ValueKind != JsonValueKind.True
            || !raiz.TryGetProperty("message", out var msg) || msg.ValueKind != JsonValueKind.Object
            || !msg.TryGetProperty("content", out var conteudo) || conteudo.ValueKind != JsonValueKind.String)
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.RespostaProvedorInvalida, metaBase);
        }

        var tokensEntrada = Inteiro(raiz, "prompt_eval_count");
        var meta = metaBase with
        {
            TokensEntrada = tokensEntrada,
            TokensSaida = Inteiro(raiz, "eval_count"),
            DuracaoCargaMs = Nanos(raiz, "load_duration"),
            DuracaoGeracaoMs = Nanos(raiz, "eval_duration"),
        };

        // Saída cortada pelo limite ou entrada que ocupou a janela inteira: o modelo não viu (ou não disse) tudo.
        if (raiz.TryGetProperty("done_reason", out var motivo) && motivo.ValueKind == JsonValueKind.String && motivo.GetString() == "length")
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.RespostaProvedorInvalida, meta);
        }

        if (tokensEntrada >= OpcoesOllama.JanelaContexto)
        {
            return RespostaMotor.Falhou(TipoFalhaMotor.ContextoTruncado, meta);
        }

        // message.thinking (se houver) é ignorado: nunca lido, gravado nem repassado.
        return RespostaMotor.Sucesso(conteudo.GetString()!, meta);
    }

    /// <summary>
    /// Confere, no máximo uma vez por <see cref="ValidadeConferencia"/>, se o modelo instalado é o aprovado (digest).
    /// </summary>
    private async Task<TipoFalhaMotor?> ConferirModeloAsync(CancellationToken ct)
    {
        if (_relogio.GetUtcNow() < _conferidoAte)
        {
            return null;
        }

        await _conferencia.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_relogio.GetUtcNow() < _conferidoAte)
            {
                return null;
            }

            var falha = await DigestInstaladoAsync(ct).ConfigureAwait(false) switch
            {
                (false, _) => TipoFalhaMotor.Indisponivel,
                (true, null) => TipoFalhaMotor.ModeloAusente,
                (true, var d) when d != _opcoes.Digest => TipoFalhaMotor.ModeloAlterado,
                _ => (TipoFalhaMotor?)null,
            };
            if (falha is null)
            {
                _conferidoAte = _relogio.GetUtcNow() + ValidadeConferencia;
            }

            return falha;
        }
        finally
        {
            _conferencia.Release();
        }
    }

    /// <summary>(respondeu, digest do modelo configurado ou nulo se não instalado).</summary>
    private async Task<(bool Respondeu, string? Digest)> DigestInstaladoAsync(CancellationToken ct)
    {
        var (status, json) = await EnviarAsync(HttpMethod.Get, "api/tags", null, ct).ConfigureAwait(false);
        if (status != HttpStatusCode.OK || json is not { ValueKind: JsonValueKind.Object } raiz
            || !raiz.TryGetProperty("models", out var modelos) || modelos.ValueKind != JsonValueKind.Array)
        {
            return (false, null);
        }

        foreach (var m in modelos.EnumerateArray())
        {
            if (m.ValueKind == JsonValueKind.Object && m.TryGetProperty("name", out var nome) && nome.ValueKind == JsonValueKind.String
                && nome.GetString() == _opcoes.Modelo)
            {
                return (true, m.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : "");
            }
        }

        return (true, null);
    }

    public async Task<SituacaoMotor> VerificarAsync(CancellationToken ct)
    {
        var (respondeu, digest) = await DigestInstaladoAsync(ct).ConfigureAwait(false);
        var (disponivel, descricao) = (respondeu, digest) switch
        {
            (false, _) => (false, "Ollama não responde no endereço local"),
            (true, null) => (false, "modelo não instalado"),
            (true, var d) when d != _opcoes.Digest => (false, "modelo instalado diferente do aprovado"),
            _ => (true, "disponível"),
        };
        return new SituacaoMotor(disponivel, Provedor, _opcoes.Modelo, descricao, _relogio.GetUtcNow());
    }

    /// <summary>
    /// Uma requisição com teto de resposta. (null, null) = sem conexão; (null, algo) = resposta acima do teto ou não JSON.
    /// Cancelamento do chamador se propaga (o processador o trata como tempo esgotado e a conexão é fechada).
    /// </summary>
    private async Task<(HttpStatusCode? Status, JsonElement? Json)> EnviarAsync(HttpMethod metodo, string caminho, string? corpo, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(metodo, caminho);
        if (corpo is not null)
        {
            req.Content = new StringContent(corpo, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return (null, null);
        }

        using (resp)
        {
            if (resp.Content.Headers.ContentLength > OpcoesOllama.TetoResposta)
            {
                return (null, default(JsonElement));
            }

            await using var fluxo = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var buffer = new byte[OpcoesOllama.TetoResposta + 1];
            var lidos = 0;
            int n;
            while (lidos < buffer.Length && (n = await fluxo.ReadAsync(buffer.AsMemory(lidos), ct).ConfigureAwait(false)) > 0)
            {
                lidos += n;
            }

            if (lidos > OpcoesOllama.TetoResposta)
            {
                return (null, default(JsonElement));
            }

            if (!resp.IsSuccessStatusCode)
            {
                return (resp.StatusCode, null);
            }

            try
            {
                using var doc = JsonDocument.Parse(buffer.AsMemory(0, lidos), new JsonDocumentOptions { MaxDepth = 32 });
                return (resp.StatusCode, doc.RootElement.Clone());
            }
            catch (JsonException)
            {
                return (null, default(JsonElement));
            }
        }
    }

    private static int? Inteiro(JsonElement raiz, string campo) =>
        raiz.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static long? Nanos(JsonElement raiz, string campo) =>
        raiz.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var ns) ? ns / 1_000_000 : null;

    public void Dispose()
    {
        _conferencia.Dispose();
        if (_donoDoHttp)
        {
            _http.Dispose();
        }
    }
}
