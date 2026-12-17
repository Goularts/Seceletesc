using Npgsql;
using NpgsqlTypes;
using Seceletesc.Dominio.Assuntos;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Infraestrutura.Banco;
using Seceletesc.Infraestrutura.Nucleo;

namespace Seceletesc.Infraestrutura.Supervisao;

/// <summary>Um conhecimento factual dentro de um grupo (o registro continua o mesmo: id, versão, aprovação).</summary>
public sealed record RegistroConhecimentoGrupo(
    Guid Id, string AssuntoOriginal, string Titulo, string Status, EstadoOperacional? Estado, string? EscopoTipo, string? EscopoNumero,
    IReadOnlyList<string> Classificacoes, DateTimeOffset? ValidoAte, int Versao, bool Associado, bool Separado);

/// <summary>Solicitação de cliente (texto já mascarado) agrupada pelo mesmo critério.</summary>
public sealed record SolicitacaoGrupo(Guid MensagemId, Guid ConversaId, string? NumeroEmpresa, string Texto, DateTimeOffset RecebidaEm, bool Associada);

public sealed record AjusteAgrupamento(
    Guid Id, string Tipo, string? ChaveOrigem, string? ChaveDestino, string? AlvoTipo, Guid? AlvoId, string? CriadoPorNome, DateTimeOffset CriadoEm, bool SemEfeito);

/// <param name="Chave">Chave canônica do grupo (conceitos do dicionário versionado).</param>
/// <param name="Justificativa">Por que estes registros estão juntos, em linguagem comum.</param>
/// <param name="Origem">"algoritmo" ou "ajuste_humano" (equivalência ou associação registrada).</param>
public sealed record GrupoAssunto(
    string Chave, string Titulo, IReadOnlyList<string> Conceitos, IReadOnlyList<string> Variacoes, IReadOnlyList<RegistroConhecimentoGrupo> Conhecimentos,
    IReadOnlyList<string> AssuntosNaPolitica, int QuantidadeSolicitacoes, IReadOnlyList<SolicitacaoGrupo> SolicitacoesRecentes,
    IReadOnlyDictionary<string, int> SolicitacoesPorNumero, string Origem, string Justificativa, EstadoOperacional Estado);

public sealed record PainelAgrupamentoAssuntos(
    string Versao, IReadOnlyList<GrupoAssunto> Grupos, int SolicitacoesSemAssunto, int SolicitacoesConsideradas, IReadOnlyList<AjusteAgrupamento> Ajustes);

/// <summary>Estado de um assunto para a página de Políticas (QA-22): só a partir do que quem consulta pode ver.</summary>
public sealed record EstadoAssunto(string Assunto, string Titulo, string Chave, EstadoOperacional Estado);

/// <summary>
/// Agrupamento contextual determinístico de assuntos e solicitações (QA Lote 05, QA-23; decisões 81 b e c). Calculado
/// na leitura pelo <see cref="AgrupadorAssuntos"/> (sem IA, igual com ou sem o Ollama) e pelos ajustes humanos
/// registrados. Só apresentação: nenhum conhecimento, assunto, conversa, fila, política ou envio é alterado, mesclado
/// ou renomeado. Só supervisor e administrador da própria empresa (rota, serviço e RLS).
/// </summary>
public sealed class ServicoAgrupamentoAssuntos(NpgsqlDataSource dataSourceSupervisao, ServicoConhecimento conhecimento)
{
    public const int JanelaDias = 90;
    public const int MaximoSolicitacoes = 3000;
    public const int SolicitacoesPorGrupo = 20;

    private readonly ExecutorTenant _executor = new(dataSourceSupervisao);

    public async Task<PainelAgrupamentoAssuntos?> PainelAsync(UsuarioSupervisao usuario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return null;
        }

