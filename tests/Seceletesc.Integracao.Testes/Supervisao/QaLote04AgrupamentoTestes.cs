using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Seceletesc.Aplicacao.Envio;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Laboratorio.Motor;

namespace Seceletesc.Integracao.Testes.Supervisao;

/// <summary>
/// QA Lote 04, QA-20 (MEL-082): agrupamento de solicitações para a revisão humana. Prova as garantias do backend:
/// leitura estrita, junção por empresa e ID controle, grupo do próprio cliente isolado, só rótulo confirmado vai ao
/// classificador, contexto sem mensagens fora de operação, papel conferido na rota e no banco, remoção definitiva,
/// e nenhuma mudança em conversa, fila, decisão ou conhecimento. A qualidade semântica é validada no laboratório.
/// </summary>
[Collection(ColecaoBanco.Nome)]
public sealed class QaLote04AgrupamentoTestes(BancoFixture banco)
{
    private const string OutroCliente = "5511977776666";

    /// <summary>Classificador determinístico do laboratório, registrando o que recebeu.</summary>
    private sealed class ClassificadorEspiao(IClassificadorSolicitacao? interno = null) : IClassificadorSolicitacao
    {
        private readonly IClassificadorSolicitacao _interno = interno ?? new ClassificadorLaboratorio();

        public List<ContextoClassificacao> Contextos { get; } = [];

        public bool Disponivel => _interno.Disponivel;

        public Task<RespostaMotor> ClassificarAsync(ContextoClassificacao contexto, CancellationToken ct)
        {
            Contextos.Add(contexto);
            return _interno.ClassificarAsync(contexto, ct);
        }
    }

    private static async Task<AmbientePipeline> AmbienteAsync(BancoFixture banco)
    {
        var amb = await AmbientePipeline.CriarAsync(banco);
        await amb.NumeroAsync();
        await amb.AlinharRelogioAoBancoAsync();
        return amb;
    }

    private static MotorFalso MotorQueTransfere() => new(ctx => Task.FromResult(MotorFalso.Rascunho(ctx, "Texto qualquer.", "inexistente")));

    /// <summary>Registra a mensagem pelo núcleo e tira da fila da IA (simula a fila já tratada).</summary>
    private static async Task RecebidaAsync(AmbientePipeline amb, string texto, string? waId = null, string? numero = null)
    {
        var m = amb.Mensagem(texto);
        if (waId is not null || numero is not null)
        {
            m = m with { WaIdCliente = waId ?? m.WaIdCliente, NumeroEmpresa = numero ?? m.NumeroEmpresa };
        }

        await amb.Orquestrador(MotorQueTransfere()).RegistrarAsync(m);
        await EsvaziarFilaAsync(amb);
    }

    private static async Task EsvaziarFilaAsync(AmbientePipeline amb)
    {
        await using var c = new NpgsqlConnection(amb.Banco.ConnectionStringAdmin);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("update fila_ia set disponivel_em = now() + interval '100 years'", c);
        await cmd.ExecuteNonQueryAsync();
    }

    private static ServicoAgrupamento Servico(AmbientePipeline amb, IClassificadorSolicitacao classificador) =>
        new(amb.SupervisaoDs, classificador, amb.Relogio);

    private static Task<long> ContarClassificacoesAsync(AmbientePipeline amb, string filtro = "true") =>
        amb.ContarAsync($"classificacoes_solicitacao where tenant_id = '{amb.TenantId}' and {filtro}");

    [Fact]
    [Trait("Regra", "INV-16")]
    public async Task Pedidos_iguais_de_clientes_diferentes_formam_um_grupo_e_cordialidade_fica_fora()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        await RecebidaAsync(amb, "Funciona no sábado de manhã?", OutroCliente);
        await RecebidaAsync(amb, "Obrigado!", OutroCliente);
        using var s = Servico(amb, new ClassificadorEspiao());

        var r = await s.AgruparAsync(amb.Supervisor, default);

