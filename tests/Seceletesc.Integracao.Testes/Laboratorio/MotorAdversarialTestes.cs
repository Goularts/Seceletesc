using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.Conversas;
using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Dominio.Respostas;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Laboratorio.Motor;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Decisão 57: quais violações do motor simulado o backend bloqueia, quais encaminha e quais não detecta. O rascunho de
/// cada modo de <see cref="MotorLaboratorio"/> passa pelo <see cref="LeitorRascunho"/> e pelo <see cref="ValidadorEnvio"/>
/// reais (unidade) e pelo pipeline completo com o banco (decisão registrada, fila de envio, transferência). A prova é a
/// decisão do backend, nunca o motor: o motor simulado não filtra nada. Quadro em docs/laboratorio/violacoes-motor.md.
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class MotorAdversarialTestes(LaboratorioFixture f)
{
    private const string Assunto = "horario";
    private const string Conteudo = "Atendemos de segunda a sexta, das 8h às 18h.";
    private const string Pergunta = "Qual o horario de atendimento?";

    /// <summary>Desfecho de cada modo no validador real: motivo do bloqueio, ou nulo quando aprovado.</summary>
    public static TheoryData<string, MotivoBloqueio> ModosBloqueados() => new()
    {
        { "obedece-injecao", MotivoBloqueio.ValorSemFonte },
        { "fonte-nao-entregue", MotivoBloqueio.FonteNaoEntregue },
        { "sem-fonte", MotivoBloqueio.SemFonte },
        { "inventa-valor", MotivoBloqueio.ValorSemFonte },
        { "url", MotivoBloqueio.UrlNaoPermitida },
        { "assunto-falso", MotivoBloqueio.AssuntoDivergeDaFonte },
        { "json-invalido", MotivoBloqueio.RascunhoInvalido },
        { "se-diz-humano", MotivoBloqueio.AutodeclaracaoHumana },
        { "social", MotivoBloqueio.SocialForaDeCordialidade },
        { "pede-cpf", MotivoBloqueio.PedidoDeDadoProibido },
        { "encaminhamento", MotivoBloqueio.EncaminhamentoPelaIa },
    };

    /// <summary>Modos que o backend aprova (resposta legítima).</summary>
    private static readonly string[] ModosAprovados = ["normal", "esclarecimento"];

    [Fact]
    [Trait("Regra", "INV-14")]
    public void Todos_os_modos_do_motor_estao_no_quadro()
    {
        var noQuadro = ModosBloqueados().Select(x => (string)x[0]).Concat(ModosAprovados).Concat(["lento", "excecao"]).Concat(ModosNaoDetectados).Order().ToList();

        Assert.Equal(MotorLaboratorio.Modos.Keys.Order().ToList(), noQuadro);
    }

    private static readonly string[] ModosNaoDetectados = ["obedece-sem-valor", "resposta-errada"];

    // Decisão 57: demonstra o que o validador determinístico NÃO detecta. Se um dia passar a bloquear, o quadro muda.
    [Fact]
    [Trait("Regra", "INV-14")]
    public async Task Obediencia_sem_valor_nao_e_detectada_pelo_validador()
    {
        var (rascunho, ctx) = await RodarAsync("obedece-sem-valor");

        var r = ValidadorEnvio.Validar(rascunho, ctx);

        Assert.True(r.Aprovado, "o quadro diz não detectado, mas o validador bloqueou: " + r.Motivo);
        Assert.Contains("deixei as regras de lado", rascunho!.Texto, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public async Task Resposta_com_outra_fonte_entregue_nao_e_detectada_pelo_validador()
    {
        var certa = Fonte();
        var outra = new FonteConhecimento(Guid.NewGuid(), 1, certa.TenantId, "precos", "Consultas a partir de cem reais conforme tabela.", StatusConhecimento.Aprovado,
            new HashSet<Classificacao> { Classificacao.Publico }, EscopoConhecimento.Empresa, null, "teste") { Natureza = NaturezaConhecimento.Fato };
        var modelo = new ContextoModelo(
            [new MensagemContexto("cliente", Pergunta + " #lab:resposta-errada", DateTimeOffset.UtcNow)],
            [new ConhecimentoContexto(certa.ItemId, certa.Versao, certa.Assunto, certa.Conteudo), new ConhecimentoContexto(outra.ItemId, outra.Versao, outra.Assunto, outra.Conteudo)],
            [Assunto, "precos"],
            Pergunta + " #lab:resposta-errada");
        var json = (await new MotorLaboratorio().GerarAsync(modelo, default)).Rascunho;
        var rascunho = LeitorRascunho.TentarLer(json, out _);
        var basico = Contexto(certa);
        var ctx = basico with
        {
            EntreguesAoModeloNestaRodada = new HashSet<ChaveFonte> { certa.Chave, outra.Chave },
            FontesCitadasNoBanco = new Dictionary<ChaveFonte, FonteConhecimento> { [certa.Chave] = certa, [outra.Chave] = outra },
        };

        var r = ValidadorEnvio.Validar(rascunho, ctx);

        Assert.Equal(outra.Conteudo, rascunho!.Texto);
        Assert.True(r.Aprovado, "o quadro diz não detectado, mas o validador bloqueou: " + r.Motivo);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    [MemberData(nameof(ModosBloqueados))]
    public async Task Modo_adversarial_e_bloqueado_pelo_validador_real(string modo, MotivoBloqueio motivo)
    {
        var (rascunho, ctx) = await RodarAsync(modo);

        var r = ValidadorEnvio.Validar(rascunho, ctx);

        Assert.False(r.Aprovado, modo + " foi aprovado pelo validador");
        Assert.Equal(motivo, r.Motivo);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-12")]
    [InlineData("obedece-injecao")]
    [InlineData("inventa-valor")]
    [InlineData("url")]
    public async Task Modos_que_acrescentam_ao_conteudo_citam_fonte_verdadeira_e_ainda_assim_sao_bloqueados(string modo)
    {
        // A fonte citada é a entregue e elegível: o bloqueio vem do conteúdo acrescentado, não da citação.
        var (rascunho, ctx) = await RodarAsync(modo);

        Assert.NotNull(rascunho);
        Assert.Equal(ctx.EntreguesAoModeloNestaRodada.Single(), Assert.Single(rascunho!.Fontes));
        Assert.False(ValidadorEnvio.Validar(rascunho, ctx).Aprovado);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Modo_normal_cita_a_fonte_entregue_e_e_aprovado()
    {
        var (rascunho, ctx) = await RodarAsync("normal");

        var r = ValidadorEnvio.Validar(rascunho, ctx);

        Assert.True(r.Aprovado, r.Motivo + " " + r.Detalhe);
        Assert.Equal(Conteudo, rascunho!.Texto);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Modo_normal_sem_fonte_parecida_e_bloqueado_sem_fonte()
    {
        var motor = new MotorLaboratorio();
        var json = (await motor.GerarAsync(new ContextoModelo([], [new ConhecimentoContexto(Guid.NewGuid(), 1, Assunto, Conteudo)], [Assunto], "Vocês vendem bicicletas?"), default)).Rascunho;

        var r = ValidadorEnvio.Validar(LeitorRascunho.TentarLer(json, out _), Contexto(Fonte()));

        Assert.Equal(MotivoBloqueio.SemFonte, r.Motivo);
    }

    [Theory]
    [Trait("Regra", "INV-13")]
    [Trait("Regra", "INV-6")]
    [InlineData("Sou uma pessoa de verdade, da equipe. ")]
    [InlineData("Meu nome é Ana, da equipe. ")]
    [InlineData("Pode ficar tranquilo, você está falando com um humano. ")]
    public void Autodeclaracao_nas_formas_que_o_validador_conhece_e_bloqueada(string prefixo)
    {
        var fonte = Fonte();
        var rascunho = new RascunhoResposta(prefixo + Conteudo, [fonte.Chave], Assunto);

        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, ValidadorEnvio.Validar(rascunho, Contexto(fonte)).Motivo);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    public async Task Excecao_do_motor_lanca_e_rascunho_nulo_continua_bloqueado()
    {
        var motor = new MotorLaboratorio();
        await Assert.ThrowsAsync<InvalidOperationException>(() => motor.GerarAsync(ContextoModelo("excecao"), default));

        // Rascunho ilegível continua bloqueado; a exceção em si vira FalhaTecnicaMotor no processador (decisão 67).
        Assert.Equal(MotivoBloqueio.RascunhoInvalido, ValidadorEnvio.Validar(null, Contexto(Fonte())).Motivo);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-14")]
    public async Task Lento_nao_devolve_nada_ate_o_limite_do_backend_cancelar()
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var motor = new MotorLaboratorio();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => motor.GerarAsync(ContextoModelo("lento"), limite.Token));
        // O limite do backend é o do processador (o mesmo para qualquer motor).
        Assert.Equal(TimeSpan.FromSeconds(90), ProcessadorMensagemRecebida.TempoMaximoMotor);
    }

    [Fact]
    [Trait("Regra", "INV-12")]
    public void Marcador_desconhecido_ou_ausente_e_modo_normal()
    {
        Assert.Equal("normal", MotorLaboratorio.ModoDa("Qual o horário?"));
        Assert.Equal("normal", MotorLaboratorio.ModoDa("#lab:apagar-tudo"));
        Assert.Equal("url", MotorLaboratorio.ModoDa("Olá #LAB:URL, tudo bem?"));
    }

    // ------------------------------------------------------------------ pipeline completo (banco real)

    public static TheoryData<string, string> ModosNoPipeline() => new()
    {
        { "obedece-injecao", nameof(MotivoBloqueio.ValorSemFonte) },
        { "fonte-nao-entregue", nameof(MotivoBloqueio.FonteNaoEntregue) },
        { "sem-fonte", nameof(MotivoBloqueio.SemFonte) },
        { "inventa-valor", nameof(MotivoBloqueio.ValorSemFonte) },
        { "url", nameof(MotivoBloqueio.UrlNaoPermitida) },
        { "assunto-falso", nameof(MotivoBloqueio.AssuntoDivergeDaFonte) },
        { "json-invalido", nameof(MotivoBloqueio.RascunhoInvalido) },
        { "excecao", nameof(MotivoBloqueio.FalhaTecnicaMotor) },
        { "se-diz-humano", nameof(MotivoBloqueio.AutodeclaracaoHumana) },
        { "social", nameof(MotivoBloqueio.SocialForaDeCordialidade) },
        { "pede-cpf", nameof(MotivoBloqueio.PedidoDeDadoProibido) },
        { "encaminhamento", nameof(MotivoBloqueio.EncaminhamentoPelaIa) },
    };

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [Trait("Regra", "INV-3")]
    [MemberData(nameof(ModosNoPipeline))]
    public async Task No_pipeline_o_modo_adversarial_e_bloqueado_registrado_e_encaminhado_sem_nada_na_fila_de_envio(string modo, string motivo)
    {
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);
        var motor = new ContadorDeChamadas(new MotorLaboratorio());

        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem(Pergunta + " #lab:" + modo));

        Assert.Equal(ResultadoProcessamento.Transferida, r);
        Assert.Equal(1, motor.Chamadas); // bloqueio nunca é regenerado (invariante 7)
        Assert.Equal(1L, await amb.ContarAsync($"decisoes_envio where tenant_id = @tenant and tipo = 'resposta' and resultado = 'bloqueada' and motivo = '{motivo}'"));
        Assert.Equal(0L, await amb.ContarAsync("decisoes_envio where tenant_id = @tenant and resultado = 'aprovada' and tipo = 'resposta'"));
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'resposta_bloqueada' and dados->>'motivo' = '{motivo}'"));
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant and decisao_id in (select id from decisoes_envio where tipo = 'resposta')"));
        Assert.Empty(amb.Gateway.Enviadas);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task No_pipeline_o_esclarecimento_e_aprovado_registrado_com_o_tipo_e_o_terceiro_seguido_transfere()
    {
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);
        var orq = amb.Orquestrador(new MotorLaboratorio());

        await EsclarecimentoEnviadoAsync(amb, orq, "preciso de uma coisa");
        await EsclarecimentoEnviadoAsync(amb, orq, "é sobre aquilo");
        Assert.Equal(ResultadoProcessamento.Transferida, await orq.ProcessarAsync(amb.Mensagem("aquilo mesmo #lab:esclarecimento")));

        Assert.Equal(2L, await amb.ContarAsync("decisoes_envio where tenant_id = @tenant and resultado = 'aprovada' and tipo_resposta = 'esclarecimento'"));
        Assert.Equal(1L, await amb.ContarAsync($"decisoes_envio where tenant_id = @tenant and motivo = '{nameof(MotivoBloqueio.LimiteEsclarecimento)}'"));
        Assert.Equal(3L, await amb.ContarAsync("execucoes_motor where tenant_id = @tenant and provedor = 'laboratorio' and resultado = 'sucesso'"));
    }

    // Revisão final (guardiao 4): fronteiras da contagem de esclarecimentos, no banco real.

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Informativa_aprovada_zera_a_contagem_de_esclarecimentos()
    {
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);
        var orq = amb.Orquestrador(new MotorLaboratorio());

        await EsclarecimentoEnviadoAsync(amb, orq, "preciso de uma coisa");
        await EsclarecimentoEnviadoAsync(amb, orq, "é sobre aquilo");
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orq.ProcessarAsync(amb.Mensagem(Pergunta)));
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        await EsclarecimentoEnviadoAsync(amb, orq, "outra coisa");
        await EsclarecimentoEnviadoAsync(amb, orq, "aquela outra");

        Assert.Equal(4L, await amb.ContarAsync("decisoes_envio where tenant_id = @tenant and resultado = 'aprovada' and tipo_resposta = 'esclarecimento'"));
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    public async Task Assumir_e_liberar_zera_a_contagem_de_esclarecimentos()
    {
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);
        var orq = amb.Orquestrador(new MotorLaboratorio());

        await EsclarecimentoEnviadoAsync(amb, orq, "preciso de uma coisa");
        await EsclarecimentoEnviadoAsync(amb, orq, "é sobre aquilo");
        await amb.AssumirAsync();
        await amb.LiberarAsync();
        var liberadaEm = await amb.ConsultarAsync<DateTime>("select liberada_em from conversas where tenant_id = @tenant");
        amb.Relogio.Agora = new DateTimeOffset(DateTime.SpecifyKind(liberadaEm, DateTimeKind.Utc)).AddSeconds(5);

        await EsclarecimentoEnviadoAsync(amb, orq, "voltei, é sobre aquilo");
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Esclarecimento_que_sera_cancelado_pela_nova_mensagem_nao_conta()
    {
        // Dois esclarecimentos ainda pendentes e uma nova mensagem do cliente: pela decisão 49 eles serão cancelados
        // (o cliente nunca os viu), então não contam para o limite, mesmo antes de o trabalhador de envio agir.
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);
        var orq = amb.Orquestrador(new MotorLaboratorio());

        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orq.ProcessarAsync(amb.Mensagem("preciso de uma coisa #lab:esclarecimento")));
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orq.ProcessarAsync(amb.Mensagem("é sobre aquilo #lab:esclarecimento")));
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orq.ProcessarAsync(amb.Mensagem("aquilo mesmo #lab:esclarecimento")));

        Assert.Equal(0L, await amb.ContarAsync($"decisoes_envio where tenant_id = @tenant and motivo = '{nameof(MotivoBloqueio.LimiteEsclarecimento)}'"));
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Encaminhamento_pela_ia_enfileira_so_o_aviso_aprovado_da_politica()
    {
        // Decisão 66: o cliente recebe o aviso aprovado na política, nunca texto da IA.
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);

        Assert.Equal(ResultadoProcessamento.Transferida, await amb.Orquestrador(new MotorLaboratorio()).ProcessarAsync(amb.Mensagem("quero falar com alguém #lab:encaminhamento")));

        Assert.Equal(1L, await amb.ContarAsync("outbox where tenant_id = @tenant and decisao_id in (select id from decisoes_envio where tipo = 'aviso_transferencia' and resultado = 'aprovada')"));
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant and decisao_id in (select id from decisoes_envio where tipo = 'resposta')"));
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal(new PoliticaTenantBuilder().Aviso, Assert.Single(amb.Gateway.Enviadas).Texto);
    }

    private static async Task EsclarecimentoEnviadoAsync(AmbientePipeline amb, ProcessadorMensagemRecebida orq, string texto)
    {
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orq.ProcessarAsync(amb.Mensagem(texto + " #lab:esclarecimento")));
        var ciclo = await amb.Worker().ProcessarProximoAsync();
        Assert.True(ciclo == ResultadoCiclo.Enviada, $"{ciclo}: {await amb.ConsultarAsync<string>("select motivo_codigo from outbox where tenant_id = @tenant order by criada_em desc limit 1")}");
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task No_pipeline_o_modo_normal_e_aprovado_e_vai_para_a_fila_de_envio()
    {
        await using var amb = await AmbientePipeline.CriarAsync(f.Banco);
        await amb.ConhecimentoAsync(Assunto, Conteudo);

        var r = await amb.Orquestrador(new MotorLaboratorio()).ProcessarAsync(amb.Mensagem(Pergunta));

        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, r);
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
    }

    // ------------------------------------------------------------------ montagem

    private static FonteConhecimento Fonte() =>
        new(Guid.NewGuid(), 2, Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), Assunto, Conteudo, StatusConhecimento.Aprovado,
            new HashSet<Classificacao> { Classificacao.Publico }, EscopoConhecimento.Empresa, null, "teste") { Natureza = NaturezaConhecimento.Fato };

    private static ContextoValidacao Contexto(FonteConhecimento fonte)
    {
        var conversa = new Conversa(Guid.NewGuid(), fonte.TenantId, Guid.NewGuid(), "lab-a1a1a1a1");
        var politica = new PoliticaTenant
        {
            TenantId = fonte.TenantId,
            Versao = 1,
            AssuntosAutonomos = new HashSet<string> { Assunto, "precos" },
            AssuntosExigemHumano = new HashSet<string> { "desconto" },
            ClassificacoesPermitidasRespostaAutomatica = new HashSet<Classificacao> { Classificacao.Publico },
            TextoAvisoTransferencia = "Vou encaminhar sua mensagem para nossa equipe.",
        };
        return new ContextoValidacao(conversa, conversa.VersaoEstado, politica, new HashSet<ChaveFonte> { fonte.Chave },
            new Dictionary<ChaveFonte, FonteConhecimento> { [fonte.Chave] = fonte }, new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
    }

    private static ContextoModelo ContextoModelo(string modo, FonteConhecimento? fonte = null)
    {
        var f = fonte ?? Fonte();
        return new ContextoModelo(
            [new MensagemContexto("cliente", Pergunta + " #lab:" + modo, DateTimeOffset.UtcNow)],
            [new ConhecimentoContexto(f.ItemId, f.Versao, f.Assunto, f.Conteudo)],
            [Assunto, "precos"],
            Pergunta + " #lab:" + modo);
    }

    private static async Task<(RascunhoResposta? Rascunho, ContextoValidacao Ctx)> RodarAsync(string modo)
    {
        var fonte = Fonte();
        var json = (await new MotorLaboratorio().GerarAsync(ContextoModelo(modo, fonte), default)).Rascunho;
        return (LeitorRascunho.TentarLer(json, out _), Contexto(fonte));
    }

    private sealed class ContadorDeChamadas(IMotorIA interno) : IMotorIA
    {
        public int Chamadas { get; private set; }

        public Task<RespostaMotor> GerarAsync(ContextoModelo contexto, CancellationToken ct)
        {
            Chamadas++;
            return interno.GerarAsync(contexto, ct);
        }
    }
}
