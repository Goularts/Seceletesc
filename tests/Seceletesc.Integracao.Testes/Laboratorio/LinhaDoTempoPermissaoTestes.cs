using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Seceletesc.Infraestrutura.Supervisao;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Linha do tempo da conversa (GET /supervisao/laboratorio/conversas/{id}/linha-do-tempo), critério do plano da F5:
/// "com a permissão do detalhe". A conversa nasce pelo caminho real (sessão de cliente simulado, webhook assinado,
/// fila e trabalhador da IA com o motor do laboratório). A linha do tempo nunca pode ser mais permissiva que o detalhe
/// (GET /supervisao/conversas/{id}): empresa contra empresa (invariante 10) e papel contra atribuição (invariante 26,
/// decisões 24, 27 e 53). O teste compara os dois status em vez de presumir a regra do atendente.
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class LinhaDoTempoPermissaoTestes(LaboratorioFixture f)
{
    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-26")]
    public async Task Linha_do_tempo_segue_a_permissao_do_detalhe_por_empresa_e_papel()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f, comEntrada: true);
        var waId = WaIdUnico();
        var conversa = await ConversaPeloCaminhoRealAsync(host, waId);

        // Administrador da empresa: 200, com itens reais (ao menos a mensagem do cliente registrada pelo webhook).
        var doAdmin = await host.Cliente(f.AdminA.Chave).GetAsync(Rota(conversa));
        Assert.Equal(HttpStatusCode.OK, doAdmin.StatusCode);
        var json = await doAdmin.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(conversa, json.GetProperty("conversaId").GetGuid());
        var itens = json.GetProperty("itens").EnumerateArray().ToList();
        Assert.NotEmpty(itens);
        Assert.Contains(itens, i => i.GetProperty("categoria").GetString() == "entrada");
        // Nenhum texto livre na linha do tempo (nem do cliente, nem de fonte de conhecimento): só descrições fixas e
        // motivos enumerados. Assim, a visibilidade do conhecimento por papel não depende da linha do tempo.
        var corpoA = await (await host.Cliente(f.AdminA.Chave).GetAsync(Rota(conversa))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("horário de atendimento", corpoA, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("horario de atendimento", corpoA, StringComparison.OrdinalIgnoreCase);

        // Administrador de outra empresa: 404 na linha do tempo e no detalhe (sem revelar que a conversa existe).
        Assert.Equal(HttpStatusCode.NotFound, (await host.Cliente(f.AdminB.Chave).GetAsync(Rota(conversa))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Cliente(f.AdminB.Chave).GetAsync(Detalhe(conversa))).StatusCode);
        var corpoB = await (await host.Cliente(f.AdminB.Chave).GetAsync(Rota(conversa))).Content.ReadAsStringAsync();
        Assert.DoesNotContain(waId, corpoB, StringComparison.Ordinal);

        // Atendente da mesma empresa: exatamente o que o detalhe lhe dá, no estado em que a conversa ficou.
        await AtendenteIgualAoDetalheAsync(host, conversa);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_nao_ve_linha_do_tempo_de_conversa_atribuida_a_outro_e_ve_a_da_fila_como_no_detalhe()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var (outroAtendente, _) = await AdministracaoSupervisao.CriarSupervisorAsync(f.ConexaoLab("seceletesc_dono"), LaboratorioFixture.TenantA, "Outro atendente fictício", PapelSupervisao.Atendente);
        var deOutro = await ConversaPorSqlAsync("Humano", outroAtendente);
        var minha = await ConversaPorSqlAsync("Humano", f.AtendenteA.Usuario.Id);
        var naFila = await ConversaPorSqlAsync("TransferenciaPendente", null);
        var automatica = await ConversaPorSqlAsync("Automatico", null);

        var detalheDeOutro = await AtendenteIgualAoDetalheAsync(host, deOutro);
        var detalheMinha = await AtendenteIgualAoDetalheAsync(host, minha);
        await AtendenteIgualAoDetalheAsync(host, naFila);
        await AtendenteIgualAoDetalheAsync(host, automatica);

        // Controles: a conversa atribuída a outro atendente nunca aparece; a atribuída a ele, sim (decisões 27 e 53).
        Assert.Equal(HttpStatusCode.NotFound, detalheDeOutro);
        Assert.Equal(HttpStatusCode.OK, detalheMinha);
        // O administrador da empresa vê todas.
        foreach (var c in new[] { deOutro, minha, naFila, automatica })
        {
            Assert.Equal(HttpStatusCode.OK, (await host.Cliente(f.AdminA.Chave).GetAsync(Rota(c))).StatusCode);
        }
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-26")]
    public async Task Conversa_inexistente_da_404()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);

        foreach (var chave in new[] { f.AdminA.Chave, f.SupervisorA.Chave, f.AtendenteA.Chave, f.AdminB.Chave })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await host.Cliente(chave).GetAsync(Rota(Guid.NewGuid()))).StatusCode);
        }
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Linha_do_tempo_exige_usuario_autenticado()
    {
        await using var host = await HostLaboratorioDeTeste.CriarAsync(f);
        var conversa = await ConversaPorSqlAsync("TransferenciaPendente", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Cliente().GetAsync(Rota(conversa))).StatusCode);
    }

    // ------------------------------------------------------------------ apoio

    private static Uri Rota(Guid conversa) => new($"/supervisao/laboratorio/conversas/{conversa}/linha-do-tempo", UriKind.Relative);

    private static Uri Detalhe(Guid conversa) => new($"/supervisao/conversas/{conversa}", UriKind.Relative);

    /// <summary>waId na faixa fictícia (55000 + 6 a 8 dígitos), único por teste.</summary>
    private static string WaIdUnico() => "55000" + Random.Shared.Next(10_000_000, 99_999_999).ToString(CultureInfo.InvariantCulture);

    /// <summary>O status do atendente na linha do tempo é o mesmo do detalhe (nunca mais permissivo). Devolve o status.</summary>
    private async Task<HttpStatusCode> AtendenteIgualAoDetalheAsync(HostLaboratorioDeTeste host, Guid conversa)
    {
        var detalhe = (await host.Cliente(f.AtendenteA.Chave).GetAsync(Detalhe(conversa))).StatusCode;
        var linha = (await host.Cliente(f.AtendenteA.Chave).GetAsync(Rota(conversa))).StatusCode;
        Assert.True(detalhe is HttpStatusCode.OK or HttpStatusCode.NotFound, "status inesperado do detalhe: " + detalhe);
        Assert.Equal(detalhe, linha);
        return detalhe;
    }

    /// <summary>
    /// Sessão de cliente simulado aberta pelo administrador A, mensagem pela rota do cliente (webhook assinado, fila),
    /// trabalhador da IA processando a fila. O id vem da listagem da supervisão do administrador A.
    /// </summary>
    private async Task<Guid> ConversaPeloCaminhoRealAsync(HostLaboratorioDeTeste host, string waId)
    {
        var sessao = await host.Cliente(f.AdminA.Chave).PostAsJsonAsync("/supervisao/laboratorio/simulador/sessoes", new { numero = LaboratorioFixture.NumeroA1, waId });
        Assert.Equal(HttpStatusCode.OK, sessao.StatusCode);
        var token = (await sessao.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

        var envio = await host.Cliente(sessao: token).PostAsJsonAsync("/laboratorio/cliente/mensagens", new { texto = "Qual o horário de atendimento?" });
        Assert.Equal(HttpStatusCode.OK, envio.StatusCode);
        await host.ProcessarFilaDaIaAsync();

        var lista = await host.Cliente(f.AdminA.Chave).GetFromJsonAsync<JsonElement>("/supervisao/conversas");
        var conversa = Assert.Single(lista.EnumerateArray(), c => c.GetProperty("waIdCliente").GetString() == waId);
        Assert.Equal(LaboratorioFixture.NumeroA1, conversa.GetProperty("numeroEmpresa").GetString());
        return conversa.GetProperty("id").GetGuid();
    }

    /// <summary>Conversa da empresa A montada direto no banco (estado e atribuição controlados pelo teste).</summary>
    private async Task<Guid> ConversaPorSqlAsync(string estado, Guid? atribuidaA)
    {
        var conversa = Guid.NewGuid();
        var cliente = Guid.NewGuid();
        await f.AdminAsync(LaboratorioFixture.BancoLab, $"""
            insert into clientes (id, tenant_id, wa_id) values ('{cliente}', '{LaboratorioFixture.TenantA}', '{WaIdUnico()}');
            insert into conversas (id, tenant_id, cliente_id, estado, versao_estado, ultima_mensagem_cliente_em, atribuida_a, numero_empresa)
            values ('{conversa}', '{LaboratorioFixture.TenantA}', '{cliente}', '{estado}', 1, now(), {(atribuidaA is { } a ? $"'{a}'" : "null")}, '{LaboratorioFixture.NumeroA1}');
            """);
        return conversa;
    }
}
