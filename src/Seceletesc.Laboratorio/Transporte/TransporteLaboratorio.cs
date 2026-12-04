using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace Seceletesc.Laboratorio.Transporte;

/// <summary>Uma mensagem vista pelo cliente simulado: o que ele escreveu ou o que efetivamente chegou do número da empresa.</summary>
public sealed record ItemCaixa(string Id, string Direcao, string Texto, DateTimeOffset Em, string? Status);

/// <summary>Falha programada para o próximo envio de um número (cenários da M2).</summary>
public sealed record FalhaProgramada(string Tipo, int? CodigoMeta, int Restantes);

/// <summary>Status a emitir depois que o envio estiver registrado no banco.</summary>
public sealed record StatusPendente(string Wamid, string Numero, string WaId, bool Falhar, DateTimeOffset CriadoEm);

/// <summary>
/// Lado "WhatsApp" do laboratório, em memória (com cópia em disco na pasta do laboratório): a caixa de cada cliente
/// simulado (empresa-número-waId) só contém o que ele enviou e o que o transporte efetivamente entregou. É a perspectiva
/// do cliente (decisão 57): não há aqui rascunho, bloqueio, cancelamento, orientação nem estado interno.
/// </summary>
public sealed class TransporteLaboratorio
{
    public const int MaximoItensPorCaixa = 500;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly ConcurrentDictionary<string, List<ItemCaixa>> _caixas = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, FalhaProgramada> _falhas = new(StringComparer.Ordinal);
    private readonly Channel<StatusPendente> _status = Channel.CreateUnbounded<StatusPendente>();
    private readonly string? _arquivo;
    private readonly Lock _trava = new();
    private long _sequencia;
    private long _versao;

    public TransporteLaboratorio(string? pasta)
    {
        if (pasta is null)
        {
            return;
        }

        _arquivo = Path.Combine(pasta, "caixas.json");
        if (File.Exists(_arquivo))
        {
            try
            {
                var salvo = JsonSerializer.Deserialize<Dictionary<string, List<ItemCaixa>>>(File.ReadAllText(_arquivo), Json);
                foreach (var (k, v) in salvo ?? [])
                {
                    _caixas[k] = v;
                }
            }
            catch (JsonException)
            {
                // Cópia corrompida: o laboratório começa com as caixas vazias (o banco continua com o histórico real).
            }
        }
    }

    /// <summary>Número de envios que passaram pelo transporte (evidência de que nada foi à rede).</summary>
    public long EnviosTransportados => Interlocked.Read(ref _sequencia);

    /// <summary>Muda a cada alteração nas caixas (a janela do cliente consulta só quando mudou).</summary>
    public long Versao => Interlocked.Read(ref _versao);

    public ChannelReader<StatusPendente> StatusPendentes => _status.Reader;

    public static string Chave(string numero, string waId) => numero + "|" + waId;

    public IReadOnlyList<ItemCaixa> Caixa(string numero, string waId)
    {
        if (!_caixas.TryGetValue(Chave(numero, waId), out var lista))
        {
            return [];
        }

        lock (_trava)
        {
            return [.. lista];
        }
    }

    /// <summary>O cliente simulado escreveu (antes de o webhook assinado ser postado).</summary>
    public void RegistrarDoCliente(string numero, string waId, string wamid, string texto, DateTimeOffset em) =>
        Acrescentar(numero, waId, new ItemCaixa(wamid, "cliente", texto, em, null));

    /// <summary>
    /// Entrega de uma mensagem da empresa (chamada pelo manipulador da Graph). Devolve o wamid fictício, ou a falha
    /// programada para o número (consumida).
    /// </summary>
    public (string? Wamid, FalhaProgramada? Falha) Entregar(string numero, string waId, string texto, DateTimeOffset em)
    {
        if (_falhas.TryGetValue(numero, out var falha))
        {
            var restante = falha with { Restantes = falha.Restantes - 1 };
            if (restante.Restantes <= 0)
            {
                _falhas.TryRemove(numero, out _);
            }
            else
            {
                _falhas[numero] = restante;
            }

            if (falha.Tipo != "falha-entrega")
            {
                return (null, falha);
            }

            // "falha-entrega": a Meta aceita (wamid), mas o status chega como failed (decisão 32).
            var wamidFalho = NovoWamid();
            Acrescentar(numero, waId, new ItemCaixa(wamidFalho, "empresa", texto, em, "aceita"));
            _status.Writer.TryWrite(new StatusPendente(wamidFalho, numero, waId, true, em));
            return (wamidFalho, null);
        }

        var wamid = NovoWamid();
        Acrescentar(numero, waId, new ItemCaixa(wamid, "empresa", texto, em, "aceita"));
        _status.Writer.TryWrite(new StatusPendente(wamid, numero, waId, false, em));
        return (wamid, null);
    }

    public void ProgramarFalha(string numero, FalhaProgramada falha) => _falhas[numero] = falha;

    public void LimparFalhas() => _falhas.Clear();

    public IReadOnlyDictionary<string, FalhaProgramada> FalhasProgramadas => _falhas;

    public void AtualizarStatus(string numero, string waId, string wamid, string status)
    {
        if (!_caixas.TryGetValue(Chave(numero, waId), out var lista))
        {
            return;
        }

        lock (_trava)
        {
            var i = lista.FindIndex(x => x.Id == wamid);
            if (i >= 0)
            {
                lista[i] = lista[i] with { Status = status };
            }
        }

        Mudou();
    }

    /// <summary>Reenfileira um status cujo envio ainda não aparece no banco.</summary>
    public void Reenfileirar(StatusPendente s) => _status.Writer.TryWrite(s);

    private string NovoWamid() => "wamid.lab.saida." + Interlocked.Increment(ref _sequencia).ToString(System.Globalization.CultureInfo.InvariantCulture)
        + "." + Guid.NewGuid().ToString("N")[..8];

    private void Acrescentar(string numero, string waId, ItemCaixa item)
    {
        var lista = _caixas.GetOrAdd(Chave(numero, waId), _ => []);
        lock (_trava)
        {
            lista.Add(item);
            if (lista.Count > MaximoItensPorCaixa)
            {
                lista.RemoveRange(0, lista.Count - MaximoItensPorCaixa);
            }
        }

        Mudou();
    }

    private void Mudou()
    {
        Interlocked.Increment(ref _versao);
        if (_arquivo is null)
        {
            return;
        }

        lock (_trava)
        {
            var copia = _caixas.ToDictionary(kv => kv.Key, kv => kv.Value);
            File.WriteAllText(_arquivo, JsonSerializer.Serialize(copia, Json));
        }
    }
}
