using Seceletesc.Dominio.Conhecimento;

namespace Seceletesc.Dominio.Testes;

/// <summary>Critério A6: a tela diz por que a IA não vai usar um item (diagnóstico do conhecimento não usado).</summary>
public sealed class AvisosUsoConhecimentoTestes
{
    private static readonly HashSet<Classificacao> Pub = [Classificacao.Publico];

    [Fact]
    public void Aprovado_publico_de_assunto_autonomo_nao_tem_aviso() =>
        Assert.Empty(ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "Horário", Pub, null, Cenario.Agora, "Empresa", false, Cenario.Politica()));

    [Fact]
    public void Caso_do_diagnostico_informacoes_de_processos()
    {
        // Assunto fora da lista, classificação Cliente com a política minimizando e escopo de uma conversa.
        var avisos = ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "informações de processos", new HashSet<Classificacao> { Classificacao.Cliente, Classificacao.Publico },
            Cenario.Agora.AddHours(5), Cenario.Agora, "Atendimento", false, Cenario.Politica());
        Assert.Equal(["assunto_nao_autonomo", "classificacao_nao_permitida", "conhecimento_de_cliente_minimizado"], avisos);
    }

    [Fact]
    public void Assunto_que_exige_humano_expirado_e_proposta()
    {
        Assert.Contains("assunto_exige_humano", ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "desconto", Pub, null, Cenario.Agora, "Empresa", false, Cenario.Politica()));
        Assert.Contains("expirado", ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "horario", Pub, Cenario.Agora, Cenario.Agora, "Empresa", true, Cenario.Politica()));
        Assert.Contains("escopo_proposta", ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "horario", Pub, null, Cenario.Agora, "Proposta", false, Cenario.Politica()));
        Assert.Contains("sem_validade", ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "horario", new HashSet<Classificacao> { Classificacao.Temporario }, null, Cenario.Agora, "Empresa", false, Cenario.Politica()));
        Assert.Contains("cliente_sem_numero", ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "horario", Pub, null, Cenario.Agora, "Cliente", false, Cenario.Politica(), clienteSemNumero: true));
    }

    [Fact]
    public void Em_revisao_avisa_o_assunto_antes_da_aprovacao() =>
        Assert.Equal(["aguarda_aprovacao", "assunto_nao_autonomo"],
            ElegibilidadeConhecimento.AvisosDeUso("Rev", "bicicletas", null, null, null, "Empresa", false, Cenario.Politica()));
}
