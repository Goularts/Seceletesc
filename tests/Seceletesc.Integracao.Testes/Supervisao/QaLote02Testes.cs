
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// QA Lote 02 (P-LOTE02, 2026-12-16): espera pela primeira mensagem pendente e ordem da listagem (MEL-027, parte),
/// usadas pelo Kanban de Atendimentos e pelas filas da Supervisão. Revisão preventiva: aviso e saída sem envio
/// correspondente não resolvem (guardião 2, seguranca 2), reação não abre pendência (guardião 1), limite por estado
/// (seguranca 1), linha oculta do atendente (seguranca 3).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class QaLote02Testes(BancoFixture banco)
{
    private static MotorFalso MotorQueTransfere() => new(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));

    private static async Task<ResumoConversa> UnicaAsync(AmbientePipeline amb) =>
        Assert.Single(await amb.Supervisao.ListarConversasAsync(amb.Supervisor, null));

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Aviso_de_encaminhamento_nao_resolve_e_nova_mensagem_nao_reinicia_a_espera()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar sobre outra coisa."));
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Equal(1L, await amb.ContarAsync("mensagens where tenant_id = @tenant and direcao = 'saida'"));

        amb.Relogio.Agora = inicio.AddMinutes(5);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Alguém aí?"));

        var c = await UnicaAsync(amb);
        Assert.Equal("TransferenciaPendente", c.Estado);
        Assert.Equal(inicio, c.PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-4")]
    public async Task Resposta_humana_enviada_resolve_e_reacao_nao_abre_pendencia()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        var orq = amb.Orquestrador(MotorQueTransfere());
        await orq.ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        await amb.Worker().ProcessarProximoAsync();
        await amb.AssumirAsync();

        amb.Relogio.Agora = inicio.AddMinutes(2);
        var conversa = await amb.ConversaIdAsync();
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.ResponderAsync(amb.Supervisor, conversa, "Olá, aqui é a equipe.")).Situacao);
        Assert.Equal(inicio, (await UnicaAsync(amb)).PendenteDesde); // só enfileirada: ainda pendente
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        Assert.Null((await UnicaAsync(amb)).PendenteDesde);

        amb.Relogio.Agora = inicio.AddMinutes(3);
        await orq.RegistrarNaoTextoAsync(amb.TenantId, AmbientePipeline.WaCliente, "reaction", "wamid.reacao." + Guid.NewGuid(), amb.Relogio.Agora, amb.NumeroPadrao);
        Assert.Null((await UnicaAsync(amb)).PendenteDesde);

        amb.Relogio.Agora = inicio.AddMinutes(20);
        await orq.ProcessarAsync(amb.Mensagem("Obrigado, mais uma dúvida."));
        Assert.Equal(inicio.AddMinutes(20), (await UnicaAsync(amb)).PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Resposta_automatica_enviada_resolve_a_pendencia()
    {
        // Revisão final, guardião 2: o caminho da decisão "resposta" (não só o humano).
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.ConhecimentoAsync("horario", "Atendemos de segunda a sexta, das 9h às 18h.");
        await amb.Orquestrador(new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Atendemos de segunda a sexta, das 9h às 18h.", "horario"))))
            .ProcessarAsync(amb.Mensagem("Qual o horário?"));
        Assert.Equal(AmbientePipeline.Inicio, (await UnicaAsync(amb)).PendenteDesde); // aprovada, ainda na fila
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());

        var c = await UnicaAsync(amb);
        Assert.Equal("Automatico", c.Estado);
        Assert.Null(c.PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Envio_de_outra_conversa_da_mesma_empresa_nao_resolve()
    {
        // Revisão final, guardião 1: o join exige a mesma conversa, não só o mesmo wamid na empresa.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        var orq = amb.Orquestrador(MotorQueTransfere());
        const string outroCliente = "5548999990201";
        await orq.ProcessarAsync(amb.Mensagem("Oi") with { WaIdCliente = outroCliente });
        var outra = await amb.ConsultarAsync<Guid>($"select cv.id from conversas cv join clientes cl on cl.id = cv.cliente_id where cv.tenant_id = @tenant and cl.wa_id = '{outroCliente}'");
        await amb.Worker().ProcessarProximoAsync();
        await amb.Supervisao.AssumirAsync(amb.Supervisor, outra);
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.ResponderAsync(amb.Supervisor, outra, "Resposta da outra conversa.")).Situacao);
        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        // O envio da outra conversa passa a ter um wamid que só a saída desta conversa usa.
        var wamid = "wamid.outra.conversa." + Guid.NewGuid();
        // Montagem do cenário só no teste: o envio enviado é imutável, então os gatilhos ficam desligados só nesta transação.
        await banco.ConsultarComoAdminAsync($"begin; set local session_replication_role = replica; update outbox set wamid = '{wamid}' where tenant_id = '{amb.TenantId}' and conversa_id = '{outra}' and autor_id is not null; commit;");

        await orq.ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        var conversa = await amb.ConsultarAsync<Guid>($"select cv.id from conversas cv join clientes cl on cl.id = cv.cliente_id where cv.tenant_id = @tenant and cl.wa_id = '{AmbientePipeline.WaCliente}'");
        await banco.ConsultarComoAdminAsync(
            $"insert into mensagens (id, tenant_id, conversa_id, direcao, texto_mascarado, wamid, ocorrida_em) values ('{Guid.NewGuid()}', '{amb.TenantId}', '{conversa}', 'saida', 'x', '{wamid}', '{inicio.AddMinutes(1):O}')");

        var lista = await amb.Supervisao.ListarConversasAsync(amb.Supervisor, null);
        Assert.Equal(inicio, lista.Single(c => c.Id == conversa).PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Saida_sem_envio_correspondente_na_mesma_conversa_nao_resolve()
    {
        // Mesmo wamid de um envio de outra empresa e saída sem envio na fila: nenhum dos dois conta como resposta.
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        await outra.Orquestrador(MotorQueTransfere()).ProcessarAsync(outra.Mensagem("Oi"));
        await outra.Worker().ProcessarProximoAsync();
        await outra.AssumirAsync();
        await outra.Supervisao.ResponderAsync(outra.Supervisor, await outra.ConversaIdAsync(), "Resposta da outra empresa.");
        await outra.Worker().ProcessarProximoAsync();
        var wamidOutra = await outra.ConsultarAsync<string>("select wamid from outbox where tenant_id = @tenant and autor_id is not null");
        Assert.False(string.IsNullOrEmpty(wamidOutra));

        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        var conversa = await amb.ConversaIdAsync();
        foreach (var wamid in new[] { wamidOutra!, "wamid.sem.envio." + Guid.NewGuid() })
        {
            await banco.ConsultarComoAdminAsync(
                $"insert into mensagens (id, tenant_id, conversa_id, direcao, texto_mascarado, wamid, ocorrida_em) values ('{Guid.NewGuid()}', '{amb.TenantId}', '{conversa}', 'saida', 'x', '{wamid}', '{inicio.AddMinutes(1):O}')");
        }

        Assert.Equal(inicio, (await UnicaAsync(amb)).PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Pendentes_vem_primeiro_da_espera_mais_antiga_e_nova_mensagem_nao_muda_a_ordem()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        var orq = amb.Orquestrador(MotorQueTransfere());
        const string antiga = "5548999990101", nova = "5548999990102", resolvida = "5548999990103";

        await orq.ProcessarAsync(amb.Mensagem("Primeiro") with { WaIdCliente = antiga });
        amb.Relogio.Agora = inicio.AddMinutes(10);
        await orq.ProcessarAsync(amb.Mensagem("Segundo") with { WaIdCliente = nova });
        amb.Relogio.Agora = inicio.AddMinutes(30);
        await orq.ProcessarAsync(amb.Mensagem("Mais uma da antiga") with { WaIdCliente = antiga });
        await banco.ConsultarComoAdminAsync(
            $"insert into clientes (id, tenant_id, wa_id) values ('{Guid.NewGuid()}', '{amb.TenantId}', '{resolvida}')");
        await banco.ConsultarComoAdminAsync($"""
            insert into conversas (id, tenant_id, cliente_id, numero_empresa, estado, versao_estado, ultima_mensagem_cliente_em)
            select '{Guid.NewGuid()}', tenant_id, id, null, 'TransferenciaPendente', 1, '{inicio.AddMinutes(40):O}' from clientes where tenant_id = '{amb.TenantId}' and wa_id = '{resolvida}'
            """);

        var lista = await amb.Supervisao.ListarConversasAsync(amb.Supervisor, "TransferenciaPendente");

        Assert.Equal([antiga, nova, resolvida], lista.Select(c => c.WaIdCliente));
        Assert.Equal(inicio, lista[0].PendenteDesde);
        Assert.Equal(inicio.AddMinutes(10), lista[1].PendenteDesde);
        Assert.Null(lista[2].PendenteDesde);
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Pendencias_antigas_nao_escondem_uma_transferencia_nova()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var antes = amb.Relogio.Agora.AddDays(-3);
        await banco.ConsultarComoAdminAsync($"""
            with cl as (
              insert into clientes (id, tenant_id, wa_id)
              select gen_random_uuid(), '{amb.TenantId}', '55489' || lpad(g::text, 8, '0') from generate_series(1, {ServicoSupervisao.LimitePorEstado + 1}) g
              returning id),
            cv as (
              insert into conversas (id, tenant_id, cliente_id, numero_empresa, estado, versao_estado, ultima_mensagem_cliente_em)
              select gen_random_uuid(), '{amb.TenantId}', id, null, 'Automatico', 1, '{antes:O}' from cl
              returning id)
            insert into mensagens (id, tenant_id, conversa_id, direcao, texto_mascarado, wamid, ocorrida_em)
            select gen_random_uuid(), '{amb.TenantId}', id, 'entrada', 'antiga', 'wamid.antiga.' || id, '{antes:O}' from cv
            """);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Preciso de ajuda agora."));

        var lista = await amb.Supervisao.ListarConversasAsync(amb.Supervisor, null);

        Assert.Contains(lista, c => c.WaIdCliente == AmbientePipeline.WaCliente && c.Estado == "TransferenciaPendente");
        Assert.Equal(ServicoSupervisao.LimitePorEstado, lista.Count(c => c.Estado == "Automatico"));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Linha_oculta_do_atendente_tem_a_espera_mas_nao_o_cliente_nem_o_apelido()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        var conversa = await amb.ConversaIdAsync();
        Assert.Equal(SituacaoOperacao.Ok, (await amb.Supervisao.DefinirApelidoAsync(amb.Supervisor, conversa, "Maria")).Situacao);
        var (atendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);

        var linha = Assert.Single(await amb.Supervisao.ListarConversasAsync(atendente, null));

        Assert.True(linha.NaFila);
        Assert.Null(linha.ClienteId);
        Assert.Null(linha.ApelidoCliente);
        Assert.StartsWith("*", linha.WaIdCliente, StringComparison.Ordinal);
        Assert.Equal(AmbientePipeline.Inicio, linha.PendenteDesde);
    }
}
