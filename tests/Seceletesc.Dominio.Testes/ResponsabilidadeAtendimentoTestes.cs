using Seceletesc.Dominio.Conversas;

namespace Seceletesc.Dominio.Testes;

/// <summary>
/// QA-12 (QA Lote 03): quem responde pela conversa no Kanban. Só leitura do estado e da situação: nada aqui transfere
/// nem muda estado (decisões 41 e 54). Precedência: o que a IA não vai tratar nunca aparece como "secretária".
/// </summary>
public sealed class ResponsabilidadeAtendimentoTestes
{
    private static readonly DateTimeOffset Desde = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static SinaisPendencia Sinais(bool filaIa = false, bool envioAberto = false, bool incerto = false, bool bloqueada = false, bool inativo = false, DateTimeOffset? liberadaEm = null) =>
        new(Desde, filaIa, envioAberto, incerto, bloqueada, inativo, liberadaEm);

    [Fact]
    [Trait("Regra", "INV-2")]
    public void Sem_pendencia_fica_com_a_secretaria()
    {
        var s = ResponsabilidadeAtendimento.Situacao(Sinais() with { PendenteDesde = null });
        Assert.Equal(SituacaoPendencia.SemPendencia, s);
        Assert.Equal(ResponsavelAtendimento.Secretaria, ResponsabilidadeAtendimento.Responsavel(EstadoConversa.Automatico, s, retomadaAtiva: false));
    }

    [Theory]
    [Trait("Regra", "INV-2")]
    [InlineData(true, false, SituacaoPendencia.AguardandoIa)]
    [InlineData(false, true, SituacaoPendencia.EnvioNaFila)]
    public void Ia_processando_ou_resposta_na_fila_fica_com_a_secretaria(bool filaIa, bool envio, SituacaoPendencia esperada)
    {
        var s = ResponsabilidadeAtendimento.Situacao(Sinais(filaIa: filaIa, envioAberto: envio));
        Assert.Equal(esperada, s);
        Assert.Equal(ResponsavelAtendimento.Secretaria, ResponsabilidadeAtendimento.Responsavel(EstadoConversa.Automatico, s, retomadaAtiva: false));
    }

    [Theory]
    [Trait("Regra", "INV-3")]
    [InlineData(SituacaoPendencia.EnvioIncerto)]
    [InlineData(SituacaoPendencia.Bloqueada)]
    [InlineData(SituacaoPendencia.NumeroInativo)]
    [InlineData(SituacaoPendencia.AnteriorALiberacao)]
    [InlineData(SituacaoPendencia.SemTratamento)]
    public void O_que_a_ia_nao_vai_tratar_aguarda_humano_mesmo_em_automatico(SituacaoPendencia s) =>
        Assert.Equal(ResponsavelAtendimento.AguardandoHumano, ResponsabilidadeAtendimento.Responsavel(EstadoConversa.Automatico, s, retomadaAtiva: false));

    [Fact]
    [Trait("Regra", "INV-3")]
    public void Numero_inativo_prevalece_sobre_a_fila_da_ia_e_o_envio()
    {
        // Revisão preventiva (guardião 3): nada que a IA não vai tratar aparece como "secretária".
        Assert.Equal(SituacaoPendencia.NumeroInativo, ResponsabilidadeAtendimento.Situacao(Sinais(filaIa: true, envioAberto: true, inativo: true)));
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public void Envio_incerto_prevalece_sobre_o_envio_na_fila()
    {
        Assert.Equal(SituacaoPendencia.EnvioIncerto, ResponsabilidadeAtendimento.Situacao(Sinais(envioAberto: true, incerto: true)));
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    public void Pendencia_anterior_a_liberacao_sem_nova_mensagem_na_fila()
    {
        Assert.Equal(SituacaoPendencia.AnteriorALiberacao, ResponsabilidadeAtendimento.Situacao(Sinais(bloqueada: true, liberadaEm: Desde.AddMinutes(30))));
        // Mensagem nova depois da liberação está na fila da IA: a IA vai tratar.
        Assert.Equal(SituacaoPendencia.AguardandoIa, ResponsabilidadeAtendimento.Situacao(Sinais(filaIa: true, liberadaEm: Desde.AddMinutes(30))));
        // Liberação antes da pendência não conta.
        Assert.Equal(SituacaoPendencia.Bloqueada, ResponsabilidadeAtendimento.Situacao(Sinais(bloqueada: true, liberadaEm: Desde.AddMinutes(-30))));
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    public void Retomada_pelo_celular_aguarda_humano_mesmo_com_a_ia_processando()
    {
        Assert.Equal(ResponsavelAtendimento.AguardandoHumano,
            ResponsabilidadeAtendimento.Responsavel(EstadoConversa.Automatico, SituacaoPendencia.AguardandoIa, retomadaAtiva: true));
    }

    [Theory]
    [Trait("Regra", "INV-5")]
    [InlineData(EstadoConversa.TransferenciaPendente, ResponsavelAtendimento.AguardandoHumano)]
    [InlineData(EstadoConversa.Humano, ResponsavelAtendimento.Humano)]
    public void Estados_humanos_seguem_o_estado(EstadoConversa estado, ResponsavelAtendimento esperado)
    {
        foreach (var s in Enum.GetValues<SituacaoPendencia>())
        {
            Assert.Equal(esperado, ResponsabilidadeAtendimento.Responsavel(estado, s, retomadaAtiva: false));
        }
    }

    [Fact]
    public void Codigos_estaveis_para_a_interface()
    {
        Assert.Equal("anterior_liberacao", ResponsabilidadeAtendimento.Codigo(SituacaoPendencia.AnteriorALiberacao));
        Assert.Equal("aguardando_humano", ResponsabilidadeAtendimento.Codigo(ResponsavelAtendimento.AguardandoHumano));
        Assert.Equal(Enum.GetValues<SituacaoPendencia>().Length, Enum.GetValues<SituacaoPendencia>().Select(ResponsabilidadeAtendimento.Codigo).Distinct().Count());
    }
}
