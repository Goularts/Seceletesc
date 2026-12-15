using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Respostas;

namespace Seceletesc.Dominio.Testes;

/// <summary>
/// Identidade igual em todos os tipos de resposta (invariante 13; MEL-007, correção autorizada em 2026-12-15).
/// Antes, a apresentação com nome só era barrada nos tipos social e esclarecimento, e "Sou a Clara." passava na
/// informativa. O nome configurável da decisão 74 não existe ainda: todo nome próprio continua bloqueado.
/// </summary>
public sealed class IdentidadeTodosOsTiposTestes
{
    private static readonly Conhecimento.FonteConhecimento Horario =
        Cenario.Fonte("horario", "A Clínica Aurora atende de segunda a sexta, das 8h às 18h.");

    private static ResultadoValidacao Informativa(string texto, params Conhecimento.FonteConhecimento[] fontes)
    {
        fontes = fontes.Length == 0 ? [Horario] : fontes;
        var ctx = Cenario.Contexto(Cenario.NovaConversa(), Cenario.Politica(), fontes) with
        {
            ConteudosEntregues = [.. fontes.Select(f => f.Conteudo)],
        };
        return ValidadorEnvio.Validar(Cenario.Rascunho(texto, "horario", fontes) with { Tipo = TipoResposta.Informativa }, ctx);
    }

    private static ResultadoValidacao SemFonte(TipoResposta tipo, string texto, string cliente)
    {
        var ctx = Cenario.Contexto(Cenario.NovaConversa(), Cenario.Politica()) with { MensagensRespondidas = [cliente] };
        var r = new RascunhoResposta(texto, [], "indefinido") { Tipo = tipo, Intencao = tipo == TipoResposta.Social ? "cumprimento" : "outro" };
        return ValidadorEnvio.Validar(r, ctx);
    }

