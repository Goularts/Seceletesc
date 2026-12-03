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
using Seceletesc.Integracao.Testes.WhatsApp;

namespace Seceletesc.Integracao.Testes.Pipeline;

/// <summary>
/// M2, parte de envio (plano docs/desenvolvimento/marcos/m2-webhook-filas.md, seções 3 e 6; decisões 44 a 49). Cada teste
/// confere a DECISÃO do backend no banco (status e motivo_codigo do outbox, estado da conversa, eventos, fila) e as
/// chamadas ao gateway, nunca só o texto. O tempo é simulado pelo relógio falso e por updates do administrador na fila e
/// nas pausas; nenhum teste espera tempo real.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class EnvioM2Testes(BancoFixture banco)
{
    private const string Operador = "Operador de teste";
    private const string Token = "token-de-teste-EAAG0123456789abcdef";
    private const string Horario = "Atendemos de segunda a sexta, das 9h às 18h.";
    private static readonly CifradorCredenciais Cifrador = new(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    // ------------------------------------------------------------------ 2. controle preventivo (decisão 48)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [Trait("Regra", "INV-3")]
    public async Task Limite_do_numero_torna_a_mensagem_incerta_e_pausa_as_demais_do_numero_sem_gastar_tentativa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numeroA) = await NumeroProntoAsync(amb);
        var (_, numeroB) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var primeira = await RespostaNaFilaAsync(amb, motor, numeroA, "5511900000101");
        var segunda = await RespostaNaFilaAsync(amb, motor, numeroA, "5511900000102");
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.Incerta, null, "erro da Meta (HTTP 429, sem código)", null, new PausaEnvio(EscopoPausa.Numero, TipoPausa.Limite)));
        var worker = amb.Worker();

        var ciclo1 = await worker.ProcessarProximoAsync();

        Assert.Equal(ResultadoCiclo.Incerta, ciclo1);
        Assert.Equal(("incerta", "resultado_incerto"), await StatusAsync(primeira));
        Assert.Equal("TransferenciaPendente", await EstadoAsync(amb, numeroA, "5511900000101"));
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'envio_pausado' and dados->>'outbox' = '{primeira}'"));
        Assert.Equal(1L, await Escalar<long>($"select count(*) from pausas_envio where escopo = 'numero' and chave = '{numeroA}' and ate > now()"));

        // A pausa real dura segundos; o teste a prolonga pelo banco para não depender do tempo de execução.
        await banco.ConsultarComoAdminAsync($"update pausas_envio set ate = now() + interval '1 hour' where escopo = 'numero' and chave = '{numeroA}'");

        var ciclo2 = await worker.ProcessarProximoAsync();

        Assert.Equal(ResultadoCiclo.FilaVazia, ciclo2);
        Assert.Single(amb.Gateway.NumerosOrigem);
        Assert.Equal(("pendente", (string?)null), await StatusAsync(segunda));
        Assert.Equal(0, await Escalar<int>($"select tentativas from outbox where id = '{segunda}'"));
        Assert.Equal("Automatico", await EstadoAsync(amb, numeroA, "5511900000102"));

        // Pausa do número A não bloqueia o número B.
        var outroNumero = await RespostaNaFilaAsync(amb, motor, numeroB, "5511900000103");
        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal(numeroB, amb.Gateway.NumerosOrigem[^1]);
        Assert.Equal("enviada", (await StatusAsync(outroNumero)).Status);
        Assert.Equal(("pendente", (string?)null), await StatusAsync(segunda));

        // Vencida a pausa, a mensagem que esperou sai, com a primeira tentativa.
        await banco.ConsultarComoAdminAsync($"update pausas_envio set ate = now() - interval '1 second' where escopo = 'numero' and chave = '{numeroA}'");
        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(segunda)).Status);
        Assert.Equal(1, await Escalar<int>($"select tentativas from outbox where id = '{segunda}'"));
        Assert.Equal(3, amb.Gateway.NumerosOrigem.Count);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task Limite_da_conversa_pausa_so_aquela_conversa()
    {
        // 131056: escopo é o par número e cliente (a conversa); outra conversa do mesmo número segue.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var primeira = await RespostaNaFilaAsync(amb, motor, numero, "5511900000201");
        var outra = await RespostaNaFilaAsync(amb, motor, numero, "5511900000202");
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.Incerta, null, "erro da Meta", 131056, new PausaEnvio(EscopoPausa.Conversa, TipoPausa.Limite)));
        var worker = amb.Worker();

        Assert.Equal(ResultadoCiclo.Incerta, await worker.ProcessarProximoAsync());
        var conversa = await Escalar<Guid>($"select conversa_id from outbox where id = '{primeira}'");
        Assert.Equal(1L, await Escalar<long>($"select count(*) from pausas_envio where escopo = 'conversa' and chave = '{conversa}'"));
        Assert.Equal(0L, await Escalar<long>($"select count(*) from pausas_envio where escopo = 'numero' and chave = '{numero}'"));

        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(outra)).Status);
    }

    // ------------------------------------------------------------------ 3. não submetida (decisões 32 e 48)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [Trait("Regra", "INV-3")]
    public async Task Nao_submetida_volta_com_espera_crescente_e_esgotada_cancela_e_transfere_sem_aviso_nem_nova_geracao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var outbox = await RespostaNaFilaAsync(amb, motor, numero, "5511900000301");
        for (var i = 0; i < ProcessadorEnvio.MaximoTentativasEnvio; i++)
        {
            amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "sem conexão com a Meta"));
        }

        var worker = amb.Worker();
        var esperas = new List<double>();
        for (var tentativa = 1; tentativa <= ProcessadorEnvio.MaximoTentativasEnvio; tentativa++)
        {
            Assert.Equal(ResultadoCiclo.DevolvidaParaFila, await worker.ProcessarProximoAsync());
            Assert.Equal(("pendente", (string?)null), await StatusAsync(outbox));
            Assert.Equal(tentativa, await Escalar<int>($"select tentativas from outbox where id = '{outbox}'"));
            esperas.Add(await Escalar<double>($"select extract(epoch from disponivel_em - clock_timestamp())::float8 from fila_envio where outbox_id = '{outbox}'"));
            Assert.True(await Escalar<bool>($"select f.disponivel_em <= o.expira_em from fila_envio f join outbox o on o.id = f.outbox_id where f.outbox_id = '{outbox}'"));

            // Ainda esperando: nada é reservado antes da hora.
            Assert.Equal(ResultadoCiclo.FilaVazia, await worker.ProcessarProximoAsync());

            // Simula a passagem do tempo.
            await banco.ConsultarComoAdminAsync($"update fila_envio set disponivel_em = now() where outbox_id = '{outbox}'");
        }

        Assert.All(esperas, e => Assert.True(e > 0, $"espera não positiva: {e}"));
        for (var i = 1; i < esperas.Count; i++)
        {
            Assert.True(esperas[i] > esperas[i - 1], "espera não cresceu: " + string.Join(", ", esperas.Select(e => e.ToString(CultureInfo.InvariantCulture))));
        }

        // Revisão final da M2 (G-M1): o esgotamento é decidido na revalidação seguinte, sem chamar o gateway de novo.
        Assert.Equal(ResultadoCiclo.Cancelada, await worker.ProcessarProximoAsync());

        Assert.Equal(("cancelada", "tentativas_esgotadas"), await StatusAsync(outbox));
        Assert.Equal(ProcessadorEnvio.MaximoTentativasEnvio, amb.Gateway.NumerosOrigem.Count);
        Assert.Equal("TransferenciaPendente", await EstadoAsync(amb, numero, "5511900000301"));
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'envio_cancelado' and dados->>'codigo' = 'tentativas_esgotadas'"));
        // Sem aviso de transferência e sem nova geração.
        Assert.Equal(0L, await amb.ContarAsync("outbox o join decisoes_envio d on d.id = o.decisao_id where o.tenant_id = @tenant and d.tipo = 'aviso_transferencia'"));
        Assert.Single(motor.Contextos);
        Assert.Equal(0L, await Escalar<long>($"select count(*) from fila_envio where outbox_id = '{outbox}'"));
        Assert.Equal(ResultadoCiclo.FilaVazia, await worker.ProcessarProximoAsync());
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Espera_da_nao_submetida_nunca_passa_da_validade_da_mensagem()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var outbox = await RespostaNaFilaAsync(amb, MotorHorario(), numero, "5511900000401");
        // Validade menor que a primeira espera (5 s).
        await banco.ConsultarComoAdminAsync($"update outbox set expira_em = clock_timestamp() + interval '3 seconds' where id = '{outbox}'");
        amb.Relogio.Agora = await amb.AgoraDoBancoAsync();
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "sem conexão com a Meta"));

        Assert.Equal(ResultadoCiclo.DevolvidaParaFila, await amb.Worker().ProcessarProximoAsync());

        Assert.True(await Escalar<bool>($"select f.disponivel_em = o.expira_em from fila_envio f join outbox o on o.id = f.outbox_id where f.outbox_id = '{outbox}'"));
    }

    // ------------------------------------------------------------------ 4. reativação (decisões 45 a 47)

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [Trait("Regra", "INV-10")]
    [InlineData("desligar")]
    [InlineData("revogar")]
    [InlineData("desconectar")]
    public async Task Resposta_automatica_anterior_a_reativacao_e_cancelada_sem_transferencia_e_nao_afeta_outro_numero(string causa)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (wabaA, numeroA) = await NumeroProntoAsync(amb);
        var (_, numeroB) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var antiga = await RespostaNaFilaAsync(amb, motor, numeroA, "5511900000501");
        var doOutroNumero = await RespostaNaFilaAsync(amb, motor, numeroB, "5511900000502");

        await PausarEReativarAsync(amb, causa, wabaA, numeroA);

        var worker = amb.Worker();
        var ciclos = new[] { await worker.ProcessarProximoAsync(), await worker.ProcessarProximoAsync() };

        Assert.Contains(ResultadoCiclo.Cancelada, ciclos);
        Assert.Contains(ResultadoCiclo.Enviada, ciclos);
        Assert.Equal(("cancelada", "anterior_a_reativacao"), await StatusAsync(antiga));
        Assert.Equal("Automatico", await EstadoAsync(amb, numeroA, "5511900000501"));
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'envio_cancelado' and dados->>'outbox' = '{antiga}' and dados->>'codigo' = 'anterior_a_reativacao'"));
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
        // Só o número B saiu; nada pelo número A.
        Assert.Equal(new string?[] { numeroB }, amb.Gateway.NumerosOrigem);
        Assert.Equal("enviada", (await StatusAsync(doOutroNumero)).Status);

        // Resposta criada depois da reativação sai normalmente.
        await amb.AlinharRelogioAoBancoAsync();
        var nova = await RespostaNaFilaAsync(amb, motor, numeroA, "5511900000501", "Qual o horário mesmo?");
        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(nova)).Status);
        Assert.Equal(numeroA, amb.Gateway.NumerosOrigem[^1]);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-5")]
    [InlineData("desligar")]
    [InlineData("revogar")]
    [InlineData("desconectar")]
    public async Task Mensagem_humana_anterior_a_reativacao_e_cancelada_e_o_estado_humano_nao_muda(string causa)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero) = await NumeroProntoAsync(amb);
        var (registro, _) = await amb.Orquestrador(MotorHorario()).RegistrarAsync(amb.Mensagem("Quero falar com alguém") with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.Registrada, registro);
        var conversa = await ConversaAsync(amb, numero, AmbientePipeline.WaCliente);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa)).Situacao);
        var resposta = await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Olá, aqui é a equipe.");
        Assert.Equal(SituacaoOperacao.Ok, resposta.Situacao);
        var humana = resposta.Id!.Value;

        await PausarEReativarAsync(amb, causa, waba, numero);

        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());

        Assert.Equal(("cancelada", "anterior_a_reativacao"), await StatusAsync(humana));
        Assert.Equal("Humano", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
        Assert.Empty(amb.Gateway.NumerosOrigem);
        Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'envio_cancelado' and dados->>'outbox' = '{humana}' and dados->>'autor' = '{amb.Supervisor.Id}'"));

        // Nova mensagem humana, depois da reativação, sai.
        await amb.AlinharRelogioAoBancoAsync();
        var nova = await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Olá de novo.");
        Assert.Equal(SituacaoOperacao.Ok, nova.Situacao);
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(nova.Id!.Value)).Status);
    }

    // ------------------------------------------------------------------ 5. credencial no envio (decisão 47)

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Credencial_nao_sai_para_mensagem_anterior_ao_marco_de_reativacao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var desde = await OperacionalDesdeAsync(numero);

        Assert.Equal(0L, await ContarCredencialAsync(amb, numero, desde.AddTicks(-10)));   // 1 microssegundo antes
        Assert.Equal(1L, await ContarCredencialAsync(amb, numero, desde));
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData("select plataforma_alterar_envio(@t, @p, 'Operador de teste', 'pausa', false)")]
    [InlineData("select plataforma_autorizar_operacao(@t, @p, 'Operador de teste', 'suspenso', false)")]
    public async Task Desligar_ou_revogar_espera_o_envio_em_curso_que_segura_a_credencial(string operacao)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var lida = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repositorio = new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador);
        var envio = repositorio.ExecutarComCredencialAsync(amb.TenantId, numero, await amb.AgoraDoBancoAsync(), async (leitura, _) =>
        {
            lida.SetResult();
            await liberar.Task; // "chamada HTTP" em curso, transação aberta
            return leitura.NumeroLiberado && leitura.Credencial is not null;
        }, default);
        await Task.WhenAny(lida.Task, envio);
        Assert.True(lida.Task.IsCompleted, "a credencial não foi lida");

        await using var dono = NpgsqlDataSource.Create(banco.ConnectionStringDono);
        Task<int> Operar(bool comTimeout) => new ExecutorTenant(dono).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            if (comTimeout)
            {
                await using var lt = new NpgsqlCommand("set local lock_timeout = '500ms'", c, tx);
                await lt.ExecuteNonQueryAsync(ct);
            }

            await using var cmd = new NpgsqlCommand(operacao, c, tx);
            cmd.Parameters.AddWithValue("t", amb.TenantId);
            cmd.Parameters.AddWithValue("p", numero);
            return await cmd.ExecuteNonQueryAsync(ct);
        });

        var erro = await Assert.ThrowsAsync<PostgresException>(() => Operar(comTimeout: true));
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, erro.SqlState);
        Assert.True(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));

        liberar.SetResult();
        Assert.True(await envio);
        await Operar(comTimeout: true);
        Assert.False(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
        Assert.Equal(0L, await ContarCredencialAsync(amb, numero, DateTimeOffset.UtcNow));
    }

    // ------------------------------------------------------------------ 6. resposta desatualizada (decisão 49)

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task Nova_mensagem_do_cliente_cancela_a_resposta_que_esperava_sem_transferir()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var antiga = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente);
        var (registro, _) = await amb.Orquestrador(motor).RegistrarAsync(amb.Mensagem("Na verdade, quero saber do sábado") with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.Registrada, registro);

        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());

        Assert.Equal(("cancelada", "resposta_desatualizada"), await StatusAsync(antiga));
        Assert.Equal("Automatico", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
        Assert.Empty(amb.Gateway.NumerosOrigem);
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
        Assert.Equal(0L, await amb.ContarAsync("outbox o join decisoes_envio d on d.id = o.decisao_id where o.tenant_id = @tenant and d.tipo = 'aviso_transferencia'"));
        // A nova mensagem continua na fila da IA para receber a própria resposta.
        Assert.Equal(1L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Reacao_do_cliente_nao_cancela_a_resposta_que_esperava()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var resposta = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente);
        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, await amb.Orquestrador(motor)
            .RegistrarNaoTextoAsync(amb.TenantId, AmbientePipeline.WaCliente, "reaction", "wamid.reacao." + Guid.NewGuid().ToString("N"), amb.Relogio.Agora, numero));

        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(resposta)).Status);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Mensagem_sinalizada_fora_de_operacao_nao_cancela_a_resposta_que_esperava()
    {
        // Mensagem ambígua (dentro da margem do marco, decisão 44): registrada e sinalizada, não vai à IA e não conta
        // como nova mensagem relevante do cliente.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var resposta = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente);
        var desde = await OperacionalDesdeAsync(numero);
        var (registro, _) = await amb.Orquestrador(motor).RegistrarAsync(amb.Mensagem("Mensagem ambígua", em: desde) with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, registro);
        Assert.Equal(1L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));

        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal("enviada", (await StatusAsync(resposta)).Status);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Resposta_ja_submetida_nao_e_cancelada_por_mensagem_que_chega_durante_o_envio()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var resposta = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente);
        string? statusDuranteOEnvio = null;
        var gateway = new GatewayControlado(async (_, _) =>
        {
            statusDuranteOEnvio = (await StatusAsync(resposta)).Status;
            await amb.Orquestrador(motor).RegistrarAsync(amb.Mensagem("Chegou enquanto enviava") with { NumeroEmpresa = numero }, CancellationToken.None);
            return new ResultadoEnvio(SituacaoEnvio.Enviada, "wamid.saida." + Guid.NewGuid().ToString("N"), null);
        });

        Assert.Equal(ResultadoCiclo.Enviada, await Worker(amb, gateway).ProcessarProximoAsync());

        Assert.Equal("enviando", statusDuranteOEnvio);
        Assert.Equal(("enviada", (string?)null), await StatusAsync(resposta));
        Assert.Equal(1L, await amb.ContarAsync("mensagens where tenant_id = @tenant and texto_mascarado = 'Chegou enquanto enviava'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-3")]
    public async Task Resposta_marcada_enviando_nao_vira_desatualizada_vira_incerta_pela_reserva_vencida()
    {
        // "Enviando" simulado pelo banco (reserva vencida de um trabalhador que caiu): nunca é cancelada como
        // desatualizada (pode ter saído); vira incerta, como sempre.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var resposta = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente);
        await banco.ConsultarComoAdminAsync($"update outbox set status = 'enviando', lease_ate = now() - interval '1 second' where id = '{resposta}'");
        await amb.Orquestrador(motor).RegistrarAsync(amb.Mensagem("Mensagem nova") with { NumeroEmpresa = numero });

        Assert.Equal(ResultadoCiclo.Incerta, await amb.Worker().ProcessarProximoAsync());

        Assert.Equal(("incerta", "lease_expirado"), await StatusAsync(resposta));
        Assert.Empty(amb.Gateway.NumerosOrigem);
        // REG-020: incerta por reserva vencida também vai para a supervisão (um humano confere se chegou).
        Assert.Equal("TransferenciaPendente", await amb.EstadoConversaAsync());
    }

    // ------------------------------------------------------------------ 7. ordem por conversa

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Mensagem_adiada_segura_as_seguintes_da_mesma_conversa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var conversa = await ConversaHumanaAsync(amb, numero);
        var primeira = (await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Primeira")).Id!.Value;
        var segunda = (await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Segunda")).Id!.Value;
        await banco.ConsultarComoAdminAsync($"update fila_envio set disponivel_em = now() + interval '1 hour' where outbox_id = '{primeira}'");
        var worker = amb.Worker();

        Assert.Equal(ResultadoCiclo.FilaVazia, await worker.ProcessarProximoAsync());
        Assert.Empty(amb.Gateway.NumerosOrigem);
        Assert.Equal(("pendente", (string?)null), await StatusAsync(segunda));
        Assert.Equal(0, await Escalar<int>($"select tentativas from outbox where id = '{segunda}'"));

        await banco.ConsultarComoAdminAsync($"update fila_envio set disponivel_em = now() where outbox_id = '{primeira}'");
        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal(["Primeira", "Segunda"], amb.Gateway.Enviadas.Select(e => e.Texto));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Dois_trabalhadores_concorrentes_nunca_reservam_duas_vezes_nem_invertem_a_conversa()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        var conversa = await ConversaHumanaAsync(amb, numero);
        var textos = Enumerable.Range(1, 6).Select(i => "Mensagem " + i.ToString(CultureInfo.InvariantCulture)).ToList();
        var ids = new List<Guid>();
        foreach (var t in textos)
        {
            ids.Add((await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, t)).Id!.Value);
        }

        var gateway = new GatewayControlado();
        await using var ds1 = banco.CriarDataSource("worker_teste", maxPool: 2);
        await using var ds2 = banco.CriarDataSource("worker_teste", maxPool: 2);
        var w1 = new ProcessadorEnvio(ds1, gateway, amb.Relogio, amb.Cifrador);
        var w2 = new ProcessadorEnvio(ds2, gateway, amb.Relogio, amb.Cifrador);

        for (var rodada = 0; rodada < 30 && gateway.Chamadas < textos.Count; rodada++)
        {
            await Task.WhenAll(w1.ProcessarProximoAsync(), w2.ProcessarProximoAsync());
        }

        Assert.Equal(textos, gateway.Textos);
        foreach (var id in ids)
        {
            Assert.Equal("enviada", (await StatusAsync(id)).Status);
            Assert.Equal(1, await Escalar<int>($"select tentativas from outbox where id = '{id}'"));
        }
    }

    // ------------------------------------------------------------------ 8. rodízio entre empresas

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Empresa_com_1000_itens_nao_atrasa_a_que_chega_depois_e_reserva_concorrente_nao_duplica()
    {
        // Itens inseridos direto pelo administrador, pelas mesmas travas da aplicação (decisão aprovada com texto_sha256 e
        // versão da conversa; o trigger de enfileiramento preenche fila_envio). Mais fiel que desligar triggers e muito
        // mais rápido que 1000 ciclos do pipeline; o que se testa aqui é só reservar_envio.
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        var numeroA = await a.NumeroAsync();
        var numeroB = await b.NumeroAsync();
        await InserirItensAsync(a.TenantId, numeroA, 1000);
        var itensB = await InserirItensAsync(b.TenantId, numeroB, 1);

        var reservados = new List<(Guid Outbox, Guid Tenant)>();
        await using (var ds = banco.CriarDataSource("worker_teste", maxPool: 1))
        {
            for (var i = 0; i < 2; i++)
            {
                var reserva = await ReservarAsync(ds);
                Assert.NotNull(reserva);
                reservados.Add(reserva.Value);
            }
        }

        Assert.Contains(reservados, r => r.Tenant == b.TenantId && r.Outbox == itensB[0]);

        // Concorrência: 40 reservas paralelas, nenhuma repetida.
        await using var paralelo = banco.CriarDataSource("worker_teste", maxPool: 8);
        var resultados = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => ReservarAsync(paralelo)));
        var ids = resultados.Where(r => r is not null).Select(r => r!.Value.Outbox).Concat(reservados.Select(r => r.Outbox)).ToList();
        Assert.Equal(42, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Empresa_toda_pausada_passa_a_vez_sem_falsa_fila_vazia()
    {
        await using var pausada = await AmbientePipeline.CriarAsync(banco);
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        var numeroPausado = await pausada.NumeroAsync();
        var numeroOutra = await outra.NumeroAsync();
        await InserirItensAsync(pausada.TenantId, numeroPausado, 3);
        var itemOutra = await InserirItensAsync(outra.TenantId, numeroOutra, 1);
        await banco.ConsultarComoAdminAsync($"""
            insert into pausas_envio (escopo, chave, ate, nivel) values ('numero', '{numeroPausado}', now() + interval '1 hour', 0);
            insert into rodizio_envio (tenant_id, servida_em) values ('{outra.TenantId}', now())
              on conflict (tenant_id) do update set servida_em = excluded.servida_em;
            """);

        await using var ds = banco.CriarDataSource("worker_teste", maxPool: 1);
        var reservado = await ReservarAsync(ds);

        Assert.NotNull(reservado);
        Assert.Equal((itemOutra[0], outra.TenantId), reservado.Value);
        Assert.Null(await ReservarAsync(ds));
    }

    // ------------------------------------------------------------------ 9. desligamento do trabalhador

    [Theory]
    [Trait("Regra", "INV-6")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Desligamento_durante_a_chamada_ao_gateway_ainda_grava_o_resultado(bool gatewayConfirma)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var resposta = await RespostaNaFilaAsync(amb, MotorHorario(), numero, AmbientePipeline.WaCliente);
        using var desligamento = new CancellationTokenSource();
        var gateway = new GatewayControlado(async (_, ct) =>
        {
            await desligamento.CancelAsync();
            if (!gatewayConfirma)
            {
                ct.ThrowIfCancellationRequested();
            }

            return new ResultadoEnvio(SituacaoEnvio.Enviada, "wamid.saida." + Guid.NewGuid().ToString("N"), null);
        });

        var ciclo = await Worker(amb, gateway).ProcessarProximoAsync(desligamento.Token);

        Assert.True(desligamento.IsCancellationRequested);
        if (gatewayConfirma)
        {
            Assert.Equal(ResultadoCiclo.Enviada, ciclo);
            Assert.Equal("enviada", (await StatusAsync(resposta)).Status);
            Assert.Equal(1L, await amb.ContarAsync("mensagens where tenant_id = @tenant and direcao = 'saida'"));
        }
        else
        {
            Assert.Equal(ResultadoCiclo.Incerta, ciclo);
            Assert.Equal(("incerta", "resultado_incerto"), await StatusAsync(resposta));
            Assert.Equal("TransferenciaPendente", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
        }

        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant and status = 'enviando'"));
    }

    // ------------------------------------------------------------------ 10. permissões (testes negativos)

    [Theory]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-6")]
    [InlineData("app_teste", "select * from reservar_envio(60)")]
    [InlineData("app_teste", "select adiar_envio(gen_random_uuid(), 'pausa')")]
    [InlineData("app_teste", "select pausar_envio(gen_random_uuid(), 'numero', 'limite', null)")]
    [InlineData("app_teste", "select situacao_envio_conversa(gen_random_uuid(), now())")]
    [InlineData("app_teste", "select * from credencial_envio('123456', now())")]
    [InlineData("supervisao_teste", "select * from reservar_envio(60)")]
    [InlineData("supervisao_teste", "select adiar_envio(gen_random_uuid(), 'pausa')")]
    [InlineData("supervisao_teste", "select pausar_envio(gen_random_uuid(), 'numero', 'limite', null)")]
    [InlineData("supervisao_teste", "select situacao_envio_conversa(gen_random_uuid(), now())")]
    [InlineData("supervisao_teste", "select * from credencial_envio('123456', now())")]
    [InlineData("app_teste", "select count(*) from pausas_envio")]
    [InlineData("worker_teste", "select count(*) from pausas_envio")]
    [InlineData("supervisao_teste", "select count(*) from pausas_envio")]
    [InlineData("app_teste", "select count(*) from rodizio_envio")]
    [InlineData("worker_teste", "select count(*) from rodizio_envio")]
    [InlineData("supervisao_teste", "select count(*) from rodizio_envio")]
    [InlineData("app_teste", "select count(*) from eventos_webhook_recusados")]
    [InlineData("worker_teste", "select count(*) from eventos_webhook_recusados")]
    [InlineData("supervisao_teste", "select count(*) from eventos_webhook_recusados")]
    [InlineData("worker_teste", "insert into pausas_envio (escopo, chave, ate) values ('app', '', now() + interval '1 hour')")]
    [InlineData("worker_teste", "delete from pausas_envio")]
    [InlineData("worker_teste", "update fila_envio set disponivel_em = now()")]
    public async Task Papeis_da_aplicacao_nao_tem_acesso_direto_as_funcoes_e_tabelas_do_envio(string usuario, string sql)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var ds = banco.CriarDataSource(usuario, maxPool: 1);

        var erro = await Assert.ThrowsAsync<PostgresException>(() => new ExecutorTenant(ds).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            return await cmd.ExecuteNonQueryAsync(ct);
        }));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, erro.SqlState);
    }

    // ------------------------------------------------------------------ 11. margem do marco (decisão 44)

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Margem_do_marco_no_banco_e_a_mesma_do_codigo()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var margem = await new ExecutorTenant(amb.App).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select margem_reativacao()", c, tx);
            return (TimeSpan)(await cmd.ExecuteScalarAsync(ct))!;
        });

        Assert.Equal(MarcoReativacao.Margem, margem);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-15")]
    [InlineData(0L, "ambigua_reativacao")]                     // no marco
    [InlineData(19_999_990L, "ambigua_reativacao")]            // marco + 2 s - 1 microssegundo
    [InlineData(20_000_000L, null)]                            // marco + 2 s: processada
    [InlineData(-10_000_000L, "anterior_a_reativacao")]        // marco - 1 s
    public async Task Margem_do_marco_nos_limites(long deslocamentoTicks, string? motivoSinal)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        var desde = await OperacionalDesdeAsync(numero);
        var recebidaEm = desde.AddTicks(deslocamentoTicks);
        var motor = MotorHorario();

        var (registro, _) = await amb.Orquestrador(motor).RegistrarAsync(amb.Mensagem("Mensagem no limite", em: recebidaEm) with { NumeroEmpresa = numero });

        if (motivoSinal is null)
        {
            Assert.Equal(ResultadoProcessamento.Registrada, registro);
            Assert.Equal(0L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
            Assert.Equal(1L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        }
        else
        {
            Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, registro);
            Assert.Equal(1L, await amb.ContarAsync("mensagens_fora_de_operacao where tenant_id = @tenant"));
            Assert.Equal(1L, await amb.ContarAsync($"eventos_historico where tenant_id = @tenant and tipo = 'mensagem_em_numero_inativo' and dados->>'motivo' = '{motivoSinal}'"));
            Assert.Equal(0L, await amb.ContarAsync("fila_ia where tenant_id = @tenant"));
        }

        Assert.Empty(motor.Contextos);
        Assert.Equal("Automatico", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
    }

    // ------------------------------------------------------------------ revisão final da M2

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-3")]
    public async Task G_B1_numero_pausado_e_religado_durante_a_geracao_descarta_o_rascunho_sem_transferir()
    {
        // Decisão 47: resposta gerada durante uma pausa nunca fica elegível, mesmo que o número já tenha sido religado.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var gerando = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var motor = new MotorFalso(async ctx =>
        {
            gerando.SetResult();
            await soltar.Task;
            return MotorFalso.Rascunho(ctx, Horario, "horario");
        });
        var processamento = amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem("Qual o horário?") with { NumeroEmpresa = numero });
        await Task.WhenAny(gerando.Task, processamento);
        Assert.True(gerando.Task.IsCompleted, "o motor não foi chamado");

        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        soltar.SetResult();
        var r = await processamento;

        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, r);
        var conversa = await ConversaAsync(amb, numero, AmbientePipeline.WaCliente);
        Assert.Equal(0L, await amb.ContarAsync($"outbox where tenant_id = @tenant and conversa_id = '{conversa}'"));
        Assert.Equal(1L, await amb.ContarAsync($"mensagens_fora_de_operacao where tenant_id = @tenant and conversa_id = '{conversa}'"));
        Assert.Equal("Automatico", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-5")]
    public async Task G_I1_mensagem_anterior_a_liberacao_nao_desatualiza_a_resposta_e_nao_a_tira_do_contexto()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var orquestrador = amb.Orquestrador(motor);
        await orquestrador.RegistrarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero });
        await amb.AssumirAsync();
        await amb.LiberarAsync();
        var liberadaEm = await LiberadaEmAsync(amb);
        if (amb.Relogio.Agora < liberadaEm.AddSeconds(5))
        {
            amb.Relogio.Agora = liberadaEm.AddSeconds(5);
        }

        // Duas mensagens depois da liberação; a mais antiga fica na fila da IA para a reconciliação (fora de ordem).
        var (_, antes) = await orquestrador.RegistrarAsync(amb.Mensagem("E no sábado?", em: amb.Relogio.Agora) with { NumeroEmpresa = numero });
        var (_, depois) = await orquestrador.RegistrarAsync(amb.Mensagem("Qual o horário?", em: amb.Relogio.Agora.AddSeconds(5)) with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orquestrador.TratarAsync(amb.TenantId, depois!.Value));
        var r1 = await amb.ConsultarAsync<Guid>("select id from outbox where tenant_id = @tenant and status = 'pendente'");

        // M2: enviada antes da liberação, chega agora (a IA não a trata).
        var (registroM2, _) = await orquestrador.RegistrarAsync(amb.Mensagem("Mensagem antiga", em: liberadaEm.AddSeconds(-5)) with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.SemAcaoDaIa, registroM2);

        // Outra geração posterior (reconciliação da mensagem fora de ordem): R1, ainda pendente, continua no contexto.
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orquestrador.TratarAsync(amb.TenantId, antes!.Value));
        var ctx = motor.Contextos[^1];
        Assert.Equal("E no sábado?", ctx.MensagemAResponder);
        Assert.Contains(ctx.Historico, m => m.Autor == "atendimento" && m.TextoMascarado == Horario);

        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal(("enviada", (string?)null), await StatusAsync(r1));
        Assert.Equal(0L, await amb.ContarAsync("outbox where tenant_id = @tenant and motivo_codigo = 'resposta_desatualizada'"));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Decisao_49_contexto_da_nova_geracao_sem_a_resposta_que_sera_cancelada_e_com_as_duas_mensagens()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var r1 = await RespostaNaFilaAsync(amb, motor, numero, AmbientePipeline.WaCliente, "Qual o horário?");

        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await amb.Orquestrador(motor).ProcessarAsync(
            amb.Mensagem("E no sábado?", em: amb.Relogio.Agora.AddSeconds(5)) with { NumeroEmpresa = numero }));

        var ctx = motor.Contextos[^1];
        Assert.Equal("E no sábado?", ctx.MensagemAResponder);
        Assert.DoesNotContain(ctx.Historico, m => m.Autor == "atendimento");
        Assert.Contains(ctx.Historico, m => m.Autor == "cliente" && m.TextoMascarado == "Qual o horário?");
        Assert.Contains(ctx.Historico, m => m.Autor == "cliente" && m.TextoMascarado == "E no sábado?");
        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal(("cancelada", "resposta_desatualizada"), await StatusAsync(r1));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task S_B5_contexto_exclui_envio_pendente_criado_antes_do_marco_de_reativacao()
    {
        // A geração é de uma mensagem fora de ordem registrada ANTES da resposta pendente: a regra da decisão 49 não a
        // exclui; só o marco de reativação a tira do contexto.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var orquestrador = amb.Orquestrador(motor);
        var (_, antes) = await orquestrador.RegistrarAsync(amb.Mensagem("E no sábado?", em: amb.Relogio.Agora) with { NumeroEmpresa = numero });
        var (_, depois) = await orquestrador.RegistrarAsync(amb.Mensagem("Qual o horário?", em: amb.Relogio.Agora.AddSeconds(5)) with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, await orquestrador.TratarAsync(amb.TenantId, depois!.Value));
        var antiga = await amb.ConsultarAsync<Guid>("select id from outbox where tenant_id = @tenant and status = 'pendente'");

        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        await orquestrador.TratarAsync(amb.TenantId, antes!.Value);

        Assert.Equal(2, motor.Contextos.Count);
        var ctx = motor.Contextos[^1];
        Assert.Equal("E no sábado?", ctx.MensagemAResponder);
        Assert.DoesNotContain(ctx.Historico, m => m.Autor == "atendimento");
        Assert.Equal(ResultadoCiclo.Cancelada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal(("cancelada", "anterior_a_reativacao"), await StatusAsync(antiga));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task G_M1_nao_submetida_na_ultima_tentativa_e_decidida_pela_revalidacao()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var outbox = await RespostaNaFilaAsync(amb, MotorHorario(), numero, AmbientePipeline.WaCliente);
        await banco.ConsultarComoAdminAsync($"update outbox set tentativas = {ProcessadorEnvio.MaximoTentativasEnvio - 1} where id = '{outbox}'");
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.NaoEnviada, null, "número sem envio liberado no momento do envio"));
        var worker = amb.Worker();

        Assert.Equal(ResultadoCiclo.DevolvidaParaFila, await worker.ProcessarProximoAsync());
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "pausa", false);
        await OperacoesPlataforma.AlterarEnvioAsync(banco.ConnectionStringDono, amb.TenantId, numero, Operador, "retomada", true);
        await banco.ConsultarComoAdminAsync($"update fila_envio set disponivel_em = now() where outbox_id = '{outbox}'");

        Assert.Equal(ResultadoCiclo.Cancelada, await worker.ProcessarProximoAsync());

        Assert.Equal(("cancelada", "anterior_a_reativacao"), await StatusAsync(outbox));
        Assert.Equal("Automatico", await EstadoAsync(amb, numero, AmbientePipeline.WaCliente));
        Assert.Equal(0L, await amb.ContarAsync("eventos_historico where tenant_id = @tenant and tipo = 'transferencia_iniciada'"));
        Assert.Single(amb.Gateway.NumerosOrigem);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task S_B4_credencial_nao_sai_com_o_numero_em_pausa_e_o_gateway_nao_chama_a_Meta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (_, numero) = await NumeroProntoAsync(amb);
        await banco.ConsultarComoAdminAsync($"insert into pausas_envio (escopo, chave, ate, nivel) values ('numero', '{numero}', now() + interval '1 hour', 0)");
        var http = new HttpQueConta(HttpStatusCode.OK, """{"messages":[{"id":"wamid.x"}]}""");
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ExecutarComCredencialAsync<ResultadoEnvio>);

        var r = await gateway.EnviarTextoAsync(amb.TenantId, numero, AmbientePipeline.WaCliente, "Olá", await amb.AgoraDoBancoAsync(), default);

        Assert.Equal(SituacaoEnvio.NaoEnviada, r.Situacao);
        Assert.Equal(0, http.Chamadas);
        Assert.Equal(0L, await ContarCredencialAsync(amb, numero, await amb.AgoraDoBancoAsync()));
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    public async Task S_M2_HTTP_500_torna_a_mensagem_incerta_e_pausa_a_WABA_sem_afetar_outra_WABA()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var (waba, numero1) = await NumeroProntoAsync(amb);
        var numero2 = NovoId();
        var dono = banco.ConnectionStringDono;
        await OperacoesPlataforma.RegistrarNumeroAsync(dono, amb.TenantId, numero2, waba, Operador);
        await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero2, Operador, "cliente conferido", true);
        await OperacoesPlataforma.AlterarEnvioAsync(dono, amb.TenantId, numero2, Operador, "autorizado para teste", true);
        var (outraWaba, numero3) = await NumeroProntoAsync(amb);
        await amb.ConhecimentoAsync("horario", Horario);
        var motor = MotorHorario();
        var primeira = await RespostaNaFilaAsync(amb, motor, numero1, "5511900000601");
        var mesmaWaba = await RespostaNaFilaAsync(amb, motor, numero2, "5511900000602");
        var outra = await RespostaNaFilaAsync(amb, motor, numero3, "5511900000603");
        var http = new HttpQueConta(HttpStatusCode.OK, """{"messages":[{"id":"wamid.ok"}]}""", primeira: (HttpStatusCode.InternalServerError, "{}"));
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true },
            new RepositorioCredenciaisWhatsApp(amb.WorkerDs, Cifrador).ExecutarComCredencialAsync<ResultadoEnvio>);
        var worker = Worker(amb, gateway);

        Assert.Equal(ResultadoCiclo.Incerta, await worker.ProcessarProximoAsync());
        Assert.Equal(("incerta", "resultado_incerto"), await StatusAsync(primeira));
        Assert.Equal(1L, await Escalar<long>($"select count(*) from pausas_envio where escopo = 'waba' and chave = '{waba}' and ate > now()"));
        await banco.ConsultarComoAdminAsync($"update pausas_envio set ate = now() + interval '1 hour' where escopo = 'waba' and chave = '{waba}'");

        Assert.Equal(ResultadoCiclo.Enviada, await worker.ProcessarProximoAsync());
        Assert.Equal(ResultadoCiclo.FilaVazia, await worker.ProcessarProximoAsync());

        Assert.Equal("enviada", (await StatusAsync(outra)).Status);
        Assert.Equal(("pendente", (string?)null), await StatusAsync(mesmaWaba));
        Assert.Equal(0, await Escalar<int>($"select tentativas from outbox where id = '{mesmaWaba}'"));
        Assert.Equal(2, http.Chamadas);
        Assert.EndsWith("/" + numero3 + "/messages", http.Ultima!.AbsolutePath, StringComparison.Ordinal);
        Assert.NotEqual(waba, outraWaba);
    }

    private async Task<DateTimeOffset> LiberadaEmAsync(AmbientePipeline amb)
    {
        var v = await banco.ConsultarComoAdminAsync($"select liberada_em from conversas where tenant_id = '{amb.TenantId}'");
        return new DateTimeOffset(DateTime.SpecifyKind((DateTime)v!, DateTimeKind.Utc));
    }

    private sealed class HttpQueConta(HttpStatusCode status, string corpo, (HttpStatusCode Status, string Corpo)? primeira = null) : HttpMessageHandler
    {
        public int Chamadas { get; private set; }

        public Uri? Ultima { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Chamadas++;
            Ultima = request.RequestUri;
            var (s, c) = Chamadas == 1 && primeira is { } p ? (p.Status, p.Corpo) : (status, corpo);
            return Task.FromResult(new HttpResponseMessage(s) { Content = new StringContent(c, Encoding.UTF8, "application/json") });
        }
    }

    // ------------------------------------------------------------------ auxiliares

    private static MotorFalso MotorHorario() => new(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, Horario, "horario")));

    private static ProcessadorEnvio Worker(AmbientePipeline amb, IGatewayWhatsApp gateway) => new(amb.WorkerDs, gateway, amb.Relogio, amb.Cifrador);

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

    /// <summary>As três causas de pausa (decisões 37 e 45) e a reativação completa.</summary>
    private async Task PausarEReativarAsync(AmbientePipeline amb, string causa, string waba, string numero)
    {
        var dono = banco.ConnectionStringDono;
        switch (causa)
        {
            case "desligar":
                await OperacoesPlataforma.AlterarEnvioAsync(dono, amb.TenantId, numero, Operador, "pausa", false);
                break;
            case "revogar":
                await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero, Operador, "suspenso", false);
                await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero, Operador, "regularizado", true);
                break;
            case "desconectar":
                await OperacoesPlataforma.DesconectarContaAsync(dono, amb.TenantId, waba, Operador, "troca de conta");
                await OperacoesPlataforma.ConectarContaAsync(dono, amb.TenantId, waba, null, Operador);
                await OperacoesPlataforma.RegistrarCredencialAsync(dono, Cifrador, amb.TenantId, waba, Token, Operador);
                await OperacoesPlataforma.AutorizarOperacaoAsync(dono, amb.TenantId, numero, Operador, "reconectado", true);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(causa));
        }

        Assert.False(await Escalar<bool>($"select envio_habilitado from tenant_numeros_whatsapp where phone_number_id = '{numero}'"));
        await OperacoesPlataforma.AlterarEnvioAsync(dono, amb.TenantId, numero, Operador, "retomada", true);
    }

    /// <summary>Resposta da IA aprovada pelo backend e na fila de envio; devolve o id no outbox.</summary>
    private static async Task<Guid> RespostaNaFilaAsync(AmbientePipeline amb, MotorFalso motor, string numero, string waCliente, string texto = "Qual o horário?")
    {
        var r = await amb.Orquestrador(motor).ProcessarAsync(amb.Mensagem(texto) with { NumeroEmpresa = numero, WaIdCliente = waCliente });
        Assert.Equal(ResultadoProcessamento.RespostaEnfileirada, r);
        var conversa = await ConversaAsync(amb, numero, waCliente);
        return await amb.ConsultarAsync<Guid>($"select id from outbox where tenant_id = @tenant and conversa_id = '{conversa}' and status = 'pendente' order by criada_em desc limit 1");
    }

    private static async Task<Guid> ConversaHumanaAsync(AmbientePipeline amb, string numero)
    {
        var (registro, _) = await amb.Orquestrador(MotorHorario()).RegistrarAsync(amb.Mensagem("Oi") with { NumeroEmpresa = numero });
        Assert.Equal(ResultadoProcessamento.Registrada, registro);
        var conversa = await ConversaAsync(amb, numero, AmbientePipeline.WaCliente);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.AssumirAsync(amb.Supervisor, conversa)).Situacao);
        return conversa;
    }

    private static Task<Guid> ConversaAsync(AmbientePipeline amb, string numero, string waCliente) =>
        amb.ConsultarAsync<Guid>($"select cv.id from conversas cv join clientes cl on cl.id = cv.cliente_id where cv.tenant_id = @tenant and cv.numero_empresa = '{numero}' and cl.wa_id = '{waCliente}'");

    private static Task<string?> EstadoAsync(AmbientePipeline amb, string numero, string waCliente) =>
        amb.ConsultarAsync<string>($"select cv.estado from conversas cv join clientes cl on cl.id = cv.cliente_id where cv.tenant_id = @tenant and cv.numero_empresa = '{numero}' and cl.wa_id = '{waCliente}'");

    private async Task<(string Status, string? Codigo)> StatusAsync(Guid outbox)
    {
        await using var c = new NpgsqlConnection(banco.ConnectionStringAdmin);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("select status, motivo_codigo from outbox where id = @id", c);
        cmd.Parameters.AddWithValue("id", outbox);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        return (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1));
    }

    private async Task<DateTimeOffset> OperacionalDesdeAsync(string numero)
    {
        var valor = await banco.ConsultarComoAdminAsync($"select operacional_desde from tenant_numeros_whatsapp where phone_number_id = '{numero}'");
        return new DateTimeOffset(DateTime.SpecifyKind((DateTime)valor!, DateTimeKind.Utc));
    }

    private static Task<long> ContarCredencialAsync(AmbientePipeline amb, string numero, DateTimeOffset criadaEm) =>
        new ExecutorTenant(amb.WorkerDs).ExecutarAsync(amb.TenantId, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select count(*) from credencial_envio(@p, @c)", c, tx);
            cmd.Parameters.AddWithValue("p", numero);
            cmd.Parameters.AddWithValue("c", criadaEm);
            return (long)(await cmd.ExecuteScalarAsync(ct))!;
        });

    private async Task<T> Escalar<T>(string sql) => (T)(await banco.ConsultarComoAdminAsync(sql))!;

    /// <summary>
    /// Itens na fila de envio inseridos pelo administrador, cada um numa conversa própria e com decisão aprovada sobre o
    /// mesmo texto (as travas do outbox continuam ativas). Devolve os ids na ordem de criação.
    /// </summary>
    private async Task<List<Guid>> InserirItensAsync(Guid tenant, string numero, int quantidade)
    {
        var prefixo = Random.Shared.Next(100_000, 999_999).ToString(CultureInfo.InvariantCulture);
        await banco.ConsultarComoAdminAsync($$"""
            do $$
            declare
              cl uuid; cv uuid; d uuid; txt text;
            begin
              -- Empresa da transação, como na aplicação: o trigger de enfileiramento lê o número da conversa sob RLS.
              perform set_config('app.tenant_id', '{{tenant}}', true);
              for i in 1..{{quantidade}} loop
                cl := gen_random_uuid(); cv := gen_random_uuid(); d := gen_random_uuid();
                txt := 'Item ' || i;
                insert into clientes (id, tenant_id, wa_id) values (cl, '{{tenant}}', '55{{prefixo}}' || lpad(i::text, 5, '0'));
                insert into conversas (id, tenant_id, cliente_id, estado, versao_estado, ultima_mensagem_cliente_em, numero_empresa)
                values (cv, '{{tenant}}', cl, 'Automatico', 1, now(), '{{numero}}');
                insert into decisoes_envio (id, tenant_id, conversa_id, versao_estado, tipo, resultado, texto_sha256)
                values (d, '{{tenant}}', cv, 1, 'resposta', 'aprovada', encode(sha256(convert_to(txt, 'UTF8')), 'hex'));
                insert into outbox (id, tenant_id, conversa_id, decisao_id, texto, status, expira_em)
                values (gen_random_uuid(), '{{tenant}}', cv, d, txt, 'pendente', now() + interval '1 hour');
              end loop;
            end $$;
            """);

        var ids = new List<Guid>();
        await using var c = new NpgsqlConnection(banco.ConnectionStringAdmin);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("select outbox_id from fila_envio where tenant_id = @t order by criada_em, outbox_id", c);
        cmd.Parameters.AddWithValue("t", tenant);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            ids.Add(r.GetGuid(0));
        }

        Assert.Equal(quantidade, ids.Count);
        return ids;
    }

    private static async Task<(Guid Outbox, Guid Tenant)?> ReservarAsync(NpgsqlDataSource ds)
    {
        await using var c = await ds.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand("select outbox_id, tenant_id from reservar_envio(60)", c);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? (r.GetGuid(0), r.GetGuid(1)) : null;
    }
}

