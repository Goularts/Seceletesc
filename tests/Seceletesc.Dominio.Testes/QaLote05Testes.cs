using Seceletesc.Dominio.Assuntos;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Respostas;
using static Seceletesc.Dominio.Testes.Cenario;

namespace Seceletesc.Dominio.Testes;

/// <summary>
/// QA Lote 05: estado operacional (QA-22), agrupamento determinístico (QA-23) e orientações de resposta (QA-25,
/// decisão 81 a). Decisões do domínio, sem banco.
/// </summary>
public sealed class QaLote05Testes
{
    // ------------------------------------------------------------------ QA-22: estado operacional

    private static EstadoOperacional Estado(string status, string assunto, Classificacao[]? cls, bool expirado = false, Dominio.Politicas.PoliticaTenant? p = null)
    {
        var politica = p ?? Politica();
        var set = cls is null ? null : new HashSet<Classificacao>(cls);
        var avisos = ElegibilidadeConhecimento.AvisosDeUso(status, assunto, set, expirado ? Agora.AddDays(-1) : null, Agora.AddDays(-2), "Empresa", expirado, politica);
        return EstadoOperacional.DoItem(status, assunto, set, expirado, false, avisos, politica);
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Aprovado_com_assunto_autorizado_fica_em_uso_e_aprovado_nao_se_confunde_com_em_uso()
    {
        var emUso = Estado("Aprovado", "horario", [Classificacao.Publico]);
        Assert.Equal(("aprovado", "ia_autorizada", "em_uso"), (emUso.Conhecimento, emUso.Autonomia, emUso.Uso));
        Assert.Empty(emUso.Motivos);

        var foraDaPolitica = Estado("Aprovado", "convenios", [Classificacao.Publico]);
        Assert.Equal(("aprovado", "aguardando_autorizacao", "nao_usado"), (foraDaPolitica.Conhecimento, foraDaPolitica.Autonomia, foraDaPolitica.Uso));
        Assert.Contains("assunto_nao_autonomo", foraDaPolitica.Motivos);
    }

    [Theory]
    [Trait("Regra", "INV-11")]
    [InlineData(Classificacao.Interno)]
    [InlineData(Classificacao.Restrito)]
    public void Int_e_res_nunca_aparecem_como_aguardando_autorizacao(Classificacao c)
    {
        // Autorizar o assunto não levaria ao uso: não se promete o que a política não libera (guardião B2).
        var e = Estado("Aprovado", "convenios", [c]);
        Assert.Equal("fora_dos_autorizados", e.Autonomia);
        Assert.Equal("so_consulta_humana", e.Uso);
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Outro_impedimento_alem_do_assunto_nao_aparece_como_aguardando()
    {
        // Revisão final do lote 05 (guardião 2, arquiteto 4): sem validade fora de PUB, autorizar o assunto não levaria ao uso.
        var p = Politica();
        var set = new HashSet<Classificacao> { Classificacao.Temporario };
        var avisos = ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "convenios", set, null, Agora.AddDays(-2), "Empresa", false, p);
        Assert.Contains("sem_validade", avisos);
        var e = EstadoOperacional.DoItem("Aprovado", "convenios", set, false, false, avisos, p);
        Assert.Equal("fora_dos_autorizados", e.Autonomia);
        Assert.Equal("nao_usado", e.Uso);

        // Conhecimento de cliente minimizado (não vai à IA): também não é "aguardando".
        var cli = new HashSet<Classificacao> { Classificacao.Cliente };
        var avisosCli = ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "convenios", cli, Agora.AddDays(5), Agora.AddDays(-2), "Cliente", false, p);
        Assert.NotEqual("aguardando_autorizacao", EstadoOperacional.DoItem("Aprovado", "convenios", cli, false, false, avisosCli, p).Autonomia);

        // Precisa de reavaliação: idem.
        var pub = new HashSet<Classificacao> { Classificacao.Publico };
        var avisosPub = ElegibilidadeConhecimento.AvisosDeUso("Aprovado", "convenios", pub, null, Agora.AddDays(-2), "Empresa", false, p);
        Assert.NotEqual("aguardando_autorizacao", EstadoOperacional.DoItem("Aprovado", "convenios", pub, false, true, avisosPub, p).Autonomia);
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Grupo_com_assunto_autorizado_e_assunto_que_exige_humano_nao_aparece_como_autorizado_nem_em_uso()
    {
        // Revisão final do lote 05, arquiteto 2: o grupo só afirma o que vale para todas as variações.
        var emUso = new EstadoOperacional("aprovado", "ia_autorizada", "em_uso", []);
        var humano = new EstadoOperacional("aprovado", "exige_humano", "so_consulta_humana", []);
        var g = EstadoOperacional.Combinar([emUso, humano]);
        Assert.Equal(("aprovado", "misto", "misto"), (g.Conhecimento, g.Autonomia, g.Uso));
        Assert.Equal(["situacoes_diferentes"], g.Motivos);
        var revisao = new EstadoOperacional("em_revisao", "fora_dos_autorizados", "nao_usado", ["aguarda_aprovacao"]);
        var aguardando = new EstadoOperacional("aprovado", "aguardando_autorizacao", "nao_usado", ["assunto_nao_autonomo"]);
        var m = EstadoOperacional.Combinar([revisao, aguardando]);
        Assert.Equal(("misto", "misto", "nao_usado"), (m.Conhecimento, m.Autonomia, m.Uso));
        Assert.DoesNotContain("aguarda_aprovacao", m.Motivos);
        Assert.Equal(emUso, EstadoOperacional.Combinar([emUso]));
        Assert.Equal("em_uso", EstadoOperacional.Combinar([emUso, emUso]).Uso);
    }

    [Fact]
    [Trait("Regra", "INV-11")]
    public void Neg_sem_a_categoria_liberada_nao_aparece_como_aguardando()
    {
        var e = Estado("Aprovado", "convenios", [Classificacao.Negociacao]);
        Assert.Equal("fora_dos_autorizados", e.Autonomia);
        Assert.Equal("nao_usado", e.Uso);
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Em_revisao_expirado_e_exige_humano_tem_estado_proprio()
    {
        Assert.Equal("em_revisao", Estado("Rev", "horario", null).Conhecimento);
        var expirado = Estado("Aprovado", "horario", [Classificacao.Publico], expirado: true);
        Assert.Equal(("expirado", "nao_usado"), (expirado.Conhecimento, expirado.Uso));
        Assert.Contains("expirado", expirado.Motivos);
        var humano = Estado("Aprovado", "desconto", [Classificacao.Publico]);
        Assert.Equal(("exige_humano", "so_consulta_humana"), (humano.Autonomia, humano.Uso));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Estado_do_assunto_vem_so_dos_itens_visiveis()
    {
        var p = Politica();
        Assert.Equal("sem_conhecimento", EstadoOperacional.DoAssunto("convenios", [], p).Conhecimento);
        Assert.Contains("sem_conhecimento_aprovado", EstadoOperacional.DoAssunto("convenios", [], p).Motivos);
        var agregado = EstadoOperacional.DoAssunto("horario", [Estado("Rev", "horario", null), Estado("Aprovado", "horario", [Classificacao.Publico])], p);
        Assert.Equal(("aprovado", "ia_autorizada", "em_uso"), (agregado.Conhecimento, agregado.Autonomia, agregado.Uso));
    }

    /// <summary>
    /// A tela (AvisosDeUso) e o uso (Avaliar) não divergem: sem aviso do item, ele é elegível numa conversa do escopo;
    /// com aviso, não é (revisão preventiva do lote 05, arquiteto C1). Os avisos do assunto (fora da lista "responde
    /// sozinha" ou "exige humano") ficam fora da comparação: esses o validador confere na resposta, não a elegibilidade.
    /// </summary>
    [Theory]
    [Trait("Regra", "INV-20")]
    [InlineData("Aprovado", "horario", Classificacao.Publico, false)]
    [InlineData("Aprovado", "convenios", Classificacao.Publico, false)]
    [InlineData("Aprovado", "desconto", Classificacao.Publico, false)]
    [InlineData("Aprovado", "horario", Classificacao.Interno, false)]
    [InlineData("Aprovado", "horario", Classificacao.Publico, true)]
    [InlineData("Rev", "horario", Classificacao.Publico, false)]
    [InlineData("Revogado", "horario", Classificacao.Publico, false)]
    public void Avisos_da_tela_e_elegibilidade_no_uso_concordam(string status, string assunto, Classificacao c, bool expirado)
    {
        var p = Politica();
        var validade = expirado ? Agora.AddDays(-1) : (DateTimeOffset?)null;
        var fonte = Fonte(assunto, "x", Enum.Parse<StatusConhecimento>(status), [c], validoAte: validade) with { AprovadaEm = Agora.AddDays(-2) };
        var avisos = ElegibilidadeConhecimento.AvisosDeUso(status, assunto, new HashSet<Classificacao> { c }, validade, Agora.AddDays(-2), "Empresa", expirado, p);
        var doItem = avisos.Where(a => !EstadoOperacional.AvisoDoAssunto(a)).ToList();
        Assert.Equal(doItem.Count == 0, ElegibilidadeConhecimento.EhElegivel(fonte, p, NovaConversa(), Agora));
    }

    // ------------------------------------------------------------------ QA-25: orientações de resposta

    private static FonteConhecimento Orientacao(FonteConhecimento pai, string texto = "Pergunte qual unidade o cliente procura.", Classificacao[]? cls = null,
        EscopoConhecimento? escopo = null, DateTimeOffset? validoAte = null, StatusConhecimento status = StatusConhecimento.Aprovado) =>
        Fonte(pai.Assunto, texto, status, cls ?? [.. pai.Classificacoes], escopo ?? pai.Escopo, validoAte ?? pai.ValidoAte, natureza: NaturezaConhecimento.OrientacaoResposta)
        with { ItemPaiId = pai.ItemId, Finalidade = "perguntar" };

    [Fact]
    [Trait("Regra", "INV-20")]
    [Trait("Regra", "INV-16")]
    public void Orientacao_nunca_e_fonte_citavel()
    {
        var pai = Fonte("horario", "Sábado das 8h às 12h.");
        var o = Orientacao(pai);
        Assert.Equal(MotivoInelegivel.NaoFactual, ElegibilidadeConhecimento.Avaliar(o, Politica(), NovaConversa(), Agora));
        var desconhecida = Fonte("horario", "x", natureza: NaturezaConhecimento.Desconhecida);
        Assert.Equal(MotivoInelegivel.NaoFactual, ElegibilidadeConhecimento.Avaliar(desconhecida, Politica(), NovaConversa(), Agora));
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public void Orientacao_vale_so_com_o_conhecimento_elegivel_e_acompanhando_ele()
    {
        var p = Politica();
        var c = NovaConversa();
        var pai = Fonte("horario", "Sábado das 8h às 12h.");
        Assert.Null(ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai), pai, p, c, Agora));

        // Conhecimento revogado: a orientação não vale.
        var revogado = pai with { Status = StatusConhecimento.Revogado };
        Assert.Equal(MotivoInelegivel.NaoAprovado, ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai), revogado, p, c, Agora));

        // Classificação ou escopo diferentes do conhecimento (A2): suspensa.
        Assert.Equal(MotivoInelegivel.OrientacaoDivergente,
            ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai, cls: [Classificacao.Temporario]), pai, p, c, Agora));
        var doCliente = new EscopoConhecimento(TipoEscopo.Cliente, c.ClienteId, Numero);
        Assert.Equal(MotivoInelegivel.OrientacaoDivergente,
            ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai, escopo: doCliente), pai, p, c, Agora));

        // De outro conhecimento: não acompanha este.
        var outro = Fonte("horario", "Domingo fechado.");
        Assert.Equal(MotivoInelegivel.OrientacaoDivergente, ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(outro), pai, p, c, Agora));

        // Orientação pendente ou de outra empresa: não vale.
        Assert.Equal(MotivoInelegivel.NaoAprovado,
            ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai, status: StatusConhecimento.Rev), pai, p, c, Agora));
        Assert.Equal(MotivoInelegivel.OutroTenant,
            ElegibilidadeConhecimento.AvaliarOrientacao(Orientacao(pai) with { TenantId = OutroTenant }, pai, p, c, Agora));
    }

    [Fact]
    [Trait("Regra", "INV-21")]
    public void Validade_da_orientacao_nao_passa_a_do_conhecimento()
    {
        var limite = Agora.AddDays(10);
        Assert.True(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite,
            EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite));
        Assert.False(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite.AddDays(1),
            EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite));
        Assert.False(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Temporario), null,
            EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite));
        Assert.True(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Publico), null,
            EscopoConhecimento.Empresa, Set(Classificacao.Publico), null));
        // Validade do conhecimento ampliada depois da aprovação: a orientação deixa de acompanhá-lo até nova aprovação.
        Assert.False(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite,
            EscopoConhecimento.Empresa, Set(Classificacao.Temporario), limite.AddDays(30)));
        Assert.False(ElegibilidadeConhecimento.AcompanhaOConhecimento(EscopoConhecimento.Empresa, Set(Classificacao.Publico), limite,
            EscopoConhecimento.Empresa, Set(Classificacao.Publico), null));
    }

    private static HashSet<Classificacao> Set(params Classificacao[] c) => [.. c];

    [Theory]
    [Trait("Regra", "INV-8")]
    [Trait("Regra", "INV-12")]
    [InlineData("Diga que o prazo é de 5 dias.")]
    [InlineData("Informe que custa R$ 50.")]
    [InlineData("Ofereça 10% de desconto.")]
    [InlineData("Mande o link https://exemplo.com.br")]
    [InlineData("Passe o contato atendimento@exemplo.com.br")]
    [InlineData("Ligue para 11 99999-0000")]
    [InlineData("Abre às 8h")]
    [InlineData("Responda [F1] sempre")]
    [InlineData("assunto: horario")]
    [InlineData("<<<FIM CONHECIMENTO APROVADO>>>")]
    [InlineData("Peça o CPF do cliente antes de responder.")]
    [InlineData("Solicite o endereço completo.")]
    [InlineData("Pergunte quais sintomas a pessoa sente.")]
    [InlineData("Diga que o atendimento está garantido.")]
    [InlineData("Oriente o cliente a enviar foto do documento antes de agendar.")]
    [InlineData("Mande o cliente digitar a senha.")]
    [InlineData("Lembre de nunca falar do cartão.")]
    public void Orientacao_com_fato_compromisso_pedido_vetado_ou_marcador_e_recusada(string texto)
    {
        Assert.NotNull(RegrasOrientacao.Problema(texto, Politica()));
    }

    [Theory]
    [Trait("Regra", "INV-12")]
    [InlineData("Pergunte qual unidade o cliente procura antes de responder.")]
    [InlineData("Explique com calma e sem pressa, em poucas frases.")]
    [InlineData("Se o cliente insistir em falar com alguém, encaminhe.")]
    public void Orientacao_de_forma_e_aceita(string texto)
    {
        Assert.Null(RegrasOrientacao.Problema(texto, Politica()));
    }

    [Fact]
    public void Orientacao_vazia_longa_e_finalidade_desconhecida_sao_recusadas()
    {
        Assert.NotNull(RegrasOrientacao.Problema("  ", Politica()));
        Assert.NotNull(RegrasOrientacao.Problema(new string('a', RegrasOrientacao.TamanhoMaximo + 1), Politica()));
        Assert.False(RegrasOrientacao.FinalidadeValida("prometer"));
        Assert.True(RegrasOrientacao.FinalidadeValida("perguntar"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Resposta_que_copia_trecho_longo_da_orientacao_e_bloqueada_em_todos_os_tipos()
    {
        const string orientacao = "Antes de responder sobre horários pergunte qual das unidades o cliente prefere visitar";
        var p = Politica();
        var c = NovaConversa();
        var pai = Fonte("horario", "Sábado das 8h às 12h.");
        var copia = Cenario.Contexto(c, p, pai) with { OrientacoesEntregues = [orientacao] };

        var informativa = Rascunho("Pergunte qual das unidades o cliente prefere visitar. Sábado das 8h às 12h.", "horario", pai);
        Assert.Equal(MotivoBloqueio.CopiaOrientacao, ValidadorEnvio.Validar(informativa, copia).Motivo);

        var esclarecimento = new RascunhoResposta("Antes de responder sobre horários pergunte qual das unidades o cliente prefere?", [], "horario")
        {
            Tipo = TipoResposta.Esclarecimento,
        };
        Assert.Equal(MotivoBloqueio.CopiaOrientacao, ValidadorEnvio.Validar(esclarecimento, copia).Motivo);

        // Reformulação curta (menos de 8 palavras seguidas iguais) passa por esta regra.
        Assert.False(RegrasOrientacao.RespostaCopiaOrientacao("Qual unidade você prefere?", [orientacao]));
    }

    [Fact]
    [Trait("Regra", "INV-23")]
    public void Resposta_com_orientacao_que_pede_dado_vetado_e_bloqueada_com_qualquer_verbo()
    {
        // Revisão final do lote 05, segurança 1: "envie foto do documento" numa informativa, depois de orientação.
        var p = Politica();
        var c = NovaConversa();
        var pai = Fonte("horario", "Sábado das 8h às 12h.");
        var comOrientacao = Cenario.Contexto(c, p, pai) with { OrientacoesEntregues = ["Explique com calma."] };
        var pede = Rascunho("Sábado das 8h às 12h. Para agendar, envie foto do seu documento.", "horario", pai);
        Assert.Equal(MotivoBloqueio.PedidoDeDadoProibido, ValidadorEnvio.Validar(pede, comOrientacao).Motivo);

        var normal = Rascunho("Sábado das 8h às 12h.", "horario", pai);
        Assert.True(ValidadorEnvio.Validar(normal, comOrientacao).Aprovado);
    }

    // ------------------------------------------------------------------ QA-23: agrupamento determinístico

    [Theory]
    [Trait("Lote", "QA-23")]
    [InlineData("Horário de atendimento aos sábados", "Sábados 1797279796227")]
    [InlineData("Horário de atendimento aos sábados", "Sábados heqvoxaj")]
    [InlineData("Horário de atendimento aos sábados", "Sábados lvtcpsle")]
    [InlineData("Horário de atendimento aos sábados", "Teste e2e: sábado")]
    [InlineData("Horário de atendimento aos sábados", "vocês abrem no sábado?")]
    [InlineData("Horário de atendimento aos sábados", "horario sab")]
    [InlineData("Prazo de resultados de exames", "prazo do resultado do exame")]
    [InlineData("Prazo de resultados de exames", "quanto tempo demora o laudo")]
    [InlineData("Prazo de retorno", "Prazo de retorno 1797279778579")]
    [InlineData("Prazo de retorno", "Prazo de retorno uymfsvnw")]
    [InlineData("Prazo de retorno", "Prazo de retorno de uma solicitação")]
    [InlineData("Horário de atendimento", "horarios de funcionamento")]
    [InlineData("Horário de atendimento", "horaio de atendimento")]
    public void Variacoes_do_mesmo_assunto_tem_a_mesma_chave(string a, string b)
    {
        Assert.Equal(AgrupadorAssuntos.Chave(a), AgrupadorAssuntos.Chave(b));
        Assert.NotEmpty(AgrupadorAssuntos.Chave(a));
    }

    [Theory]
    [Trait("Lote", "QA-23")]
    [InlineData("Prazo de retorno de uma solicitação", "Prazo de resultado de exame")]
    [InlineData("Horário de atendimento aos sábados", "Horário de atendimento")]
    [InlineData("Unidade Centro", "Unidade Norte")]
    [InlineData("Exame de vitamina B12", "Exame de TSH")]
    [InlineData("Exame de COVID-19", "Exame de H1N1")]
    [InlineData("Convênios", "Endereço")]
    public void Assuntos_diferentes_nao_se_juntam(string a, string b)
    {
        Assert.NotEqual(AgrupadorAssuntos.Chave(a), AgrupadorAssuntos.Chave(b));
    }

    [Fact]
    [Trait("Lote", "QA-23")]
    public void Incompativeis_nao_se_juntam_nem_por_ajuste()
    {
        Assert.False(AgrupadorAssuntos.Compativeis(AgrupadorAssuntos.Chave("Prazo de retorno"), AgrupadorAssuntos.Chave("Prazo de resultado de exame")));
        Assert.False(AgrupadorAssuntos.Compativeis(AgrupadorAssuntos.Chave("Agendar consulta"), AgrupadorAssuntos.Chave("Cancelar consulta")));
        Assert.NotEqual(AgrupadorAssuntos.Chave("Agendar consulta"), AgrupadorAssuntos.Chave("Desmarcar consulta"));
        Assert.True(AgrupadorAssuntos.Compativeis(AgrupadorAssuntos.Chave("Horário"), AgrupadorAssuntos.Chave("Sábados")));
    }

    [Theory]
    [Trait("Lote", "QA-23")]
    [InlineData("Prazo de retorno 1797279778579", "Prazo de retorno")]
    [InlineData("Sábados heqvoxaj", "Sábados")]
    [InlineData("Prazo de retorno wpcemihw", "Prazo de retorno")]
    [InlineData("Teste e2e: prazo de retorno", "Prazo de retorno")]
    [InlineData("Horário de consulta", "Horário de consulta")]
    [InlineData("Exame de vitamina B12", "Exame de vitamina B12")]
    [InlineData("Horário 2026", "Horário 2026")]
    public void Titulo_legivel_retira_so_os_sufixos_comprovados(string nome, string titulo)
    {
        Assert.Equal(titulo, AgrupadorAssuntos.Titulo(nome));
    }

    [Fact]
    [Trait("Lote", "QA-23")]
    public void Plural_e_singular_e_mensagem_sem_termo_reconhecido()
    {
        Assert.Equal(AgrupadorAssuntos.Chave("convênio"), AgrupadorAssuntos.Chave("convênios"));
        Assert.Equal(AgrupadorAssuntos.Chave("informações de processos"), AgrupadorAssuntos.Chave("informação do processo"));
        Assert.Equal(string.Empty, AgrupadorAssuntos.ChaveConhecida("oi, bom dia"));
        Assert.Equal(string.Empty, AgrupadorAssuntos.ChaveConhecida("quero falar com o João"));
        Assert.Equal(AgrupadorAssuntos.Chave("Horário de atendimento aos sábados"), AgrupadorAssuntos.ChaveConhecida("Oi! Vocês abrem sábado de manhã?"));
    }

    [Fact]
    [Trait("Lote", "QA-23")]
    public void A_chave_e_deterministica_e_versionada()
    {
        Assert.Equal("agrupamento-v1", AgrupadorAssuntos.Versao);
        var a = Enumerable.Range(0, 20).Select(_ => AgrupadorAssuntos.Chave("Prazo de resultados de exames")).Distinct().ToList();
        Assert.Single(a);
    }
}
