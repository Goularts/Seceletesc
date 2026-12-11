using System.Text.Json;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Respostas;

namespace Seceletesc.Dominio.Testes;

/// <summary>Formato 2 do rascunho (decisão 65): listas fechadas, referências curtas, regras por tipo.</summary>
public sealed class LeitorRascunhoV2Testes
{
    private static string Json(object o) => JsonSerializer.Serialize(o);

    [Fact]
    public void Le_resposta_social()
    {
        var r = LeitorRascunho.TentarLer(Json(new { tipo = "social", intencao = "cumprimento", assunto = "indefinido", texto = "Olá!", fontes = Array.Empty<string>() }), out _);
        Assert.NotNull(r);
        Assert.Equal(TipoResposta.Social, r!.Tipo);
        Assert.Equal(2, r.VersaoFormato);
        Assert.Empty(r.Fontes);
    }

    [Fact]
    public void Resolve_referencias_curtas_e_a_desconhecida_vira_fonte_nao_entregue()
    {
        var item = Guid.NewGuid();
        var r = LeitorRascunho.TentarLer(Json(new { tipo = "informativa", intencao = "pedido_informacao", assunto = "horario", texto = "Das 8h às 12h.", fontes = new[] { "F1", "F7" } }), out _)!
            .ResolverReferencias(new Dictionary<string, ChaveFonte> { ["F1"] = new(item, 3) });
        Assert.Equal([new ChaveFonte(item, 3), new ChaveFonte(Guid.Empty, 0)], r.Fontes);
    }

    [Theory]
    [InlineData("""{"tipo":"encaminhamento","intencao":"outro","assunto":"x","texto":"Vou te passar para a equipe","fontes":[],"motivo_encaminhamento":"outro"}""")]
    [InlineData("""{"tipo":"encaminhamento","intencao":"outro","assunto":"x","texto":"","fontes":[]}""")]
    [InlineData("""{"tipo":"encaminhamento","intencao":"outro","assunto":"x","texto":"","fontes":[],"motivo_encaminhamento":"inventado"}""")]
    [InlineData("""{"tipo":"social","intencao":"cumprimento","assunto":"x","texto":"Olá","fontes":["F1"]}""")]
    [InlineData("""{"tipo":"esclarecimento","intencao":"outro","assunto":"x","texto":"Qual?","fontes":["F1"]}""")]
    [InlineData("""{"tipo":"social","intencao":"cumprimento","assunto":"x","texto":"","fontes":[]}""")]
    [InlineData("""{"tipo":"social","intencao":"cumprimento","assunto":"x","texto":"Olá","fontes":[],"motivo_encaminhamento":"outro"}""")]
    [InlineData("""{"tipo":"humano","intencao":"outro","assunto":"x","texto":"Olá","fontes":[]}""")]
    [InlineData("""{"tipo":"social","intencao":"vender","assunto":"x","texto":"Olá","fontes":[]}""")]
    [InlineData("""{"tipo":"informativa","intencao":"outro","assunto":"x","texto":"Olá","fontes":["abc"]}""")]
    [InlineData("""{"tipo":"informativa","intencao":"outro","assunto":"x","texto":"Olá","fontes":[],"aprovar":true}""")]
    [InlineData("""{"tipo":"social","tipo":"informativa","intencao":"outro","assunto":"x","texto":"Olá","fontes":[]}""")]
    [InlineData("""{"tipo":"social","intencao":"cumprimento","assunto":"x","texto":"<think>pensando</think>Olá","fontes":[]}""")]
    public void Recusa_o_que_foge_do_formato(string json) =>
        Assert.Null(LeitorRascunho.TentarLer(json, out _));

    [Fact]
    public void Esquema_enviado_ao_provedor_tem_as_mesmas_listas_do_leitor()
    {
        using var doc = JsonDocument.Parse(EsquemaRascunho.JsonSchema());
        var props = doc.RootElement.GetProperty("properties");
        Assert.Equal(EsquemaRascunho.Tipos, props.GetProperty("tipo").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(EsquemaRascunho.Intencoes, props.GetProperty("intencao").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.False(doc.RootElement.GetProperty("additionalProperties").GetBoolean());
    }
}
