using Seceletesc.Dominio.Assuntos;
using Seceletesc.Dominio.Tenants;

namespace Seceletesc.Dominio.Testes;

/// <summary>QA Lote 01: nome do assunto do catálogo (QA-02/QA-03) e fuso do cadastro da empresa (QA-01).</summary>
public sealed class QaLote01DominioTestes
{
    [Theory]
    [Trait("Regra", "INV-9")]
    [InlineData("Horário", "horario")]
    [InlineData("  Informações   de processos ", "informacoes de processos")]
    [InlineData("Ｈｏｒáｒｉｏ", "horario")]
    public void Chave_do_assunto_ignora_acentos_largura_e_espacos(string nome, string chave)
    {
        Assert.Equal(chave, NomeAssunto.Chave(nome));
        Assert.Null(NomeAssunto.Problema(nome));
    }

    [Theory]
    [Trait("Regra", "INV-9")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("horario, precos")]
    [InlineData("hora​rio")]
    [InlineData("hora\nrio")]
    public void Nome_de_assunto_invalido_e_recusado(string nome)
    {
        Assert.NotNull(NomeAssunto.Problema(nome));
    }

    [Fact]
    [Trait("Regra", "INV-9")]
    public void Nome_de_assunto_acima_do_limite_e_recusado()
    {
        Assert.NotNull(NomeAssunto.Problema(new string('a', NomeAssunto.TamanhoMaximo + 1)));
        Assert.Null(NomeAssunto.Problema(new string('a', NomeAssunto.TamanhoMaximo)));
    }

    [Fact]
    [Trait("Regra", "INV-9")]
    public void Nome_que_passa_do_limite_depois_de_normalizado_e_recusado()
    {
        // Revisão final (seguranca 4): "ﬀ" vira "ff" na NFKC; a chave do catálogo tem até 100 caracteres.
        Assert.NotNull(NomeAssunto.Problema(new string('\uFB00', 60)));
    }

    [Fact]
    public void Todos_os_fusos_permitidos_resolvem_neste_ambiente()
    {
        FusosHorarios.ConferirTodos();
        Assert.Contains("America/Sao_Paulo", FusosHorarios.Permitidos);
        Assert.Equal(TimeSpan.FromHours(-2), FusosHorarios.Resolver("America/Noronha").BaseUtcOffset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Europe/Lisbon")]
    [InlineData("america/sao_paulo")]
    public void Fuso_fora_da_lista_nao_e_aceito(string? fuso)
    {
        Assert.False(FusosHorarios.EhPermitido(fuso));
        if (fuso is not null)
        {
            Assert.ThrowsAny<Exception>(() => FusosHorarios.Resolver(fuso));
        }
    }
}
