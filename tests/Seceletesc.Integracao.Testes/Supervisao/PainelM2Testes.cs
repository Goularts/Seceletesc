using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.Criptografia;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// M2, painel (decisões 42, 43, 45, 46, 51 a 53): visto compartilhado, visibilidade do atendente, envios cancelados na
/// reativação e ocorrências do WhatsApp. Pela API real; as travas do banco são conferidas com os papéis reais.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class PainelM2Testes(BancoFixture banco)
{
    private const string Operador = "Operador de teste";
    private const string Token = "token-de-teste-EAAG0123456789abcdef";
    private const string ClienteA = "5511900007777";
    private const string ClienteB = "5511900008888";
    private static readonly CifradorCredenciais Cifrador = new(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    // ------------------------------------------------------------------ visto compartilhado (decisões 43 e 52)

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-15")]
    public async Task Visto_do_supervisor_vale_para_todos_e_nova_mensagem_restabelece_a_pendencia()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        var (conversa, m1) = await SinalizadaAsync(amb, numero, ClienteA, "Primeira no número inativo");
        var (supervisor, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        var antes = await SituacaoConversaAsync(amb, conversa);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        Assert.Contains((await ListarAsync(admin, "?sinalPendente=true")).EnumerateArray(), c => Id(c) == conversa);

        var r1 = await PostarVistoAsync(api.Cliente(chaveSupervisor), conversa, m1);
        var r2 = await PostarVistoAsync(api.Cliente(chaveSupervisor), conversa, m1);

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.DoesNotContain((await ListarAsync(admin, "?sinalPendente=true")).EnumerateArray(), c => Id(c) == conversa);
        var resumo = Assert.Single((await ListarAsync(admin, "")).EnumerateArray(), c => Id(c) == conversa);
        Assert.Equal(0, resumo.GetProperty("sinaisPendentes").GetInt32());
        var mensagem = Assert.Single((await DetalheAsync(admin, conversa)).GetProperty("mensagens").EnumerateArray(), m => m.GetProperty("id").GetGuid() == m1);
        Assert.Equal(supervisor.Id, mensagem.GetProperty("vistaPor").GetGuid());
        Assert.Equal(JsonValueKind.String, mensagem.GetProperty("vistaEm").ValueKind);
        // Idempotente: uma visualização e um evento.
        Assert.Equal(1L, await amb.ContarAsync("visualizacoes_sinal where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'sinal_visto'"));
        // Não muda estado, versão, atribuição nem retomada.
        Assert.Equal(antes, await SituacaoConversaAsync(amb, conversa));

        await SinalizadaAsync(amb, numero, ClienteA, "Segunda no número inativo");

        var pendente = Assert.Single((await ListarAsync(admin, "?sinalPendente=true")).EnumerateArray(), c => Id(c) == conversa);
        Assert.Equal(1, pendente.GetProperty("sinaisPendentes").GetInt32());
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Visto_so_vale_para_mensagem_sinalizada_da_propria_conversa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inativo = await amb.NumeroAsync(operacional: false);
        var ativo = await amb.NumeroAsync();
        await amb.AlinharRelogioAoBancoAsync();
        var (conversa, _) = await SinalizadaAsync(amb, inativo, ClienteA, "Sinalizada A");
        var (_, deOutraConversa) = await SinalizadaAsync(amb, inativo, ClienteB, "Sinalizada B");
        await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(amb.Mensagem("Normal") with { NumeroEmpresa = ativo, WaIdCliente = ClienteA });
        var naoSinalizada = await amb.ConsultarAsync<Guid>("select id from mensagens where tenant_id = @tenant and texto_mascarado = 'Normal'");
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostarVistoAsync(admin, conversa, deOutraConversa)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostarVistoAsync(admin, conversa, naoSinalizada)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostarVistoAsync(admin, conversa, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PostAsJsonAsync(new Uri($"/supervisao/conversas/{conversa}/sinais/visto", UriKind.Relative), new { mensagens = Array.Empty<Guid>() })).StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("visualizacoes_sinal where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_so_marca_a_conversa_atribuida_a_ele_e_marcar_nao_muda_estado_nem_atribuicao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        var (conversa, m1) = await SinalizadaAsync(amb, numero, ClienteA, "Sinalizada");
        var (atendente, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();

        Assert.Equal(HttpStatusCode.NotFound, (await PostarVistoAsync(api.Cliente(chaveAtendente), conversa, m1)).StatusCode);
        Assert.Equal(0L, await amb.ContarAsync("visualizacoes_sinal where tenant_id = @tenant"));

        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa)).Situacao);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AtribuirAsync(amb.Supervisor, conversa, atendente.Id)).Situacao);
        var antes = await SituacaoConversaAsync(amb, conversa);

        Assert.Equal(HttpStatusCode.OK, (await PostarVistoAsync(api.Cliente(chaveAtendente), conversa, m1)).StatusCode);

        Assert.Equal(1L, await amb.ContarAsync($"visualizacoes_sinal where tenant_id = @tenant and usuario_id = '{atendente.Id}'"));
        Assert.Equal(antes, await SituacaoConversaAsync(amb, conversa));
        Assert.Contains("Humano", antes, StringComparison.Ordinal);
        Assert.Contains(atendente.Id.ToString(), antes, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Banco_recusa_visto_em_nome_de_outro_usuario_ou_de_atendente_sem_atribuicao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        var (conversa, m1) = await SinalizadaAsync(amb, numero, ClienteA, "Sinalizada");
        var (supervisor, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        var (atendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);

        Task<int> Inserir(Guid quemOpera, Guid autor) => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, quemOpera, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("insert into visualizacoes_sinal (tenant_id, mensagem_id, conversa_id, usuario_id) values (@t, @m, @c, @u)", c, tx);
            cmd.Parameters.AddWithValue("t", amb.TenantId);
            cmd.Parameters.AddWithValue("m", m1);
            cmd.Parameters.AddWithValue("c", conversa);
            cmd.Parameters.AddWithValue("u", autor);
            return await cmd.ExecuteNonQueryAsync(ct);
        });

        var emNomeDeOutro = await Assert.ThrowsAsync<PostgresException>(() => Inserir(supervisor.Id, amb.Supervisor.Id));
        var atendenteSemAtribuicao = await Assert.ThrowsAsync<PostgresException>(() => Inserir(atendente.Id, atendente.Id));

        Assert.Equal("P0001", emNomeDeOutro.SqlState);
        Assert.Equal("P0001", atendenteSemAtribuicao.SqlState);
        Assert.Equal(0L, await amb.ContarAsync("visualizacoes_sinal where tenant_id = @tenant"));

        // O próprio supervisor, autenticado, grava (controle positivo da trava).
        Assert.Equal(1, await Inserir(supervisor.Id, supervisor.Id));
    }

    [Theory]
    [Trait("Regra", "INV-15")]
    [InlineData("update visualizacoes_sinal set vista_em = now() - interval '1 day'")]
    [InlineData("update visualizacoes_sinal set usuario_id = usuario_id")]
    [InlineData("delete from visualizacoes_sinal")]
    public async Task Visto_e_imutavel(string sql)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        var (conversa, m1) = await SinalizadaAsync(amb, numero, ClienteA, "Sinalizada");
        await using var api = amb.Api();
        Assert.Equal(HttpStatusCode.OK, (await PostarVistoAsync(api.Cliente(amb.ChaveSupervisor), conversa, m1)).StatusCode);

        // Papel da supervisão (autenticado como administrador): sem permissão.
        var supervisao = await Assert.ThrowsAsync<PostgresException>(() => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, amb.Supervisor.Id, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));
        // Dono das tabelas: a trava de imutabilidade.
        await using var dono = NpgsqlDataSource.Create(banco.ConnectionStringDono);
        var doDono = await Assert.ThrowsAsync<PostgresException>(() => new Infraestrutura.Banco.ExecutorTenant(dono).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, supervisao.SqlState);
        Assert.Equal("P0001", doDono.SqlState);
        Assert.Equal(1L, await amb.ContarAsync($"visualizacoes_sinal where tenant_id = @tenant and usuario_id = '{amb.Supervisor.Id}'"));
    }

    // ------------------------------------------------------------------ atendente (decisões 42 e 53)

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    public async Task Atendente_ve_resumo_oculto_das_sinalizadas_nao_atribuidas_sem_detalhe_e_sem_assumir()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        var (naoAtribuida, _) = await SinalizadaAsync(amb, numero, ClienteA, "Sinalizada livre");
        var (deOutro, _) = await SinalizadaAsync(amb, numero, ClienteB, "Sinalizada de outro");
        var (_, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        var (outroAtendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, deOutro)).Situacao);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AtribuirAsync(amb.Supervisor, deOutro, outroAtendente.Id)).Situacao);
        await using var api = amb.Api();
        var atendente = api.Cliente(chaveAtendente);

        var lista = await ListarAsync(atendente, "");

        var resumo = Assert.Single(lista.EnumerateArray(), c => Id(c) == naoAtribuida);
        Assert.Equal("*********7777", resumo.GetProperty("waIdCliente").GetString());
        Assert.DoesNotContain(ClienteA, lista.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(lista.EnumerateArray(), c => Id(c) == deOutro);
        Assert.DoesNotContain(ClienteB, lista.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await atendente.GetAsync(new Uri($"/supervisao/conversas/{naoAtribuida}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await atendente.GetAsync(new Uri($"/supervisao/conversas/{deOutro}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await atendente.PostAsync(new Uri($"/supervisao/conversas/{naoAtribuida}/assumir", UriKind.Relative), null)).StatusCode);
        Assert.Equal("Automatico", await EstadoAsync(amb, naoAtribuida));

        // Religar o número não põe a conversa na fila nem muda o estado.
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);

        var depois = Assert.Single((await ListarAsync(api.Cliente(amb.ChaveSupervisor), "")).EnumerateArray(), c => Id(c) == naoAtribuida);
        Assert.False(depois.GetProperty("naFila").GetBoolean());
        Assert.Equal("Automatico", depois.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, depois.GetProperty("atribuidaA").ValueKind);
        var paraAtendente = Assert.Single((await ListarAsync(atendente, "")).EnumerateArray(), c => Id(c) == naoAtribuida);
        Assert.False(paraAtendente.GetProperty("naFila").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await atendente.PostAsync(new Uri($"/supervisao/conversas/{naoAtribuida}/assumir", UriKind.Relative), null)).StatusCode);
    }

    // ------------------------------------------------------------------ envios cancelados na reativação (decisões 45 e 46)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-26")]
    public async Task Mensagem_humana_cancelada_na_reativacao_aparece_no_resumo_e_so_para_o_autor()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var (registro, _) = await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(amb.Mensagem("Quero falar com alguém") with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.Registrada, registro);
        var conversa = await amb.ConsultarAsync<Guid>($"select id from conversas where tenant_id = @tenant and numero_empresa = '{numero}'");
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa)).Situacao);
        var humana = (await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Olá, aqui é a equipe.")).Id!.Value;
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        var (_, chaveOutro) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);

        var resumo = Assert.Single((await ListarAsync(admin, "")).EnumerateArray(), c => Id(c) == conversa);
        var minhas = await (await admin.GetAsync(new Uri("/supervisao/minhas-mensagens-nao-enviadas", UriKind.Relative))).JsonAsync();
        var doOutro = await (await api.Cliente(chaveOutro).GetAsync(new Uri("/supervisao/minhas-mensagens-nao-enviadas", UriKind.Relative))).JsonAsync();

        Assert.Equal(1, resumo.GetProperty("enviosCanceladosNaReativacao").GetInt32());
        Assert.Equal("Humano", resumo.GetProperty("estado").GetString());
        var minha = Assert.Single(minhas.EnumerateArray(), m => m.GetProperty("id").GetGuid() == humana);
        Assert.Equal("anterior_a_reativacao", minha.GetProperty("motivoCodigo").GetString());
        Assert.Equal("cancelada", minha.GetProperty("status").GetString());
        Assert.Equal(conversa, minha.GetProperty("conversaId").GetGuid());
        Assert.Equal(0, doOutro.GetArrayLength());
    }

    // ------------------------------------------------------------------ ocorrências do WhatsApp (decisões 50 e 51)

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task So_o_administrador_le_as_ocorrencias_e_o_banco_aplica_a_mesma_regra()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        await banco.ConsultarComoAdminAsync($"""
            insert into ocorrencias_whatsapp (tenant_id, origem, waba_id, campo, evento, detalhe, chave)
            values ('{amb.TenantId}', 'conta', (select waba_id from tenant_numeros_whatsapp where phone_number_id = '{numero}'),
                    'account_update', 'ACCOUNT_VIOLATION', 'SCAM', '{new string('a', 48)}{Guid.NewGuid().ToString("N")[..16]}')
            """);
        var (supervisor, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        var (atendente, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();

        var doAdmin = await api.Cliente(amb.ChaveSupervisor).GetAsync(new Uri("/supervisao/whatsapp/ocorrencias", UriKind.Relative));
        var doSupervisor = await api.Cliente(chaveSupervisor).GetAsync(new Uri("/supervisao/whatsapp/ocorrencias", UriKind.Relative));
        var doAtendente = await api.Cliente(chaveAtendente).GetAsync(new Uri("/supervisao/whatsapp/ocorrencias", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, doAdmin.StatusCode);
        Assert.Contains((await doAdmin.JsonAsync()).EnumerateArray(), o => o.GetProperty("evento").GetString() == "ACCOUNT_VIOLATION");
        Assert.Equal(HttpStatusCode.Forbidden, doSupervisor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, doAtendente.StatusCode);

        // Direto no banco, autenticado: a política de RLS devolve só para o administrador.
        Task<long> Contar(Guid usuario) => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, usuario, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select count(*) from ocorrencias_whatsapp", c, tx);
            return (long)(await cmd.ExecuteScalarAsync(ct))!;
        });
        Assert.Equal(1L, await Contar(amb.Supervisor.Id));
        Assert.Equal(0L, await Contar(supervisor.Id));
        Assert.Equal(0L, await Contar(atendente.Id));
    }

    // ------------------------------------------------------------------ revisão final da M2

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task Resposta_automatica_cancelada_na_reativacao_aparece_no_resumo_sem_mudar_o_estado()
    {
        // Decisão 45: cancelada, registrada e sinalizada no painel, sem transferência.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada,
            await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero }));
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        var conversa = await amb.ConsultarAsync<Guid>($"select id from conversas where tenant_id = @tenant and numero_empresa = '{numero}'");
        await using var api = amb.Api();

        var resumo = Assert.Single((await ListarAsync(api.Cliente(amb.ChaveSupervisor), "")).EnumerateArray(), c => Id(c) == conversa);

        Assert.Equal(1, resumo.GetProperty("enviosCanceladosNaReativacao").GetInt32());
        Assert.True(resumo.GetProperty("temEnvioCanceladoNaReativacao").GetBoolean());
        Assert.Equal("Automatico", resumo.GetProperty("estado").GetString());
        Assert.False(resumo.GetProperty("naFila").GetBoolean());
        Assert.Equal(1L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'cancelada' and motivo_codigo = 'anterior_a_reativacao'"));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [InlineData(false, "numero_inativo")]          // trabalhador processa durante a pausa
    [InlineData(true, "anterior_a_reativacao")]    // trabalhador processa depois da reativação
    public async Task Decisao_54_numero_inativo_no_envio_cancela_e_sinaliza_sem_transferir_nos_dois_momentos(bool religar, string codigo)
    {
        // Decisão 54 (G-I2): mesmo desfecho (cancelada, registrada, sinalizada, sem transferência) quer o trabalhador pegue
        // a resposta durante a pausa, quer depois da reativação.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada,
            await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero }));
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        if (religar)
        {
            await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        }

        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        var conversa = await amb.ConsultarAsync<Guid>($"select id from conversas where tenant_id = @tenant and numero_empresa = '{numero}'");
        await using var api = amb.Api();
        var resumo = Assert.Single((await ListarAsync(api.Cliente(amb.ChaveSupervisor), "")).EnumerateArray(), c => Id(c) == conversa);

        Assert.Equal(1L, await amb.ContarAsync($"outbox where tenant_id = @tenant and status = 'cancelada' and motivo_codigo = '{codigo}'"));
        Assert.Equal("Automatico", resumo.GetProperty("estado").GetString());
        Assert.False(resumo.GetProperty("naFila").GetBoolean());
        Assert.Equal(0L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and conversa_id = '{conversa}' and tipo = 'transferencia_iniciada'"));
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and conversa_id = '{conversa}' and tipo = 'envio_cancelado' and dados->>'codigo' = '{codigo}'"));
        Assert.True(resumo.GetProperty(religar ? "temEnvioCanceladoNaReativacao" : "temEnvioCanceladoNumeroInativo").GetBoolean());
        Assert.Empty(amb.Gateway.NumerosOrigem);
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    [Trait("Regra", "INV-6")]
    public async Task Decisao_54_vale_so_para_resposta_automatica_a_humana_com_numero_inativo_e_cancelada_e_informada_ao_autor()
    {
        // A decisão 54 trata da resposta automática. A humana com o número inativo é cancelada, aparece para o autor e a
        // conversa continua com o humano (a liberação é recusada enquanto há resposta humana na fila).
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Quero falar com alguém") with { NumeroEmpresa = numero });
        var conversa = await amb.ConsultarAsync<Guid>($"select id from conversas where tenant_id = @tenant and numero_empresa = '{numero}'");
        await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Olá, aqui é a equipe.")).Situacao);
        await amb.Banco.ConsultarComoAdminAsync($"update outbox set status = 'cancelada' where conversa_id = '{conversa}' and autor_id is null and status = 'pendente'");
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);

        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());

        Assert.Equal(1L, await amb.ContarAsync($"outbox where tenant_id = @tenant and conversa_id = '{conversa}' and autor_id is not null and motivo_codigo = 'numero_inativo'"));
        Assert.Equal("Humano", await amb.ConsultarAsync<string>($"select estado from conversas where id = '{conversa}'"));
        await using var api = amb.Api();
        var minhas = await (await api.Cliente(amb.ChaveSupervisor).GetAsync(new Uri("/supervisao/minhas-mensagens-nao-enviadas", UriKind.Relative))).JsonAsync();
        Assert.Contains(minhas.EnumerateArray(), m => m.GetProperty("motivoCodigo").GetString() == "numero_inativo");
        Assert.Empty(amb.Gateway.NumerosOrigem);
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    [Trait("Regra", "INV-6")]
    public async Task Decisao_54_nao_muda_o_envio_incerto_que_continua_transferindo()
    {
        // Preservado: resultado incerto continua indo a um humano (decisão 54 só trata do número inativo).
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.Incerta, null, "timeout"));

        Assert.Equal(ResultadoCiclo.Incerta, await amb.Worker().ProcessarProximoAsync());

        Assert.Equal("TransferenciaPendente", await amb.ConsultarAsync<string>($"select estado from conversas where tenant_id = @tenant and numero_empresa = '{numero}'"));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task S_B7_visto_lido_no_banco_respeita_o_papel_e_a_atribuicao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        var (conversa, m1) = await SinalizadaAsync(amb, numero, ClienteA, "Sinalizada");
        var (supervisor, chaveSupervisor) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);
        var (atendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        Assert.Equal(HttpStatusCode.OK, (await PostarVistoAsync(api.Cliente(chaveSupervisor), conversa, m1)).StatusCode);

        Task<long> Ler(Guid usuario) => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, usuario, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select count(*) from visualizacoes_sinal where conversa_id = @c", c, tx);
            cmd.Parameters.AddWithValue("c", conversa);
            return (long)(await cmd.ExecuteScalarAsync(ct))!;
        });

        Assert.Equal(0L, await Ler(atendente.Id));
        Assert.Equal(1L, await Ler(supervisor.Id));
        Assert.Equal(1L, await Ler(amb.Supervisor.Id));

        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa)).Situacao);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AtribuirAsync(amb.Supervisor, conversa, atendente.Id)).Situacao);

        Assert.Equal(1L, await Ler(atendente.Id));
    }

    // ------------------------------------------------------------------ auxiliares

    private static Guid Id(JsonElement c) => c.GetProperty("id").GetGuid();

    private static async Task<JsonElement> ListarAsync(HttpClient c, string filtro)
    {
        var r = await c.GetAsync(new Uri("/supervisao/conversas" + filtro, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.JsonAsync();
    }

    private static async Task<JsonElement> DetalheAsync(HttpClient c, Guid conversa)
    {
        var r = await c.GetAsync(new Uri($"/supervisao/conversas/{conversa}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.JsonAsync();
    }

    private static Task<HttpResponseMessage> PostarVistoAsync(HttpClient c, Guid conversa, Guid mensagem) =>
        c.PostAsJsonAsync(new Uri($"/supervisao/conversas/{conversa}/sinais/visto", UriKind.Relative), new { mensagens = new[] { mensagem } });

    /// <summary>Mensagem recebida num número inativo (sinalizada, sem IA); devolve a conversa e a mensagem.</summary>
    private static async Task<(Guid Conversa, Guid Mensagem)> SinalizadaAsync(AmbientePipeline amb, string numero, string waCliente, string texto)
    {
        var (registro, _) = await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(
            amb.Mensagem(texto) with { NumeroEmpresa = numero, WaIdCliente = waCliente });
        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, registro);
        var conversa = await amb.ConsultarAsync<Guid>(
            $"select cv.id from conversas cv join clientes cl on cl.id = cv.cliente_id where cv.tenant_id = @tenant and cv.numero_empresa = '{numero}' and cl.wa_id = '{waCliente}'");
        var mensagem = await amb.ConsultarAsync<Guid>(
            $"select f.mensagem_id from mensagens_fora_de_operacao f join mensagens m on m.id = f.mensagem_id where f.tenant_id = @tenant and m.texto_mascarado = '{texto}'");
        Assert.NotEqual(Guid.Empty, mensagem);
        return (conversa, mensagem);
    }

    private static Task<string?> EstadoAsync(AmbientePipeline amb, Guid conversa) =>
        amb.ConsultarAsync<string>($"select estado from conversas where id = '{conversa}'");

    /// <summary>Estado, versão, responsável e pendência de retomada da conversa, para comparar antes e depois.</summary>
    private static async Task<string> SituacaoConversaAsync(AmbientePipeline amb, Guid conversa) =>
        (await amb.ConsultarAsync<string>(
            $"select concat_ws('|', estado, versao_estado::text, coalesce(atribuida_a::text, '-'), marcada_retomada_humana::text, coalesce(retomada_encerrada_em::text, '-')) from conversas where id = '{conversa}'"))!;

    private static string NovoId() => "9" + Random.Shared.NextInt64(10_000_000_000_000, 99_999_999_999_999).ToString(CultureInfo.InvariantCulture);

    /// <summary>Conta conectada com credencial, número autorizado e com envio ligado pelas operações da plataforma.</summary>
    private async Task<(string Waba, string Numero)> NumeroProntoAsync(AmbientePipeline amb)
    {
        var waba = NovoId();
        var numero = NovoId();
        var dono = banco.ConnectionStringDono;
        await OperacoesPlataforma.ConectarContaAsync(dono, amb.TenantId, waba, null, Operador);
        await OperacoesPlataforma.RegistrarCredencialAsync(dono, Cifrador, amb.TenantId, waba, Token, Operador);
        await OperacoesPlataforma.RegistrarNumeroAsync(dono, amb.TenantId, numero, waba, Operador);
        await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero, Operador, "cliente conferido", true);
        await OperacoesPlataforma.AlterarEnvioAsync(dono, amb.TenantId, numero, Operador, "autorizado para teste", true);
        await amb.AlinharRelogioAoBancoAsync();
        return (waba, numero);
    }
}