        Assert.Equal("concluido", r.Situacao);
        Assert.Equal(3, r.Classificadas);
        var painel = await s.PainelAsync(amb.Supervisor, default);
        var g = Assert.Single(painel.Grupos);
        Assert.Equal(2, g.Solicitacoes);
        Assert.False(g.Especifico);
        Assert.Equal("provisorio", g.Situacao);
        Assert.Equal(1, await ContarClassificacoesAsync(amb, "situacao = 'nao_pedido'"));
        Assert.Equal(0, painel.Pendentes);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Pedido_que_depende_do_proprio_cliente_fica_num_grupo_da_conversa_nunca_juntado()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Preciso da segunda via do meu boleto");
        await RecebidaAsync(amb, "Pode mandar meu boleto de novo?", OutroCliente);
        var espiao = new ClassificadorEspiao();
        using var s = Servico(amb, espiao);

        await s.AgruparAsync(amb.Supervisor, default);

        var grupos = (await s.PainelAsync(amb.Supervisor, default)).Grupos;
        Assert.Equal(2, grupos.Count);
        Assert.All(grupos, g => Assert.True(g.Especifico));
        Assert.All(grupos, g => Assert.Equal(1, g.Solicitacoes));

        // Confirmado, o grupo específico continua fora do que é oferecido ao classificador.
        await s.ConfirmarAsync(amb.Supervisor, grupos[0].Id, null, default);
        await RecebidaAsync(amb, "Qual o horário?");
        await s.AgruparAsync(amb.Supervisor, default);
        Assert.Empty(espiao.Contextos[^1].Grupos);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task So_rotulo_confirmado_por_humano_vai_ao_classificador_e_nunca_texto_de_outra_conversa()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Bom dia, tudo bem?");
        await RecebidaAsync(amb, "Qual o horário de vocês?");
        await RecebidaAsync(amb, "Quero agendar uma consulta", OutroCliente);
        var espiao = new ClassificadorEspiao();
        using var s = Servico(amb, espiao);

        await s.AgruparAsync(amb.Supervisor, default);

        Assert.All(espiao.Contextos, c => Assert.Empty(c.Grupos)); // provisórios nunca vão ao modelo
        var agendamento = espiao.Contextos.Single(c => c.Mensagem.Contains("agendar", StringComparison.Ordinal));
        Assert.Empty(agendamento.Anteriores); // a conversa do outro cliente não aparece como contexto
        var horario = espiao.Contextos.Single(c => c.Mensagem.Contains("horário", StringComparison.Ordinal));
        Assert.Equal(["Bom dia, tudo bem?"], horario.Anteriores);

        var grupoHorario = (await s.PainelAsync(amb.Supervisor, default)).Grupos.Single(g => g.Rotulo == "horário de funcionamento");
        Assert.Equal(SituacaoOperacao.Ok, (await s.ConfirmarAsync(amb.Supervisor, grupoHorario.Id, "Horário de atendimento", default)).Situacao);
        await RecebidaAsync(amb, "Até que horas vocês abrem?", OutroCliente);
        await s.AgruparAsync(amb.Supervisor, default);

