using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// QA funcional da F5 (2026-12-08): QA-01 (apelido do cliente, decisão 58) e QA-02 (conhecimento: aprovação no escopo
/// do cliente da conversa de origem, o 422; correções B1, B2 e B3 da revisão preventiva; nomes de autores).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class QaF5Testes(BancoFixture banco)
{
    private const string Horario = SupervisaoApiTestes.Horario;

    // ------------------------------------------------------------------ QA-02.5: o 422 e o escopo do cliente

    [Fact]
    [Trait("Regra", "INV-17")]
    [Trait("Regra", "INV-21")]
    [Trait("Regra", "INV-10")]
    public async Task Orientacao_aprovada_no_escopo_do_cliente_da_conversa_de_origem()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        var item = await OrientarAsync(admin, conversa, "Processos: o retorno sai em até dois dias úteis.");

        // A listagem traz a abrangência da proposta e a conversa de origem (QA-02), sem GUID digitado.
        var resumo = (await admin.GetFromJsonAsync<JsonElement>("/supervisao/conhecimento")).EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == item);
        Assert.Equal("Atendimento", resumo.GetProperty("escopoTipo").GetString());
        Assert.Equal(conversa, resumo.GetProperty("conversaOrigem").GetGuid());

        // Antes (o 422 do QA): o telefone ou o número da empresa no lugar do id do cliente. A validação continua.
        var comTelefone = await AprovarAsync(admin, item, "Cliente", null, AmbientePipeline.WaCliente);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, comTelefone.StatusCode);

        // Agora: cliente e número resolvidos da conversa de origem, pelo administrador.
        var aprovada = await AprovarAsync(admin, item, "Cliente", cliente, numero);
        Assert.Equal(HttpStatusCode.OK, aprovada.StatusCode);
        Assert.Equal("Aprovado", await amb.ConsultarAsync<string>($"select status from itens_conhecimento where id = '{item}'"));
        Assert.Equal(numero, await amb.ConsultarAsync<string>($"select escopo_numero from versoes_conhecimento where item_id = '{item}' and versao = 2"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-21")]
    public async Task Aprovacao_recusa_escopo_de_cliente_fora_do_numero_da_conversa_de_outra_empresa_e_proposta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        var outroNumeroDaEmpresa = await amb.NumeroAsync();
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        var numeroDeOutra = await outra.NumeroAsync();
        await outra.ConversaNaFilaAsync(Horario);
        var clienteDeOutra = await outra.ConsultarAsync<Guid>("select id from clientes where tenant_id = @tenant");
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var item = await OrientarAsync(admin, conversa, "Retorno em dois dias úteis.");

        // B1: o cliente não conversa no outro número da empresa (decisão 39); nem cliente nem número de outra empresa.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AprovarAsync(admin, item, "Cliente", cliente, outroNumeroDaEmpresa)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AprovarAsync(admin, item, "Cliente", cliente, numeroDeOutra)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AprovarAsync(admin, item, "Cliente", clienteDeOutra, numero)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AprovarAsync(admin, item, "Proposta", conversa, null)).StatusCode);
        Assert.Equal("Rev", await amb.ConsultarAsync<string>($"select status from itens_conhecimento where id = '{item}'"));
        Assert.Equal(1L, await amb.ContarAsync($"versoes_conhecimento where item_id = '{item}'"));

        // B1 também na sugestão avulsa e na edição.
        var avulsa = await admin.PostAsJsonAsync("/supervisao/conhecimento",
            new { assunto = "agenda", conteudo = "Retorno na terça.", sugeridas = new { escopoTipo = "Cliente", escopoRef = cliente, escopoNumero = outroNumeroDaEmpresa } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, avulsa.StatusCode);
        var edicao = await admin.PostAsJsonAsync($"/supervisao/conhecimento/{item}/editar",
            new { versaoBase = 1, conteudo = "Retorno em dois dias úteis.", permissoes = new { escopoTipo = "Cliente", escopoRef = cliente, escopoNumero = outroNumeroDaEmpresa } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, edicao.StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-17")]
    [Trait("Regra", "INV-21")]
    public async Task Supervisor_nao_amplia_escopo_de_orientacao_e_aprova_no_escopo_da_origem()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        var (_, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        await using var api = amb.Api();
        var sup = api.Cliente(chaveSupervisor);
        var item = await OrientarAsync(sup, conversa, "Retorno em dois dias úteis.");

        Assert.Equal(HttpStatusCode.Forbidden, (await AprovarAsync(sup, item, "Cliente", cliente, numero)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AprovarAsync(sup, item, "Empresa", null, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AprovarAsync(sup, item, "Atendimento", conversa, null)).StatusCode);
    }

    // ------------------------------------------------------------------ B2: atendente só no que é dele

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    public async Task Atendente_nao_aponta_conhecimento_para_cliente_ou_conversa_de_outro()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        var (a, chaveA) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        var (_, chaveB) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        Assert.Equal(HttpStatusCode.OK, (await api.Cliente(amb.ChaveSupervisor).PostAsJsonAsync($"/supervisao/conversas/{conversa}/atribuir", new { responsavel = a.Id })).StatusCode);

        async Task<HttpResponseMessage> Sugerir(HttpClient h, string escopo, Guid? escopoRef, string? escopoNumero) =>
            await h.PostAsJsonAsync("/supervisao/conhecimento",
                new { assunto = "agenda", conteudo = "Retorno na terça.", sugeridas = new { escopoTipo = escopo, escopoRef, escopoNumero } });

        var b = api.Cliente(chaveB);
        var deOutroAtendimento = await Sugerir(b, "Atendimento", conversa, null);
        var deOutroCliente = await Sugerir(b, "Cliente", cliente, numero);
        var inexistente = await Sugerir(b, "Atendimento", Guid.NewGuid(), null);
        var doProprio = await Sugerir(api.Cliente(chaveA), "Cliente", cliente, numero);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, deOutroAtendimento.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, deOutroCliente.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, inexistente.StatusCode);
        // Mesma resposta para o que é de outro e para o que não existe: nada se revela.
        Assert.Equal(await Detalhe(deOutroAtendimento), await Detalhe(inexistente));
        Assert.Equal(HttpStatusCode.Created, doProprio.StatusCode);
    }

    // ------------------------------------------------------------------ QA-01: apelido do cliente (decisão 58)

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    public async Task Fila_com_telefone_oculto_nao_expoe_id_nem_apelido_do_cliente()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var (_, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        Assert.Equal(HttpStatusCode.OK, (await DefinirApelidoAsync(admin, conversa, "Maria da recepção")).StatusCode);

        var doAdmin = (await admin.GetFromJsonAsync<JsonElement>("/supervisao/conversas")).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conversa);
        var doAtendente = (await api.Cliente(chaveAtendente).GetFromJsonAsync<JsonElement>("/supervisao/conversas")).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == conversa);

        Assert.Equal("Maria da recepção", doAdmin.GetProperty("apelidoCliente").GetString());
        Assert.Equal(JsonValueKind.String, doAdmin.GetProperty("clienteId").ValueKind);
        Assert.StartsWith("*", doAtendente.GetProperty("waIdCliente").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, doAtendente.GetProperty("clienteId").ValueKind);
        Assert.Equal(JsonValueKind.Null, doAtendente.GetProperty("apelidoCliente").ValueKind);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Apelido_segue_papel_e_atribuicao_e_preserva_o_historico()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var (a, chaveA) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        var (_, chaveB) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var atendenteA = api.Cliente(chaveA);

        var antesDeAtribuir = await DefinirApelidoAsync(atendenteA, conversa, "Cliente A");
        await admin.PostAsJsonAsync($"/supervisao/conversas/{conversa}/atribuir", new { responsavel = a.Id });
        var doAtribuido = await DefinirApelidoAsync(atendenteA, conversa, "Cliente A");
        var deOutroAtendente = await DefinirApelidoAsync(api.Cliente(chaveB), conversa, "Outro");
        var adminTroca = await DefinirApelidoAsync(admin, conversa, "Cliente Alfa");
        var atendenteSobrescreve = await DefinirApelidoAsync(atendenteA, conversa, "Cliente A de novo");
        var adminRemove = await DefinirApelidoAsync(admin, conversa, "  ");

        Assert.Equal(HttpStatusCode.NotFound, antesDeAtribuir.StatusCode);
        Assert.Equal(HttpStatusCode.OK, doAtribuido.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deOutroAtendente.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminTroca.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, atendenteSobrescreve.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminRemove.StatusCode);

        var detalhe = await admin.GetFromJsonAsync<JsonElement>($"/supervisao/conversas/{conversa}");
        Assert.Equal(JsonValueKind.Null, detalhe.GetProperty("conversa").GetProperty("apelidoCliente").ValueKind);
        // Histórico append-only: definição, troca e remoção; auditoria sem o texto.
        Assert.Equal(3L, await amb.ContarAsync("apelidos_cliente where tenant_id = @tenant"));
        Assert.Equal(3L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'cliente_apelido_definido'"));
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and dados::text like '%Alfa%'"));
    }

    [Theory]
    [Trait("Regra", "INV-23")]
    [InlineData("CPF 123.456.789-09")]
    [InlineData("ana@exemplo.com")]
    [InlineData("Ana 48999990000")]
    [InlineData("Ana (48) 99999-0000")]
    [InlineData("48 99999 0000")]
    [InlineData("+55.48.99999.0000")]
    [InlineData("Mar⁠ia")]
    [InlineData("Ana​")]
    [InlineData("Ana‮evil")]
    [InlineData("Nome muito longo que passa de sessenta caracteres no total, sim!!")]
    public async Task Apelido_com_dado_protegido_telefone_controle_ou_longo_e_recusado(string apelido)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        await using var api = amb.Api();

        var r = await DefinirApelidoAsync(api.Cliente(amb.ChaveSupervisor), conversa, apelido);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("apelidos_cliente where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-23")]
    [Trait("Regra", "INV-10")]
    public async Task Apelido_e_nomes_nunca_chegam_ao_app_nem_ao_worker()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);

        foreach (var ds in new[] { amb.App, amb.WorkerDs })
        {
            var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(ds).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
            {
                await using var cmd = new NpgsqlCommand("select count(*) from apelidos_cliente", c, tx);
                return await cmd.ExecuteScalarAsync(ct);
            }));
            Assert.Equal("42501", erro.SqlState);
        }

        foreach (var papel in new[] { "seceletesc_app", "seceletesc_worker" })
        {
            Assert.False(await amb.ConsultarAsync<bool>($"select has_function_privilege('{papel}', 'nome_usuario_supervisao(uuid)', 'execute')"));
            Assert.False(await amb.ConsultarAsync<bool>($"select has_table_privilege('{papel}', 'apelidos_cliente', 'select')"));
        }
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Banco_recusa_apelido_em_nome_de_outro_usuario_e_de_atendente_sem_conversa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        var (atendente, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);

        Task<int> Inserir(string chave, Guid definidoPor, string apelido = "x") =>
            new ExecutorTenant(amb.SupervisaoDs).ExecutarAutenticadoAsync(amb.TenantId, chave, async (c, tx, ct) =>
            {
                await using var cmd = new NpgsqlCommand("insert into apelidos_cliente (tenant_id, cliente_id, apelido, definido_por) values (@t, @c, @a, @u)", c, tx);
                cmd.Parameters.AddWithValue("t", amb.TenantId);
                cmd.Parameters.AddWithValue("c", cliente);
                cmd.Parameters.AddWithValue("a", apelido);
                cmd.Parameters.AddWithValue("u", definidoPor);
                return await cmd.ExecuteNonQueryAsync(ct);
            });

        var emNomeDoAdmin = await Assert.ThrowsAsync<PostgresException>(() => Inserir(chaveAtendente, amb.Supervisor.Id));
        var semConversa = await Assert.ThrowsAsync<PostgresException>(() => Inserir(chaveAtendente, atendente.Id));
        // Telefone formatado direto no banco, sem passar pelo backend: o CHECK recusa (23514).
        var telefone = await Assert.ThrowsAsync<PostgresException>(() => Inserir(amb.ChaveSupervisor, amb.Supervisor.Id, "Ana (48) 99999-0000"));

        Assert.Equal("P0001", emNomeDoAdmin.SqlState);
        Assert.Equal("P0001", semConversa.SqlState);
        Assert.Equal("23514", telefone.SqlState);
        Assert.Equal(0L, await amb.ContarAsync("apelidos_cliente where tenant_id = @tenant"));
    }

    // ------------------------------------------------------------------ QA-02: nomes de autores

    [Fact]
    [Trait("Regra", "INV-17")]
    [Trait("Regra", "INV-10")]
    public async Task Versoes_trazem_nomes_de_quem_propos_e_aprovou_so_da_propria_empresa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var sugestao = await (await admin.PostAsJsonAsync("/supervisao/conhecimento", new { assunto = "estacionamento", conteudo = "Estacionamento gratuito." })).JsonAsync();
        var item = sugestao.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await AprovarAsync(admin, item, "Empresa", null, null)).StatusCode);

        var versoes = (await admin.GetFromJsonAsync<JsonElement>($"/supervisao/conhecimento/{item}")).GetProperty("versoes").EnumerateArray().ToList();
        var nome = await amb.ConsultarAsync<string>($"select nome from usuarios_supervisao where id = '{amb.Supervisor.Id}'");
        Assert.Equal(nome, versoes[0].GetProperty("propostaPorNome").GetString());
        Assert.Equal(nome, versoes[1].GetProperty("aprovadaPorNome").GetString());

        // A função só responde pela empresa da transação autenticada: usuário de outra empresa = nulo.
        var nomeDeOutra = await new ExecutorTenant(amb.SupervisaoDs).ExecutarAutenticadoAsync(amb.TenantId, amb.ChaveSupervisor, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select nome_usuario_supervisao(@u)", c, tx);
            cmd.Parameters.AddWithValue("u", outra.Supervisor.Id);
            return await cmd.ExecuteScalarAsync(ct);
        });
        Assert.True(nomeDeOutra is null or DBNull);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Apelido_em_conversa_de_outra_empresa_e_404_e_nao_grava()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();

        var r = await DefinirApelidoAsync(api.Cliente(outra.ChaveSupervisor), conversa, "Intruso");

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("apelidos_cliente where tenant_id = @tenant"));
        Assert.Equal(0L, await outra.ContarAsync("apelidos_cliente where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_nao_recebe_rejeicao_nem_origem_de_sugestao_de_outra_pessoa()
    {
        // Revisão preventiva do QA (seguranca 9 e 10), conferido no JSON da API.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var (a, chaveA) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var atendente = api.Cliente(chaveA);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/supervisao/conversas/{conversa}/atribuir", new { responsavel = a.Id })).StatusCode);

        // Sugestão do próprio atendente, rejeitada pelo administrador: o atendente não vê quem rejeitou nem o motivo.
        var propria = (await (await atendente.PostAsJsonAsync("/supervisao/conhecimento", new { assunto = "agenda", conteudo = "Agenda abre às 8h." })).JsonAsync()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/supervisao/conhecimento/{propria}/rejeitar", new { motivo = "motivo interno da gestão" })).StatusCode);
        var detalhe = await atendente.GetAsync(new Uri($"/supervisao/conhecimento/{propria}", UriKind.Relative));
        if (detalhe.StatusCode == HttpStatusCode.OK)
        {
            var corpo = await detalhe.Content.ReadAsStringAsync();
            Assert.DoesNotContain("motivo interno da gestão", corpo, StringComparison.Ordinal);
            foreach (var v in (await detalhe.JsonAsync()).GetProperty("versoes").EnumerateArray())
            {
                Assert.Equal(JsonValueKind.Null, v.GetProperty("rejeitadaPorNome").ValueKind);
                Assert.Equal(JsonValueKind.Null, v.GetProperty("rejeitadaEm").ValueKind);
                Assert.Equal(JsonValueKind.Null, v.GetProperty("motivoRejeicao").ValueKind);
            }
        }
        else
        {
            Assert.Equal(HttpStatusCode.NotFound, detalhe.StatusCode);
        }

        // Orientação do administrador na conversa atribuída ao atendente: a origem não vai ao atendente.
        var doAdmin = await OrientarAsync(admin, conversa, "Retorno em dois dias úteis.");
        var lista = (await atendente.GetFromJsonAsync<JsonElement>("/supervisao/conhecimento")).EnumerateArray()
            .Where(i => i.GetProperty("id").GetGuid() == doAdmin).ToList();
        foreach (var i in lista)
        {
            Assert.Equal(JsonValueKind.Null, i.GetProperty("conversaOrigem").ValueKind);
        }
    }

    // ------------------------------------------------------------------ apoio

    private static async Task<Guid> OrientarAsync(HttpClient h, Guid conversa, string texto)
    {
        var r = await h.PostAsJsonAsync($"/supervisao/conversas/{conversa}/orientar", new { texto, assunto = "processos" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.JsonAsync()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> AprovarAsync(HttpClient h, Guid item, string escopo, Guid? escopoRef, string? escopoNumero) =>
        h.PostAsJsonAsync($"/supervisao/conhecimento/{item}/aprovar",
            new { versaoProposta = 1, permissoes = new { classificacoes = new[] { "Publico" }, escopoTipo = escopo, escopoRef, escopoNumero } });

    private static Task<HttpResponseMessage> DefinirApelidoAsync(HttpClient h, Guid conversa, string apelido) =>
        h.PostAsJsonAsync($"/supervisao/conversas/{conversa}/apelido", new { apelido });

    private static async Task<string?> Detalhe(HttpResponseMessage r) => (await r.JsonAsync()).GetProperty("detail").GetString();
}