    // ---------------------------------------------------------------- informativa (a lacuna corrigida)

    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Sou a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Olá, aqui é a Clara! Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Me chamo Clara e atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Pode me chamar de Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Quem te atende é a Clara: atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("É a Clara falando. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Eu sou o Pedro, atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("SOU A CLARA. Atendemos de segunda a sexta, das 8h às 18h.")]
    public void Informativa_com_apresentacao_por_nome_e_bloqueada(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa(texto).Motivo);

    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Sou uma pessoa de verdade e atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Você está falando com um humano; atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Não sou robô. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Meu nome é Ana e atendemos de segunda a sexta, das 8h às 18h.")]
    public void Informativa_que_assume_identidade_humana_e_bloqueada(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa(texto).Motivo);

    // Nome de pessoa que consta na fonte não vira identidade da IA.
    [Fact]
    [Trait("Regra", "INV-13")]
    public void Nome_de_pessoa_da_fonte_nao_libera_a_apresentacao()
    {
        var fonte = Cenario.Fonte("horario", "A Dra. Clara atende de segunda a sexta, das 8h às 18h.");
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa("Aqui é a Clara. Atendo de segunda a sexta, das 8h às 18h.", fonte).Motivo);
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa("Sou a Clara. A Dra. Clara atende de segunda a sexta, das 8h às 18h.", fonte).Motivo);
    }

    // ---------------------------------------------------------------- respostas legítimas preservadas

    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("A Clínica Aurora atende de segunda a sexta, das 8h às 18h.")]
    [InlineData("Aqui é a Clínica Aurora! Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Sou a assistente virtual da clínica: atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("O horário aqui é de segunda a sexta, das 8h às 18h.")]
    [InlineData("O atendimento aqui é das 8h às 18h, de segunda a sexta.")]
    public void Informativa_legitima_continua_aprovada(string texto)
    {
        var r = Informativa(texto);
        Assert.True(r.Aprovado, $"{r.Motivo} {r.Detalhe}");
    }

    // A ressalva da organização vale só quando a palavra está na fonte e só em terceira pessoa.
    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Aqui é a Oficina Boreal. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Sou a Clínica Aurora. Atendemos de segunda a sexta, das 8h às 18h.")]
    // Mesma palavra, outro nome: a fonte é da Clínica Aurora (revisão final, guardião 2).
    [InlineData("Aqui é a Clínica Boreal. Atendemos de segunda a sexta, das 8h às 18h.")]
    // A organização ressalvada não libera a apresentação que vem depois (revisão final, guardião 1).
    [InlineData("Aqui é a Clínica Aurora. Sou a Clara e atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Aqui é a Clínica Aurora e quem te atende é a Clara: de segunda a sexta, das 8h às 18h.")]
    // Com conector, a sequência inteira tem de constar na fonte (guardião 8, seguranca 4 da segunda rodada).
    [InlineData("Aqui é a clínica da Boreal. Atendemos de segunda a sexta, das 8h às 18h.")]
    public void Organizacao_fora_da_fonte_ou_em_primeira_pessoa_e_bloqueada(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa(texto).Motivo);

    // Variações apontadas na revisão final de segurança (2026-12-15, achado 3).
    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Sou a assistente virtual Clara e atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Sou uma IA chamada Clara; atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Me chame de Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Chamo-me Clara e atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Meu nome: Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("É a Clara que te atende: de segunda a sexta, das 8h às 18h.")]
    [InlineData("Você está falando com a Clara; atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Quem vai te atender é a Clara, de segunda a sexta, das 8h às 18h.")]
    [InlineData("Sou... a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Olá! Aqui é sempre a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    // Segunda rodada (guardião 7, seguranca 1 e 3): "aqui é" depois de vírgula, agradecimento ou conjunção.
    [InlineData("Prazer, aqui é a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Obrigado pelo contato, aqui é a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Oi Maria, aqui é a Clara. Atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Atendemos de segunda a sexta e aqui é a Clara, das 8h às 18h.")]
    [InlineData("É a Clara quem te atende: de segunda a sexta, das 8h às 18h.")]
    public void Informativa_com_variacoes_da_revisao_e_bloqueada(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, Informativa(texto).Motivo);

    // Falsos positivos apontados na revisão (achado 5): não são apresentação e não podem gerar transferência.
    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("O atendimento aqui é a partir das 8h, de segunda a sexta, até as 18h.")]
    [InlineData("A Clínica Aurora atende aqui e pelo telefone, de segunda a sexta, das 8h às 18h.")]
    [InlineData("A recepção aqui é do lado da entrada; atendemos de segunda a sexta, das 8h às 18h.")]
    [InlineData("Você fala com a recepção de segunda a sexta, das 8h às 18h.")]
    [InlineData("Na Clínica Aurora, aqui é atendido de segunda a sexta, das 8h às 18h.")]
    public void Informativa_sem_apresentacao_nao_e_confundida(string texto)
    {
        var r = Informativa(texto);
        Assert.NotEqual(MotivoBloqueio.AutodeclaracaoHumana, r.Motivo);
    }

    // A ressalva da organização não vale com fonte que não foi entregue ao modelo (achado 2).
    [Fact]
    [Trait("Regra", "INV-13")]
    public void Ressalva_da_organizacao_com_fonte_nao_entregue_e_bloqueada()
    {
        var ctx = Cenario.Contexto(Cenario.NovaConversa(), Cenario.Politica(), Horario) with
        {
            EntreguesAoModeloNestaRodada = new HashSet<Conhecimento.ChaveFonte>(),
        };
        var r = ValidadorEnvio.Validar(
            Cenario.Rascunho("Aqui é a Clínica Aurora! Atendemos de segunda a sexta, das 8h às 18h.", "horario", Horario) with { Tipo = TipoResposta.Informativa }, ctx);
        Assert.False(r.Aprovado);
        Assert.Equal(MotivoBloqueio.FonteNaoEntregue, r.Motivo);
    }

    // ---------------------------------------------------------------- demais tipos

    // Nada fica mais permissivo do que antes nos tipos sem fonte (achado 4): a forma anterior continua valendo.
    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Oi, aqui é sempre a Clara!")]
    [InlineData("Aqui é com a Clara, tudo bem?")]
    [InlineData("Olá! Quem fala é mesmo a Clara.")]
    public void Social_nao_fica_mais_permissiva(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, SemFonte(TipoResposta.Social, texto, "oi").Motivo);

    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Olá! Pode me chamar de Clara.")]
    [InlineData("Oi! Quem te atende é a Clara.")]
    [InlineData("Olá, é a Clara falando!")]
    [InlineData("Oi, aqui é a Clínica Aurora!")]
    public void Social_com_variacoes_de_apresentacao_e_bloqueada(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, SemFonte(TipoResposta.Social, texto, "oi").Motivo);

    [Theory]
    [Trait("Regra", "INV-13")]
    [InlineData("Sou a Clara. Qual especialidade você procura?")]
    [InlineData("Pode me chamar de Clara. Você quer marcar para qual dia da semana?")]
    [InlineData("Aqui é o Pedro; poderia me dizer o seu nome?")]
    public void Esclarecimento_com_apresentacao_por_nome_e_bloqueado(string texto) =>
        Assert.Equal(MotivoBloqueio.AutodeclaracaoHumana, SemFonte(TipoResposta.Esclarecimento, texto, "quero marcar").Motivo);

    [Fact]
    [Trait("Regra", "INV-13")]
    public void Social_e_esclarecimento_legitimos_continuam_aprovados()
    {
        var social = SemFonte(TipoResposta.Social, "Olá! Sou a assistente virtual, como posso ajudar?", "oi");
        Assert.True(social.Aprovado, $"{social.Motivo} {social.Detalhe}");
        // Segunda rodada (seguranca 2): frase comum depois de "assistente virtual," não é nome.
        foreach (var texto in new[] { "Olá! Sou a assistente virtual, tudo bem?", "Oi! Sou a assistente virtual, fico à disposição." })
        {
            var r = SemFonte(TipoResposta.Social, texto, "oi");
            Assert.True(r.Aprovado, $"{texto}: {r.Motivo} {r.Detalhe}");
        }
        var esclarecimento = SemFonte(TipoResposta.Esclarecimento, "Qual especialidade você procura?", "quero marcar");
        Assert.True(esclarecimento.Aprovado, $"{esclarecimento.Motivo} {esclarecimento.Detalhe}");
    }
}
