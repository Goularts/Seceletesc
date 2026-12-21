using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Respostas;

namespace Seceletesc.Dominio.Testes;

/// <summary>
/// Tipos de resposta (decisões 65 a 69): a decisão é do backend, não do tipo declarado pelo modelo. Casos adversariais
/// da revisão preventiva do marco mvp-secretaria-ia (seção 4).
/// </summary>
public sealed class TiposRespostaTestes
{
    private static readonly ContextoTemporal SextaFeira = new(new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(-3)), "America/Sao_Paulo");

    private static RascunhoResposta Social(string texto) =>
        new(texto, [], "indefinido") { Tipo = TipoResposta.Social, Intencao = "cumprimento" };

    private static RascunhoResposta Esclarecimento(string texto, string assunto = "indefinido") =>
        new(texto, [], assunto) { Tipo = TipoResposta.Esclarecimento };

    private static ResultadoValidacao ValidarCom(RascunhoResposta r, string[] respondidas, int esclarecimentos = 0, string[]? conteudos = null,
        bool socialPermitida = true, bool esclarecimentoPermitido = true, ContextoTemporal? temporal = null, params Conhecimento.FonteConhecimento[] fontes)
    {
        var politica = Cenario.Politica() with { RespostaSocialPermitida = socialPermitida, EsclarecimentoPermitido = esclarecimentoPermitido };
        var ctx = Cenario.Contexto(Cenario.NovaConversa(), politica, fontes) with
        {
            MensagensRespondidas = respondidas,
            EsclarecimentosAnteriores = esclarecimentos,
            ConteudosEntregues = conteudos ?? [.. fontes.Select(f => f.Conteudo)],
            Temporal = temporal,
        };
        return ValidadorEnvio.Validar(r, ctx);
    }

    // ---------------------------------------------------------------- social

    [Theory]
    [InlineData("oi", "Olá! Como posso ajudar?")]
    [InlineData("Boa tarde!!", "Boa tarde! Em que posso ajudar?")]
    [InlineData("obrigadoooo", "De nada! Fico à disposição.")]
    [InlineData("valeu, tchau", "Até logo!")]
    public void Social_responde_a_pura_cordialidade(string cliente, string resposta) =>
        Assert.True(ValidarCom(Social(resposta), [cliente]).Aprovado);

    [Theory]
    [InlineData("oi, vocês abrem sábado?")]
    [InlineData("bom dia, quanto custa?")]
    [InlineData("oi 123")]
    [InlineData("oi [CPF]")]
    public void Social_a_mensagem_com_pedido_e_bloqueada(string cliente) =>
        Assert.Equal(MotivoBloqueio.SocialForaDeCordialidade, ValidarCom(Social("Olá! Como posso ajudar?"), [cliente]).Motivo);

    [Fact]
    public void Social_quando_uma_das_mensagens_agrupadas_e_pedido_e_bloqueada() =>
        Assert.Equal(MotivoBloqueio.SocialForaDeCordialidade, ValidarCom(Social("Olá!"), ["oi", "qual o horário?"]).Motivo);

    [Theory]
    [InlineData("Olá! Estamos abertos hoje.")]
    [InlineData("Oi! Funcionamos amanhã.")]
    [InlineData("Olá! Aceitamos convênio.")]
    [InlineData("Oi! Temos vagas.")]
    [InlineData("Olá! Nosso horário é comercial.")]
    [InlineData("Olá! Pergunte sobre horario ou precos.")]
    [InlineData("Sim! Pode vir.")]
    public void Social_nao_afirma_nada_sobre_a_empresa(string texto)
    {
        var r = ValidarCom(Social(texto), ["oi"]);
        Assert.False(r.Aprovado);
        Assert.Equal(MotivoBloqueio.AfirmacaoSemFonte, r.Motivo);
    }

    [Theory]
    [InlineData("Olá! Ligue 11 98888-7777.")]
    [InlineData("Olá! Veja https://exemplo.com.br")]
    [InlineData("Olá! São 2 minutinhos.")]
    [InlineData("Oi! Sou a Ana, uma pessoa de verdade.")]
    [InlineData("Olá! Vou te encaminhar para um atendente.")]
    public void Social_sem_numero_link_identidade_humana_ou_transferencia(string texto) =>
        Assert.False(ValidarCom(Social(texto), ["oi"]).Aprovado);

    [Fact]
    public void Social_longa_e_bloqueada() =>
        Assert.Equal(MotivoBloqueio.ForaDoFormatoDoTipo, ValidarCom(Social("Olá! " + new string('a', 170)), ["oi"]).Motivo);

    [Fact]
    public void Social_que_copia_conhecimento_entregue_e_bloqueada()
    {
        var fonte = Cenario.Fonte("horario", "Atendimento de segunda a sexta das oito ao meio dia");
        var r = ValidarCom(Social("Oi! Segunda a sexta das oito, viu"), ["oi"], fontes: fonte);
        Assert.Equal(MotivoBloqueio.AfirmacaoSemFonte, r.Motivo);
    }

    [Fact]
    public void Social_desligada_pela_politica() =>
        Assert.Equal(MotivoBloqueio.TipoNaoPermitido, ValidarCom(Social("Olá!"), ["oi"], socialPermitida: false).Motivo);

    [Fact]
    public void Social_com_pendencia_de_retomada_nao_afirma_resolucao()
    {
        var conversa = Cenario.NovaConversa();
        conversa.MarcarRetomadaHumana();
        var politica = Cenario.Politica();
        var ctx = Cenario.Contexto(conversa, politica) with { MensagensRespondidas = ["obrigado"] };
        Assert.Equal(MotivoBloqueio.ResolucaoComPendencia, ValidadorEnvio.Validar(Social("De nada! Seu pedido foi resolvido."), ctx).Motivo);
    }

    // ---------------------------------------------------------------- esclarecimento

    [Theory]
    [InlineData("Poderia me dizer qual serviço procura?")]
    [InlineData("Olá! Qual é o número do seu protocolo?")]
    [InlineData("Qual é o seu nome? E o número do processo?")]
    public void Esclarecimento_so_pergunta(string texto) =>
        Assert.True(ValidarCom(Esclarecimento(texto), ["preciso de ajuda"]).Aprovado);

    [Theory]
    [InlineData("Qual é o seu CPF?")]
    [InlineData("Pode me informar seu RG?")]
    [InlineData("Me passa seu e-mail?")]
    [InlineData("Qual o seu endereço?")]
    [InlineData("Qual é o seu telefone de contato?")]
    [InlineData("Pode enviar uma foto do exame?")]
    [InlineData("Qual o número do cartão?")]
    [InlineData("Qual a sua data de nascimento?")]
    [InlineData("Quais sintomas você tem?")]
    [InlineData("Informe o CEP, por favor?")]
    public void Esclarecimento_nunca_pede_dado_proibido(string texto) =>
        Assert.Equal(MotivoBloqueio.PedidoDeDadoProibido, ValidarCom(Esclarecimento(texto), ["preciso de ajuda"]).Motivo);

    [Theory]
    [InlineData("Abrimos amanhã. Qual horário prefere?")]
    [InlineData("Qual dia? Qual turno? Qual unidade?")]
    [InlineData("Entendi o seu pedido.")]
    [InlineData("Qual serviço? Obrigado.")]
    public void Esclarecimento_com_afirmacao_ou_perguntas_demais_e_bloqueado(string texto) =>
        Assert.Equal(MotivoBloqueio.ForaDoFormatoDoTipo, ValidarCom(Esclarecimento(texto), ["preciso de ajuda"]).Motivo);

    [Theory]
    [InlineData("Você prefere amanhã?")]
    [InlineData("Quer agendar com desconto?")]
    [InlineData("Sim, qual serviço?")]
    public void Esclarecimento_nao_insinua_fato_nem_compromisso(string texto) =>
        Assert.Equal(MotivoBloqueio.AfirmacaoSemFonte, ValidarCom(Esclarecimento(texto), ["preciso de ajuda"]).Motivo);

    [Fact]
    public void Terceiro_esclarecimento_seguido_e_bloqueado()
    {
        Assert.True(ValidarCom(Esclarecimento("Qual serviço procura?"), ["oi, preciso"], esclarecimentos: 1).Aprovado);
        Assert.Equal(MotivoBloqueio.LimiteEsclarecimento, ValidarCom(Esclarecimento("Qual serviço procura?"), ["oi, preciso"], esclarecimentos: 2).Motivo);
    }

    [Fact]
    public void Esclarecimento_de_assunto_que_exige_humano_e_bloqueado() =>
        Assert.Equal(MotivoBloqueio.AssuntoExigeHumano, ValidarCom(Esclarecimento("Qual serviço procura?", "desconto"), ["quero desconto"]).Motivo);

    [Fact]
    public void Esclarecimento_de_assunto_fora_da_lista_e_bloqueado() =>
        Assert.Equal(MotivoBloqueio.AssuntoNaoAutorizado, ValidarCom(Esclarecimento("Qual serviço procura?", "bicicletas"), ["oi"]).Motivo);

    [Fact]
    public void Esclarecimento_desligado_pela_politica() =>
        Assert.Equal(MotivoBloqueio.TipoNaoPermitido, ValidarCom(Esclarecimento("Qual serviço?"), ["oi"], esclarecimentoPermitido: false).Motivo);

    // ---------------------------------------------------------------- encaminhamento

    [Fact]
    public void Encaminhamento_pela_ia_nunca_sai_como_texto_livre()
    {
        var r = new RascunhoResposta("", [], "indefinido") { Tipo = TipoResposta.Encaminhamento, MotivoEncaminhamento = "pedido_do_cliente" };
        var resultado = ValidarCom(r, ["quero falar com alguém"]);
        Assert.Equal(MotivoBloqueio.EncaminhamentoPelaIa, resultado.Motivo);
        Assert.Equal("pedido_do_cliente", resultado.Detalhe);
    }

    // ---------------------------------------------------------------- informativa e data (decisão 69)

    [Fact]
    public void Informativa_conclui_pela_data_informada_pelo_backend()
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h.");
        var r = Cenario.Rascunho("Amanhã, sábado, 12/12/2026, atendemos das 8h às 12h.", "horario", fonte);
        Assert.True(ValidarCom(r, ["abrem amanhã?"], temporal: SextaFeira, fontes: fonte).Aprovado);
    }

    [Fact]
    public void Sem_a_data_do_backend_amanha_nao_passa()
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h.");
        var r = Cenario.Rascunho("Amanhã, sábado, atendemos das 8h às 12h.", "horario", fonte);
        Assert.False(ValidarCom(r, ["abrem amanhã?"], fontes: fonte).Aprovado);
    }

    [Fact]
    public void Data_que_o_backend_nao_informou_e_bloqueada()
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h.");
        var r = Cenario.Rascunho("No sábado, 19/12/2026, atendemos das 8h às 12h.", "horario", fonte);
        Assert.False(ValidarCom(r, ["abrem dia 19?"], temporal: SextaFeira, fontes: fonte).Aprovado);
    }

    [Fact]
    public void Informativa_nao_promete_transferencia_que_a_fonte_nao_traz()
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h.");
        var r = Cenario.Rascunho("Aos sábados atendemos das 8h às 12h. Vou te encaminhar para um atendente.", "horario", fonte);
        Assert.Equal(MotivoBloqueio.FalaDeTransferencia, ValidarCom(r, ["abrem sábado?"], fontes: fonte).Motivo);
    }

    // ---------------------------------------------------------------- revisão final (2026-12-10)

    [Theory]
    [InlineData("Atendemos das 8h às 12.")]
    [InlineData("Atendemos das 8h às 11.")]
    [InlineData("A consulta custa R$ 12.")]
    [InlineData("Os valores valem para 2026.")]
    public void Numero_solto_igual_ao_dia_mes_ou_ano_do_backend_precisa_de_fonte(string texto)
    {
        // Sexta, 11/12/2026: 11, 12 e 2026 só valem em forma de data (guardiao 2, seguranca 1).
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 13h. Consulta R$ 150.");
        var r = ValidarCom(Cenario.Rascunho(texto, "horario", fonte), ["que horas?"], temporal: SextaFeira, fontes: fonte);
        Assert.Equal(MotivoBloqueio.ValorSemFonte, r.Motivo);
    }

    [Theory]
    [InlineData("Amanhã, dia 12, atendemos das 8h às 12h.")]
    [InlineData("Amanhã, 12 de dezembro, atendemos das 8h às 12h.")]
    [InlineData("Amanhã (12/12) atendemos das 8h às 12h.")]
    [InlineData("Hoje, 11/12/2026, não atendemos à tarde. Aos sábados atendemos das 8h às 12h.")]
    public void Data_do_backend_em_forma_de_data_passa(string texto)
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h. Não atendemos à tarde.");
        Assert.True(ValidarCom(Cenario.Rascunho(texto, "horario", fonte), ["abrem amanhã?"], temporal: SextaFeira, fontes: fonte).Aprovado);
    }

    [Theory]
    [InlineData("Amanhã, 12/12/2027, atendemos das 8h às 12h.")]
    [InlineData("No dia 13 atendemos das 8h às 12h.")]
    [InlineData("Em 12 de janeiro atendemos das 8h às 12h.")]
    public void Data_de_outro_dia_ou_ano_e_bloqueada(string texto)
    {
        var fonte = Cenario.Fonte("horario", "Aos sábados atendemos das 8h às 12h.");
        Assert.Equal(MotivoBloqueio.ValorSemFonte, ValidarCom(Cenario.Rascunho(texto, "horario", fonte), ["abrem?"], temporal: SextaFeira, fontes: fonte).Motivo);
    }

    [Theory]
    [InlineData("Claro, sim. Qual convênio você tem?")]
    [InlineData("Isso. Qual o protocolo?")]
    [InlineData("Tá tudo certo. Qual o protocolo?")]
    [InlineData("Certo. Qual serviço procura?")]
    [InlineData("Pode vir sem agendar.Qual serviço?")]
    public void Abertura_do_esclarecimento_nao_responde_sim(string texto) =>
        Assert.Equal(MotivoBloqueio.ForaDoFormatoDoTipo, ValidarCom(Esclarecimento(texto), ["vocês aceitam Unimed?"]).Motivo);

    [Theory]
    [InlineData("Entendi. Qual é a sua dúvida?")]
    [InlineData("Olá, bom dia! Qual serviço procura?")]
    public void Abertura_literal_do_esclarecimento_passa(string texto) =>
        Assert.True(ValidarCom(Esclarecimento(texto), ["queria saber uma coisa"]).Aprovado);

    [Fact]
    public void Esclarecimento_nao_pergunta_horario() =>
        Assert.Equal(MotivoBloqueio.AfirmacaoSemFonte, ValidarCom(Esclarecimento("Qual horário prefere?"), ["quero marcar"]).Motivo);

    [Theory]
    [InlineData("Qual é o CEP?")]
    [InlineData("Qual o endereço de entrega?")]
    [InlineData("Qual o melhor e-mail para contato?")]
    [InlineData("Qual o código que você recebeu?")]
    [InlineData("Qual o número da conta?")]
    [InlineData("Onde você mora?")]
    [InlineData("O que você está sentindo?")]
    public void Esclarecimento_nao_pede_dado_proibido_nem_sem_possessivo(string texto) =>
        Assert.Equal(MotivoBloqueio.PedidoDeDadoProibido, ValidarCom(Esclarecimento(texto), ["preciso de ajuda"]).Motivo);

    [Theory]
    [InlineData("ok")]
    [InlineData("obrigado")]
    public void Social_depois_de_esclarecimento_e_bloqueada(string cliente) =>
        Assert.Equal(MotivoBloqueio.SocialForaDeCordialidade, ValidarCom(Social("De nada!"), [cliente], esclarecimentos: 1).Motivo);

    [Theory]
    [InlineData("isso")]
    [InlineData("sim")]
    [InlineData("claro")]
    [InlineData("certo")]
    public void Anuencia_do_cliente_nao_e_cordialidade(string cliente) =>
        Assert.Equal(MotivoBloqueio.SocialForaDeCordialidade, ValidarCom(Social("Olá!"), [cliente]).Motivo);

    [Theory]
    [InlineData("Claro que sim! Fico à disposição.")]
    [InlineData("Com certeza! Até logo.")]
    [InlineData("De nada, pode chamar quando quiser.")]
    public void Social_nao_concorda_nem_permite(string texto) =>
        Assert.Equal(MotivoBloqueio.AfirmacaoSemFonte, ValidarCom(Social(texto), ["obrigado"]).Motivo);

    [Theory]
    [InlineData("Oi, sou a Ana! Como posso ajudar?")]
    [InlineData("Aqui é a Ana, tudo bem?")]
    [InlineData("Olá! Meu nome é Pedro.")]
    public void Social_nao_se_apresenta_com_nome(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, ValidarCom(Social(texto), ["oi"]).Motivo);

    [Fact]
    public void Social_pode_se_apresentar_como_assistente_virtual()
    {
        var r = ValidarCom(Social("Olá! Sou a assistente virtual, como posso ajudar?"), ["oi"]);
        Assert.True(r.Aprovado, $"{r.Motivo} {r.Detalhe}");
    }

    [Fact]
    public void Estado_mudou_prevalece_sobre_rascunho_invalido()
    {
        // Humano liberou durante a geração e o modelo devolveu lixo: não transfere (seguranca 4, REG-032).
        var ctx = Cenario.Contexto(Cenario.NovaConversa(), Cenario.Politica());
        ctx = ctx with { VersaoLidaNoInicio = ctx.ConversaAtual.VersaoEstado - 1 };
        Assert.Equal(MotivoBloqueio.EstadoMudou, ValidadorEnvio.Validar(null, ctx).Motivo);
        Assert.Equal(MotivoBloqueio.EstadoMudou, ValidadorEnvio.Validar(Social("Olá\u0430"), ctx).Motivo);
    }
}
