using System.Globalization;
using System.Net;
using System.Text;
using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Criptografia;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Integracao.Testes.Supervisao;

namespace Seceletesc.Integracao.Testes.WhatsApp;

/// <summary>
/// M1 (decisão 34; plano técnico, seção 4.13): contas do WhatsApp por empresa. Credencial cifrada por empresa e WABA,
/// lida só pelo envio e só com as três etapas do número cumpridas (conta conectada com credencial, autorização
/// operacional, envio habilitado). Conversa por número (decisão 35) e número inativo sem IA (decisão 36). Nada fala com a Meta.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class ContasWhatsAppTestes(BancoFixture banco)
{
    private const string Operador = "Operador de teste";
    private const string Token = "token-de-teste-EAAG0123456789abcdef";
    private static readonly CifradorCredenciais Cifrador = new(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    // ------------------------------------------------------------------ cifragem

    [Fact]
    [Trait("Regra", "INV-10")]
    public void Credencial_cifrada_so_decifra_na_mesma_empresa_WABA_e_chave()
    {
        var tenant = Guid.NewGuid();
        var cifrado = Cifrador.Cifrar(Token, tenant, "111111");

        Assert.Equal(Token, Cifrador.Decifrar(cifrado, tenant, "111111"));
        Assert.Null(Cifrador.Decifrar(cifrado, Guid.NewGuid(), "111111"));
        Assert.Null(Cifrador.Decifrar(cifrado, tenant, "222222"));
        Assert.Null(new CifradorCredenciais(new byte[32]).Decifrar(cifrado, tenant, "111111"));
        cifrado[^1] ^= 1;
        Assert.Null(Cifrador.Decifrar(cifrado, tenant, "111111"));
        Assert.DoesNotContain("EAAG", Encoding.UTF8.GetString(Cifrador.Cifrar(Token, tenant, "111111")), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public void Chave_das_credenciais_invalida_nao_gera_cifrador()
    {
        Assert.Null(CifradorCredenciais.DaConfiguracao(null));
        Assert.Null(CifradorCredenciais.DaConfiguracao("nao-e-base64"));
        Assert.Null(CifradorCredenciais.DaConfiguracao(Convert.ToBase64String(new byte[16])));
        Assert.NotNull(CifradorCredenciais.DaConfiguracao(CifradorCredenciais.GerarChaveBase64()));
    }

    // ------------------------------------------------------------------ três etapas

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Credencial_so_sai_para_o_envio_com_as_tres_etapas_do_numero()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var repo = new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador);
        var waba = NovoId();
        var numero = NovoId();

        await OperacoesPlataforma.ConectarContaAsync(banco.ConnectionStringDono, amb.TenantId, waba, null, Operador);
        await OperacoesPlataforma.RegistrarNumeroAsync(banco.ConnectionStringDono, amb.TenantId, numero, waba, Operador);
        Assert.Null(await repo.ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));

        await OperacoesPlataforma.RegistrarCredencialAsync(banco.ConnectionStringDono, Cifrador, amb.TenantId, waba, Token, Operador);
        Assert.Null(await repo.ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));

        await OperacoesPlataforma.AutorizarOperacaoAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "cliente conferido", true);
        Assert.Null(await repo.ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));

        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "autorizado pelo Victor", true);
        var credencial = await repo.ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default);

        Assert.NotNull(credencial);
        Assert.Equal(Token, credencial.Token);
        Assert.Equal(waba, credencial.WabaId);
        Assert.DoesNotContain(Token, credencial.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Numero_novo_comeca_com_envio_desligado()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb, habilitar: false);

        Assert.False(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
        Assert.Null(await new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Habilitar_envio_sem_autorizacao_operacional_ou_sem_credencial_e_recusado()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);

        // Conta com credencial, mas número sem autorização operacional.
        var (_, semAutorizacao) = await NumeroProntoAsync(amb, autorizar: false, habilitar: false);
        var erroAutorizacao = await Assert.ThrowsAsync<PostgresException>(() =>
            OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, semAutorizacao, Operador, "teste", true));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erroAutorizacao.SqlState);

        // Número autorizado, mas a conta não tem credencial vigente.
        var waba = NovoId();
        var semCredencial = NovoId();
        await OperacoesPlataforma.ConectarContaAsync(banco.ConnectionStringDono, amb.TenantId, waba, null, Operador);
        await OperacoesPlataforma.RegistrarNumeroAsync(banco.ConnectionStringDono, amb.TenantId, semCredencial, waba, Operador);
        await OperacoesPlataforma.AutorizarOperacaoAsync(banco.ConnectionStringDono, amb.TenantId, semCredencial, Operador, "cliente conferido", true);
        var erroCredencial = await Assert.ThrowsAsync<PostgresException>(() =>
            OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, semCredencial, Operador, "teste", true));
        Assert.Equal("P0001", erroCredencial.SqlState);

        Assert.Equal(0L, await Escalar<long>($"select count(*) from tenant_numeros_whatsapp where phone_number_id in ('{semAutorizacao}', '{semCredencial}') and envio_habilitado"));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("", "motivo")]
    [InlineData("Operador", "")]
    public async Task Autorizar_e_habilitar_exigem_operador_e_motivo(string operador, string motivo)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb, autorizar: false, habilitar: false);

        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            OperacoesPlataforma.AutorizarOperacaoAsync(banco.ConnectionStringDono, amb.TenantId, numero, operador, motivo, true));

        Assert.Equal("P0001", erro.SqlState);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Revogar_a_autorizacao_desliga_o_envio()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);

        await OperacoesPlataforma.AutorizarOperacaoAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "contrato suspenso", false);

        Assert.False(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
        Assert.Null(await new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-15")]
    public async Task Desconectar_a_conta_revoga_a_credencial_e_desliga_o_envio_com_registro()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero) = await NumeroProntoAsync(amb);

        await OperacoesPlataforma.DesconectarContaAsync(banco.ConnectionStringDono, amb.TenantId, waba, Operador, "cliente encerrou o contrato");

        Assert.Null(await new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));
        Assert.False(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
        Assert.Equal(0L, await Escalar<long>($"select count(*) from credenciais_whatsapp where waba_id = '{waba}' and revogada_em is null"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'conta_whatsapp_desconectada'"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'envio_whatsapp_desabilitado'"));

        // Revisão da M1, S4/G8: a autorização operacional também cai; ao reconectar, as três etapas são refeitas.
        Assert.Equal(1L, await Escalar<long>($"select count(*) from tenant_numeros_whatsapp where phone_number_id = '{numero}' and operacao_autorizada_em is null"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'operacao_whatsapp_revogada'"));
        await OperacoesPlataforma.ConectarContaAsync(banco.ConnectionStringDono, amb.TenantId, waba, null, Operador);
        await OperacoesPlataforma.RegistrarCredencialAsync(banco.ConnectionStringDono, Cifrador, amb.TenantId, waba, Token, Operador);
        var semAutorizacao = await Assert.ThrowsAsync<PostgresException>(() =>
            OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "reconexão", true));
        Assert.Equal(PostgresErrorCodes.CheckViolation, semAutorizacao.SqlState);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Nova_credencial_revoga_a_anterior()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero) = await NumeroProntoAsync(amb);

        await OperacoesPlataforma.RegistrarCredencialAsync(banco.ConnectionStringDono, Cifrador, amb.TenantId, waba, "token-novo-EAAG9876543210fedcba", Operador);

        Assert.Equal(1L, await Escalar<long>($"select count(*) from credenciais_whatsapp where waba_id = '{waba}' and revogada_em is null"));
        Assert.Equal("token-novo-EAAG9876543210fedcba", (await new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default))!.Token);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Credencial_cifrada_com_outra_chave_nao_e_usada()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var outraChave = new CifradorCredenciais(Enumerable.Repeat((byte)7, 32).ToArray());

        Assert.Null(await new RepositorioCredenciaisWhatsApp(amb.WorkerDs, outraChave).ObterParaEnvioAsync(amb.TenantId, numero, DateTimeOffset.UtcNow, default));
    }

    [Fact]
    [Trait("Regra", "INV-15")]
    public async Task Operacoes_ficam_no_historico_com_o_operador_e_sem_o_token()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await NumeroProntoAsync(amb);

        foreach (var tipo in new[] { "conta_whatsapp_conectada", "credencial_whatsapp_registrada", "numero_whatsapp_registrado", "operacao_whatsapp_autorizada", "envio_whatsapp_habilitado" })
        {
            Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = '{tipo}' and dados->>'operador' = '{Operador}'"));
        }

        Assert.Equal(0L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and dados::text like '%EAAG%'"));
    }

    [Fact]
    [Trait("Regra", "INV-15")]
    public async Task Credencial_nao_se_altera_nem_se_apaga()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, _) = await NumeroProntoAsync(amb);

        foreach (var sql in new[] { $"update credenciais_whatsapp set chave_id = '0000000000000000' where waba_id = '{waba}'", $"delete from credenciais_whatsapp where waba_id = '{waba}'" })
        {
            var erro = await Assert.ThrowsAsync<PostgresException>(() => ComoDonoAsync(amb.TenantId, sql));
            Assert.Equal("P0001", erro.SqlState);
        }
    }

    // ------------------------------------------------------------------ isolamento

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Credencial_de_numero_de_outra_empresa_nao_sai()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        var (_, numeroA) = await NumeroProntoAsync(a);

        Assert.Null(await new RepositorioCredenciaisWhatsApp(b.WorkerDs, Cifrador).ObterParaEnvioAsync(b.TenantId, numeroA, DateTimeOffset.UtcNow, default));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Conta_de_uma_empresa_nao_e_tomada_por_outra()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero) = await NumeroProntoAsync(a);

        var conta = await Assert.ThrowsAsync<PostgresException>(() => OperacoesPlataforma.ConectarContaAsync(banco.ConnectionStringDono, b.TenantId, waba, null, Operador));
        var credencial = await Assert.ThrowsAsync<PostgresException>(() => OperacoesPlataforma.RegistrarCredencialAsync(banco.ConnectionStringDono, Cifrador, b.TenantId, waba, Token, Operador));
        var numeroDeA = await Assert.ThrowsAsync<PostgresException>(() => OperacoesPlataforma.RegistrarNumeroAsync(banco.ConnectionStringDono, b.TenantId, numero, null, Operador));
        var envio = await Assert.ThrowsAsync<PostgresException>(() => OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, b.TenantId, numero, Operador, "x", false));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, conta.SqlState);
        Assert.Equal("P0001", credencial.SqlState);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, numeroDeA.SqlState);
        Assert.Equal("P0001", envio.SqlState);
        Assert.True(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Operacao_da_plataforma_exige_a_empresa_da_transacao()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);

        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            ComoDonoAsync(b.TenantId, $"select plataforma_conectar_conta('{a.TenantId}', '{NovoId()}', null, 'x')"));

        Assert.Equal("P0001", erro.SqlState);
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData("app_teste")]
    [InlineData("worker_teste")]
    [InlineData("supervisao_teste")]
    public async Task Nenhum_papel_da_aplicacao_le_a_tabela_de_credenciais(string usuario)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await NumeroProntoAsync(amb);
        await using var ds = banco.CriarDataSource(usuario, maxPool: 1);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(ds).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select token_cifrado from credenciais_whatsapp", c, tx);
            return await cmd.ExecuteScalarAsync(ct);
        }));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, erro.SqlState);
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData("app_teste")]
    [InlineData("supervisao_teste")]
    public async Task So_o_worker_pede_a_credencial_de_envio(string usuario)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await using var ds = banco.CriarDataSource(usuario, maxPool: 1);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(ds).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"select token_cifrado from credencial_envio('{numero}', now())", c, tx);
            return await cmd.ExecuteScalarAsync(ct);
        }));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, erro.SqlState);
    }

    // ------------------------------------------------------------------ conversa por número (decisão 35)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-10")]
    public async Task Cada_numero_da_empresa_tem_a_sua_conversa_com_o_contato()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero1) = await NumeroProntoAsync(amb);
        var (_, numero2) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        var orquestrador = amb.Orquestrador(motor);

        await orquestrador.ProcessarAsync(amb.Mensagem("Oi, sou eu pelo primeiro número") with { NumeroEmpresa = numero1 });
        amb.Relogio.Agora += TimeSpan.FromMinutes(1);
        await orquestrador.ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero2 });

        // O contato é um só na empresa; as conversas (histórico e contexto) são separadas por número.
        Assert.Equal(1L, await amb.ContarAsync("clientes where tenant_id = @tenant"));
        Assert.Equal(2L, await amb.ContarAsync("conversas where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync($"mensagens m join conversas cv on cv.id = m.conversa_id where m.tenant_id = @tenant and cv.numero_empresa = '{numero1}'"));
        Assert.Equal(1L, await amb.ContarAsync($"mensagens m join conversas cv on cv.id = m.conversa_id where m.tenant_id = @tenant and cv.numero_empresa = '{numero2}'"));
        // O modelo, ao responder pelo segundo número, não vê a conversa do primeiro.
        Assert.DoesNotContain(motor.Contextos[^1].Historico, h => h.TextoMascarado.Contains("primeiro número", StringComparison.Ordinal));

        // Cada resposta sai pelo número da sua conversa.
        await amb.Worker().ProcessarProximoAsync();
        await amb.Worker().ProcessarProximoAsync();
        Assert.Equal(new[] { numero1, numero2 }.Order(StringComparer.Ordinal), amb.Gateway.NumerosOrigem.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    public async Task Eco_do_app_poe_sob_controle_humano_so_a_conversa_daquele_numero()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero1) = await NumeroProntoAsync(amb);
        var (_, numero2) = await NumeroProntoAsync(amb);
        var orquestrador = amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}")));
        await orquestrador.RegistrarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero1 });
        await orquestrador.RegistrarAsync(amb.Mensagem("Oi de novo") with { NumeroEmpresa = numero2 });

        await orquestrador.RegistrarEcoAsync(amb.TenantId, amb.Mensagem("x").WaIdCliente, "Respondi pelo celular", "text", "wamid.eco." + Guid.NewGuid().ToString("N"), amb.Relogio.Agora, numero2);

        Assert.Equal("Automatico", await amb.ConsultarAsync<string>($"select estado from conversas where tenant_id = @tenant and numero_empresa = '{numero1}'"));
        Assert.Equal("Humano", await amb.ConsultarAsync<string>($"select estado from conversas where tenant_id = @tenant and numero_empresa = '{numero2}'"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Conversa_nao_aponta_para_numero_de_outra_empresa()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        var (_, numeroB) = await NumeroProntoAsync(b, habilitar: false);

        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            a.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(a.Mensagem("Oi") with { NumeroEmpresa = numeroB }));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, erro.SqlState);
        Assert.Equal(0L, await a.ContarAsync("mensagens where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Supervisao_nao_troca_o_numero_da_conversa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero1) = await NumeroProntoAsync(amb, habilitar: false);
        var (_, numero2) = await NumeroProntoAsync(amb, habilitar: false);
        await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero1 });

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(amb.SupervisaoDs).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"update conversas set numero_empresa = '{numero2}'", c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        // A supervisão nem tem permissão na coluna; o trigger do banco é a segunda barreira.
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, erro.SqlState);
        Assert.Equal(numero1, await amb.ConsultarAsync<string>("select numero_empresa from conversas where tenant_id = @tenant"));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("outro_numero")]
    [InlineData("nulo")]
    public async Task Numero_da_conversa_nunca_muda_nem_pela_aplicacao(string caso)
    {
        // Decisão 35: misturar números numa conversa é proibido; o trigger vale para todos os papéis.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero1) = await NumeroProntoAsync(amb, habilitar: false);
        var (_, numero2) = await NumeroProntoAsync(amb, habilitar: false);
        await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).RegistrarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero1 });
        var novo = caso == "nulo" ? "null" : $"'{numero2}'";

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(amb.App).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand($"update conversas set numero_empresa = {novo}", c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        Assert.Equal("P0001", erro.SqlState);
        Assert.Equal(numero1, await amb.ConsultarAsync<string>("select numero_empresa from conversas where tenant_id = @tenant"));
    }

    // ------------------------------------------------------------------ número inativo (decisão 36)

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("sem_autorizacao")]
    [InlineData("envio_desligado")]
    [InlineData("conta_desconectada")]
    public async Task Mensagem_em_numero_inativo_e_registrada_mas_nao_vai_a_IA_nem_gera_resposta(string caso)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero) = await NumeroProntoAsync(amb, autorizar: caso != "sem_autorizacao", habilitar: caso == "conta_desconectada");
        if (caso == "conta_desconectada")
        {
            await OperacoesPlataforma.DesconectarContaAsync(banco.ConnectionStringDono, amb.TenantId, waba, Operador, "teste");
        }

        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));

        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        Assert.Empty(motor.Contextos);
        Assert.Equal(1L, await amb.ContarAsync("mensagens where tenant_id = @tenant and direcao = 'entrada'"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo'"));
        Assert.Equal(0L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant"));
        // Sem transferência automática (decisão 32: sem transferências desnecessárias); a conversa fica visível à supervisão.
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Mensagem_nao_textual_em_numero_inativo_so_e_registrada_sem_aviso_ao_cliente()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb, habilitar: false);

        var r = await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}")))
            .RegistrarNaoTextoAsync(amb.TenantId, amb.Mensagem("x").WaIdCliente, "image", "wamid.img." + Guid.NewGuid().ToString("N"), amb.Relogio.Agora, numero);

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Numero_desligado_depois_do_registro_tira_a_mensagem_da_fila_sem_ir_ao_motor()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        var orquestrador = amb.Orquestrador(motor);
        var (registro, mensagemId) = await orquestrador.RegistrarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.Registrada, registro);

        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        var r = await orquestrador.TratarAsync(amb.TenantId, mensagemId!.Value);

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        Assert.Empty(motor.Contextos);
        Assert.Equal(0L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo'"));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Numero_desligado_durante_a_geracao_descarta_o_rascunho_sem_fila_de_envio_nem_transferencia(bool rascunhoValido)
    {
        // Revisão da M1b, S4: o operador desliga o envio enquanto o motor gera. Rascunho válido não vai para a fila de
        // envio; rascunho inválido não vira transferência (com aviso ao cliente).
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(async ctx =>
        {
            await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
            return rascunhoValido ? MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario") : "{}";
        });

        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        Assert.Single(motor.Contextos);
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant"));
        Assert.Equal(0L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo'"));
    }

    // ------------------------------------------------------------------ reativação (decisão 40)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-15")]
    public async Task Mensagens_da_inatividade_ficam_no_historico_mas_nao_entram_no_contexto_da_IA_depois_da_reativacao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        var orquestrador = amb.Orquestrador(motor);
        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa,
            await orquestrador.ProcessarAsync(amb.Mensagem("Mensagem durante a pausa") with { NumeroEmpresa = numero }));

        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        await amb.AlinharRelogioAoBancoAsync();
        await orquestrador.ProcessarAsync(amb.Mensagem("Mensagem depois da reativação") with { NumeroEmpresa = numero });

        var contexto = Assert.Single(motor.Contextos);
        Assert.Equal("Mensagem depois da reativação", contexto.MensagemAResponder);
        Assert.DoesNotContain(contexto.Historico, m => m.TextoMascarado.Contains("durante a pausa", StringComparison.Ordinal));
        // Continua no histórico e na auditoria, com o marco de reativação registrado.
        Assert.Equal(1L, await amb.ContarAsync("mensagens where tenant_id = @tenant and texto_mascarado = 'Mensagem durante a pausa'"));
        Assert.Equal(1L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo'"));
        Assert.True(await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'numero_whatsapp_reativado'") >= 2);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Mensagem_da_inatividade_que_chega_depois_da_reativacao_nao_e_processada()
    {
        // Webhook atrasado: a mensagem foi enviada pelo cliente durante a inatividade, mas chega depois da reativação.
        // Nada recebido antes do marco é processado (decisão 40), nem gera transferência ou aviso.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        var enviadaNaPausa = await amb.AgoraDoBancoAsync();
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);

        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Enviada na pausa, entregue depois", em: enviadaNaPausa) with { NumeroEmpresa = numero });

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        Assert.Empty(motor.Contextos);
        Assert.Equal(1L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
        Assert.Equal(1L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo' and dados->>'motivo' = 'anterior_a_reativacao'"));
        Assert.Equal(0L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant"));
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-3")]
    public async Task Mensagem_recebida_em_operacao_e_parada_na_fila_durante_a_pausa_nao_some_depois_da_reativacao()
    {
        // Revisão da M1c, G2: a decisão 40 vale para o que foi RECEBIDO durante a inatividade. A mensagem recebida com o
        // número operacional, que ficou na fila durante a pausa, não é descartada em silêncio depois da reativação: segue
        // o fluxo normal (aqui, o rascunho inválido interrompe a automação e aciona a supervisão).
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        var orquestrador = amb.Orquestrador(motor);
        var (_, naFila) = await orquestrador.RegistrarAsync(amb.Mensagem("Registrada antes da pausa") with { NumeroEmpresa = numero });
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);

        var r = await orquestrador.TratarAsync(amb.TenantId, naFila!.Value);

        Assert.Equal(ResultadoProcessamento.Transferida, r);
        Assert.Single(motor.Contextos);
        Assert.Equal(0L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-15")]
    public async Task Marco_de_reativacao_so_muda_ao_ligar_o_envio_e_a_marca_e_imutavel()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb, habilitar: false);
        await amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))).ProcessarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero });

        await using var dono = new NpgsqlConnection(banco.ConnectionStringDono);
        await dono.OpenAsync();
        await using var recuar = new NpgsqlCommand("update tenant_numeros_whatsapp set operacional_desde = now() - interval '30 days' where phone_number_id = @p", dono);
        recuar.Parameters.AddWithValue("p", numero);
        var erroMarco = await Assert.ThrowsAsync<PostgresException>(() => recuar.ExecuteNonQueryAsync());
        var erroMarca = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(amb.App).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("delete from mensagens_fora_de_operacao", c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        Assert.Equal("P0001", erroMarco.SqlState);
        Assert.Equal("42501", erroMarca.SqlState);
        Assert.Equal(1L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
    }

    // ------------------------------------------------------------------ sinal no painel (decisão 41)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-26")]
    public async Task Painel_sinaliza_mensagem_em_numero_inativo_sem_transferir_responder_nem_acionar_a_IA()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, inativo) = await NumeroProntoAsync(amb, habilitar: false);
        var (_, ativo) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Pelo número inativo") with { NumeroEmpresa = inativo });
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = ativo });
        var conversaInativa = await amb.ConsultarAsync<Guid>($"select id from conversas where tenant_id = @tenant and numero_empresa = '{inativo}'");
        await using var api = amb.Api();
        var admin = api.Cliente(amb.ChaveSupervisor);
        var (_, chaveAtendente) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);

        var sinalizadas = await (await admin.GetAsync(new Uri("/supervisao/conversas?foraDeOperacao=true", UriKind.Relative))).JsonAsync();
        var todas = await (await admin.GetAsync(new Uri("/supervisao/conversas", UriKind.Relative))).JsonAsync();
        var detalhe = await (await admin.GetAsync(new Uri($"/supervisao/conversas/{conversaInativa}", UriKind.Relative))).JsonAsync();
        var doAtendente = await (await api.Cliente(chaveAtendente).GetAsync(new Uri("/supervisao/conversas?foraDeOperacao=true", UriKind.Relative))).JsonAsync();

        var sinal = Assert.Single(sinalizadas.EnumerateArray());
        Assert.Equal(conversaInativa, sinal.GetProperty("id").GetGuid());
        Assert.Equal(1, sinal.GetProperty("mensagensForaDeOperacao").GetInt32());
        Assert.True(sinal.GetProperty("temMensagemForaDeOperacao").GetBoolean());
        Assert.Equal("Automatico", sinal.GetProperty("estado").GetString());
        Assert.False(sinal.GetProperty("naFila").GetBoolean());
        Assert.Equal(2, todas.GetArrayLength());
        Assert.Contains(todas.EnumerateArray(), c => !c.GetProperty("temMensagemForaDeOperacao").GetBoolean());
        // Consulta humana preservada: a mensagem aparece no detalhe, marcada.
        var mensagem = Assert.Single(detalhe.GetProperty("mensagens").EnumerateArray());
        Assert.Equal("Pelo número inativo", mensagem.GetProperty("texto").GetString());
        Assert.True(mensagem.GetProperty("foraDeOperacao").GetBoolean());
        // Sem resposta, transferência nem IA na conversa do número inativo.
        Assert.Single(motor.Contextos);
        Assert.Equal(0L, await amb.ContarAsync($"outbox where tenant_id = @tenant and conversa_id = '{conversaInativa}'"));
        // Decisão 53 (M2): o atendente vê o resumo da sinalizada não atribuída, com telefone parcialmente oculto, mas
        // não o conteúdo, e não a assume fora da fila (a conversa não entra na fila).
        var resumo = Assert.Single(doAtendente.EnumerateArray());
        Assert.Equal(conversaInativa, resumo.GetProperty("id").GetGuid());
        Assert.StartsWith("****", resumo.GetProperty("waIdCliente").GetString(), StringComparison.Ordinal);
        Assert.False(resumo.GetProperty("naFila").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await api.Cliente(chaveAtendente).GetAsync(new Uri($"/supervisao/conversas/{conversaInativa}", UriKind.Relative))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Cliente(chaveAtendente).PostAsync(new Uri($"/supervisao/conversas/{conversaInativa}/assumir", UriKind.Relative), null)).StatusCode);
        Assert.Equal("Automatico", await amb.ConsultarAsync<string>($"select estado from conversas where id = '{conversaInativa}'"));
    }

    // ------------------------------------------------------------------ conhecimento do cliente por número (decisão 39)

    [Theory]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-17")]
    [InlineData("cliente_sem_numero")]
    [InlineData("empresa_com_numero")]
    [InlineData("numero_de_outra_empresa")]
    public async Task Banco_exige_o_numero_da_empresa_no_escopo_de_cliente_e_so_nele(string caso)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        var numero = caso == "numero_de_outra_empresa" ? await outra.NumeroAsync() : await amb.NumeroAsync();
        await amb.ConversaAtendidaPelaIaAsync(SupervisaoApiTestes.Horario);
        var cliente = await amb.ConsultarAsync<Guid>("select id from clientes where tenant_id = @tenant");
        var (escopo, refEscopo, numeroEscopo) = caso switch
        {
            "cliente_sem_numero" => ("Cliente", (Guid?)cliente, (string?)null),
            "empresa_com_numero" => ("Empresa", null, numero),
            _ => ("Cliente", cliente, numero),
        };

        var erro = await Assert.ThrowsAsync<PostgresException>(() => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, amb.Supervisor.Id, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("""
                insert into itens_conhecimento (id, tenant_id, assunto, status, versao_vigente) values (@i, @t, 'agenda', 'Rev', 1);
                insert into versoes_conhecimento (item_id, versao, tenant_id, conteudo, classificacoes, escopo_tipo, escopo_ref, escopo_numero, origem, proposta_por)
                values (@i, 1, @t, 'Retorno na terça.', '{}', @e, @er, @en, 'contornando a API', @u)
                """, c, tx);
            cmd.Parameters.AddWithValue("i", Guid.NewGuid());
            cmd.Parameters.AddWithValue("t", amb.TenantId);
            cmd.Parameters.AddWithValue("e", escopo);
            cmd.Parameters.AddWithValue("er", (object?)refEscopo ?? DBNull.Value);
            cmd.Parameters.Add(new NpgsqlParameter("en", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)numeroEscopo ?? DBNull.Value });
            cmd.Parameters.AddWithValue("u", amb.Supervisor.Id);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        Assert.Equal(caso == "numero_de_outra_empresa" ? "23503" : "P0001", erro.SqlState);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-17")]
    [Trait("Regra", "INV-21")]
    public async Task Conhecimento_vindo_de_um_cliente_nao_passa_para_outro_numero_sem_o_administrador()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero1 = await amb.NumeroAsync();
        var numero2 = await amb.NumeroAsync();
        await amb.ConversaAtendidaPelaIaAsync(SupervisaoApiTestes.Horario);
        var conversa = await amb.ConsultarAsync<Guid>("select id from conversas where tenant_id = @tenant");
        var cliente = await amb.ConsultarAsync<Guid>("select id from clientes where tenant_id = @tenant");
        var (supervisor, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Supervisor);

        var deOutroNumero = await amb.Conhecimento.SugerirAsync(amb.Supervisor, "agenda", "Prefere ser atendido à tarde.",
            new PermissoesConhecimento(null, "Cliente", cliente, null, numero2), conversa);
        var semNumero = await amb.Conhecimento.SugerirAsync(amb.Supervisor, "agenda", "Prefere ser atendido à tarde.",
            new PermissoesConhecimento(null, "Cliente", cliente, null), null);
        var item = (await amb.Conhecimento.SugerirAsync(amb.Supervisor, "agenda", "Prefere ser atendido à tarde.",
            new PermissoesConhecimento(null, "Cliente", cliente, null, numero1), conversa)).Id!.Value;
        var supervisorTroca = await amb.Conhecimento.AprovarAsync(supervisor, item, 1, new PermissoesConhecimento(["Publico"], "Cliente", cliente, null, numero2));
        var direto = await Assert.ThrowsAsync<PostgresException>(() => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, supervisor.Id, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("""
                insert into versoes_conhecimento (item_id, versao, tenant_id, conteudo, classificacoes, escopo_tipo, escopo_ref, escopo_numero, origem, aprovada_por, aprovada_em)
                values (@i, 2, @t, 'Prefere ser atendido à tarde.', '{Publico}', 'Cliente', @cl, @n, 'contornando a API', @u, now())
                """, c, tx);
            cmd.Parameters.AddWithValue("i", item);
            cmd.Parameters.AddWithValue("t", amb.TenantId);
            cmd.Parameters.AddWithValue("cl", cliente);
            cmd.Parameters.AddWithValue("n", numero2);
            cmd.Parameters.AddWithValue("u", supervisor.Id);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));
        var supervisorMantem = await amb.Conhecimento.AprovarAsync(supervisor, item, 1, new PermissoesConhecimento(["Publico"], "Cliente", cliente, null, numero1));

        Assert.Equal(SituacaoOperacao.Invalida, deOutroNumero.Situacao);
        Assert.Equal(SituacaoOperacao.Invalida, semNumero.Situacao);
        Assert.Equal(SituacaoOperacao.Proibida, supervisorTroca.Situacao);
        Assert.Equal("P0001", direto.SqlState);
        Assert.Equal(SituacaoOperacao.Ok, supervisorMantem.Situacao);
        Assert.Equal(numero1, await amb.ConsultarAsync<string>($"select escopo_numero from versoes_conhecimento where item_id = '{item}' and versao = 2"));
    }

    [Fact]
    [Trait("Regra", "INV-20")]
    public async Task Conhecimento_de_cliente_aprovado_sem_numero_nao_e_usado_e_vai_para_reavaliacao()
    {
        // Versões anteriores à decisão 39 (sem número) continuam no histórico, sem exclusão silenciosa: não são usadas e
        // aparecem na lista de reavaliação da supervisão.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        await amb.ConversaAtendidaPelaIaAsync(SupervisaoApiTestes.Horario);
        var cliente = await amb.ConsultarAsync<Guid>("select id from clientes where tenant_id = @tenant");
        var item = await amb.ConhecimentoAsync("agenda", "Retorno na terça.", escopo: Dominio.Conhecimento.TipoEscopo.Cliente, escopoRef: cliente, escopoNumero: numero);
        await using (var dono = new NpgsqlConnection(banco.ConnectionStringAdmin))
        {
            // Simula o dado antigo: a migração 0010 não reescreve versões (imutáveis); aqui, só para o teste, o número sai.
            await dono.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                alter table versoes_conhecimento disable trigger tg_versoes_imutaveis;
                update versoes_conhecimento set escopo_numero = null where item_id = @i;
                alter table versoes_conhecimento enable trigger tg_versoes_imutaveis;
                """, dono);
            cmd.Parameters.AddWithValue("i", item.ItemId);
            await cmd.ExecuteNonQueryAsync();
        }

        var motor = new MotorFalso(_ => Task.FromResult("{}"));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Quando é meu retorno?"));
        var reavaliar = await amb.Conhecimento.ListarAsync(amb.Supervisor, null, soReavaliacao: true);

        Assert.Equal(numero, await amb.ConsultarAsync<string>("select numero_empresa from conversas where tenant_id = @tenant")); // revisão da M1c, S7
        Assert.DoesNotContain(Assert.Single(motor.Contextos).Conhecimentos, k => k.ItemId == item.ItemId);
        Assert.Contains(reavaliar, i => i.Id == item.ItemId);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Supervisao_nao_ve_as_contas_do_WhatsApp()
    {
        // Revisão da M1, S7: menor privilégio; nenhuma rota da supervisão usa as contas.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await NumeroProntoAsync(amb, habilitar: false);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(amb.SupervisaoDs).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select waba_id from contas_whatsapp", c, tx);
            return await cmd.ExecuteScalarAsync(ct);
        }));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, erro.SqlState);
    }

    // ------------------------------------------------------------------ worker com o gateway real (revisão da M1, G4)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task Resposta_por_numero_sem_envio_habilitado_e_cancelada_e_sinalizada_sem_transferir_e_sem_chamar_a_Meta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var http = new HttpQueRegistra();
        var worker = await RespostaNaFilaAsync(amb, numero, new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ExecutarComCredencialAsync<ResultadoEnvio>));
        // O envio do número é desligado com a resposta já na fila: a barreira do envio ainda vale (decisão 36 barra a IA antes).
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);

        var r = await worker.ProcessarProximoAsync();

        Assert.Equal(Infraestrutura.Nucleo.ResultadoCiclo.Cancelada, r);
        Assert.Null(http.Uri);
        // Decisão 54 (G-I2): cancelada, registrada e sinalizada, sem transferência automática.
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
        Assert.Equal(1L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'cancelada' and motivo_codigo = 'numero_inativo'"));
        Assert.Equal(0L, await amb.ContarAsync("mensagens where tenant_id = @tenant and direcao = 'saida'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Falha_ao_ler_a_credencial_devolve_a_resposta_para_a_fila_sem_marcar_incerta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var http = new HttpQueRegistra();
        var worker = await RespostaNaFilaAsync(amb, numero, new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            CredenciaisDeTeste.Falha(new NpgsqlException("banco fora"))));

        var r = await worker.ProcessarProximoAsync();

        Assert.Equal(Infraestrutura.Nucleo.ResultadoCiclo.DevolvidaParaFila, r);
        Assert.Null(http.Uri);
        Assert.Equal(1L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'pendente'"));
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'incerta'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Sem_chave_das_credenciais_a_resposta_e_cancelada_e_vai_para_supervisao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var worker = await RespostaNaFilaAsync(amb, numero, new GatewaySemCredenciais());

        Assert.Equal(Infraestrutura.Nucleo.ResultadoCiclo.Cancelada, await worker.ProcessarProximoAsync());
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    // ------------------------------------------------------------------ gateway com o cadastro real

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-10")]
    public async Task Gateway_envia_pelo_numero_da_conversa_com_a_credencial_da_empresa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var http = new HttpQueRegistra();
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ExecutarComCredencialAsync<ResultadoEnvio>);

        var r = await gateway.EnviarTextoAsync(amb.TenantId, numero, "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Enviada, r.Situacao);
        Assert.Equal("Bearer " + Token, http.Autorizacao);
        Assert.EndsWith("/" + numero + "/messages", http.Uri!.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Gateway_com_o_interruptor_geral_desligado_nao_le_credencial_nem_chama_a_Meta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var http = new HttpQueRegistra();
        var consultas = 0;
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = false },
            CredenciaisDeTeste.Fixa(null, () => consultas++));

        var r = await gateway.EnviarTextoAsync(amb.TenantId, numero, "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.FalhaDefinitiva, r.Situacao);
        Assert.Equal(0, consultas);
        Assert.Null(http.Uri);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Falha_ao_ler_a_credencial_e_nao_enviada_e_nao_incerta()
    {
        var http = new HttpQueRegistra();
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            CredenciaisDeTeste.Falha(new NpgsqlException("banco fora")));

        var r = await gateway.EnviarTextoAsync(Guid.NewGuid(), "123456", "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.NaoEnviada, r.Situacao);
        Assert.Null(http.Uri);
    }

    // ------------------------------------------------------------------ auxiliares

    private static string NovoId() => "9" + Random.Shared.NextInt64(10_000_000_000_000, 99_999_999_999_999).ToString(CultureInfo.InvariantCulture);

    /// <summary>Conta conectada com credencial, número ligado e, se pedido, autorizado e com envio habilitado.</summary>
    private async Task<(string Waba, string Numero)> NumeroProntoAsync(AmbientePipeline amb, bool autorizar = true, bool habilitar = true)
    {
        var waba = NovoId();
        var numero = NovoId();
        var dono = banco.ConnectionStringDono;
        await OperacoesPlataforma.ConectarContaAsync(dono, amb.TenantId, waba, null, Operador);
        await OperacoesPlataforma.RegistrarCredencialAsync(dono, Cifrador, amb.TenantId, waba, Token, Operador);
        await OperacoesPlataforma.RegistrarNumeroAsync(dono, amb.TenantId, numero, waba, Operador);
        if (autorizar)
        {
            await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero, Operador, "cliente conferido", true);
        }

        if (habilitar)
        {
            await OperacoesPlataforma.AlterarEnvioAsync(dono, amb.TenantId, numero, Operador, "autorizado para teste", true);
            await amb.AlinharRelogioAoBancoAsync();
        }

        return (waba, numero);
    }

    /// <summary>Resposta da IA aprovada pelo backend e na fila de envio, numa conversa pelo número dado; devolve o worker.</summary>
    private static async Task<Infraestrutura.Nucleo.ProcessadorEnvio> RespostaNaFilaAsync(AmbientePipeline amb, string numero, IGatewayWhatsApp gateway)
    {
        await amb.ConhecimentoAsync("horario", SupervisaoApiTestes.Horario);
        var motor = new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, SupervisaoApiTestes.Horario, "horario")));
        await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });
        Assert.Equal(1L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'pendente'"));
        return new Infraestrutura.Nucleo.ProcessadorEnvio(amb.WorkerDs, gateway, amb.Relogio, amb.Cifrador);
    }

    private async Task<T> Escalar<T>(string sql) => (T)(await banco.ConsultarComoAdminAsync(sql))!;

    private async Task ComoDonoAsync(Guid tenant, string sql)
    {
        await using var ds = NpgsqlDataSource.Create(banco.ConnectionStringDono);
        await new ExecutorTenant(ds).ExecutarAsync(tenant, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        });
    }

    private sealed class HttpQueRegistra : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }

        public string? Autorizacao { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Autorizacao = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"messages":[{"id":"wamid.m1"}]}""", Encoding.UTF8, "application/json") });
        }
    }
}