        // Só os itens factuais que o papel vê (o supervisor não vê NEG, EXC e RES): a apresentação não amplia o acesso.
        var itens = await conhecimento.ListarParaAgrupamentoAsync(usuario, ct).ConfigureAwait(false);
        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            var assuntosPolitica = politica is null ? [] : politica.AssuntosAutonomos.Concat(politica.AssuntosExigemHumano).Distinct(StringComparer.Ordinal).ToList();
            var solicitacoes = await SolicitacoesAsync(c, tx, t).ConfigureAwait(false);
            var ajustes = await AjustesAsync(c, tx, t).ConfigureAwait(false);
            return Montar(itens, assuntosPolitica, solicitacoes, ajustes, politica);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Estado de cada assunto (política e conhecimento visível), para a página de Políticas.</summary>
    public async Task<IReadOnlyList<EstadoAssunto>> EstadoDosAssuntosAsync(UsuarioSupervisao usuario, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var itens = await conhecimento.ListarParaAgrupamentoAsync(usuario, ct).ConfigureAwait(false);
        return await _executor.ExecutarAutenticadoAsync<IReadOnlyList<EstadoAssunto>>(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false)
                ?? new Dominio.Politicas.PoliticaTenant { TenantId = usuario.TenantId, Versao = 0, AssuntosAutonomos = new HashSet<string>() };
            var nomes = politica.AssuntosAutonomos.Concat(politica.AssuntosExigemHumano).Concat(itens.Select(i => i.Assunto))
                .GroupBy(NomeAssunto.Chave, StringComparer.Ordinal)
                .Select(g => g.First());
            return [.. nomes.Select(nome =>
            {
                var chave = NomeAssunto.Chave(nome);
                var estados = itens.Where(i => NomeAssunto.Chave(i.Assunto) == chave && i.Estado is not null).Select(i => i.Estado!);
                return new EstadoAssunto(nome, AgrupadorAssuntos.Titulo(nome), chave, EstadoOperacional.DoAssunto(nome, estados, politica));
            }).OrderBy(e => e.Titulo, StringComparer.CurrentCultureIgnoreCase)];
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Registra um ajuste (decisão 81 c). Equivalência: duas chaves passam a aparecer juntas (recusada entre conceitos
    /// incompatíveis). Associação: o registro aparece no grupo indicado. Separação: o registro aparece sozinho.
    /// </summary>
    public async Task<ResultadoOperacao> AjustarAsync(UsuarioSupervisao usuario, string? tipo, string? chaveOrigem, string? chaveDestino, string? alvoTipo, Guid? alvoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("ajustar o agrupamento exige supervisor ou administrador");
        }

        if (ValidarAjuste(tipo, chaveOrigem, chaveDestino, alvoTipo, alvoId) is { } erro)
        {
            return ResultadoOperacao.Invalida(erro);
        }

        var itens = await conhecimento.ListarParaAgrupamentoAsync(usuario, ct).ConfigureAwait(false);
        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            if (alvoTipo == "item" && !await ServicoConhecimento.ItemFatoVisivelAsync(c, tx, usuario, alvoId!.Value, t).ConfigureAwait(false))
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "conhecimento não encontrado" };
            }

            // Só chaves que o algoritmo produz hoje nesta empresa (revisão final do lote 05, segurança 2 e arquiteto 3):
            // nada de texto livre gravado para sempre, nem grupo "fantasma".
            var politica = await RepositorioNucleo.ObterPoliticaVigenteAsync(c, tx, usuario.TenantId, t).ConfigureAwait(false);
            var nomesPolitica = politica is null ? [] : politica.AssuntosAutonomos.Concat(politica.AssuntosExigemHumano).ToList();
            var conhecidas = ChavesConhecidas(itens.Select(i => i.Assunto), nomesPolitica, (await SolicitacoesAsync(c, tx, t).ConfigureAwait(false)).Select(x => x.Texto));
            if ((chaveOrigem is not null && !conhecidas.Contains(chaveOrigem)) || (chaveDestino is not null && !conhecidas.Contains(chaveDestino)))
            {
                return ResultadoOperacao.Invalida("grupo não encontrado no agrupamento atual");
            }

