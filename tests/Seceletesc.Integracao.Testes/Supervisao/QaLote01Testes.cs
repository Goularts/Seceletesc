using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Seceletesc.Dominio.Assuntos;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// QA Lote 01 (P-LOTE01, 2026-12-16): catálogo de assuntos (MEL-012, MEL-071), classificação registrada na decisão
/// (MEL-015), caixa do aviso de encaminhamento (MEL-072), cadastro da empresa e fuso (MEL-035), e a reconferência do
/// assunto no envio (guardiao 4 da revisão preventiva).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class QaLote01Testes(BancoFixture banco)
{
    private const string Horario = SupervisaoApiTestes.Horario;

    // ------------------------------------------------------------------ catálogo: quem cadastra

    [Fact]
    [Trait("Regra", "INV-16")]
    [Trait("Regra", "INV-17")]
    public async Task Orientacao_nao_cadastra_assunto_e_a_aprovacao_cadastra_e_vincula()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var conversa = await amb.ConversaNaFilaAsync(Horario);
        var (_, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var atendente = api.Cliente(chaveAtendente);
        await atendente.PostAsync($"/supervisao/conversas/{conversa}/assumir", null);

        // Sugestão e orientação (qualquer papel) nunca criam assunto no catálogo.
        var r = await atendente.PostAsJsonAsync($"/supervisao/conversas/{conversa}/orientar", new { texto = "Sábados só com agendamento.", assunto = "Sábados" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var item = (await r.JsonAsync()).GetProperty("id").GetGuid();
        var sugestao = await admin.PostAsJsonAsync("/supervisao/conhecimento", new { assunto = "Estacionamento", conteudo = "Há estacionamento conveniado." });
        Assert.Equal(HttpStatusCode.Created, sugestao.StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("assuntos where tenant_id = @tenant"));
        Assert.Null(await amb.ConsultarAsync<Guid?>($"select assunto_id from itens_conhecimento where id = '{item}'"));

        // A aprovação (supervisor ou administrador) cadastra e vincula, com a chave do validador.
        var aprovar = await admin.PostAsJsonAsync($"/supervisao/conhecimento/{item}/aprovar",
            new { versaoProposta = 1, permissoes = new { classificacoes = new[] { "Publico" }, escopoTipo = "Atendimento", escopoRef = conversa } });
        Assert.Equal(HttpStatusCode.OK, aprovar.StatusCode);
        var assuntoId = await amb.ConsultarAsync<Guid>($"select assunto_id from itens_conhecimento where id = '{item}'");
        Assert.Equal(NomeAssunto.Chave("Sábados"), await amb.ConsultarAsync<string>($"select chave from assuntos where id = '{assuntoId}'"));
        Assert.Equal("aprovacao", await amb.ConsultarAsync<string>($"select origem from assuntos where id = '{assuntoId}'"));

        // As telas leem o mesmo registro: o item traz o id do catálogo e a origem em atendimento.
        var lista = (await admin.GetFromJsonAsync<JsonElement>("/supervisao/conhecimento")).EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == item);
        Assert.Equal(assuntoId, lista.GetProperty("assuntoId").GetGuid());
        Assert.True(lista.GetProperty("nasceuEmAtendimento").GetBoolean());
        var catalogo = await admin.GetFromJsonAsync<JsonElement>("/supervisao/assuntos");
        Assert.Contains(catalogo.EnumerateArray(), a => a.GetProperty("id").GetGuid() == assuntoId && a.GetProperty("nome").GetString() == "Sábados");

        // O catálogo e o histórico são do administrador.
        Assert.Equal(HttpStatusCode.Forbidden, (await atendente.GetAsync("/supervisao/assuntos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await atendente.GetAsync("/supervisao/politica/versoes")).StatusCode);
        var (_, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        var supervisor = api.Cliente(chaveSupervisor);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/supervisao/assuntos")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/supervisao/politica/versoes")).StatusCode);

        // O vínculo não muda depois de gravado, nem por UPDATE direto (revisão final, seguranca 3 e 6).
        await using var dono = new NpgsqlConnection(banco.ConnectionStringAdmin);
        await dono.OpenAsync();
        foreach (var sql in new[] { $"update itens_conhecimento set assunto_id = null where id = '{item}'", $"update itens_conhecimento set assunto_id = '{Guid.NewGuid()}' where id = '{item}'" })
        {
            Assert.Equal("P0001", await SoGatilhoDoVinculoAsync(dono, sql));
        }
    }

    /// <summary>
    /// Executa o UPDATE só com o gatilho do vínculo ligado (os outros gatilhos da tabela rodam antes e exigiriam empresa e
    /// identidade na sessão), numa transação desfeita no fim: nada muda para os outros testes.
    /// </summary>
    private static async Task<string?> SoGatilhoDoVinculoAsync(NpgsqlConnection dono, string sql)
    {
        await using var tx = await dono.BeginTransactionAsync();
        await using (var prepara = new NpgsqlCommand("alter table itens_conhecimento disable trigger user; alter table itens_conhecimento enable trigger tg_itens_zassunto;", dono, tx))
        {
            await prepara.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand(sql, dono, tx);
        var erro = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        await tx.RollbackAsync();
        return erro.SqlState;
    }

    [Fact]
    [Trait("Regra", "INV-17")]
    public async Task Banco_so_vincula_assunto_na_transicao_da_aprovacao()
    {
        // Item aprovado ainda sem vínculo: um UPDATE solto, sem nova versão vigente, não o liga a um assunto qualquer.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(api.Cliente(amb.ChaveSupervisor), 1, ["horario", "precos"], ["desconto"])).StatusCode);
        var fonte = await amb.ConhecimentoAsync("horario", Horario);
        await using var dono = new NpgsqlConnection(banco.ConnectionStringAdmin);
        await dono.OpenAsync();
        await using (var limpa = new NpgsqlCommand($"alter table itens_conhecimento disable trigger user; update itens_conhecimento set assunto_id = null where id = '{fonte.ItemId}'; alter table itens_conhecimento enable trigger user;", dono))
        {
            await limpa.ExecuteNonQueryAsync();
        }

        var outro = await amb.ConsultarAsync<Guid>("select id from assuntos where tenant_id = @tenant and chave = 'precos'");
        Assert.Equal("P0001", await SoGatilhoDoVinculoAsync(dono, $"update itens_conhecimento set assunto_id = '{outro}' where id = '{fonte.ItemId}'"));
    }

    [Fact]
    [Trait("Regra", "INV-25")]
    public async Task Publicar_politica_cadastra_assuntos_e_recusa_o_mesmo_assunto_com_grafia_diferente()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        var ambos = await PublicarAsync(admin, 1, ["Horário"], ["horario"]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ambos.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PublicarAsync(admin, 1, ["Horário", "horario"], [])).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PublicarAsync(admin, 1, ["horário, preços"], [])).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PublicarAsync(admin, 1, ["hor​ario"], [])).StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("assuntos where tenant_id = @tenant"));

        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["Horário", "precos"], ["desconto"])).StatusCode);
        Assert.Equal(3L, await amb.ContarAsync("assuntos where tenant_id = @tenant and origem = 'politica'"));

        // Aprovar conhecimento de "horario" reaproveita o mesmo assunto (mesma chave), sem duplicar.
        var item = await SugerirAsync(admin, "horario", Horario);
        Assert.Equal(HttpStatusCode.OK, (await AprovarPublicoAsync(admin, item)).StatusCode);
        Assert.Equal(3L, await amb.ContarAsync("assuntos where tenant_id = @tenant"));
        Assert.Equal(await amb.ConsultarAsync<Guid>($"select id from assuntos where tenant_id = @tenant and chave = '{NomeAssunto.Chave("Horário")}'"),
            await amb.ConsultarAsync<Guid>($"select assunto_id from itens_conhecimento where id = '{item}'"));

        // Histórico do tratamento por versão.
        var versoes = await admin.GetFromJsonAsync<JsonElement>("/supervisao/politica/versoes");
        Assert.Equal(2, versoes[0].GetProperty("versao").GetInt32());
        Assert.Contains(versoes[0].GetProperty("assuntosAutonomos").EnumerateArray(), x => x.GetString() == "Horário");
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    public async Task Banco_nao_deixa_aplicacao_nem_atendente_cadastrar_assunto()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);

        // Nenhum papel da aplicação insere direto no catálogo.
        foreach (var papel in new[] { "app_teste", "supervisao_teste", "worker_teste" })
        {
            await using var c = new NpgsqlConnection(banco.ConnectionString(papel));
            await c.OpenAsync();
            await using (var set = new NpgsqlCommand($"select set_config('app.tenant_id', '{amb.TenantId}', false)", c))
            {
                await set.ExecuteNonQueryAsync();
            }

            await using var cmd = new NpgsqlCommand($"insert into assuntos (tenant_id, nome, chave, origem) values ('{amb.TenantId}', 'x', 'x', 'migracao')", c);
            var e = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, e.SqlState);
        }

        // A função exige supervisor ou administrador comprovado na transação: o atendente é recusado.
        var (atendente, chave) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using (var c = new NpgsqlConnection(banco.ConnectionString("supervisao_teste")))
        {
            await c.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            await using (var set = new NpgsqlCommand($"select set_config('app.tenant_id', '{amb.TenantId}', true)", c, tx))
            {
                await set.ExecuteNonQueryAsync();
            }

            await using (var auth = new NpgsqlCommand("select * from autenticar_transacao(@k)", c, tx))
            {
                auth.Parameters.AddWithValue("k", chave);
                await auth.ExecuteNonQueryAsync();
            }

            await using var cmd = new NpgsqlCommand($"select garantir_assunto('{amb.TenantId}', 'Sábados', 'sabados', 'aprovacao')", c, tx);
            var e = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteScalarAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, e.SqlState);
        }

        _ = atendente;
        Assert.Equal(0L, await amb.ContarAsync("assuntos where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Catalogo_e_cadastro_ficam_isolados_entre_empresas()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        await using var apiA = a.Api();
        await using var apiB = b.Api();
        var adminA = apiA.Cliente(a.ChaveSupervisor);
        var adminB = apiB.Cliente(b.ChaveSupervisor);

        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(adminA, 1, ["exclusivo de A"], [])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminA.PutAsJsonAsync("/supervisao/empresa", new { versaoEsperada = 0, nomeFantasia = "Empresa A", fusoHorario = "America/Manaus" })).StatusCode);

        var catalogoB = await adminB.GetFromJsonAsync<JsonElement>("/supervisao/assuntos");
        Assert.DoesNotContain(catalogoB.EnumerateArray(), x => x.GetProperty("nome").GetString() == "exclusivo de A");
        var cadastroB = await adminB.GetFromJsonAsync<JsonElement>("/supervisao/empresa");
        Assert.Equal(JsonValueKind.Null, cadastroB.GetProperty("perfil").ValueKind);
        Assert.Equal(b.TenantId, cadastroB.GetProperty("empresaId").GetGuid());

        // A função recusa cadastrar assunto para outra empresa, mesmo com identidade comprovada.
        await using var c = new NpgsqlConnection(banco.ConnectionString("supervisao_teste"));
        await c.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand($"select set_config('app.tenant_id', '{b.TenantId}', true)", c, tx))
        {
            await set.ExecuteNonQueryAsync();
        }

        await using (var auth = new NpgsqlCommand("select * from autenticar_transacao(@k)", c, tx))
        {
            auth.Parameters.AddWithValue("k", b.ChaveSupervisor);
            await auth.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand($"select garantir_assunto('{a.TenantId}', 'invasor', 'invasor', 'politica')", c, tx);
        var e = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteScalarAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, e.SqlState);
    }

    // ------------------------------------------------------------------ o catálogo não concede nada

    [Fact]
    [Trait("Regra", "INV-9")]
    [Trait("Regra", "INV-25")]
    public async Task Assunto_do_catalogo_fora_da_politica_nao_vai_ao_contexto_nem_passa_no_validador()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        // "sabados" entra no catálogo (aprovado), mas não está em nenhuma lista da política.
        var item = await SugerirAsync(admin, "sabados", "Atendimento aos sábados só com agendamento.");
        Assert.Equal(HttpStatusCode.OK, (await AprovarPublicoAsync(admin, item)).StatusCode);
        var assuntosAntes = await amb.ContarAsync("assuntos where tenant_id = @tenant");

        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Atendimento aos sábados só com agendamento.", "sabados")));
        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Vocês atendem sábado?"));

        Assert.Equal(ResultadoProcessamento.Transferida, r);
        Assert.DoesNotContain(motor.Contextos.Single().AssuntosAutonomos, a => NomeAssunto.Chave(a) == "sabados");
        // O item aprovado continua elegível (comportamento existente); quem barra a citação é o validador.
        Assert.Equal("AssuntoNaoAutorizado", await amb.ConsultarAsync<string>("select motivo from decisoes_envio where tenant_id = @tenant and tipo = 'resposta'"));
        // O assunto declarado não estava na política: a decisão não aponta assunto e nada novo entra no catálogo.
        Assert.Null(await amb.ConsultarAsync<Guid?>("select assunto_id from decisoes_envio where tenant_id = @tenant and tipo = 'resposta'"));
        Assert.Equal(assuntosAntes, await amb.ContarAsync("assuntos where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-8")]
    public async Task Decisao_registra_o_assunto_do_catalogo_quando_esta_na_politica()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["horario", "precos"], ["desconto"])).StatusCode);
        await amb.ConhecimentoAsync("horario", Horario);

        var r = await amb.Orquestrador(new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, Horario, "horario"))))
            .ProcessarAsync(amb.Mensagem("Vocês atendem sábado?"));

        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, r);
        Assert.Equal(await amb.ConsultarAsync<Guid>("select id from assuntos where tenant_id = @tenant and chave = 'horario'"),
            await amb.ConsultarAsync<Guid>("select assunto_id from decisoes_envio where tenant_id = @tenant and tipo = 'resposta'"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-21")]
    public async Task Autorizar_o_assunto_nao_amplia_o_escopo_do_conhecimento_de_cliente()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var conversa = await amb.ConversaAtendidaPelaIaAsync(Horario);
        var cliente = await amb.ConsultarAsync<Guid>($"select cliente_id from conversas where id = '{conversa}'");
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        // Conhecimento do cliente no número, nascido em atendimento; o assunto passa a "responde sozinha".
        await amb.ConhecimentoAsync("retorno", "O retorno sai em dois dias úteis.", escopo: TipoEscopo.Cliente, escopoRef: cliente, escopoNumero: numero);
        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["horario", "precos", "retorno"], ["desconto"])).StatusCode);

        // Outro cliente, no mesmo número: o item do primeiro não vai ao contexto.
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "O retorno sai em dois dias úteis.", "retorno")));
        var outro = amb.Mensagem("Quando sai meu retorno?") with { WaIdCliente = "5548999990003" };
        var r = await amb.Orquestrador(motor).ProcessarAsync(outro);

        Assert.Equal(ResultadoProcessamento.Transferida, r); // citar o item de outro cliente é bloqueado
        Assert.DoesNotContain(motor.Contextos.Single().Conhecimentos, k => k.Assunto == "retorno");

        // Controle positivo (revisão final, guardiao 4): o próprio cliente, no mesmo número, recebe o item.
        var dono = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "O retorno sai em dois dias úteis.", "retorno")));
        await amb.Orquestrador(dono).ProcessarAsync(amb.Mensagem("Quando sai meu retorno?"));
        Assert.Contains(dono.Contextos.Single().Conhecimentos, k => k.Assunto == "retorno");
        Assert.Equal(0L, await amb.ContarAsync("outbox o join decisoes_envio d on d.id = o.decisao_id and d.tipo = 'resposta' join conversas c on c.id = o.conversa_id join clientes cl on cl.id = c.cliente_id where o.tenant_id = @tenant and cl.wa_id = '5548999990003'"));
    }

    // ------------------------------------------------------------------ aviso de encaminhamento (MEL-072)
    [Fact]
    [Trait("Regra", "INV-6")]
    public void Politica_sem_o_campo_do_aviso_continua_enviando_e_o_desligado_sobrevive_a_ida_e_volta()
    {
        var tenant = Guid.NewGuid();
        Assert.True(PoliticaJson.Ler(tenant, 1, """{"assuntosAutonomos":["horario"]}""").EnviarAvisoTransferencia);

        var desligado = PoliticaJson.Ler(tenant, 1, """{"assuntosAutonomos":["horario"],"enviarAvisoTransferencia":false}""");
        Assert.False(desligado.EnviarAvisoTransferencia);
        Assert.False(PoliticaJson.Ler(tenant, 2, PoliticaJson.Serializar(desligado)).EnviarAvisoTransferencia);
    }


    [Fact]
    [Trait("Regra", "INV-3")]
    [Trait("Regra", "INV-6")]
    public async Task Aviso_desligado_transfere_e_sinaliza_sem_enviar_nem_gravar_bloqueio()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco, p => p.EnviarAviso = false);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));

        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Quero falar sobre outra coisa."));
        var ciclo = await amb.Worker().ProcessarProximoAsync();

        Assert.Equal(ResultadoProcessamento.Transferida, r);
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
        Assert.Equal(ResultadoCiclo.FilaVazia, ciclo);
        Assert.Empty(amb.Gateway.Enviadas);
        Assert.Equal(0L, await amb.ContarAsync("decisoes_envio where tenant_id = @tenant and tipo = 'aviso_transferencia'"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'aviso_transferencia_desligado'"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Aviso_ligado_continua_saindo_so_com_o_texto_aprovado()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));

        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Quero falar sobre outra coisa."));
        var ciclo = await amb.Worker().ProcessarProximoAsync();

        Assert.Equal(ResultadoCiclo.Enviada, ciclo);
        Assert.Equal("Vou encaminhar sua mensagem para nossa equipe.", Assert.Single(amb.Gateway.Enviadas).Texto);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Aviso_na_fila_e_cancelado_sem_nova_transferencia_se_a_politica_desligar()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Quero falar sobre outra coisa."));
        var versao = await amb.VersaoConversaAsync();

        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["horario", "precos"], ["desconto"], enviarAviso: false)).StatusCode);
        var ciclo = await amb.Worker().ProcessarProximoAsync();

        Assert.Equal(ResultadoCiclo.Cancelada, ciclo);
        Assert.Empty(amb.Gateway.Enviadas);
        Assert.Equal("aviso de encaminhamento desligado na política", await amb.ConsultarAsync<string>("select motivo from outbox where tenant_id = @tenant"));
        Assert.Equal(versao, await amb.VersaoConversaAsync());
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    // ------------------------------------------------------------------ resposta na fila com assunto retirado

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-9")]
    public async Task Resposta_na_fila_e_cancelada_se_o_assunto_sair_de_responde_sozinha()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        await amb.ConhecimentoAsync("horario", Horario);
        var r = await amb.Orquestrador(new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, Horario, "horario"))))
            .ProcessarAsync(amb.Mensagem("Qual o horário?"));
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, r);

        // O administrador passa "horario" para "exige humano" antes do envio.
        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["precos"], ["desconto", "horario"])).StatusCode);
        var ciclo = await amb.Worker().ProcessarProximoAsync();

        Assert.Equal(ResultadoCiclo.Cancelada, ciclo);
        Assert.Empty(amb.Gateway.Enviadas);
        Assert.Equal("assunto da fonte deixou de ser autorizado na política", await amb.ConsultarAsync<string>("select motivo from outbox where tenant_id = @tenant"));
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    [Fact]
    [Trait("Regra", "INV-9")]
    public async Task Esclarecimento_na_fila_nao_sai_se_o_assunto_passar_a_exigir_humano()
    {
        // Revisão final (guardiao 3): assunto que exige humano não é esclarecido, nem na corrida entre decisão e envio.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 1, ["horario", "precos"], ["desconto"])).StatusCode);
        var json = JsonSerializer.Serialize(new { tipo = "esclarecimento", intencao = "outro", texto = "Entendi. Qual dia você quer saber?", fontes = Array.Empty<string>(), assunto = "horario" });
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await amb.Orquestrador(new MotorFalso(_ => Task.FromResult(json))).ProcessarAsync(amb.Mensagem("vocês abrem?")));
        Assert.NotNull(await amb.ConsultarAsync<Guid?>("select assunto_id from decisoes_envio where tenant_id = @tenant and tipo = 'resposta'"));

        Assert.Equal(HttpStatusCode.OK, (await PublicarAsync(admin, 2, ["precos"], ["desconto", "horario"])).StatusCode);
        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        Assert.Empty(amb.Gateway.Enviadas);
        Assert.Equal("assunto do esclarecimento passou a exigir humano", await amb.ConsultarAsync<string>("select motivo from outbox where tenant_id = @tenant"));
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    // ------------------------------------------------------------------ cadastro da empresa e fuso (MEL-035)

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Cadastro_da_empresa_e_gravado_so_pelo_administrador_com_fuso_da_lista()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        var (_, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        // Todo papel vê a empresa em uso e que o cadastro ainda não foi feito.
        var visto = await api.Cliente(chaveAtendente).GetFromJsonAsync<JsonElement>("/supervisao/empresa");
        Assert.Equal(amb.TenantId, visto.GetProperty("empresaId").GetGuid());
        Assert.Equal("Empresa de teste", visto.GetProperty("nomeCadastroPlataforma").GetString());
        Assert.Equal(JsonValueKind.Null, visto.GetProperty("perfil").ValueKind);

        var corpo = new { versaoEsperada = 0, nomeFantasia = "Clínica Exemplo", fusoHorario = "America/Sao_Paulo" };
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Cliente(chaveAtendente).PutAsJsonAsync("/supervisao/empresa", corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Cliente(chaveSupervisor).PutAsJsonAsync("/supervisao/empresa", corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PutAsJsonAsync("/supervisao/empresa", corpo with { fusoHorario = "Europe/Lisbon" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PutAsJsonAsync("/supervisao/empresa", corpo with { nomeFantasia = " " })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/supervisao/empresa", corpo)).StatusCode);
        // Sem recadastro: a mesma versão esperada de novo é conflito (outra aba ou outro administrador).
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/supervisao/empresa", corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/supervisao/empresa", corpo with { versaoEsperada = 1, fusoHorario = "America/Manaus" })).StatusCode);
        var lido = await admin.GetFromJsonAsync<JsonElement>("/supervisao/empresa");
        Assert.Equal(2, lido.GetProperty("perfil").GetProperty("versao").GetInt32());
        Assert.Equal("America/Manaus", lido.GetProperty("perfil").GetProperty("fusoHorario").GetString());
        Assert.Equal(2L, await amb.ContarAsync("perfis_empresa where tenant_id = @tenant"));

        // O banco também recusa gravar em nome de outro usuário ou sem administrador.
        await using var c = new NpgsqlConnection(banco.ConnectionString("supervisao_teste"));
        await c.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand($"select set_config('app.tenant_id', '{amb.TenantId}', true)", c, tx))
        {
            await set.ExecuteNonQueryAsync();
        }

        await using (var auth = new NpgsqlCommand("select * from autenticar_transacao(@k)", c, tx))
        {
            auth.Parameters.AddWithValue("k", chaveAtendente);
            await auth.ExecuteNonQueryAsync();
        }

        await using var cmd = new NpgsqlCommand(
            $"insert into perfis_empresa (tenant_id, versao, nome_fantasia, fuso_horario, gravado_por) values ('{amb.TenantId}', 3, 'X', 'America/Sao_Paulo', '{amb.Supervisor.Id}')", c, tx);
        await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public async Task Fuso_do_cadastro_define_a_data_informada_e_nao_reabre_conhecimento_vencido()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        await amb.ConhecimentoAsync("horario", Horario);
        // Vencido há um minuto (instante absoluto): nenhum fuso o traz de volta.
        await amb.ConhecimentoAsync("precos", "Consulta: R$ 100.", classificacoes: [Classificacao.Temporario], validoAte: AmbientePipeline.Inicio.AddMinutes(-1));
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/supervisao/empresa", new { versaoEsperada = 0, nomeFantasia = "Ilha", fusoHorario = "America/Noronha" })).StatusCode);

        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, Horario, "horario")));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?"));

        var temporal = motor.Contextos.Single().Temporal!;
        Assert.Equal("America/Noronha", temporal.Fuso);
        Assert.Equal(TimeSpan.FromHours(-2), temporal.AgoraLocal.Offset);
        Assert.DoesNotContain(motor.Contextos.Single().Conhecimentos, k => k.Assunto == "precos");
        Assert.DoesNotContain("Ilha", JsonSerializer.Serialize(motor.Contextos.Single()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_cadastro_vale_o_fuso_padrao_do_processo()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, Horario, "horario")));

        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?"));

        Assert.Equal(ProcessadorMensagemRecebida.FusoPadrao, motor.Contextos.Single().Temporal!.Fuso);
    }

    // ------------------------------------------------------------------ chave do backfill

    /// <summary>
    /// A chave em SQL da migração 0016 (usada só no backfill) é igual à do C# para os nomes do laboratório e as formas
    /// comuns (acentos, cedilha, maiúsculas, espaços, compatibilidade). A expressão é a mesma do script.
    /// </summary>
    [Theory]
    [InlineData("horario")]
    [InlineData("Horário")]
    [InlineData("  Informações   de processos ")]
    [InlineData("CONVÊNIOS")]
    [InlineData("Sábados heqvoxaj")]
    [InlineData("Prazo de retorno 1797279778579")]
    [InlineData("ﬁnanceiro")]
    [InlineData("Ｈｏｒáｒｉｏ")]
    [InlineData("Açúcar e Pão")]
    [InlineData("endereço da clínica")]
    public async Task Chave_sql_do_backfill_igual_a_do_validador(string nome)
    {
        await using var c = new NpgsqlConnection(banco.ConnectionStringAdmin);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            select btrim(regexp_replace(
                     lower(normalize(regexp_replace(normalize(normalize(@p, NFKC), NFD), '[̀-ͯ]', '', 'g'), NFC) collate "pg_c_utf8"),
                     '\s+', ' ', 'g'))
            """, c);
        cmd.Parameters.AddWithValue("p", nome);
        Assert.Equal(NomeAssunto.Chave(nome), (string)(await cmd.ExecuteScalarAsync())!);
    }

    // ------------------------------------------------------------------ auxiliares

    private static Task<HttpResponseMessage> PublicarAsync(HttpClient h, int versaoEsperada, string[] autonomos, string[] humano, bool enviarAviso = true) =>
        h.PutAsJsonAsync("/supervisao/politica", new
        {
            versaoEsperada,
            conteudo = new
            {
                assuntosAutonomos = autonomos,
                assuntosExigemHumano = humano,
                classificacoesPermitidas = new[] { "Publico", "Temporario", "Cliente" },
                enviarConhecimentoClienteAoModelo = true,
                textoAvisoTransferencia = "Vou encaminhar sua mensagem para nossa equipe.",
                enviarAvisoTransferencia = enviarAviso,
            },
        });

    private static async Task<Guid> SugerirAsync(HttpClient h, string assunto, string conteudo)
    {
        var r = await h.PostAsJsonAsync("/supervisao/conhecimento", new { assunto, conteudo });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.JsonAsync()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> AprovarPublicoAsync(HttpClient h, Guid item) =>
        h.PostAsJsonAsync($"/supervisao/conhecimento/{item}/aprovar",
            new { versaoProposta = 1, permissoes = new { classificacoes = new[] { "Publico" }, escopoTipo = "Empresa" } });
}