/// <summary>
/// 1. Classificação dos erros da Meta (decisão 48) com o gateway real e respostas HTTP simuladas no formato da Meta. Nenhuma
/// resposta de erro é "não enviada": só o que comprovadamente não foi submetido volta à fila.
/// </summary>
public sealed class EnvioM2ClassificacaoTestes
{
    private static string Erro(int codigo) =>
        "{\"error\":{\"message\":\"(#" + codigo.ToString(CultureInfo.InvariantCulture) + ") mensagem da Meta\",\"type\":\"OAuthException\",\"code\":"
        + codigo.ToString(CultureInfo.InvariantCulture) + ",\"error_data\":{\"messaging_product\":\"whatsapp\",\"details\":\"detalhe\"},\"fbtrace_id\":\"Az8or2yhqkZfEZ\"}}";

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [InlineData(429, null, "Incerta", "Numero", "Limite")]
    [InlineData(429, -1, "Incerta", "Numero", "Limite")]          // 429 com corpo vazio
    [InlineData(400, 4, "Incerta", "App", "Limite")]
    [InlineData(400, 80007, "Incerta", "Waba", "Limite")]
    [InlineData(400, 130429, "Incerta", "Numero", "Limite")]
    [InlineData(400, 131056, "Incerta", "Conversa", "Limite")]
    [InlineData(429, 131056, "Incerta", "Conversa", "Limite")]    // o código prevalece sobre o status
    [InlineData(401, 190, "Incerta", "Waba", "Configuracao")]
    [InlineData(400, 130472, "FalhaDefinitiva", null, null)]
    [InlineData(400, 131049, "FalhaDefinitiva", null, null)]
    [InlineData(400, 131000, "Incerta", "Waba", "Limite")]
    [InlineData(503, 131016, "Incerta", "Waba", "Limite")]
    [InlineData(500, null, "Incerta", "Waba", "Limite")]
    [InlineData(400, -1, "Incerta", null, null)]                  // 400 sem corpo
    public async Task Erro_da_Meta_e_classificado_pelo_codigo_e_nunca_volta_como_nao_enviado(int status, int? codigo, string situacao, string? escopo, string? tipo)
    {
        var corpo = codigo switch { null => "{}", -1 => "", { } c => Erro(c) };
        var http = new HttpRespostaFixa((HttpStatusCode)status, corpo);
        var gateway = Gateway(http);

        var r = await gateway.EnviarTextoAsync(Guid.NewGuid(), "123456789", "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(1, http.Chamadas);
        Assert.NotEqual(SituacaoEnvio.NaoEnviada, r.Situacao);
        Assert.NotEqual(SituacaoEnvio.Enviada, r.Situacao);
        Assert.Equal(situacao, r.Situacao.ToString());
        Assert.Equal(escopo, r.Pausa?.Escopo.ToString());
        Assert.Equal(tipo, r.Pausa?.Tipo.ToString());
        Assert.Equal(codigo is > 0 ? codigo : null, r.CodigoErro);
        Assert.Null(r.Wamid);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [InlineData("{}")]
    [InlineData("{\"messages\":[]}")]
    [InlineData("")]
    public async Task Sucesso_sem_identificador_da_mensagem_e_incerto(string corpo)
    {
        var http = new HttpRespostaFixa(HttpStatusCode.OK, corpo);

        var r = await Gateway(http).EnviarTextoAsync(Guid.NewGuid(), "123456789", "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(SituacaoEnvio.Incerta, r.Situacao);
        Assert.Null(r.Pausa);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task S_M1_pedido_sai_com_conexao_nova_e_HTTP_1_1_exato()
    {
        var http = new HttpQueCaptura();

        await Gateway(http).EnviarTextoAsync(Guid.NewGuid(), "123456789", "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        var pedido = Assert.Single(http.Pedidos);
        Assert.True(pedido.ConnectionClose);
        Assert.Equal(HttpVersion.Version11, pedido.Versao);
        Assert.Equal(HttpVersionPolicy.RequestVersionExact, pedido.Politica);
    }

    [Theory]
    [Trait("Regra", "INV-6")]
    [Trait("Regra", "INV-7")]
    [InlineData("{\"messages\":[{\"id\":\"wamid.confirmado\"}]}", "Enviada")]
    [InlineData("{}", "Incerta")]
    public async Task S_B3_falha_no_fim_da_transacao_da_credencial_preserva_o_envio_confirmado(string corpo, string esperado)
    {
        var http = new HttpRespostaFixa(HttpStatusCode.OK, corpo);
        ExecutarComCredencial<ResultadoEnvio> comFalhaNoCommit = async (_, _, _, acao, ct) =>
        {
            await acao(new LeituraCredencial(true, new CredencialEnvio("123456", "token-de-teste-EAAG0123456789abcdef")), ct);
            throw new NpgsqlException("falha no commit da transação da credencial");
        };
        var gateway = new GatewayWhatsAppCloud(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true }, comFalhaNoCommit);

        var r = await gateway.EnviarTextoAsync(Guid.NewGuid(), "123456789", "5511999990000", "Olá", DateTimeOffset.UtcNow, default);

        Assert.Equal(1, http.Chamadas);
        Assert.Equal(esperado, r.Situacao.ToString());
        Assert.Equal(esperado == "Enviada" ? "wamid.confirmado" : null, r.Wamid);
    }

    private sealed class HttpQueCaptura : HttpMessageHandler
    {
        public List<(bool? ConnectionClose, Version Versao, HttpVersionPolicy Politica)> Pedidos { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add((request.Headers.ConnectionClose, request.Version, request.VersionPolicy));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"messages\":[{\"id\":\"wamid.c\"}]}", Encoding.UTF8, "application/json") });
        }
    }

    private static GatewayWhatsAppCloud Gateway(HttpMessageHandler http) =>
        new(new HttpClient(http), new OpcoesWhatsApp { EnvioHabilitado = true }, CredenciaisDeTeste.Fixa(new CredencialEnvio("123456", "token-de-teste-EAAG0123456789abcdef")));

    private sealed class HttpRespostaFixa(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public int Chamadas { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Chamadas++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });
        }
    }
}

/// <summary>Gateway simulado seguro para concorrência, com ação opcional por chamada (número da chamada, token do envio).</summary>
internal sealed class GatewayControlado(Func<int, CancellationToken, Task<ResultadoEnvio>>? acao = null) : IGatewayWhatsApp
{
    private readonly Lock _trava = new();
    private readonly List<string> _textos = [];

    public List<string> Textos
    {
        get
        {
            lock (_trava)
            {
                return [.. _textos];
            }
        }
    }

    public int Chamadas
    {
        get
        {
            lock (_trava)
            {
                return _textos.Count;
            }
        }
    }

    public async Task<ResultadoEnvio> EnviarTextoAsync(Guid tenantId, string? numeroOrigem, string waIdDestino, string texto, DateTimeOffset criadaEm, CancellationToken ct)
    {
        int n;
        lock (_trava)
        {
            _textos.Add(texto);
            n = _textos.Count;
        }

        return acao is null
            ? new ResultadoEnvio(SituacaoEnvio.Enviada, "wamid.saida." + Guid.NewGuid().ToString("N"), null)
            : await acao(n, ct);
    }
}