            var id = Guid.NewGuid();
            await using var cmd = RepositorioNucleo.Cmd(c, tx, """
                insert into ajustes_agrupamento (id, tenant_id, tipo, versao_algoritmo, chave_origem, chave_destino, alvo_tipo, alvo_id, criado_por)
                values (@id, tenant_atual(), @tipo, @v, @o, @d, @at, @a, usuario_autenticado())
                """);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("tipo", tipo!);
            cmd.Parameters.AddWithValue("v", AgrupadorAssuntos.Versao);
            cmd.Parameters.Add(new NpgsqlParameter("o", NpgsqlDbType.Text) { Value = (object?)chaveOrigem ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("d", NpgsqlDbType.Text) { Value = (object?)chaveDestino ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("at", NpgsqlDbType.Text) { Value = (object?)alvoTipo ?? DBNull.Value });
            cmd.Parameters.Add(new NpgsqlParameter("a", NpgsqlDbType.Uuid) { Value = (object?)alvoId ?? DBNull.Value });
            try
            {
                await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false);
            }
            catch (PostgresException e) when (e.SqlState == "P0001")
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "registro não encontrado nesta empresa" };
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "agrupamento_ajustado",
                new { usuario = usuario.Id, ajuste = id, tipo }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: id);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>Desfaz um ajuste (fica registrado como revogado, com autor e data).</summary>
    public async Task<ResultadoOperacao> DesfazerAsync(UsuarioSupervisao usuario, Guid ajusteId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (!usuario.PodeGerirAtendimento)
        {
            return ResultadoOperacao.Proibida("ajustar o agrupamento exige supervisor ou administrador");
        }

        return await _executor.ExecutarAutenticadoAsync(usuario.TenantId, usuario.Credencial, async (c, tx, t) =>
        {
            await using var cmd = RepositorioNucleo.Cmd(c, tx,
                "update ajustes_agrupamento set revogado_por = usuario_autenticado(), revogado_em = now() where id = @id and revogado_em is null");
            cmd.Parameters.AddWithValue("id", ajusteId);
            if (await cmd.ExecuteNonQueryAsync(t).ConfigureAwait(false) == 0)
            {
                return ResultadoOperacao.NaoEncontrada with { Detalhe = "ajuste não encontrado ou já desfeito" };
            }

            await RepositorioNucleo.InserirEventoAsync(c, tx, usuario.TenantId, null, "agrupamento_ajuste_desfeito",
                new { usuario = usuario.Id, ajuste = ajusteId }, t).ConfigureAwait(false);
            return new ResultadoOperacao(SituacaoOperacao.Ok, Id: ajusteId);
        }, ct).ConfigureAwait(false);
    }

    internal static string? ValidarAjuste(string? tipo, string? chaveOrigem, string? chaveDestino, string? alvoTipo, Guid? alvoId)
    {
        static bool ChaveValida(string? k) => k is { Length: > 0 and <= 120 } && k.All(ch => char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch) || ch is '+' or '-');
        switch (tipo)
        {
            case "equivalencia":
                if (!ChaveValida(chaveOrigem) || !ChaveValida(chaveDestino) || chaveOrigem == chaveDestino || alvoTipo is not null || alvoId is not null)
                {
                    return "equivalência liga dois grupos diferentes";
                }

                return AgrupadorAssuntos.Compativeis(chaveOrigem!, chaveDestino!)
                    ? null
                    : "estes grupos tratam de coisas incompatíveis (por exemplo, retorno de solicitação e resultado de exame) e não se juntam";
            case "associacao":
                return ChaveValida(chaveDestino) && chaveOrigem is null && alvoTipo is "item" or "mensagem" && alvoId is not null
                    ? null
                    : "associação indica um registro e o grupo de destino";
            case "separacao":
                return chaveOrigem is null && chaveDestino is null && alvoTipo is "item" or "mensagem" && alvoId is not null
                    ? null
                    : "separação indica só o registro";
            default:
                return "tipo de ajuste: equivalencia, associacao ou separacao";
        }
    }

    /// <summary>Chaves que o algoritmo produz para os registros atuais (nomes de conhecimento, da política e solicitações).</summary>
    internal static HashSet<string> ChavesConhecidas(IEnumerable<string> assuntosItens, IEnumerable<string> assuntosPolitica, IEnumerable<string> textosSolicitacoes)
    {
        var chaves = new HashSet<string>(StringComparer.Ordinal);
        foreach (var k in assuntosItens.Concat(assuntosPolitica).Select(AgrupadorAssuntos.Chave).Concat(textosSolicitacoes.Select(AgrupadorAssuntos.ChaveConhecida)))
        {
            if (k.Length > 0)
            {
                chaves.Add(k);
            }
        }

        return chaves;
    }

    private sealed record Solicitacao(Guid Id, Guid ConversaId, string? Numero, string Texto, DateTimeOffset Em);

    private sealed record Ajuste(Guid Id, string Tipo, string? Origem, string? Destino, string? AlvoTipo, Guid? AlvoId, string? Autor, DateTimeOffset Em);

    private static async Task<List<Solicitacao>> SolicitacoesAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
    {
        // Mesmo critério de "solicitação" do lote 04: mensagem de cliente em número da empresa, texto, fora das sinalizadas.
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select m.id, m.conversa_id, cv.numero_empresa, m.texto_mascarado, m.criada_em
              from mensagens m
              join conversas cv on cv.tenant_id = m.tenant_id and cv.id = m.conversa_id
             where m.direcao = 'entrada' and m.criada_em > now() - make_interval(days => @dias)
               and m.texto_mascarado not like '[mensagem não textual%'
               and not exists (select 1 from mensagens_fora_de_operacao f where f.tenant_id = m.tenant_id and f.mensagem_id = m.id)
             order by m.criada_em desc, m.id
             limit @lim
            """);
        cmd.Parameters.AddWithValue("dias", JanelaDias);
        cmd.Parameters.AddWithValue("lim", MaximoSolicitacoes);
        var lista = new List<Solicitacao>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            lista.Add(new Solicitacao(r.GetGuid(0), r.GetGuid(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetString(3), r.GetFieldValue<DateTimeOffset>(4)));
        }

        return lista;
    }

    private static async Task<List<Ajuste>> AjustesAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = RepositorioNucleo.Cmd(c, tx, """
            select id, tipo, chave_origem, chave_destino, alvo_tipo, alvo_id, nome_usuario_supervisao(criado_por), criado_em
              from ajustes_agrupamento
             where revogado_em is null and versao_algoritmo = @v
             order by criado_em, id
            """);
        cmd.Parameters.AddWithValue("v", AgrupadorAssuntos.Versao);
        var lista = new List<Ajuste>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            lista.Add(new Ajuste(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetGuid(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetFieldValue<DateTimeOffset>(7)));
        }

        return lista;
    }

    private static PainelAgrupamentoAssuntos Montar(
        IReadOnlyList<ResumoConhecimento> itens, IReadOnlyList<string> assuntosPolitica, IReadOnlyList<Solicitacao> solicitacoes, IReadOnlyList<Ajuste> ajustes,
        Dominio.Politicas.PoliticaTenant? politica)
    {
        // Equivalências: união das chaves (a menor em ordem alfabética representa o conjunto; o último ajuste prevalece
        // sobre nada, porque a união é comutativa). Associação e separação: a mais recente de cada registro vale.
        var pai = new Dictionary<string, string>(StringComparer.Ordinal);
        string Raiz(string k)
        {
            while (pai.TryGetValue(k, out var p) && p != k)
            {
                k = p;
            }

            return k;
        }

        // Chave que o algoritmo não produz mais (registro mudou ou versão nova): o ajuste fica sem efeito.
        var conhecidas = ChavesConhecidas(itens.Select(i => i.Assunto), assuntosPolitica, solicitacoes.Select(s => s.Texto));

        // Conceitos de cada conjunto, para a compatibilidade valer sobre o conjunto inteiro e não só sobre as raízes
        // (revisão final do lote 05, arquiteto 8).
        var conceitosDaRaiz = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        HashSet<string> Conceitos(string raiz) => conceitosDaRaiz.TryGetValue(raiz, out var c)
            ? c
            : conceitosDaRaiz[raiz] = raiz.Split('+', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

        var semEfeito = new HashSet<Guid>();
        foreach (var a in ajustes.Where(a => a.Tipo == "equivalencia"))
        {
            if (!conhecidas.Contains(a.Origem!) || !conhecidas.Contains(a.Destino!))
            {
                semEfeito.Add(a.Id);
                continue;
            }

            var (x, y) = (Raiz(a.Origem!), Raiz(a.Destino!));
            if (x == y)
            {
                continue;
            }

            var (cx, cy) = (Conceitos(x), Conceitos(y));
            if (!AgrupadorAssuntos.Compativeis(string.Join('+', cx.Order(StringComparer.Ordinal)), string.Join('+', cy.Order(StringComparer.Ordinal))))
            {
                semEfeito.Add(a.Id);
                continue;
            }

            var (menor, maior) = string.CompareOrdinal(x, y) < 0 ? (x, y) : (y, x);
            pai[maior] = menor;
            pai.TryAdd(menor, menor);
            conceitosDaRaiz[menor] = [.. cx.Union(cy)];
        }

        var destinoDoRegistro = new Dictionary<Guid, (string? Destino, bool Separado)>();
        foreach (var a in ajustes.Where(a => a.Tipo is "associacao" or "separacao"))
        {
            if (a.Tipo == "associacao" && !conhecidas.Contains(a.Destino!))
            {
                semEfeito.Add(a.Id);
                continue;
            }

            destinoDoRegistro[a.AlvoId!.Value] = a.Tipo == "separacao" ? (null, true) : (a.Destino, false);
        }

        var grupos = new Dictionary<string, Acumulador>(StringComparer.Ordinal);
        Acumulador Grupo(string chave) => grupos.TryGetValue(chave, out var g) ? g : grupos[chave] = new Acumulador(chave);

        foreach (var i in itens)
        {
            var chaveAlgoritmo = AgrupadorAssuntos.Chave(i.Assunto);
            var (chave, associado, separado) = destinoDoRegistro.TryGetValue(i.Id, out var d)
                ? (d.Separado ? "separado-" + i.Id.ToString("N") : Raiz(d.Destino!), !d.Separado, d.Separado)
                : (Raiz(chaveAlgoritmo.Length == 0 ? "sem-assunto" : chaveAlgoritmo), false, false);
            var g = Grupo(chave);
            g.HumanoEnvolvido |= associado || separado || chave != chaveAlgoritmo;
            g.Conhecimentos.Add(new RegistroConhecimentoGrupo(i.Id, i.Assunto, i.AssuntoTitulo ?? AgrupadorAssuntos.Titulo(i.Assunto), i.Status, i.Estado,
                i.EscopoTipo, i.EscopoNumero, i.Classificacoes, i.ValidoAte, i.VersaoVigente, associado, separado));
        }

        foreach (var nome in assuntosPolitica)
        {
            var chave = AgrupadorAssuntos.Chave(nome);
            Grupo(Raiz(chave.Length == 0 ? "sem-assunto" : chave)).AssuntosPolitica.Add(nome);
        }

        var semAssunto = 0;
        foreach (var s in solicitacoes)
        {
            string chave;
            var associada = false;
            if (destinoDoRegistro.TryGetValue(s.Id, out var d))
            {
                chave = d.Separado ? "separado-" + s.Id.ToString("N") : Raiz(d.Destino!);
                associada = !d.Separado;
            }
            else
            {
                // Na solicitação valem só os conceitos do dicionário: palavra solta do cliente não cria grupo.
                chave = AgrupadorAssuntos.ChaveConhecida(s.Texto);
                if (chave.Length == 0)
                {
                    semAssunto++;
                    continue;
                }

                chave = Raiz(chave);
            }

            var g = Grupo(chave);
            g.HumanoEnvolvido |= associada;
            g.Solicitacoes.Add(new SolicitacaoGrupo(s.Id, s.ConversaId, s.Numero, s.Texto, s.Em, associada));
        }

        var politicaEfetiva = politica ?? new Dominio.Politicas.PoliticaTenant { TenantId = Guid.Empty, Versao = 0, AssuntosAutonomos = new HashSet<string>() };
        var lista = grupos.Values
            .Where(g => g.Conhecimentos.Count > 0 || g.AssuntosPolitica.Count > 0 || g.Solicitacoes.Count > 0)
            .Select(g => g.Fechar(politicaEfetiva))
            .OrderByDescending(g => g.QuantidadeSolicitacoes).ThenBy(g => g.Titulo, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // Ajuste sobre conhecimento que quem consulta não vê some da lista: nem o id aparece (revisão final do lote 05,
        // segurança 5 e arquiteto 9; decisão 24).
        var idsItens = itens.Select(i => i.Id).ToHashSet();
        var idsSolicitacoes = solicitacoes.Select(s => s.Id).ToHashSet();
        var listaAjustes = ajustes
            .Where(a => a.AlvoTipo != "item" || idsItens.Contains(a.AlvoId!.Value))
            .Select(a => new AjusteAgrupamento(a.Id, a.Tipo, a.Origem, a.Destino, a.AlvoTipo, a.AlvoId, a.Autor, a.Em,
                semEfeito.Contains(a.Id) || (a.AlvoId is { } alvo && !idsItens.Contains(alvo) && !idsSolicitacoes.Contains(alvo)))).ToList();
        return new PainelAgrupamentoAssuntos(AgrupadorAssuntos.Versao, lista, semAssunto, solicitacoes.Count, listaAjustes);
    }

    private sealed class Acumulador(string chave)
    {
        public List<RegistroConhecimentoGrupo> Conhecimentos { get; } = [];

        public List<string> AssuntosPolitica { get; } = [];

        public List<SolicitacaoGrupo> Solicitacoes { get; } = [];

        public bool HumanoEnvolvido { get; set; }

        public GrupoAssunto Fechar(Dominio.Politicas.PoliticaTenant politica)
        {
            string[] conceitos = chave.StartsWith("separado-", StringComparison.Ordinal) || chave == "sem-assunto"
                ? []
                : chave.Split('+', StringSplitOptions.RemoveEmptyEntries);

            // Título: o legível mais frequente entre os registros (política e conhecimento); sem registro, o dos conceitos.
            var titulos = Conhecimentos.Select(c => c.Titulo).Concat(AssuntosPolitica.Select(AgrupadorAssuntos.Titulo)).ToList();
            var titulo = titulos.Count > 0
                ? titulos.GroupBy(x => x, StringComparer.CurrentCultureIgnoreCase).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase).First().Key
                : chave.StartsWith("separado-", StringComparison.Ordinal) ? "Separado pela supervisão" : AgrupadorAssuntos.TituloDaChave(chave);

            // Variações: os nomes originais, para a colisão de títulos nunca esconder o registro (segurança M7).
            var variacoes = Conhecimentos.Select(c => c.AssuntoOriginal).Concat(AssuntosPolitica)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
            var porNumero = Solicitacoes.GroupBy(s => s.NumeroEmpresa ?? "sem número").ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var justificativa = conceitos.Length == 0
                ? (chave == "sem-assunto" ? "Nome sem termo reconhecível pelo dicionário." : "Registro separado por supervisor ou administrador.")
                : $"Mesmos conceitos pelo dicionário {AgrupadorAssuntos.Versao}: {AgrupadorAssuntos.TituloDaChave(chave).ToLowerInvariant()}."
                  + (HumanoEnvolvido ? " Inclui ajuste registrado por supervisor ou administrador." : string.Empty);
            // Estado conservador entre as variações (revisão final do lote 05, arquiteto 2): cada nome com os seus itens, e o
            // grupo fica com a autonomia mais restrita; "em uso" só se todas as variações estiverem em uso.
            var nomes = AssuntosPolitica.Concat(Conhecimentos.Select(c => c.AssuntoOriginal)).Distinct(StringComparer.Ordinal).ToList();
            var estado = nomes.Count == 0
                ? EstadoOperacional.DoAssunto(titulo, [], politica)
                : EstadoOperacional.Combinar(nomes.Select(n => EstadoOperacional.DoAssunto(n,
                    Conhecimentos.Where(c => c.Estado is not null && string.Equals(c.AssuntoOriginal, n, StringComparison.Ordinal)).Select(c => c.Estado!), politica)));
            return new GrupoAssunto(chave, titulo, conceitos, variacoes, Conhecimentos, AssuntosPolitica, Solicitacoes.Count,
                [.. Solicitacoes.OrderByDescending(s => s.RecebidaEm).Take(SolicitacoesPorGrupo)], porNumero,
                HumanoEnvolvido ? "ajuste_humano" : "algoritmo", justificativa, estado);
        }
    }
}
