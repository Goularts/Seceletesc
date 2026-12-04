using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Supervisao;
using Seceletesc.Integracao.Testes.Pipeline;
using Seceletesc.Laboratorio.TempoReal;

namespace Seceletesc.Integracao.Testes.Laboratorio;

/// <summary>
/// Tempo real (decisões 24, 27, 50, 51 e 53): ingresso de uso único e curto, hub só empurra, e o vigia entrega cada
/// aviso só a quem a regra da API deixaria ver. O vigia lê o banco real (RLS da empresa) e usa a mesma
/// <see cref="ServicoSupervisao.ListarConversasAsync(UsuarioSupervisao, string?, CancellationToken)"/> da API; o hub é falso e registra o
/// que foi empurrado para cada grupo.
/// </summary>
[Collection(ColecaoLaboratorio.Nome)]
public sealed class TempoRealTestes(LaboratorioFixture f)
{
    // ------------------------------------------------------------------ ingresso

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Ingresso_e_de_uso_unico()
    {
        var ingressos = new IngressosTempoReal(new RelogioFalso(DateTimeOffset.UtcNow));
        var usuario = new UsuarioSupervisao(Guid.NewGuid(), Guid.NewGuid(), PapelSupervisao.Atendente);
        var (ingresso, _) = ingressos.Emitir(usuario);

        Assert.Equal(usuario, ingressos.Consumir(ingresso));
        Assert.Null(ingressos.Consumir(ingresso));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Ingresso_expira_em_30_segundos()
    {
        var relogio = new RelogioFalso(DateTimeOffset.UtcNow);
        var ingressos = new IngressosTempoReal(relogio);
        var usuario = new UsuarioSupervisao(Guid.NewGuid(), Guid.NewGuid(), PapelSupervisao.Administrador);
        var (vale, expira) = ingressos.Emitir(usuario);
        var (vence, _) = ingressos.Emitir(usuario);

        Assert.Equal(relogio.Agora + TimeSpan.FromSeconds(30), expira);
        relogio.Agora += TimeSpan.FromSeconds(29);
        Assert.Equal(usuario, ingressos.Consumir(vale));
        relogio.Agora += TimeSpan.FromSeconds(1);
        Assert.Null(ingressos.Consumir(vence));
    }

    [Theory]
    [Trait("Regra", "INV-26")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ingresso-inventado")]
    public void Ingresso_inexistente_nao_entra(string? ingresso)
    {
        Assert.Null(new IngressosTempoReal(TimeProvider.System).Consumir(ingresso));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Ingressos_sao_distintos_e_ligados_ao_usuario_que_pediu()
    {
        var ingressos = new IngressosTempoReal(TimeProvider.System);
        var a = new UsuarioSupervisao(Guid.NewGuid(), Guid.NewGuid(), PapelSupervisao.Atendente);
        var b = new UsuarioSupervisao(Guid.NewGuid(), Guid.NewGuid(), PapelSupervisao.Administrador);
        var (ia, _) = ingressos.Emitir(a);
        var (ib, _) = ingressos.Emitir(b);

        Assert.NotEqual(ia, ib);
        Assert.Equal(b, ingressos.Consumir(ib));
        Assert.Equal(a, ingressos.Consumir(ia));
    }

    // ------------------------------------------------------------------ hub

    [Fact]
    [Trait("Regra", "INV-26")]
    public void Hub_nao_tem_metodos_publicos_alem_dos_overrides()
    {
        // O SignalR expõe como invocável todo método público do hub: aqui só podem existir os herdados e sobrescritos.
        var proprios = typeof(HubTempoReal).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ToList();

        Assert.All(proprios, m => Assert.NotEqual(typeof(HubTempoReal), m.GetBaseDefinition().DeclaringType));
        Assert.Equal(["OnConnectedAsync", "OnDisconnectedAsync"], proprios.Select(m => m.Name).Order().ToArray());
        Assert.Empty(typeof(HubTempoReal).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));
    }

    // ------------------------------------------------------------------ vigia

    [Fact]
    [Trait("Regra", "INV-26")]
    [Trait("Regra", "INV-10")]
    public async Task Administrador_recebe_evento_sem_conversa_e_supervisor_nao()
    {
        await using var cenario = await CenarioAsync();
        var admin = await cenario.UsuarioAsync(PapelSupervisao.Administrador);
        var supervisor = await cenario.UsuarioAsync(PapelSupervisao.Supervisor);
        cenario.Conectar(admin);
        cenario.Conectar(supervisor);
        await cenario.Vigia.CicloAsync(default);

        await cenario.EventoAsync(null, "conta_conectada");
        await cenario.Vigia.CicloAsync(default);

        var paraAdmin = cenario.Hub.Para(ConexoesTempoReal.GrupoUsuario(admin.Id));
        Assert.Contains(paraAdmin, a => a is { Tipo: "empresa", ConversaId: null, Evento: "conta_conectada" });
        Assert.Empty(cenario.Hub.Para(ConexoesTempoReal.GrupoUsuario(supervisor.Id)));
        Assert.DoesNotContain(cenario.Hub.Para(ConexoesTempoReal.GrupoGestao(cenario.Tenant)), a => a.ConversaId is null);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Gestao_recebe_evento_de_conversa_da_propria_empresa()
    {
        await using var cenario = await CenarioAsync();
        var supervisor = await cenario.UsuarioAsync(PapelSupervisao.Supervisor);
        cenario.Conectar(supervisor);
        var conversa = await cenario.ConversaAsync("Automatico", null);
        await cenario.Vigia.CicloAsync(default);

        await cenario.EventoAsync(conversa, "resposta_aprovada");
        await cenario.Vigia.CicloAsync(default);

        Assert.Contains(cenario.Hub.Para(ConexoesTempoReal.GrupoGestao(cenario.Tenant)), a => a is { Tipo: "conversa", Evento: "resposta_aprovada" } && a.ConversaId == conversa);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Atendente_recebe_so_aviso_das_conversas_que_a_API_lhe_mostra_e_fila_sem_id_para_as_outras()
    {
        await using var cenario = await CenarioAsync();
        var atendente = await cenario.UsuarioAsync(PapelSupervisao.Atendente);
        var outroAtendente = await cenario.UsuarioAsync(PapelSupervisao.Atendente);
        var naFila = await cenario.ConversaAsync("TransferenciaPendente", null);
        var minha = await cenario.ConversaAsync("Humano", atendente.Id);
        var deOutro = await cenario.ConversaAsync("Humano", outroAtendente.Id);
        var automatica = await cenario.ConversaAsync("Automatico", null);
        cenario.Conectar(atendente);
        await cenario.Vigia.CicloAsync(default);

        foreach (var c in new[] { naFila, minha, deOutro, automatica })
        {
            await cenario.EventoAsync(c, "mensagem_recebida");
        }

        await cenario.EventoAsync(null, "conta_conectada");
        await cenario.Vigia.CicloAsync(default);

        // A regra é a da API naquele momento: o teste confere contra a própria listagem.
        var visiveis = (await cenario.Supervisao.ListarConversasAsync(atendente, null)).Select(x => x.Id).ToHashSet();
        Assert.Equal(new HashSet<Guid> { naFila, minha }, visiveis);

        var recebidos = cenario.Hub.Para(ConexoesTempoReal.GrupoUsuario(atendente.Id));
        Assert.Equal(visiveis, recebidos.Where(a => a.Tipo == "conversa").Select(a => a.ConversaId!.Value).ToHashSet());
        Assert.DoesNotContain(recebidos, a => a.ConversaId == deOutro || a.ConversaId == automatica);
        var fila = Assert.Single(recebidos, a => a.Tipo == "fila");
        Assert.Null(fila.ConversaId);
        Assert.DoesNotContain(recebidos, a => a.Tipo == "empresa");
        // O atendente nunca entra no grupo de gestão: o que vai para lá não chega a ele.
        Assert.False(cenario.Hub.GrupoTemUsuario(ConexoesTempoReal.GrupoGestao(cenario.Tenant), atendente.Id));
    }

    [Fact]
    [Trait("Regra", "INV-10")]
    public async Task Empresa_A_nunca_recebe_evento_da_empresa_B()
    {
        await using var a = await CenarioAsync();
        await using var b = await CenarioAsync(a.Hub, a.Conexoes);
        var adminA = await a.UsuarioAsync(PapelSupervisao.Administrador);
        var atendenteA = await a.UsuarioAsync(PapelSupervisao.Atendente);
        var adminB = await b.UsuarioAsync(PapelSupervisao.Administrador);
        a.Conectar(adminA);
        a.Conectar(atendenteA);
        b.Conectar(adminB);
        var conversaB = await b.ConversaAsync("TransferenciaPendente", null);
        await a.Vigia.CicloAsync(default);

        await b.EventoAsync(conversaB, "transferencia_iniciada");
        await b.EventoAsync(null, "conta_desconectada");
        await a.Vigia.CicloAsync(default);

        Assert.Empty(a.Hub.Para(ConexoesTempoReal.GrupoGestao(a.Tenant)));
        Assert.Empty(a.Hub.Para(ConexoesTempoReal.GrupoUsuario(adminA.Id)));
        Assert.Empty(a.Hub.Para(ConexoesTempoReal.GrupoUsuario(atendenteA.Id)));
        // Controle positivo: B recebeu os próprios eventos.
        Assert.Contains(a.Hub.Para(ConexoesTempoReal.GrupoGestao(b.Tenant)), x => x.ConversaId == conversaB);
        Assert.Contains(a.Hub.Para(ConexoesTempoReal.GrupoUsuario(adminB.Id)), x => x is { Tipo: "empresa", Evento: "conta_desconectada" });
        Assert.DoesNotContain(a.Hub.Todos(), x => x.ConversaId == conversaB && x.Grupo != ConexoesTempoReal.GrupoGestao(b.Tenant));
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Tipo_de_evento_fora_do_formato_e_substituido_e_conteudo_nunca_vai_no_aviso()
    {
        await using var cenario = await CenarioAsync();
        var admin = await cenario.UsuarioAsync(PapelSupervisao.Administrador);
        cenario.Conectar(admin);
        await cenario.Vigia.CicloAsync(default);

        await cenario.EventoAsync(null, "Tipo-Com <script>", dados: """{"texto":"Maria Secreta"}""");
        await cenario.Vigia.CicloAsync(default);

        var aviso = Assert.Single(cenario.Hub.Para(ConexoesTempoReal.GrupoUsuario(admin.Id)));
        Assert.Equal("evento", aviso.Evento);
        Assert.DoesNotContain("Maria", System.Text.Json.JsonSerializer.Serialize(cenario.Hub.Todos()), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Regra", "INV-26")]
    public async Task Usuario_desativado_e_desconectado_na_revalidacao()
    {
        await using var cenario = await CenarioAsync();
        var admin = await cenario.UsuarioAsync(PapelSupervisao.Administrador);
        var contexto = cenario.Conectar(admin);
        await cenario.Vigia.CicloAsync(default);
        Assert.False(contexto.Abortado);

        await cenario.AdminAsync($"update usuarios_supervisao set ativo = false where id = '{admin.Id}'");
        cenario.Relogio.Agora += VigiaEventos.Revalidacao;
        await cenario.EventoAsync(null, "conta_conectada");
        await cenario.Vigia.CicloAsync(default);

        Assert.True(contexto.Abortado);
        Assert.Empty(cenario.Conexoes.Todas());
        Assert.Empty(cenario.Hub.Para(ConexoesTempoReal.GrupoUsuario(admin.Id)));
    }

    // ------------------------------------------------------------------ montagem

    private async Task<Cenario> CenarioAsync(HubFalso? hub = null, ConexoesTempoReal? conexoes = null)
    {
        var tenant = Guid.NewGuid();
        var c = new Cenario(f, tenant, hub ?? new HubFalso(), conexoes ?? new ConexoesTempoReal());
        await c.AdminAsync($"insert into tenants (id, nome) values ('{tenant}', 'Empresa do tempo real')");
        return c;
    }

    internal sealed class Cenario : IAsyncDisposable
    {
        private readonly LaboratorioFixture _f;
        private readonly NpgsqlDataSource _supervisaoDs;
        private readonly NpgsqlDataSource _workerDs;

        public Cenario(LaboratorioFixture f, Guid tenant, HubFalso hub, ConexoesTempoReal conexoes)
        {
            _f = f;
            Tenant = tenant;
            Hub = hub;
            Conexoes = conexoes;
            _supervisaoDs = f.Banco.CriarDataSource("supervisao_teste", maxPool: 4);
            _workerDs = f.Banco.CriarDataSource("worker_teste", maxPool: 4);
            Supervisao = new ServicoSupervisao(_supervisaoDs, Relogio);
            Vigia = new VigiaEventos(conexoes, hub, new ExecutorTenant(_workerDs), Supervisao, Relogio, NullLogger<VigiaEventos>.Instance);
        }

        public Guid Tenant { get; }

        public HubFalso Hub { get; }

        public ConexoesTempoReal Conexoes { get; }

        public RelogioFalso Relogio { get; } = new(DateTimeOffset.UtcNow);

        public ServicoSupervisao Supervisao { get; }

        public VigiaEventos Vigia { get; }

        public async Task<UsuarioSupervisao> UsuarioAsync(PapelSupervisao papel)
        {
            var (id, chave) = await AdministracaoSupervisao.CriarSupervisorAsync(_f.Banco.ConnectionStringDono, Tenant, "Usuário " + papel, papel);
            return new UsuarioSupervisao(id, Tenant, papel) { Credencial = chave };
        }

        /// <summary>Conecta como o hub faria depois de consumir o ingresso: grupo do usuário e, para gestão, da empresa.</summary>
        public ContextoFalso Conectar(UsuarioSupervisao u)
        {
            var ctx = new ContextoFalso();
            Conexoes.Adicionar(ctx, u);
            Hub.Entrar(ConexoesTempoReal.GrupoUsuario(u.Id), u.Id);
            if (u.PodeGerirAtendimento)
            {
                Hub.Entrar(ConexoesTempoReal.GrupoGestao(u.TenantId), u.Id);
            }

            return ctx;
        }

        public async Task<Guid> ConversaAsync(string estado, Guid? atribuidaA)
        {
            var conversa = Guid.NewGuid();
            var cliente = Guid.NewGuid();
            await AdminAsync($"""
                insert into clientes (id, tenant_id, wa_id) values ('{cliente}', '{Tenant}', '5500012{Random.Shared.Next(100000, 999999)}');
                insert into conversas (id, tenant_id, cliente_id, estado, versao_estado, ultima_mensagem_cliente_em, atribuida_a)
                values ('{conversa}', '{Tenant}', '{cliente}', '{estado}', 1, now(), {(atribuidaA is { } a ? $"'{a}'" : "null")});
                """);
            return conversa;
        }

        public Task EventoAsync(Guid? conversa, string tipo, string dados = "{}") =>
            AdminAsync($"insert into eventos_historico (tenant_id, conversa_id, tipo, dados) values ('{Tenant}', {(conversa is { } c ? $"'{c}'" : "null")}, '{tipo.Replace("'", "''", StringComparison.Ordinal)}', '{dados}')");

        public async Task AdminAsync(string sql)
        {
            await using var c = new NpgsqlConnection(_f.Banco.ConnectionStringAdmin);
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand(sql, c);
            await cmd.ExecuteNonQueryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await _supervisaoDs.DisposeAsync();
            await _workerDs.DisposeAsync();
        }
    }

    internal sealed record AvisoEnviado(string Grupo, string Tipo, Guid? ConversaId, string Evento);

    /// <summary>Hub falso: registra os avisos por grupo e quem entrou em cada grupo.</summary>
    internal sealed class HubFalso : IHubContext<HubTempoReal>
    {
        private readonly ConcurrentQueue<AvisoEnviado> _avisos = new();
        private readonly ConcurrentDictionary<string, HashSet<Guid>> _membros = new();

        public HubFalso() => Clients = new ClientesFalsos(_avisos);

        public IHubClients Clients { get; }

        public IGroupManager Groups => throw new NotSupportedException();

        public void Entrar(string grupo, Guid usuario) => _membros.GetOrAdd(grupo, _ => []).Add(usuario);

        public bool GrupoTemUsuario(string grupo, Guid usuario) => _membros.TryGetValue(grupo, out var m) && m.Contains(usuario);

        public IReadOnlyList<AvisoEnviado> Para(string grupo) => [.. _avisos.Where(a => a.Grupo == grupo)];

        public IReadOnlyList<AvisoEnviado> Todos() => [.. _avisos];
    }

    internal sealed class ClientesFalsos(ConcurrentQueue<AvisoEnviado> avisos) : IHubClients
    {
        public IClientProxy All => throw new NotSupportedException("o vigia nunca envia para todos");

        public IClientProxy Group(string groupName) => new Proxy(groupName, avisos);

        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();

        public IClientProxy Client(string connectionId) => throw new NotSupportedException();

        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();

        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();

        public IClientProxy Groups(IReadOnlyList<string> groupNames) => throw new NotSupportedException();

        public IClientProxy User(string userId) => throw new NotSupportedException();

        public IClientProxy Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();

        private sealed class Proxy(string grupo, ConcurrentQueue<AvisoEnviado> destino) : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            {
                Assert.Equal(HubTempoReal.Metodo, method);
                var aviso = Assert.IsType<Aviso>(Assert.Single(args));
                destino.Enqueue(new AvisoEnviado(grupo, aviso.Tipo, aviso.ConversaId, aviso.Evento));
                return Task.CompletedTask;
            }
        }
    }

    internal sealed class ContextoFalso : HubCallerContext
    {
        public bool Abortado { get; private set; }

        public override string ConnectionId { get; } = Guid.NewGuid().ToString("N");

        public override string? UserIdentifier => null;

        public override ClaimsPrincipal? User => null;

        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

        public override IFeatureCollection Features { get; } = new FeatureCollection();

        public override CancellationToken ConnectionAborted => CancellationToken.None;

        public override void Abort() => Abortado = true;
    }
}
