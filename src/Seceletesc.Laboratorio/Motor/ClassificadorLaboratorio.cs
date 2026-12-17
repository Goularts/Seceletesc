using System.Text.Json;
using Seceletesc.Dominio.Agrupamento;
using Seceletesc.Dominio.Comum;
using Seceletesc.Dominio.Contratos;

namespace Seceletesc.Laboratorio.Motor;

/// <summary>
/// Classificador simulado e determinístico, só do laboratório e dos testes (QA-20). Recebe só o
/// <see cref="ContextoClassificacao"/>; não acessa banco. Nunca é substituto do Ollama: o laboratório usa um ou outro
/// pela configuração (decisão 67). Regras fixas por palavras, para os testes provarem o comportamento do backend
/// (leitura estrita, junção, isolamento), não a qualidade semântica.
/// Marcadores: <c>#lab:classifica-invalido</c> devolve rótulo com telefone; <c>#lab:classifica-grupo-falso</c> cita
/// um grupo que não foi oferecido; <c>#lab:classifica-json</c> devolve fora do formato.
/// </summary>
public sealed class ClassificadorLaboratorio : IClassificadorSolicitacao
{
    public static readonly MetadadosMotor Metadados = new("laboratorio", "classificador-simulado", VersaoInstrucao: "agrupamento-lab-v1");

    private static readonly string[] Cordialidades = ["oi", "ola", "bom dia", "boa tarde", "boa noite", "obrigado", "obrigada", "valeu", "tchau", "ok"];

    private static readonly (string[] Palavras, string Rotulo, bool Proprio)[] Regras =
    [
        (["boleto", "pagamento", "fatura"], "segunda via de boleto", true),
        (["meu processo", "meu protocolo", "meu pedido"], "andamento do próprio processo", true),
        (["sabado", "domingo", "fim de semana"], "horário de funcionamento no fim de semana", false),
        (["horario", "abre", "fecha", "funciona"], "horário de funcionamento", false),
        (["agendar", "agendamento", "marcar consulta", "consulta"], "agendamento de consulta", false),
        (["endereco", "onde fica", "localizacao"], "endereço da unidade", false),
        (["preco", "valor", "quanto custa"], "valores de serviços", false),
    ];

    public bool Disponivel => true;

    public Task<RespostaMotor> ClassificarAsync(ContextoClassificacao contexto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var texto = Normalizacao.ParaComparacao(contexto.Mensagem);
        if (texto.Contains("#lab:classifica-json", StringComparison.Ordinal))
        {
            return Task.FromResult(RespostaMotor.Sucesso("{\"pedido\":", Metadados));
        }

        if (texto.Contains("#lab:classifica-invalido", StringComparison.Ordinal))
        {
            return Responder(true, "", "ligar para 11 98888 7777", "", "", false);
        }

        if (texto.Contains("#lab:classifica-grupo-falso", StringComparison.Ordinal))
        {
            return Responder(true, "G99", "", "", "", false);
        }

        var limpo = texto.Trim(' ', '!', '.', ',', '?');
        if (limpo.Length == 0 || Cordialidades.Contains(limpo, StringComparer.Ordinal))
        {
            return Responder(false, "", "", "", "", false);
        }

        var regra = Regras.FirstOrDefault(r => r.Palavras.Any(p => texto.Contains(p, StringComparison.Ordinal)));
        var (rotulo, proprio) = regra.Rotulo is null ? ("outros pedidos", false) : (regra.Rotulo, regra.Proprio);
        var assunto = contexto.Assuntos.FirstOrDefault(a => texto.Contains(Normalizacao.ParaComparacao(a), StringComparison.Ordinal)) ?? "";
        var grupo = proprio ? "" : contexto.Grupos.FirstOrDefault(g => LeitorClassificacao.Chave(g.Rotulo) == LeitorClassificacao.Chave(rotulo))?.Referencia ?? "";
        return Responder(true, grupo, grupo.Length > 0 ? "" : rotulo, "pedido simulado: " + rotulo, assunto, proprio);
    }

    private static Task<RespostaMotor> Responder(bool pedido, string grupo, string rotulo, string descricao, string assunto, bool proprio) =>
        Task.FromResult(RespostaMotor.Sucesso(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["pedido"] = pedido,
            ["grupo"] = grupo,
            ["rotulo"] = rotulo,
            ["descricao"] = descricao,
            ["assunto"] = assunto,
            ["do_proprio_cliente"] = proprio,
        }), Metadados));
}