        var oferecidos = espiao.Contextos[^1].Grupos;
        var unico = Assert.Single(oferecidos);
        Assert.Equal("Horário de atendimento", unico.Rotulo);
        Assert.Equal("G1", unico.Referencia);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Grupos_sao_separados_por_numero_e_outra_empresa_nao_ve_nada()
    {
        await using var amb = await AmbienteAsync(banco);
        var segundo = await amb.NumeroAsync();
        await amb.AlinharRelogioAoBancoAsync();
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        await RecebidaAsync(amb, "Vocês abrem no sábado?", numero: segundo);
        using var s = Servico(amb, new ClassificadorEspiao());
        await s.AgruparAsync(amb.Supervisor, default);

        var grupos = (await s.PainelAsync(amb.Supervisor, default)).Grupos;
        Assert.Equal(2, grupos.Count);
        Assert.Equal(2, grupos.Select(g => g.NumeroEmpresa).Distinct().Count());

        // Separar solicitações de números diferentes é recusado.
        var membros = new List<Guid>();
        foreach (var g in grupos)
        {
            membros.AddRange((await s.DetalheAsync(amb.Supervisor, g.Id, default))!.Solicitacoes.Select(x => x.MensagemId));
        }

        Assert.Equal(SituacaoOperacao.Invalida, (await s.SepararAsync(amb.Supervisor, membros, "sábado", default)).Situacao);

        await using var outra = await AmbienteAsync(banco);
        using var s2 = Servico(outra, new ClassificadorEspiao());
        Assert.Empty((await s2.PainelAsync(outra.Supervisor, default)).Grupos);
        Assert.Null(await s2.DetalheAsync(outra.Supervisor, grupos[0].Id, default));
        Assert.Equal(SituacaoOperacao.NaoEncontrada, (await s2.ConfirmarAsync(outra.Supervisor, grupos[0].Id, null, default)).Situacao);
        Assert.Equal(SituacaoOperacao.NaoEncontrada, (await s2.RemoverAsync(outra.Supervisor, membros[0], default)).Situacao);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Mensagem_de_numero_inativo_nao_e_classificada_nem_vai_como_contexto()
    {
        await using var amb = await AmbienteAsync(banco);
        var inativo = await amb.NumeroAsync(operacional: false);
        await RecebidaAsync(amb, "Vocês abrem no sábado?", numero: inativo);
        var espiao = new ClassificadorEspiao();
        using var s = Servico(amb, espiao);

        var r = await s.AgruparAsync(amb.Supervisor, default);

        Assert.Equal("concluido", r.Situacao);
        Assert.Empty(espiao.Contextos);
        Assert.Equal(0, await ContarClassificacoesAsync(amb));
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Com_a_fila_da_ia_pendente_nao_chama_o_classificador()
    {
        await using var amb = await AmbienteAsync(banco);
        await amb.Orquestrador(MotorQueTransfere()).RegistrarAsync(amb.Mensagem("Vocês abrem no sábado?"));
        var espiao = new ClassificadorEspiao();
        using var s = Servico(amb, espiao);

        var r = await s.AgruparAsync(amb.Supervisor, default);

        Assert.Equal("fila_ia", r.Situacao);
        Assert.Empty(espiao.Contextos);
        Assert.Equal(0, await ContarClassificacoesAsync(amb));
        await EsvaziarFilaAsync(amb);
    }

    [Fact]
    [Trait("Regra", "INV-3")]
    public async Task Sem_motor_responde_indisponivel_sem_reservar_nada()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        using var s = Servico(amb, new ClassificadorIndisponivel());

        var r = await s.AgruparAsync(amb.Supervisor, default);

        Assert.Equal("indisponivel", r.Situacao);
        Assert.Equal(0, await ContarClassificacoesAsync(amb));
        Assert.False((await s.PainelAsync(amb.Supervisor, default)).Disponivel);
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Leitura_estrita_recusa_rotulo_com_telefone_e_grupo_nao_oferecido_e_para_em_3_tentativas()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Teste #lab:classifica-invalido");
        await RecebidaAsync(amb, "Teste #lab:classifica-grupo-falso", OutroCliente);
        await RecebidaAsync(amb, "Teste #lab:classifica-json", "5511966665555");
        var espiao = new ClassificadorEspiao();
        using var s = Servico(amb, espiao);

        var r = await s.AgruparAsync(amb.Supervisor, default);
        Assert.Equal(3, r.Falhas);
        Assert.Empty((await s.PainelAsync(amb.Supervisor, default)).Grupos);
        Assert.Equal(1, await ContarClassificacoesAsync(amb, "falha = 'rotulo_conteudo'"));
        Assert.Equal(1, await ContarClassificacoesAsync(amb, "falha = 'grupo_nao_oferecido'"));
        Assert.Equal(1, await ContarClassificacoesAsync(amb, "falha = 'formato'"));

        await s.AgruparAsync(amb.Supervisor, default);
        await s.AgruparAsync(amb.Supervisor, default);
        var chamadas = espiao.Contextos.Count;
        await s.AgruparAsync(amb.Supervisor, default);
        Assert.Equal(9, chamadas);
        Assert.Equal(chamadas, espiao.Contextos.Count); // depois de 3 tentativas, não chama mais
        Assert.Equal(3, await ContarClassificacoesAsync(amb, "tentativas = 3 and situacao = 'falhou'"));
        Assert.Equal(3, (await s.PainelAsync(amb.Supervisor, default)).Falhas);
    }

    [Fact]
    [Trait("Regra", "INV-17")]
    public async Task Removida_nunca_volta_separar_e_confirmar_sao_do_humano()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        await RecebidaAsync(amb, "Abre domingo também?", OutroCliente);
        await RecebidaAsync(amb, "Atendem no fim de semana?", "5511966665555");
        using var s = Servico(amb, new ClassificadorEspiao());
        await s.AgruparAsync(amb.Supervisor, default);
        var grupo = Assert.Single((await s.PainelAsync(amb.Supervisor, default)).Grupos);
        var membros = (await s.DetalheAsync(amb.Supervisor, grupo.Id, default))!.Solicitacoes;
        Assert.Equal(3, membros.Count);

        Assert.Equal(SituacaoOperacao.Ok, (await s.RemoverAsync(amb.Supervisor, membros[0].MensagemId, default)).Situacao);
        await s.AgruparAsync(amb.Supervisor, default);
        Assert.Equal(1, await ContarClassificacoesAsync(amb, "situacao = 'removida' and removida_por is not null"));
        Assert.Equal(2, (await s.DetalheAsync(amb.Supervisor, grupo.Id, default))!.Solicitacoes.Count);
        await Assert.ThrowsAsync<PostgresException>(() => AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, amb.Supervisor.Id, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand($"update classificacoes_solicitacao set situacao = 'falhou', removida_por = null, removida_em = null where mensagem_id = '{membros[0].MensagemId}'", c, tx);
            return await cmd.ExecuteNonQueryAsync(t);
        }));

        // Separar com rótulo inválido é recusado; com rótulo humano, nasce confirmado.
        Assert.Equal(SituacaoOperacao.Invalida, (await s.SepararAsync(amb.Supervisor, [membros[1].MensagemId], "ligue 11988887777", default)).Situacao);
        var sep = await s.SepararAsync(amb.Supervisor, [membros[1].MensagemId], "Atendimento aos domingos", default);
        Assert.Equal(SituacaoOperacao.Ok, sep.Situacao);
        var novo = (await s.DetalheAsync(amb.Supervisor, sep.Id!.Value, default))!;
        Assert.Equal("confirmado", novo.Grupo.Situacao);
        Assert.Equal("humano", novo.Grupo.Origem);
        Assert.Single(novo.Solicitacoes);

        // Rótulo repetido no mesmo número: conflito, sem estado parcial.
        Assert.Equal(SituacaoOperacao.Conflito, (await s.ConfirmarAsync(amb.Supervisor, grupo.Id, "atendimento aos DOMINGOS", default)).Situacao);
        Assert.Equal(SituacaoOperacao.Ok, (await s.ConfirmarAsync(amb.Supervisor, grupo.Id, "Atendimento no fim de semana", default)).Situacao);
        Assert.Equal(1, await amb.ContarAsync($"grupos_solicitacao where id = '{grupo.Id}' and situacao = 'confirmado' and confirmado_por = '{amb.Supervisor.Id}'"));
    }

    [Fact]
    [Trait("Regra", "INV-18")]
    public async Task Agrupar_e_revisar_nao_muda_conversa_fila_decisao_nem_conhecimento_e_o_vinculo_nao_aprova()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        var pendente = await amb.ConhecimentoAsync("horario", "Abrimos aos sábados das 8h às 12h.", status: "Rev");
        var antes = await RetratoAsync(amb);
        using var s = Servico(amb, new ClassificadorEspiao());

        await s.AgruparAsync(amb.Supervisor, default);
        var grupo = Assert.Single((await s.PainelAsync(amb.Supervisor, default)).Grupos);
        await s.ConfirmarAsync(amb.Supervisor, grupo.Id, null, default);
        Assert.Equal(SituacaoOperacao.Ok, (await s.VincularConhecimentoAsync(amb.Supervisor, grupo.Id, pendente.ItemId, default)).Situacao);
        Assert.Equal(SituacaoOperacao.Ok, (await s.VincularConhecimentoAsync(amb.Supervisor, grupo.Id, pendente.ItemId, default)).Situacao);
        Assert.Equal(SituacaoOperacao.NaoEncontrada, (await s.VincularConhecimentoAsync(amb.Supervisor, grupo.Id, Guid.NewGuid(), default)).Situacao);

        Assert.Equal(antes, await RetratoAsync(amb));
        Assert.Equal(pendente.ItemId, (await s.DetalheAsync(amb.Supervisor, grupo.Id, default))!.Grupo.ItemConhecimentoId);

        // Auditoria sem conversa, texto ou rótulo.
        var eventos = await amb.ConsultarAsync<string>(
            "select string_agg(coalesce(conversa_id::text, '') || dados::text, ' ') from eventos_historico where tenant_id = @tenant and tipo like 'agrupamento_%'");
        Assert.NotNull(eventos);
        Assert.DoesNotContain("sábado", eventos, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("horário", eventos, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("classificador-simulado", eventos, StringComparison.Ordinal);
    }

    private static async Task<string> RetratoAsync(AmbientePipeline amb) => string.Join("|",
        await amb.ConsultarAsync<long>("select sum(versao_estado)::bigint from conversas where tenant_id = @tenant"),
        await amb.ConsultarAsync<string>("select string_agg(estado, ',' order by id) from conversas where tenant_id = @tenant"),
        await amb.ContarAsync($"fila_ia where tenant_id = '{amb.TenantId}'"),
        await amb.ContarAsync($"fila_envio where tenant_id = '{amb.TenantId}'"),
        await amb.ContarAsync($"decisoes_envio where tenant_id = '{amb.TenantId}'"),
        await amb.ContarAsync($"outbox where tenant_id = '{amb.TenantId}'"),
        await amb.ConsultarAsync<string>("select string_agg(status || ':' || coalesce(versao_vigente::text, ''), ',' order by id) from itens_conhecimento where tenant_id = @tenant"),
        await amb.ContarAsync($"versoes_conhecimento where tenant_id = '{amb.TenantId}'"));

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_e_recusado_na_rota_e_no_banco()
    {
        await using var amb = await AmbienteAsync(banco);
        await RecebidaAsync(amb, "Vocês abrem no sábado?");
        using (var s = Servico(amb, new ClassificadorEspiao()))
        {
            await s.AgruparAsync(amb.Supervisor, default);
        }

        var (atendente, chave) = await amb.CriarUsuarioAsync(PapelSupervisao.Atendente);
        await using var api = amb.Api();
        using var http = api.Cliente(chave);

        // Lote 05 (decisão 81 b): as rotas do agrupamento pelo modelo não são mais expostas, para nenhum papel.
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/supervisao/agrupamento")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync("/supervisao/agrupamento/executar", null)).StatusCode);

        // No banco, a RLS esconde grupos e classificações do atendente.
        var visiveis = await AmbientePipeline.ExecutarComPapelAsync(amb.SupervisaoDs, amb.TenantId, atendente.Id, async (c, tx, t) =>
        {
            await using var cmd = new NpgsqlCommand("select (select count(*) from grupos_solicitacao) + (select count(*) from classificacoes_solicitacao)", c, tx);
            return (long)(await cmd.ExecuteScalarAsync(t))!;
        });
        Assert.Equal(0, visiveis);
        Assert.True(await ContarClassificacoesAsync(amb) > 0);

        using var adm = api.Cliente(amb.ChaveSupervisor);
        Assert.Equal(HttpStatusCode.NotFound, (await adm.GetAsync("/supervisao/agrupamento")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adm.PostAsync("/supervisao/agrupamento/executar", null)).StatusCode);
    }

    [Fact]
    [Trait("Regra", "INV-14")]
    public async Task Api_usa_o_classificador_indisponivel()
    {
        await using var amb = await AmbientePipeline.CriarAsync(banco);
        await using var api = amb.Api();
        Assert.IsType<ClassificadorIndisponivel>(api.Services.GetRequiredService<IClassificadorSolicitacao>());
    }
}
