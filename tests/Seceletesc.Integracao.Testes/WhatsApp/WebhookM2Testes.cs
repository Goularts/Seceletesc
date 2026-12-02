using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.WhatsApp;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Integracao.Testes.Supervisao;

namespace Seceletesc.Integracao.Testes.WhatsApp;

/// <summary>
/// M2, webhook (decisões 50 e 51): eventos da conta na empresa da WABA, recusas só com metadados na plataforma,
/// divergência de WABA, carga inválida assinada e erro de dado do cliente. Pela API real, com o POST assinado.
/// Confere o que ficou no banco (colunas inteiras contra os valores da carga), não só o status HTTP.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class WebhookM2Testes(BancoFixture banco)
{
    private const string Segredo = "segredo-de-teste-do-app";
    private const string NomeDoCliente = "Maria Secreta da Silva";
    private const string WaIdDoCliente = "5511912345678";

    // ------------------------------------------------------------------ eventos da conta (decisão 51)

    [Theory]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-15")]
    [InlineData("account_update", "ACCOUNT_VIOLATION", "SCAM")]
    [InlineData("phone_number_quality_update", "FLAGGED", "TIER_1K")]
    [InlineData("account_alerts", "OBA_APPROVED", "WARNING")]
    public async Task Evento_da_conta_vira_ocorrencia_enumerada_da_empresa_sem_texto_livre_e_sem_duplicar(string campo, string evento, string detalhe)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var waba = await WabaAsync(numero);
        var textoLivre = "Descrição livre com o nome " + NomeDoCliente;
        object valor = campo switch
        {
            "account_update" => new
            {
                phone_number = "1555" + Guid.NewGuid().ToString("N")[..7],
                @event = evento,
                ban_info = new { waba_ban_state = textoLivre, waba_ban_date = "amanhã, " + NomeDoCliente },
                violation_info = new { violation_type = detalhe },
            },
            "phone_number_quality_update" => new { display_phone_number = "15550001111", @event = evento, current_limit = detalhe, nome = NomeDoCliente },
            _ => new
            {
                entity_type = "WABA",
                entity_id = waba,
                alert_severity = detalhe,
                alert_status = "ACTIVE",
                alert_type = evento,
                alert_description = textoLivre,
            },
        };
        var corpo = Lote(waba, campo, valor);
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        var r1 = await PostarAssinadoAsync(api, corpo);
        var r2 = await PostarAssinadoAsync(api, corpo);

        // REG-021 (corrigido): o papel seceletesc_app só tem INSERT em ocorrencias_whatsapp, e o insert usa
        // "on conflict (tenant_id, chave) do nothing", que exige SELECT nas colunas do conflito: 42501, o webhook responde
        // 500 e nenhuma ocorrência da conta é gravada (a Meta reenvia o lote, e os eventos de cliente do mesmo lote, que
        // vêm depois das contas no processador, também não são registrados).
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        Assert.Equal(1L, await amb.ContarAsync(
            $"ocorrencias_whatsapp where tenant_id = @tenant and origem = 'conta' and waba_id = '{waba}' and campo = '{campo}' and evento = '{evento}' and detalhe = '{detalhe}' and phone_number_id is null"));
        Assert.Equal(1L, await amb.ContarAsync("ocorrencias_whatsapp where tenant_id = @tenant"));
        var linha = await amb.ConsultarAsync<string>("select string_agg(row_to_json(o)::text, ' ') from ocorrencias_whatsapp o where tenant_id = @tenant");
        Assert.DoesNotContain("Maria", linha!, StringComparison.Ordinal);
        Assert.DoesNotContain("15550001111", linha!, StringComparison.Ordinal);
        Assert.DoesNotContain("Descri", linha!, StringComparison.Ordinal);
        Assert.DoesNotContain("amanh", linha!, StringComparison.Ordinal);
        Assert.DoesNotContain("ACTIVE", linha!, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Regra", "INV-10")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Evento_de_WABA_sem_numero_cadastrado_ou_desconhecida_fica_so_na_plataforma(bool contaCadastrada)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var waba = "9" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (contaCadastrada)
        {
            await banco.ConsultarComoAdminAsync($"insert into contas_whatsapp (waba_id, tenant_id) values ('{waba}', '{amb.TenantId}')");
        }

        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        // Conteúdo próprio do teste: a chave de idempotência hoje não inclui a WABA (ver o teste de colisão abaixo).
        var r = await PostarAssinadoAsync(api, Lote(waba, "account_update", new { @event = "DISABLED_UPDATE", phone_number = waba }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0L, await Escalar<long>($"select count(*) from ocorrencias_whatsapp where waba_id = '{waba}'"));
        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{waba}' and motivo = 'waba_desconhecida' and campo = 'account_update'"));
    }

    [Fact]
    [Trait("Regra", "INV-15")]
    public async Task Mesmo_evento_de_conta_de_duas_WABAs_gera_dois_registros()
    {
        // Duas WABAs desconhecidas mandam um account_update com o mesmo conteúdo (o value não traz a WABA; ela vem em
        // entry.id). São dois eventos distintos e cada um precisa do próprio registro.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var waba1 = NovaWaba();
        var waba2 = NovaWaba();
        var valor = new { @event = "PARTNER_REMOVED", marca = Guid.NewGuid().ToString("N") };
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        Assert.Equal(HttpStatusCode.OK, (await PostarAssinadoAsync(api, Lote(waba1, "account_update", valor))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostarAssinadoAsync(api, Lote(waba2, "account_update", valor))).StatusCode);

        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{waba1}' and motivo = 'waba_desconhecida'"));
        // REG-022 (corrigido): a chave de idempotência dos eventos da conta é HMAC("conta|" + mudança) e não inclui entry.id (nem
        // entry.time). O segundo evento colide com o primeiro (unique de eventos_webhook_recusados.chave) e é descartado;
        // na empresa, o mesmo vale para duas WABAs da mesma empresa com o mesmo evento (unique (tenant_id, chave)), e
        // para o mesmo evento repetido em outro momento.
        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{waba2}' and motivo = 'waba_desconhecida'"));
    }

    // ------------------------------------------------------------------ recusas na plataforma

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-23")]
    public async Task Numero_desconhecido_e_recusado_so_com_metadados_e_sem_duplicar()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numeroDesconhecido = "8" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var wamid = "wamid.HBgNNTUxMTkxMjM0NTY3OBUCABIYFjNFQjA" + Guid.NewGuid().ToString("N");
        const string texto = "Meu endereço é Rua das Flores 100, sou a Maria";
        var corpo = MensagemTexto("1234567890", numeroDesconhecido, wamid, texto, amb.Relogio.Agora);
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        Assert.Equal(HttpStatusCode.OK, (await PostarAssinadoAsync(api, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostarAssinadoAsync(api, corpo)).StatusCode);

        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{numeroDesconhecido}'"));
        Assert.Equal(1L, await Escalar<long>(
            $"select count(*) from eventos_webhook_recusados where identificador = '{numeroDesconhecido}' and motivo = 'numero_desconhecido' and campo = 'messages' and tipo = 'mensagem'"));
        var linha = await Escalar<string>($"select row_to_json(e)::text from eventos_webhook_recusados e where identificador = '{numeroDesconhecido}'");
        foreach (var proibido in new[] { WaIdDoCliente, wamid, "HBgN", texto, "Rua das Flores", "Maria", NomeDoCliente })
        {
            Assert.DoesNotContain(proibido, linha, StringComparison.Ordinal);
        }

        Assert.Equal(0L, await Escalar<long>($"select count(*) from mensagens where wamid = '{wamid}'"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Campo_nao_suportado_e_recusado()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var waba = NovaWaba();
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        var r = await PostarAssinadoAsync(api, Lote(waba, "message_template_status_update", new { @event = "APPROVED", message_template_name = "promo" }));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(1L, await Escalar<long>(
            $"select count(*) from eventos_webhook_recusados where identificador = '{waba}' and motivo = 'campo_nao_suportado' and campo = 'message_template_status_update'"));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Mudanca_messages_sem_metadata_e_carga_invalida()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var waba = NovaWaba();
        await using var api = new ApiWebhookM2(banco, amb.Relogio);
        var valor = new
        {
            messaging_product = "whatsapp",
            contacts = new[] { new { profile = new { name = NomeDoCliente }, wa_id = WaIdDoCliente } },
            messages = new[] { new { from = WaIdDoCliente, id = "wamid.sem-meta", timestamp = Ts(amb.Relogio.Agora), type = "text", text = new { body = "Oi" } } },
        };

        var r = await PostarAssinadoAsync(api, Lote(waba, "messages", valor));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{waba}' and motivo = 'carga_invalida' and campo = 'messages'"));
        var linha = await Escalar<string>($"select row_to_json(e)::text from eventos_webhook_recusados e where identificador = '{waba}'");
        Assert.DoesNotContain(WaIdDoCliente, linha, StringComparison.Ordinal);
        Assert.DoesNotContain("Maria", linha, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public async Task JSON_invalido_assinado_responde_200_e_registra_carga_invalida_sem_assinatura_nada_e_gravado()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = new ApiWebhookM2(banco, amb.Relogio);
        var chaves = new ChaveIdempotenciaWebhook(Segredo);
        var assinado = "{\"object\": \"whatsapp_business_account\", \"entry\": [ quebrado " + Guid.NewGuid().ToString("N");
        var semAssinatura = "{\"object\": \"whatsapp_business_account\", \"entry\": [ quebrado " + Guid.NewGuid().ToString("N");
        var antes = await Escalar<long>("select count(*) from eventos_webhook_recusados");

        var r1 = await PostarAsync(api, assinado, AssinaturaWebhook.Calcular(Encoding.UTF8.GetBytes(assinado), Segredo));
        var meio = await Escalar<long>("select count(*) from eventos_webhook_recusados");
        var r2 = await PostarAsync(api, semAssinatura, null);
        var depois = await Escalar<long>("select count(*) from eventos_webhook_recusados");

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(1L, await Escalar<long>(
            $"select count(*) from eventos_webhook_recusados where chave = '{chaves.Calcular(Encoding.UTF8.GetBytes(assinado))}' and motivo = 'carga_invalida' and campo is null and identificador is null"));
        Assert.Equal(antes + 1, meio);
        Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);
        Assert.Equal(meio, depois);
        Assert.Equal(0L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where chave = '{chaves.Calcular(Encoding.UTF8.GetBytes(semAssinatura))}'"));
    }

    // ------------------------------------------------------------------ divergência de WABA

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Numero_da_empresa_com_entry_de_outra_WABA_e_processado_e_a_divergencia_registrada()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var outraWaba = NovaWaba();
        var wamid = "wamid.div." + Guid.NewGuid().ToString("N");
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        var r = await PostarAssinadoAsync(api, MensagemTexto(outraWaba, numero, wamid, "Qual o horário?", amb.Relogio.Agora));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(1L, await amb.ContarAsync($"mensagens where tenant_id = @tenant and wamid = '{wamid}'"));
        Assert.Equal(1L, await Escalar<long>($"select count(*) from eventos_webhook_recusados where identificador = '{numero}' and motivo = 'divergencia_waba' and campo = 'messages'"));
        Assert.Equal(0L, await amb.ContarAsync("ocorrencias_whatsapp where tenant_id = @tenant"));
    }

    // ------------------------------------------------------------------ erro de dado (decisão 50)

    [Fact]
    [Trait("Regra", "INV-15")]
    [Trait("Regra", "INV-23")]
    public async Task Evento_de_cliente_com_erro_de_dado_vira_ocorrencia_da_empresa_dona_do_numero_sem_dado_do_cliente()
    {
        // Sem caminho realista pela API: o leitor já descarta o que o banco recusaria (NUL, wa_id e wamid fora do
        // formato). O evento é montado com um texto que o PostgreSQL recusa (0x00: SQLSTATE 22021) e entregue ao
        // processador do webhook real, com a origem como o leitor produziria.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var waba = await WabaAsync(numero);
        var chaves = new ChaveIdempotenciaWebhook(Segredo);
        var wamid = "wamid.nul." + Guid.NewGuid().ToString("N");
        var origem = new OrigemWebhook("messages", waba, chaves.Calcular("recusa|" + wamid), chaves.Calcular("evento|" + wamid));
        var evento = new MensagemTextoWhatsApp(numero, wamid, amb.Relogio.Agora, WaIdDoCliente, "Sou a Maria\0 e quero ajuda") { Origem = origem };
        var processador = new ProcessadorWebhookWhatsApp(amb.App, amb.Orquestrador(new MotorFalso(_ => Task.FromResult("{}"))));

        // REG-021 (corrigido): a gravação da ocorrência falhava com 42501 (o papel seceletesc_app não tem SELECT, exigido pelo
        // "on conflict (tenant_id, chave)"); a exceção sai do catch do processador e o webhook responderia 500.
        var r1 = await processador.ProcessarAsync(new LoteWebhook([evento], [], []));
        var r2 = await processador.ProcessarAsync(new LoteWebhook([evento], [], []));

        Assert.Equal(1, r1.Recusados);
        Assert.Equal(1, r2.Recusados);
        Assert.Equal(1L, await amb.ContarAsync(
            $"ocorrencias_whatsapp where tenant_id = @tenant and origem = 'cliente_nao_registrado' and phone_number_id = '{numero}' and campo = 'messages' and evento = 'MENSAGEM' and detalhe ~ '^2[23][0-9A-Z]{{3}}$'"));
        Assert.Equal(0L, await outra.ContarAsync("ocorrencias_whatsapp where tenant_id = @tenant"));
        var linha = await amb.ConsultarAsync<string>("select row_to_json(o)::text from ocorrencias_whatsapp o where tenant_id = @tenant");
        foreach (var proibido in new[] { WaIdDoCliente, wamid, "Maria", "ajuda" })
        {
            Assert.DoesNotContain(proibido, linha!, StringComparison.Ordinal);
        }

        Assert.Equal(0L, await amb.ContarAsync($"mensagens where tenant_id = @tenant and wamid = '{wamid}'"));
    }

    [Fact]
    [Trait("Regra", "INV-15")]
    public async Task Texto_com_surrogate_isolado_nao_derruba_o_lote_assinado()
    {
        // Conteúdo do cliente (escape \ud800 sem par) num JSON válido. O leitor declara que só JSON inválido o faz lançar;
        // o evento ruim não pode levar junto os demais eventos do lote nem fazer a Meta reenviar o lote para sempre.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var waba = await WabaAsync(numero);
        var bom = "wamid.bom." + Guid.NewGuid().ToString("N");
        var ruim = "wamid.ruim." + Guid.NewGuid().ToString("N");
        var ts = Ts(amb.Relogio.Agora);
        var corpo = "{\"object\":\"whatsapp_business_account\",\"entry\":[{\"id\":\"" + waba + "\",\"changes\":[{\"field\":\"messages\",\"value\":{\"metadata\":{\"phone_number_id\":\""
            + numero + "\"},\"messages\":["
            + "{\"from\":\"" + WaIdDoCliente + "\",\"id\":\"" + ruim + "\",\"timestamp\":\"" + ts + "\",\"type\":\"text\",\"text\":{\"body\":\"oi \\ud800 tudo\"}},"
            + "{\"from\":\"" + WaIdDoCliente + "\",\"id\":\"" + bom + "\",\"timestamp\":\"" + ts + "\",\"type\":\"text\",\"text\":{\"body\":\"Qual o horário?\"}}"
            + "]}}]}]}";
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        var r = await PostarAssinadoAsync(api, corpo);

        // REG-023 (corrigido): LeitorWebhookWhatsApp.LerLote chamava JsonElement.GetString(), que lança ArgumentException ("Cannot
        // transcode invalid UTF-16 string") para o escape \ud800 sem par; o endpoint só trata JsonException, então o
        // webhook responde 500, nada do lote é registrado (nem a mensagem válida) e a Meta reenvia o lote indefinidamente.
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(1L, await amb.ContarAsync($"mensagens where tenant_id = @tenant and wamid = '{bom}'"));
    }

    // ------------------------------------------------------------------ isolamento

    [Fact]
    [Trait("Regra", "INV-10")]
    [Trait("Regra", "INV-26")]
    public async Task Ocorrencia_de_uma_empresa_nunca_aparece_para_outra()
    {
        await using var a = await AmbientePipeline.CriarAsync(banco);
        await using var b = await AmbientePipeline.CriarAsync(banco);
        var wabaA = await WabaAsync(await a.NumeroAsync());
        var wabaB = await WabaAsync(await b.NumeroAsync());
        await using var api = new ApiWebhookM2(banco, a.Relogio);

        // REG-021 (corrigido): mesmo 42501 da gravação de ocorrências (falta SELECT para o "on conflict"); nada é gravado para A.
        Assert.Equal(HttpStatusCode.OK, (await PostarAssinadoAsync(api, Lote(wabaA, "phone_number_quality_update",
            new { @event = "DOWNGRADE", current_limit = "TIER_250", display_phone_number = wabaA }))).StatusCode);

        var deA = await (await api.Cliente(a.ChaveSupervisor).GetAsync(new Uri("/supervisao/whatsapp/ocorrencias", UriKind.Relative))).JsonAsync();
        var respostaB = await api.Cliente(b.ChaveSupervisor).GetAsync(new Uri("/supervisao/whatsapp/ocorrencias", UriKind.Relative));
        var deB = await respostaB.JsonAsync();

        Assert.Contains(deA.EnumerateArray(), o => o.GetProperty("wabaId").GetString() == wabaA && o.GetProperty("evento").GetString() == "DOWNGRADE");
        Assert.Equal(HttpStatusCode.OK, respostaB.StatusCode);
        Assert.Equal(0, deB.GetArrayLength());
        Assert.DoesNotContain(wabaA, deB.GetRawText(), StringComparison.Ordinal);
        Assert.NotEqual(wabaA, wabaB);
        Assert.Equal(0L, await b.ContarAsync("ocorrencias_whatsapp where tenant_id = @tenant"));
    }

    // ------------------------------------------------------------------ revisão final da M2

    [Theory]
    [Trait("Regra", "INV-15")]
    [InlineData("mudanca_numerica")]
    [InlineData("erro_numerico_no_status")]
    [InlineData("valor_lista")]
    public async Task S_B1_elemento_de_tipo_inesperado_nao_derruba_o_lote_assinado(string caso)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync();
        var waba = await WabaAsync(numero);
        var bom = "wamid.bom." + Guid.NewGuid().ToString("N");
        var ts = Ts(amb.Relogio.Agora);
        var mensagemValida = "{\"from\":\"" + WaIdDoCliente + "\",\"id\":\"" + bom + "\",\"timestamp\":\"" + ts + "\",\"type\":\"text\",\"text\":{\"body\":\"Qual o horário?\"}}";
        var valorValido = "{\"metadata\":{\"phone_number_id\":\"" + numero + "\"},\"messages\":[" + mensagemValida + "]";
        var corpo = caso switch
        {
            "mudanca_numerica" => "{\"object\":\"whatsapp_business_account\",\"entry\":["
                + "{\"id\":\"" + waba + "\",\"changes\":[5]},"
                + "{\"id\":\"" + waba + "\",\"changes\":[{\"field\":\"messages\",\"value\":" + valorValido + "}}]}]}",
            "erro_numerico_no_status" => "{\"object\":\"whatsapp_business_account\",\"entry\":[{\"id\":\"" + waba + "\",\"changes\":[{\"field\":\"messages\",\"value\":"
                + valorValido + ",\"statuses\":[{\"id\":\"wamid.st." + Guid.NewGuid().ToString("N") + "\",\"status\":\"failed\",\"timestamp\":\"" + ts + "\",\"errors\":[1]}]}}]}]}",
            _ => "{\"object\":\"whatsapp_business_account\",\"entry\":[{\"id\":\"" + waba + "\",\"changes\":["
                + "{\"field\":\"messages\",\"value\":{\"metadata\":[1],\"messages\":[7]}},"
                + "{\"field\":\"account_update\",\"value\":{\"event\":\"X\",\"ban_info\":[1],\"violation_info\":\"y\"}},"
                + "{\"field\":\"messages\",\"value\":" + valorValido + "}}]}]}",
        };
        await using var api = new ApiWebhookM2(banco, amb.Relogio);

        var r = await PostarAssinadoAsync(api, corpo);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(1L, await amb.ContarAsync($"mensagens where tenant_id = @tenant and wamid = '{bom}'"));
    }

    [Theory]
    [Trait("Regra", "INV-15")]
    [InlineData("ocorrencias_whatsapp")]
    [InlineData("eventos_webhook_recusados")]
    public async Task S_B6_truncate_dos_registros_do_webhook_e_recusado_inclusive_para_o_dono(string tabela)
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await banco.ConsultarComoAdminAsync($"select registrar_evento_recusado('messages', null, null, 'carga_invalida', '{new string('b', 32)}{Guid.NewGuid():N}')");

        var erros = new Dictionary<string, string>();
        foreach (var usuario in new[] { "seceletesc_dono", "app_teste", "worker_teste", "supervisao_teste" })
        {
            // Sempre dentro de uma transação desfeita no fim: se a trava falhar, nada é apagado de verdade.
            await using var c = new Npgsql.NpgsqlConnection(banco.ConnectionString(usuario));
            await c.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            try
            {
                await using var cmd = new Npgsql.NpgsqlCommand($"truncate {tabela}", c, tx);
                await cmd.ExecuteNonQueryAsync();
                erros[usuario] = "aceito";
            }
            catch (Npgsql.PostgresException e)
            {
                erros[usuario] = e.SqlState;
            }
            finally
            {
                await tx.RollbackAsync();
            }
        }

        Assert.Equal("P0001", erros["seceletesc_dono"]);
        Assert.Equal(Npgsql.PostgresErrorCodes.InsufficientPrivilege, erros["app_teste"]);
        Assert.Equal(Npgsql.PostgresErrorCodes.InsufficientPrivilege, erros["worker_teste"]);
        Assert.Equal(Npgsql.PostgresErrorCodes.InsufficientPrivilege, erros["supervisao_teste"]);
        Assert.True(await Escalar<long>("select count(*) from eventos_webhook_recusados") > 0);
    }

    // ------------------------------------------------------------------ auxiliares

    private static string NovaWaba() => "7" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private async Task<string> WabaAsync(string numero) => await Escalar<string>($"select waba_id from tenant_numeros_whatsapp where phone_number_id = '{numero}'");

    private async Task<T> Escalar<T>(string sql) => (T)(await banco.ConsultarComoAdminAsync(sql))!;

    private static string Ts(DateTimeOffset em) => em.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Lote(string entryId, string campo, object valor) => JsonSerializer.Serialize(new
    {
        @object = "whatsapp_business_account",
        entry = new[] { new { id = entryId, time = 1_700_000_000, changes = new[] { new { field = campo, value = valor } } } },
    });

    private static string MensagemTexto(string entryId, string numero, string wamid, string texto, DateTimeOffset em) => Lote(entryId, "messages", new
    {
        messaging_product = "whatsapp",
        metadata = new { display_phone_number = "15550001111", phone_number_id = numero },
        contacts = new[] { new { profile = new { name = NomeDoCliente }, wa_id = WaIdDoCliente } },
        messages = new[] { new { from = WaIdDoCliente, id = wamid, timestamp = Ts(em), type = "text", text = new { body = texto } } },
    });

    private static Task<HttpResponseMessage> PostarAssinadoAsync(ApiWebhookM2 api, string corpo) =>
        PostarAsync(api, corpo, AssinaturaWebhook.Calcular(Encoding.UTF8.GetBytes(corpo), Segredo));

    private static async Task<HttpResponseMessage> PostarAsync(ApiWebhookM2 api, string corpo, string? assinatura)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri("/whatsapp/webhook", UriKind.Relative))
        {
            Content = new StringContent(corpo, Encoding.UTF8, "application/json"),
        };
        if (assinatura is not null)
        {
            pedido.Headers.Add("X-Hub-Signature-256", assinatura);
        }

        return await api.CreateClient().SendAsync(pedido);
    }

    /// <summary>A API real com os papéis da aplicação, o webhook configurado e a supervisão (sem envio: nada sai).</summary>
    private sealed class ApiWebhookM2(BancoFixture banco, TimeProvider relogio) : WebApplicationFactory<Program>
    {
        public HttpClient Cliente(string chave)
        {
            var c = CreateClient();
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", chave);
            return c;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("WhatsApp:ProcessamentoHabilitado", "true");
            builder.UseSetting("WhatsApp:EnvioHabilitado", "false");
            builder.ConfigureTestServices(s => s.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>());
            builder.UseSetting("ConnectionStrings:Supervisao", banco.ConnectionString("supervisao_teste"));
            builder.UseSetting("ConnectionStrings:App", banco.ConnectionString("app_teste"));
            builder.UseSetting("ConnectionStrings:Worker", banco.ConnectionString("worker_teste"));
            builder.UseSetting("WhatsApp:AppSecret", Segredo);
            builder.UseSetting("WhatsApp:TokenVerificacao", "token-de-verificacao-de-teste");
            builder.UseSetting("DadosProtegidos:ChavePublicaPem", AmbientePipeline.ChavePublicaPem);
            builder.ConfigureTestServices(s => s.AddSingleton(relogio));
        }
    }
}
