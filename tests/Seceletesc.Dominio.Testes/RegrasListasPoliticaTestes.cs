using Seceletesc.Dominio.Envio;
using Seceletesc.Dominio.Politicas;
using static Seceletesc.Dominio.Testes.Cenario;

namespace Seceletesc.Dominio.Testes;

/// <summary>
/// QA Lote 04, QA-17 (MEL-080): regra única das listas da política. Um domínio listado libera os subdomínios dele, então
/// sufixo público e variantes que a normalização do envio transformaria nele são recusados (revisão preventiva,
/// seguranca 1, 2 e 11; guardião 7).
/// </summary>
public sealed class RegrasListasPoliticaTestes
{
    [Theory]
    [InlineData("exemplo.com.br")]
    [InlineData("agenda.clinica-aurora.com.br")]
    [InlineData("empresa.com")]
    [InlineData("a1.b2.net")]
    public void Dominio_valido_e_aceito(string d) => Assert.Null(RegrasListasPolitica.ProblemaDominio(d));

    [Theory]
    [InlineData("com.br")]
    [InlineData("gov.br")]
    [InlineData("github.io")]
    [InlineData("blogspot.com")]
    [InlineData("vercel.app")]
    [InlineData("sp.gov.br")]
    [InlineData("com")]
    [InlineData(".com.br")]
    [InlineData("com.br.")]
    [InlineData("COM.BR")]
    [InlineData("cõm.br")]
    [InlineData("ｃｏｍ.ｂｒ")]
    [InlineData("com​.br")]
    [InlineData("https://empresa.com.br")]
    [InlineData("empresa.com.br/agenda")]
    [InlineData("empresa.com.br:8080")]
    [InlineData("*.empresa.com.br")]
    [InlineData("user@empresa.com.br")]
    [InlineData("-empresa.com.br")]
    [InlineData("xn--empresa-9za.com.br")]
    [InlineData("empresa..com.br")]
    [InlineData(" ")]
    [InlineData("s3.us-east-1.amazonaws.com")]
    [InlineData("meubucket.s3.amazonaws.com")]
    [InlineData("conta.blob.core.windows.net")]
    [InlineData("storage.googleapis.com")]
    [InlineData("qualquer.r2.dev")]
    [InlineData("usuario.pythonanywhere.com")]
    [InlineData("espaco.hf.space")]
    public void Sufixo_publico_formato_invalido_e_variantes_sao_recusados(string d) =>
        Assert.NotNull(RegrasListasPolitica.ProblemaDominio(d));

    [Theory]
    [InlineData("01310100", true)]
    [InlineData("01310-100", false)]
    [InlineData("0131010", false)]
    [InlineData("０１３１０１００", false)]
    [InlineData("0131010a", false)]
    public void Cep_so_com_8_digitos_ascii(string cep, bool valido) =>
        Assert.Equal(valido, RegrasListasPolitica.ProblemaCep(cep) is null);

    [Theory]
    [InlineData("​")]
    [InlineData("  ")]
    [InlineData("⁠​")]
    public void Termo_vazio_depois_da_normalizacao_e_recusado(string termo) =>
        Assert.NotNull(RegrasListasPolitica.ProblemaTermo(termo));

    [Fact]
    [Trait("Regra", "INV-25")]
    [Trait("Regra", "ADV-17")]
    public void Politica_gravada_com_sufixo_publico_nao_libera_link_no_envio()
    {
        // REG-038: política publicada antes da regra, com "com.br" na lista, liberava qualquer site .com.br.
        var fonte = Fonte("horario", "Agende em https://golpe.com.br");
        var politica = Politica(p => p.Dominios.Add("com.br"));

        var r = ValidadorEnvio.Validar(Rascunho("Agende em https://golpe.com.br", "horario", fonte), Contexto(NovaConversa(), politica, fonte));

        Assert.False(r.Aprovado);
        Assert.Equal(MotivoBloqueio.UrlNaoPermitida, r.Motivo);
    }

    [Fact]
    [Trait("Regra", "ADV-17")]
    public void Politica_com_sufixo_e_dominio_valido_continua_liberando_so_o_valido()
    {
        var fonte = Fonte("horario", "Agende em https://agenda.empresa.com.br");
        var politica = Politica(p => { p.Dominios.Add("com.br"); p.Dominios.Add("empresa.com.br"); });

        var r = ValidadorEnvio.Validar(Rascunho("Agende em https://agenda.empresa.com.br", "horario", fonte), Contexto(NovaConversa(), politica, fonte));

        Assert.True(r.Aprovado, r.Motivo?.ToString());
    }
}
