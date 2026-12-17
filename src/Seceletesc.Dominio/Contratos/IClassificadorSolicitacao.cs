namespace Seceletesc.Dominio.Contratos;

/// <summary>Grupo confirmado por um humano, oferecido ao modelo só pela referência curta desta chamada (G1, G2...).</summary>
public sealed record GrupoOferecido(string Referencia, string Rotulo);

/// <summary>
/// Tudo o que o classificador recebe (QA Lote 04, QA-20, MEL-082). Montado pelo backend: a mensagem e até duas anteriores
/// da mesma conversa (texto mascarado, só entrada, fora as de número inativo e as retidas), os nomes dos assuntos do
/// catálogo da empresa e os rótulos de grupos confirmados por humano no mesmo ID controle. Nunca texto de outro cliente,
/// rótulo provisório do modelo, telefone, apelido, identificadores ou dados protegidos (revisão preventiva do lote 04).
/// </summary>
public sealed record ContextoClassificacao(
    string Mensagem,
    IReadOnlyList<string> Anteriores,
    IReadOnlyList<string> Assuntos,
    IReadOnlyList<GrupoOferecido> Grupos);

/// <summary>
/// Classificador de solicitações (plug-in), implementado pelo mesmo adaptador do motor de respostas. Devolve uma proposta
/// bruta (JSON, lida só pelo leitor estrito do backend) ou uma falha tipificada; nunca envia nada, não acessa banco, não
/// muda estado e não escreve conteúdo de conhecimento. Fora do caminho do atendimento.
/// </summary>
public interface IClassificadorSolicitacao
{
    /// <summary>Falso quando não há motor configurado: a função responde "indisponível" sem reservar nem marcar nada.</summary>
    bool Disponivel { get; }

    Task<RespostaMotor> ClassificarAsync(ContextoClassificacao contexto, CancellationToken ct);
}
