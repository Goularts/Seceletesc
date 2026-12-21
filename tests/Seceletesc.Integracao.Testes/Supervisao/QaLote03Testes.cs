using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Infraestrutura.Nucleo;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// QA Lote 03, QA-12 (P-LOTE03, 2026-12-16): a coluna do Kanban é de quem responde pela conversa, calculada pelo
/// backend a partir do estado e da situação da pendência. Conversa que a IA não vai tratar não aparece como atendida
/// pela secretária, mas nada muda de estado: não há transferência nova (decisões 41 e 54; pendência MEL-032).
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class QaLote03Testes(BancoFixture banco)
{
    private static MotorFalso MotorQueTransfere() => new(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));

    private static async Task<ResumoConversa> UnicaAsync(AmbientePipeline amb) =>
        Assert.Single(await amb.Supervisao.ListarConversasAsync(amb.Supervisor, null));

    [Fact]
    [Trait("Regra", "INV-2")]
    public async Task Mensagem_na_fila_da_ia_fica_com_a_secretaria()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).RegistrarAsync(amb.Mensagem("Qual o horário?"));

        var c = await UnicaAsync(amb);

        Assert.Equal("Automatico", c.Estado);
        Assert.Equal("aguardando_ia", c.SituacaoPendencia);
        Assert.Equal("secretaria", c.Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Resposta_aprovada_na_fila_fica_com_a_secretaria_e_depois_do_envio_nao_ha_pendencia()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.ConhecimentoAsync("horario", "Atendemos de segunda a sexta, das 9h às 18h.");
        await amb.Orquestrador(new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Atendemos de segunda a sexta, das 9h às 18h.", "horario"))))
            .ProcessarAsync(amb.Mensagem("Qual o horário?"));

        var naFila = await UnicaAsync(amb);
        Assert.Equal("envio_na_fila", naFila.SituacaoPendencia);
        Assert.Equal("secretaria", naFila.Responsavel);

        Assert.Equal(ResultadoCiclo.Enviada, await amb.Worker().ProcessarProximoAsync());
        var enviada = await UnicaAsync(amb);
        Assert.Equal("sem_pendencia", enviada.SituacaoPendencia);
        Assert.Equal("secretaria", enviada.Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-5")]
    public async Task Liberada_sem_resposta_vai_para_aguardando_humano_sem_transferir()
    {
        // Diagnóstico do QA-12: transferida, assumida e liberada sem resposta. A IA não trata a mensagem anterior à
        // liberação (padrão da pendência MEL-032), então ninguém está respondendo, mas o estado continua Automatico.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var inicio = amb.Relogio.Agora;
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        await amb.Worker().ProcessarProximoAsync(); // aviso de encaminhamento: não é resposta
        await amb.AssumirAsync();
        amb.Relogio.Agora = inicio.AddMinutes(30);
        await amb.LiberarAsync();
        var versao = await amb.VersaoConversaAsync();

        var c = await UnicaAsync(amb);

        Assert.Equal("Automatico", c.Estado);
        Assert.Equal(inicio, c.PendenteDesde);
        Assert.Equal("anterior_liberacao", c.SituacaoPendencia);
        Assert.Equal("aguardando_humano", c.Responsavel);
        Assert.Equal(versao, await amb.VersaoConversaAsync()); // a listagem não transfere nem muda o estado
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Transferida_aguarda_humano_e_assumida_fica_com_o_humano()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        Assert.Equal("aguardando_humano", (await UnicaAsync(amb)).Responsavel);

        await amb.AssumirAsync();
        Assert.Equal("humano", (await UnicaAsync(amb)).Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-7")]
    public async Task Resposta_bloqueada_aparece_como_bloqueada_e_aguarda_humano()
    {
        // Revisão final do lote 03 (seguranca 3, guardião 4): a consulta da situação "bloqueada" pelo SQL real.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));

        var c = await UnicaAsync(amb);

        Assert.Equal("TransferenciaPendente", c.Estado);
        Assert.Equal("bloqueada", c.SituacaoPendencia);
        Assert.Equal("aguardando_humano", c.Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-6")]
    public async Task Envio_incerto_aparece_como_incerto_e_aguarda_humano()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.ConhecimentoAsync("horario", "Atendemos de segunda a sexta, das 9h às 18h.");
        await amb.Orquestrador(new MotorFalso(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Atendemos de segunda a sexta, das 9h às 18h.", "horario"))))
            .ProcessarAsync(amb.Mensagem("Qual o horário?"));
        amb.Gateway.Respostas.Enqueue(() => new ResultadoEnvio(SituacaoEnvio.Incerta, null, "timeout"));
        Assert.Equal(ResultadoCiclo.Incerta, await amb.Worker().ProcessarProximoAsync());

        var c = await UnicaAsync(amb);

        Assert.Equal("envio_incerto", c.SituacaoPendencia);
        Assert.Equal("aguardando_humano", c.Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Numero_inativo_aguarda_humano_sem_transferir_e_o_atendente_continua_com_a_linha_oculta()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var numero = await amb.NumeroAsync(operacional: false);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Oi, tem alguém?") with { NumeroEmpresa = numero });

        var c = await UnicaAsync(amb);
        Assert.Equal("Automatico", c.Estado);
        Assert.Equal("numero_inativo", c.SituacaoPendencia);
        Assert.Equal("aguardando_humano", c.Responsavel);

        var (atendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        var linha = Assert.Single(await amb.Supervisao.ListarConversasAsync(atendente, null));
        Assert.Null(linha.ClienteId);
        Assert.Null(linha.ApelidoCliente);
        Assert.StartsWith("*", linha.WaIdCliente, StringComparison.Ordinal);
        Assert.Equal("numero_inativo", linha.SituacaoPendencia);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_nao_ve_nem_assume_a_conversa_liberada_sem_resposta()
    {
        // Revisão preventiva, seguranca M1 e guardião 1: o responsável calculado é só exibição, não permissão.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        await amb.Worker().ProcessarProximoAsync();
        await amb.AssumirAsync();
        await amb.LiberarAsync();
        Assert.Equal("aguardando_humano", (await UnicaAsync(amb)).Responsavel);

        var (atendente, _) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        Assert.Empty(await amb.Supervisao.ListarConversasAsync(atendente, null));
        Assert.Equal(SituacaoOperacao.Proibida, (await amb.Supervisao.AssumirAsync(atendente, await amb.ConversaIdAsync())).Situacao);
        Assert.Equal("Automatico", await amb.EstadoConversaAsync());
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Supervisao_le_so_as_colunas_de_identificacao_da_fila_da_ia_sem_escrita_nem_bypass()
    {
        // Revisão preventiva, seguranca M2 (migração 0018).
        var r = await banco.ConsultarComoAdminAsync("""
            select concat_ws(',',
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'tenant_id', 'select'),
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'conversa_id', 'select'),
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'mensagem_id', 'select'),
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'tentativas', 'select'),
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'disponivel_em', 'select'),
              has_column_privilege('seceletesc_supervisao', 'fila_ia', 'deteccao_falhou', 'select'),
              has_table_privilege('seceletesc_supervisao', 'fila_ia', 'insert'),
              has_table_privilege('seceletesc_supervisao', 'fila_ia', 'update'),
              has_table_privilege('seceletesc_supervisao', 'fila_ia', 'delete'),
              (select rolbypassrls from pg_roles where rolname = 'seceletesc_supervisao'),
              (select relrowsecurity from pg_class where relname = 'fila_ia'))
            """);
        Assert.Equal("t,t,t,f,f,f,f,f,f,f,t", r);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Fila_da_ia_de_uma_conversa_nao_muda_a_situacao_de_outra_da_mesma_empresa()
    {
        // Revisão preventiva, seguranca B3: cada exists() repete tenant_id e conversa_id.
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        var orq = amb.Orquestrador(MotorQueTransfere());
        await orq.ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        await amb.Worker().ProcessarProximoAsync();
        await amb.AssumirAsync();
        amb.Relogio.Agora = amb.Relogio.Agora.AddMinutes(10);
        await amb.LiberarAsync();
        const string outroCliente = "5548999990301";
        await orq.RegistrarAsync(amb.Mensagem("Qual o horário?") with { WaIdCliente = outroCliente });

        var lista = await amb.Supervisao.ListarConversasAsync(amb.Supervisor, null);

        Assert.Equal("aguardando_ia", lista.Single(c => c.WaIdCliente == outroCliente).SituacaoPendencia);
        Assert.Equal("anterior_liberacao", lista.Single(c => c.WaIdCliente == AmbientePipeline.WaCliente).SituacaoPendencia);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Linha_oculta_mantem_so_os_codigos_da_situacao()
    {
        var r = new ResumoConversa(Guid.NewGuid(), "5548999990000", "Automatico", 1, null, true, false, null, null, null,
            ClienteId: Guid.NewGuid(), ApelidoCliente: "Maria", SituacaoPendencia: "numero_inativo", Responsavel: "aguardando_humano");

        var o = ServicoSupervisao.Ocultar(r);

        Assert.Null(o.ClienteId);
        Assert.Null(o.ApelidoCliente);
        Assert.Equal("numero_inativo", o.SituacaoPendencia);
        Assert.Equal("aguardando_humano", o.Responsavel);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Fila_da_ia_de_outra_empresa_nao_aparece_nem_muda_a_situacao()
    {
        await using var outra = await AmbientePipeline.CriarAsync(banco);
        await outra.Orquestrador(MotorQueTransfere()).RegistrarAsync(outra.Mensagem("Mensagem da outra empresa"));

        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).ProcessarAsync(amb.Mensagem("Quero falar com alguém."));
        await amb.Worker().ProcessarProximoAsync();
        await amb.AssumirAsync();
        amb.Relogio.Agora = amb.Relogio.Agora.AddMinutes(10);
        await amb.LiberarAsync();

        // A leitura nova da supervisão na fila da IA continua presa à empresa da transação (RLS).
        var visiveis = await AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, amb.Supervisor.Id, async (c, tx, ct) =>
        {
            await using var cmd = new NpgsqlCommand("select count(*) from fila_ia", c, tx);
            return (long)(await cmd.ExecuteScalarAsync(ct))!;
        });
        Assert.Equal(0L, visiveis);
        Assert.Equal("anterior_liberacao", (await UnicaAsync(amb)).SituacaoPendencia);
    }
}
