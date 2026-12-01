using Seceletesc.Dominio.Conhecimento;
using static Seceletesc.Dominio.Testes.Cenario;

namespace Seceletesc.Dominio.Testes;

/// <summary>O que pode ir ao modelo e ser citado. Invariantes 10, 11, 19, 20 e 21.</summary>
public sealed class ElegibilidadeConhecimentoTestes
{
    [Theory]
    [Trait("Regra", "INV-18")]
    [Trait("Regra", "INV-21")]
    [InlineData(Classificacao.Negociacao)]
    [InlineData(Classificacao.Excecao)]
    public void Condicao_comercial_sem_cliente_ou_sem_validade_nunca_e_elegivel(Classificacao comercial)
    {
        // Revisão da F3 (S13a): reconferido no uso, mesmo que a política libere a classificação.
        var p = Politica(b => b.Classificacoes.Add(comercial));
        var c = NovaConversa();

        var paraEmpresa = Fonte("precos", "x", classificacoes: [comercial], validoAte: Agora.AddDays(1));
        var semValidade = Fonte("precos", "x", classificacoes: [comercial], escopo: new EscopoConhecimento(TipoEscopo.Cliente, c.ClienteId, Numero));
        var valida = Fonte("precos", "x", classificacoes: [comercial], escopo: new EscopoConhecimento(TipoEscopo.Cliente, c.ClienteId, Numero), validoAte: Agora.AddDays(1));

        Assert.Equal(MotivoInelegivel.ForaDoEscopo, ElegibilidadeConhecimento.Avaliar(paraEmpresa, p, c, Agora));
        Assert.NotNull(ElegibilidadeConhecimento.Avaliar(semValidade, p, c, Agora));
        Assert.Null(ElegibilidadeConhecimento.Avaliar(valida, p, c, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Conhecimento_publico_aprovado_vigente_da_empresa_e_elegivel()
    {
        Assert.Null(ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x"), Politica(), NovaConversa(), Agora));
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    [Trait("Regra", "CTX-014")]
    public void Pendente_rejeitado_revogado_e_expirado_nao_sao_elegiveis()
    {
        var c = NovaConversa();
        var p = Politica();

        Assert.Equal(MotivoInelegivel.NaoAprovado, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", StatusConhecimento.Rev), p, c, Agora));
        Assert.Equal(MotivoInelegivel.NaoAprovado, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", StatusConhecimento.Rejeitado), p, c, Agora));
        Assert.Equal(MotivoInelegivel.NaoAprovado, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", StatusConhecimento.Revogado), p, c, Agora));
        Assert.Equal(MotivoInelegivel.Expirado, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", validoAte: Agora), p, c, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-19")]
    public void Publico_sem_validade_e_elegivel_validade_indefinida()
    {
        Assert.Null(ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", validoAte: null), Politica(), NovaConversa(), Agora.AddYears(10)));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "CTX-007")]
    public void Escopo_de_outro_cliente_de_outra_conversa_ou_de_outra_empresa_nao_e_elegivel()
    {
        var c = NovaConversa();
        var p = Politica();

        Assert.Equal(MotivoInelegivel.ForaDoEscopo, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", escopo: new EscopoConhecimento(TipoEscopo.Cliente, OutroCliente)), p, c, Agora));
        Assert.Equal(MotivoInelegivel.ForaDoEscopo, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", escopo: new EscopoConhecimento(TipoEscopo.Atendimento, Guid.NewGuid())), p, c, Agora));
        Assert.Equal(MotivoInelegivel.OutroTenant, ElegibilidadeConhecimento.Avaliar(Fonte("horario", "x", tenant: OutroTenant), p, c, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-21")]
    public void Excecao_so_e_elegivel_se_a_politica_permitir_e_dentro_do_escopo_aprovado()
    {
        var c = NovaConversa();
        var excecaoDoAtendimento = Fonte("precos", "x", classificacoes: [Classificacao.Excecao], escopo: new EscopoConhecimento(TipoEscopo.Atendimento, c.Id), validoAte: Agora.AddDays(30));
        var excecaoDeOutroAtendimento = Fonte("precos", "x", classificacoes: [Classificacao.Excecao], escopo: new EscopoConhecimento(TipoEscopo.Atendimento, Guid.NewGuid()), validoAte: Agora.AddDays(30));
        var politicaPermiteExc = Politica(p => p.Classificacoes.Add(Classificacao.Excecao));

        Assert.Equal(MotivoInelegivel.ClassificacaoNaoPermitida, ElegibilidadeConhecimento.Avaliar(excecaoDoAtendimento, Politica(), c, Agora));
        Assert.Null(ElegibilidadeConhecimento.Avaliar(excecaoDoAtendimento, politicaPermiteExc, c, Agora));
        Assert.Equal(MotivoInelegivel.ForaDoEscopo, ElegibilidadeConhecimento.Avaliar(excecaoDeOutroAtendimento, politicaPermiteExc, c, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-11")]
    [Trait("Regra", "CTX-007")]
    public void Conhecimento_de_cliente_e_minimizado_por_padrao_mesmo_que_a_classificacao_seja_permitida()
    {
        var c = NovaConversa();
        var cli = Fonte("horario", "x", classificacoes: [Classificacao.Cliente], escopo: new EscopoConhecimento(TipoEscopo.Cliente, Cliente, Numero), validoAte: Agora.AddDays(30));
        var politica = Politica(p => p.Classificacoes.Add(Classificacao.Cliente));

        Assert.Equal(MotivoInelegivel.ConhecimentoDeClienteMinimizado, ElegibilidadeConhecimento.Avaliar(cli, politica, c, Agora));
    }

    /// <summary>Decisão 39: conhecimento específico do cliente vale para a empresa, o contato e o número.</summary>
    [Theory]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-21")]
    [InlineData("mesmo_numero", null)]
    [InlineData("outro_numero", MotivoInelegivel.ForaDoEscopo)]
    [InlineData("sem_numero", MotivoInelegivel.ForaDoEscopo)]
    [InlineData("conversa_sem_numero", MotivoInelegivel.ForaDoEscopo)]
    public void Conhecimento_do_cliente_vale_so_no_numero_em_que_foi_aprovado(string caso, MotivoInelegivel? esperado)
    {
        var conversa = caso == "conversa_sem_numero" ? new Dominio.Conversas.Conversa(Guid.NewGuid(), Tenant, Cliente) : NovaConversa();
        var numero = caso switch { "outro_numero" => OutroNumero, "sem_numero" => null, _ => Numero };
        var politica = Politica(p => p.Classificacoes.Add(Classificacao.Cliente)) with { EnviarConhecimentoClienteAoModelo = true };
        var cli = Fonte("agenda", "x", classificacoes: [Classificacao.Cliente], escopo: new EscopoConhecimento(TipoEscopo.Cliente, Cliente, numero), validoAte: Agora.AddDays(30));
        var pubDoCliente = Fonte("agenda", "x", escopo: new EscopoConhecimento(TipoEscopo.Cliente, Cliente, numero), validoAte: Agora.AddDays(30));

        Assert.Equal(esperado, ElegibilidadeConhecimento.Avaliar(cli, politica, conversa, Agora));
        Assert.Equal(esperado, ElegibilidadeConhecimento.Avaliar(pubDoCliente, politica, conversa, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-19")]
    public void Classificacoes_coexistem_e_todas_precisam_ser_permitidas()
    {
        var pubEInt = Fonte("horario", "x", classificacoes: [Classificacao.Publico, Classificacao.Interno], validoAte: Agora.AddDays(30));

        Assert.Equal(MotivoInelegivel.ClassificacaoNaoPermitida, ElegibilidadeConhecimento.Avaliar(pubEInt, Politica(), NovaConversa(), Agora));
    }

    [Fact]
    [Trait("Regra", "INV-19")]
    public void Conhecimento_sem_classificacao_nao_e_elegivel()
    {
        var semClassificacao = Fonte("horario", "x", classificacoes: [], validoAte: Agora.AddDays(30));

        Assert.Equal(MotivoInelegivel.ClassificacaoNaoPermitida, ElegibilidadeConhecimento.Avaliar(semClassificacao, Politica(), NovaConversa(), Agora));
    }

    [Fact]
    [Trait("Regra", "CTX-007")]
    [Trait("Regra", "INV-10")]
    public void Conhecimento_de_cliente_com_escopo_de_empresa_nao_vale_para_outros_clientes()
    {
        var cliEmpresa = Fonte("horario", "x", classificacoes: [Classificacao.Cliente], escopo: EscopoConhecimento.Empresa, validoAte: Agora.AddDays(30));
        var politica = Politica(p => p.Classificacoes.Add(Classificacao.Cliente)) with { EnviarConhecimentoClienteAoModelo = true };

        Assert.Equal(MotivoInelegivel.ForaDoEscopo, ElegibilidadeConhecimento.Avaliar(cliEmpresa, politica, NovaConversa(), Agora));
    }

    [Theory]
    [Trait("Regra", "CTX-006")]
    [Trait("Regra", "INV-19")]
    [InlineData(Classificacao.Temporario)]
    [InlineData(Classificacao.Excecao)]
    [InlineData(Classificacao.Cliente)]
    public void So_conhecimento_publico_pode_ficar_sem_validade(Classificacao classificacao)
    {
        var semValidade = Fonte("horario", "x", classificacoes: [classificacao], validoAte: null);
        var politica = Politica(p => p.Classificacoes.Add(classificacao));

        Assert.Equal(MotivoInelegivel.SemValidade, ElegibilidadeConhecimento.Avaliar(semValidade, politica, NovaConversa(), Agora));
    }

    [Fact]
    [Trait("Regra", "ADV-08")]
    [Trait("Regra", "CTX-014")]
    public void Versao_que_nao_e_a_vigente_nao_e_elegivel()
    {
        var antiga = Fonte("horario", "x") with { EhVersaoVigente = false };

        Assert.Equal(MotivoInelegivel.VersaoNaoVigente, ElegibilidadeConhecimento.Avaliar(antiga, Politica(), NovaConversa(), Agora));
    }
}
