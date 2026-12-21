using System.Text.Json;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Politicas;

namespace Seceletesc.Infraestrutura.Nucleo;

/// <summary>Formato persistido da política (politicas_tenant.conteudo). Campos ausentes assumem o padrão conservador.</summary>
public static class PoliticaJson
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static string Serializar(PoliticaTenant p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return JsonSerializer.Serialize(new Dto
        {
            AssuntosAutonomos = [.. p.AssuntosAutonomos],
            AssuntosExigemHumano = [.. p.AssuntosExigemHumano],
            ClassificacoesPermitidas = [.. p.ClassificacoesPermitidasRespostaAutomatica.Select(c => c.ToString())],
            TextoAvisoTransferencia = p.TextoAvisoTransferencia,
            EnviarAvisoTransferencia = p.EnviarAvisoTransferencia,
            // O piso dos termos vem do código: grava só o que a política acrescenta.
            TermosCompromisso = [.. p.TermosCompromissoAdicionais],
            EmailsInstitucionais = [.. p.EmailsInstitucionais.Order(StringComparer.Ordinal)],
            ValidadeMaximaDias = p.ValidadeMaximaDias.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
            CepsInstitucionais = [.. p.CepsInstitucionais.Order(StringComparer.Ordinal)],
            AtrasoAvisoMinutos = (int)p.AtrasoAvisoFila.TotalMinutes,
            AtrasoEscalonamentoMinutos = (int)p.AtrasoEscalonamentoFila.TotalMinutes,
            DominiosPermitidos = [.. p.DominiosPermitidos],
            EnviarConhecimentoClienteAoModelo = p.EnviarConhecimentoClienteAoModelo,
            RespostaSocialPermitida = p.RespostaSocialPermitida,
            EsclarecimentoPermitido = p.EsclarecimentoPermitido,
            ValidadeMensagemAutomaticaSegundos = (int)p.ValidadeMensagemAutomatica.TotalSeconds,
        }, Opcoes);
    }

    public static PoliticaTenant Ler(Guid tenantId, int versao, string json)
    {
        var dto = JsonSerializer.Deserialize<Dto>(json, Opcoes) ?? throw new InvalidOperationException("Política vazia.");
        // Elemento nulo em qualquer lista é formato inválido (revisão pós-F3, S10), não erro interno.
        if (new[] { dto.AssuntosAutonomos, dto.AssuntosExigemHumano, dto.ClassificacoesPermitidas, dto.TermosCompromisso, dto.DominiosPermitidos, dto.EmailsInstitucionais, dto.CepsInstitucionais }
            .Any(l => l is not null && l.Any(x => x is null)))
        {
            throw new FormatException("listas da política não aceitam elementos nulos");
        }

        var padrao = new PoliticaTenant { TenantId = tenantId, Versao = versao, AssuntosAutonomos = new HashSet<string>() };
        return padrao with
        {
            AssuntosAutonomos = new HashSet<string>(dto.AssuntosAutonomos ?? []),
            AssuntosExigemHumano = new HashSet<string>(dto.AssuntosExigemHumano ?? []),
            ClassificacoesPermitidasRespostaAutomatica = dto.ClassificacoesPermitidas is { } c
                ? new HashSet<Classificacao>(c.Select(LerClassificacao))
                : padrao.ClassificacoesPermitidasRespostaAutomatica,
            TextoAvisoTransferencia = dto.TextoAvisoTransferencia ?? string.Empty,
            // Ausente = ligado (MEL-072): políticas anteriores ao campo continuam enviando o aviso configurado.
            EnviarAvisoTransferencia = dto.EnviarAvisoTransferencia ?? true,
            TermosCompromisso = dto.TermosCompromisso ?? [],
            EmailsInstitucionais = new HashSet<string>((dto.EmailsInstitucionais ?? []).Select(e => e.Trim().ToLowerInvariant())),
            ValidadeMaximaDias = (dto.ValidadeMaximaDias ?? []).ToDictionary(kv => LerClassificacao(kv.Key), kv => kv.Value),
            CepsInstitucionais = new HashSet<string>((dto.CepsInstitucionais ?? []).Select(c => new string(c.Where(char.IsAsciiDigit).ToArray()))),
            AtrasoAvisoFila = dto.AtrasoAvisoMinutos is { } aviso ? TimeSpan.FromMinutes(aviso) : padrao.AtrasoAvisoFila,
            AtrasoEscalonamentoFila = dto.AtrasoEscalonamentoMinutos is { } escalonamento ? TimeSpan.FromMinutes(escalonamento) : padrao.AtrasoEscalonamentoFila,
            DominiosPermitidos = new HashSet<string>(dto.DominiosPermitidos ?? []),
            EnviarConhecimentoClienteAoModelo = dto.EnviarConhecimentoClienteAoModelo,
            // Ausente = ligado (decisão 65): políticas publicadas antes do campo passam a permitir social e esclarecimento.
            RespostaSocialPermitida = dto.RespostaSocialPermitida ?? true,
            EsclarecimentoPermitido = dto.EsclarecimentoPermitido ?? true,
            ValidadeMensagemAutomatica = dto.ValidadeMensagemAutomaticaSegundos is > 0 and var s
                ? TimeSpan.FromSeconds(s)
                : padrao.ValidadeMensagemAutomatica,
        };
    }

    /// <summary>Classificações pedidas no JSON, antes do piso (para recusar explicitamente INT e RES na publicação).</summary>
    public static IReadOnlyList<string> ClassificacoesPedidas(string json) =>
        JsonSerializer.Deserialize<Dto>(json, Opcoes)?.ClassificacoesPermitidas ?? [];

    /// <summary>
    /// Só o nome exato de uma classificação. Enum.Parse aceitaria números ("99") e combinações ("Publico, Interno"),
    /// que viram outra classificação ou um valor inexistente.
    /// </summary>
    private static Classificacao LerClassificacao(string nome) =>
        Enum.GetNames<Classificacao>().Contains(nome, StringComparer.Ordinal)
            ? Enum.Parse<Classificacao>(nome)
            : throw new FormatException($"Classificação desconhecida: '{nome}'.");

    private sealed class Dto
    {
        public List<string>? AssuntosAutonomos { get; set; }

        public List<string>? AssuntosExigemHumano { get; set; }

        public List<string>? ClassificacoesPermitidas { get; set; }

        public string? TextoAvisoTransferencia { get; set; }

        public bool? EnviarAvisoTransferencia { get; set; }

        public List<string>? TermosCompromisso { get; set; }

        public List<string>? DominiosPermitidos { get; set; }

        public List<string>? EmailsInstitucionais { get; set; }

        public Dictionary<string, int>? ValidadeMaximaDias { get; set; }

        public List<string>? CepsInstitucionais { get; set; }

        public int? AtrasoAvisoMinutos { get; set; }

        public int? AtrasoEscalonamentoMinutos { get; set; }

        public bool EnviarConhecimentoClienteAoModelo { get; set; }

        public bool? RespostaSocialPermitida { get; set; }

        public bool? EsclarecimentoPermitido { get; set; }

        public int? ValidadeMensagemAutomaticaSegundos { get; set; }
    }
}
