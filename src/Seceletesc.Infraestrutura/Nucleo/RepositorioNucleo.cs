using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using Seceletesc.Dominio.DadosProtegidos;
using NpgsqlTypes;
using Seceletesc.Dominio.Conhecimento;
using Seceletesc.Dominio.Contratos;
using Seceletesc.Dominio.Conversas;
using Seceletesc.Dominio.Politicas;
using Seceletesc.Infraestrutura.Criptografia;

namespace Seceletesc.Infraestrutura.Nucleo;

/// <summary>
/// Acesso ao banco do núcleo de envio. Todo método roda dentro da transação já vinculada ao tenant
/// (ExecutorTenant): o RLS garante o isolamento entre empresas; os filtros por cliente e conversa
/// garantem o isolamento entre clientes (plano técnico, seção 4.5).
/// </summary>
internal static class RepositorioNucleo
{
    public static async Task<(Guid Id, string WaId)> ObterOuCriarClienteAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, string waId, CancellationToken ct)
    {
        await using (var ins = Cmd(c, tx, "insert into clientes (id, tenant_id, wa_id) values (@id, @t, @w) on conflict (tenant_id, wa_id) do nothing"))
        {
            ins.Parameters.AddWithValue("id", Guid.NewGuid());
            ins.Parameters.AddWithValue("t", tenantId);
            ins.Parameters.AddWithValue("w", waId);
            await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using var sel = Cmd(c, tx, "select id from clientes where wa_id = @w");
        sel.Parameters.AddWithValue("w", waId);
        return ((Guid)(await sel.ExecuteScalarAsync(ct).ConfigureAwait(false))!, waId);
    }

    /// <summary>
    /// Conversa do contato no número da empresa em que ele escreveu (decisão 35): cada número tem a sua conversa, com
    /// histórico, estado e janela de 24h próprios. O número é gravado na criação e nunca muda (trava no banco).
    /// Número nulo só no uso direto do núcleo (sem webhook): conversa sem número, que nunca envia.
    /// </summary>
    public static async Task<Conversa> ObterOuCriarConversaComTravaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid clienteId, string? numeroEmpresa, CancellationToken ct)
    {
        var numero = string.IsNullOrEmpty(numeroEmpresa) ? null : numeroEmpresa;
        await using (var ins = Cmd(c, tx, """
            insert into conversas (id, tenant_id, cliente_id, numero_empresa, estado, versao_estado)
            values (@id, @t, @cl, @n, 'Automatico', 1) on conflict on constraint uq_conversa_contato_numero do nothing
            """))
        {
            ins.Parameters.AddWithValue("id", Guid.NewGuid());
            ins.Parameters.AddWithValue("t", tenantId);
            ins.Parameters.AddWithValue("cl", clienteId);
            ins.Parameters.Add(new NpgsqlParameter("n", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)numero ?? DBNull.Value });
            await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using var sel = Cmd(c, tx, "select id from conversas where cliente_id = @cl and numero_empresa is not distinct from @n");
        sel.Parameters.AddWithValue("cl", clienteId);
        sel.Parameters.Add(new NpgsqlParameter("n", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)numero ?? DBNull.Value });
        var id = (Guid)(await sel.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        return (await LerConversaAsync(c, tx, "id = @x", id, ct).ConfigureAwait(false))!;
    }

    /// <summary>
    /// A IA só processa a mensagem se o número da conversa está operacional (autorização operacional, envio habilitado
    /// e conta conectada; decisão 36) e se a mensagem foi recebida a partir do marco de reativação do número (decisão
    /// 40: nada recebido durante a inatividade é processado depois). Conversa sem número (uso direto do núcleo) não
    /// passa por esta verificação: ela nunca envia, porque o gateway recusa a saída sem número.
    /// Com <paramref name="recebidaEm"/> nulo, confere só se o número está operacional agora: é o caso da mensagem já
    /// na fila, que foi registrada com o número operacional e a partir do marco (revisão da M1c, G2).
    /// </summary>
    public static async Task<bool> NumeroDaConversaOperacionalAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, DateTimeOffset? recebidaEm, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, recebidaEm is null
            ? "select numero_empresa is null or numero_operacional(numero_empresa) from conversas where id = @id"
            : "select numero_empresa is null or numero_operacional_para(numero_empresa, @r) from conversas where id = @id");
        cmd.Parameters.AddWithValue("id", conversaId);
        if (recebidaEm is { } r)
        {
            cmd.Parameters.AddWithValue("r", r);
        }
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is true;
    }

    /// <summary>
    /// Marca a mensagem como recebida fora de operação (decisões 36, 40 e 41): fica no histórico e na auditoria, sai do
    /// contexto da IA e aparece sinalizada no painel. O evento registra o fato no histórico da conversa.
    /// </summary>
    public static async Task MarcarForaDeOperacaoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid conversaId, Guid mensagemId, CancellationToken ct)
    {
        await using (var cmd = Cmd(c, tx, """
            insert into mensagens_fora_de_operacao (tenant_id, mensagem_id, conversa_id) values (@t, @m, @c) on conflict do nothing
            """))
        {
            cmd.Parameters.AddWithValue("t", tenantId);
            cmd.Parameters.AddWithValue("m", mensagemId);
            cmd.Parameters.AddWithValue("c", conversaId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        // Motivo na auditoria (revisão da M1c, S5; decisão 44): número inativo agora, mensagem anterior ao marco, ou
        // ambígua (dentro da margem do marco de reativação).
        string motivo;
        await using (var m = Cmd(c, tx, """
            select motivo_fora_de_operacao(@c, (select ocorrida_em from mensagens where id = @m))
            """))
        {
            m.Parameters.AddWithValue("c", conversaId);
            m.Parameters.AddWithValue("m", mensagemId);
            motivo = (string)(await m.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
        }

        await InserirEventoAsync(c, tx, tenantId, conversaId, "mensagem_em_numero_inativo", new { mensagem = mensagemId, motivo }, ct).ConfigureAwait(false);
    }

    /// <summary>Marco de reativação do número da conversa (decisão 40), ou nulo.</summary>
    public static async Task<DateTimeOffset?> MarcoReativacaoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, "select marco_reativacao_conversa(@c)");
        cmd.Parameters.AddWithValue("c", conversaId);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is DateTime d ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)) : null;
    }

    public static Task<Conversa?> ObterConversaComTravaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, CancellationToken ct) =>
        LerConversaAsync(c, tx, "id = @x", conversaId, ct);

    public static async Task SalvarConversaAsync(NpgsqlConnection c, NpgsqlTransaction tx, Conversa conversa, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, """
            update conversas set estado = @e, versao_estado = @v, ultima_mensagem_cliente_em = @u,
                   liberada_em = @l, marcada_retomada_humana = @m
             where id = @id
            """);
        cmd.Parameters.AddWithValue("e", conversa.Estado.ToString());
        cmd.Parameters.AddWithValue("v", conversa.VersaoEstado);
        cmd.Parameters.AddWithValue("u", (object?)conversa.UltimaMensagemClienteEm ?? DBNull.Value);
        cmd.Parameters.AddWithValue("l", (object?)conversa.LiberadaEm ?? DBNull.Value);
        cmd.Parameters.AddWithValue("m", conversa.MarcadaRetomadaHumana);
        cmd.Parameters.AddWithValue("id", conversa.Id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Grava a mensagem já mascarada. Devolve falso se o wamid já existe (reenvio do webhook).</summary>
    public static async Task<bool> InserirMensagemAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid id, Guid tenantId, Guid conversaId, string direcao, string textoMascarado, string? wamid, DateTimeOffset em, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, """
            insert into mensagens (id, tenant_id, conversa_id, direcao, texto_mascarado, wamid, ocorrida_em)
            values (@id, @t, @c, @d, @tx, @w, @em) on conflict (tenant_id, wamid) do nothing
            """);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("d", direcao);
        cmd.Parameters.AddWithValue("tx", textoMascarado);
        cmd.Parameters.AddWithValue("w", (object?)wamid ?? DBNull.Value);
        cmd.Parameters.AddWithValue("em", em);
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 1;
    }

    public static async Task InserirDadoProtegidoAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid id, Guid tenantId, Guid conversaId, Guid mensagemId, string categoria, DadoCifrado dado, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, """
            insert into dados_protegidos (id, tenant_id, conversa_id, mensagem_id, categoria, chave_id, chave_cifrada, nonce, cifrado, tag)
            values (@id, @t, @c, @m, @cat, @kid, @k, @n, @x, @g)
            """);
        cmd.Parameters.AddWithValue("kid", dado.ChaveId);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("m", mensagemId);
        cmd.Parameters.AddWithValue("cat", categoria);
        cmd.Parameters.AddWithValue("k", dado.ChaveCifrada);
        cmd.Parameters.AddWithValue("n", dado.Nonce);
        cmd.Parameters.AddWithValue("x", dado.Cifrado);
        cmd.Parameters.AddWithValue("g", dado.Tag);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public static async Task<PoliticaTenant?> ObterPoliticaVigenteAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, "select versao, conteudo::text from politicas_tenant order by versao desc limit 1");
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await r.ReadAsync(ct).ConfigureAwait(false) ? PoliticaJson.Ler(tenantId, r.GetInt32(0), r.GetString(1)) : null;
    }

    private const string SelectFonte = """
        select v.item_id, v.versao, v.tenant_id, i.assunto, v.conteudo, i.status, v.classificacoes,
               v.escopo_tipo, v.escopo_ref, v.valido_ate, v.origem,
               (v.versao = i.versao_vigente and v.aprovada_por is not null) as vigente, v.aprovada_em, v.escopo_numero,
               i.natureza, i.item_pai_id, i.finalidade
          from versoes_conhecimento v join itens_conhecimento i on i.id = v.item_id
        """;

    /// <summary>
    /// Candidatos para o contexto do modelo: versão vigente, aprovada e com escopo desta empresa, deste cliente
    /// ou desta conversa. O domínio (ElegibilidadeConhecimento) aplica as demais regras e tem a palavra final.
    /// </summary>
    public static async Task<List<FonteConhecimento>> ListarFontesCandidatasAsync(NpgsqlConnection c, NpgsqlTransaction tx, Conversa conversa, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, SelectFonte + """
             where v.versao = i.versao_vigente and i.status = 'Aprovado' and v.aprovada_por is not null
               and i.natureza = 'fato'
               and (v.escopo_tipo = 'Empresa'
                    or (v.escopo_tipo = 'Cliente' and v.escopo_ref = @cliente and v.escopo_numero = @numero)
                    or (v.escopo_tipo = 'Atendimento' and v.escopo_ref = @conversa))
             order by i.assunto, v.item_id
            """);
        cmd.Parameters.AddWithValue("cliente", conversa.ClienteId);
        cmd.Parameters.AddWithValue("conversa", conversa.Id);
        cmd.Parameters.Add(new NpgsqlParameter("numero", NpgsqlDbType.Text) { Value = (object?)conversa.NumeroEmpresa ?? DBNull.Value });
        return await LerFontesAsync(cmd, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Orientações de resposta (decisão 81 a) aprovadas e vigentes dos conhecimentos indicados, em ordem estável. Só
    /// candidatas: o domínio (<see cref="ElegibilidadeConhecimento.AvaliarOrientacao"/>) decide diante do pai elegível.
    /// </summary>
    public static async Task<List<FonteConhecimento>> ListarOrientacoesCandidatasAsync(NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyCollection<Guid> pais, CancellationToken ct)
    {
        if (pais.Count == 0)
        {
            return [];
        }

        await using var cmd = Cmd(c, tx, SelectFonte + """
             where v.versao = i.versao_vigente and i.status = 'Aprovado' and v.aprovada_por is not null
               and i.natureza = 'orientacao_resposta' and i.item_pai_id = any(@pais)
             order by i.item_pai_id, i.criado_em, i.id
            """);
        cmd.Parameters.Add(new NpgsqlParameter("pais", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = pais.ToArray() });
        return await LerFontesAsync(cmd, ct).ConfigureAwait(false);
    }

    /// <summary>Versão vigente aprovada, no banco, dos itens indicados (para conferir o conhecimento de uma orientação).</summary>
    public static async Task<Dictionary<Guid, FonteConhecimento>> ObterVigentesAsync(NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyCollection<Guid> itens, CancellationToken ct)
    {
        if (itens.Count == 0)
        {
            return [];
        }

        await using var cmd = Cmd(c, tx, SelectFonte + " where v.item_id = any(@itens) and v.versao = i.versao_vigente");
        cmd.Parameters.Add(new NpgsqlParameter("itens", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = itens.ToArray() });
        return (await LerFontesAsync(cmd, ct).ConfigureAwait(false)).ToDictionary(f => f.ItemId);
    }

    /// <summary>Estado atual, no banco, das versões citadas (nunca de cache).</summary>
    public static async Task<Dictionary<ChaveFonte, FonteConhecimento>> ObterFontesAsync(NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyCollection<ChaveFonte> chaves, CancellationToken ct)
    {
        if (chaves.Count == 0)
        {
            return [];
        }

        await using var cmd = Cmd(c, tx, SelectFonte + " where (v.item_id, v.versao) in (select * from unnest(@itens, @versoes))");
        cmd.Parameters.Add(new NpgsqlParameter("itens", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = chaves.Select(k => k.ItemId).ToArray() });
        cmd.Parameters.Add(new NpgsqlParameter("versoes", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = chaves.Select(k => k.Versao).ToArray() });
        return (await LerFontesAsync(cmd, ct).ConfigureAwait(false)).ToDictionary(f => f.Chave);
    }

    public static async Task<List<MensagemContexto>> ListarHistoricoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, int limite, CancellationToken ct)
    {
        // Reações não são fala do cliente. Respostas já aprovadas que ainda estão na fila de envio entram como
        // atendimento (a mensagem fora de ordem precisa ver o que já foi respondido), sempre mascaradas: dado
        // protegido nunca chega ao motor (invariante 23). Mensagens recebidas fora de operação (número inativo ou
        // anteriores ao marco de reativação) ficam fora do contexto (decisão 40).
        await using var cmd = Cmd(c, tx, """
            select direcao, texto, em from (
              select direcao, texto_mascarado as texto, ocorrida_em as em from mensagens m
               where conversa_id = @c and not (direcao = 'entrada' and texto_mascarado = @reacao)
                 and not exists (select 1 from mensagens_fora_de_operacao f where f.mensagem_id = m.id and f.tenant_id = m.tenant_id)
              union all
              select 'fila', texto, criada_em from outbox o
               where conversa_id = @c and status in ('pendente', 'enviando')
                 -- Decisão 49: resposta automática ainda não submetida com mensagem do cliente posterior (que a IA trata)
                 -- será cancelada; não entra como dita. A mensagem que a originou continua no contexto.
                 and not (o.status = 'pendente'
                          and exists (select 1 from decisoes_envio d where d.id = o.decisao_id and d.tipo = 'resposta')
                          and exists (select 1 from mensagens n join conversas cv on cv.id = n.conversa_id
                                       where n.conversa_id = o.conversa_id and n.direcao = 'entrada' and n.criada_em > o.criada_em
                                         and n.texto_mascarado <> @reacao
                                         and (cv.liberada_em is null or n.ocorrida_em > cv.liberada_em)
                                         and not exists (select 1 from mensagens_fora_de_operacao x where x.mensagem_id = n.id and x.tenant_id = n.tenant_id)))
                 -- Decisões 45 e 46: pendente criado antes da reativação será cancelado; não entra como dito (S-B5).
                 and not (o.status = 'pendente' and o.criada_em < coalesce(marco_reativacao_conversa(o.conversa_id), '-infinity'::timestamptz))
               order by em desc limit @lim) h
             order by em
            """);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("lim", limite);
        cmd.Parameters.AddWithValue("reacao", ProcessadorMensagemRecebida.TextoReacao);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var lista = new List<MensagemContexto>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var direcao = r.GetString(0);
            var texto = direcao == "fila" ? MascararOuReter(r.GetString(1)) : r.GetString(1);
            lista.Add(new MensagemContexto(direcao == "entrada" ? "cliente" : "atendimento", texto, r.GetFieldValue<DateTimeOffset>(2)));
        }

        return lista;
    }

    private static string MascararOuReter(string texto)
    {
        try
        {
            return DetectorDadosProtegidos.Mascarar(texto).Texto;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return "[CONTEÚDO RETIDO]"; // falha fechada: na dúvida, nada do texto vai ao motor
        }
    }

    /// <summary>Fuso do cadastro vigente da empresa da sessão (MEL-035); nulo sem cadastro.</summary>
    public static async Task<string?> FusoDaEmpresaAsync(NpgsqlConnection c, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, "select fuso_horario from perfis_empresa order by versao desc limit 1");
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }

    public static async Task InserirDecisaoAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid id, Guid tenantId, Guid conversaId, long versaoEstado, string tipo, bool aprovada,
        string? motivo, string? detalhe, int? politicaVersao, IEnumerable<ChaveFonte> entregues, IEnumerable<ChaveFonte> citadas,
        string? textoAprovado, CancellationToken ct, string? tipoResposta = null, string? intencao = null, string? chaveAssunto = null,
        IEnumerable<ChaveFonte>? orientacoes = null)
    {
        // assunto_id: só leitura no catálogo pela chave (MEL-015); sem correspondência, fica nulo ("sem registro").
        await using var cmd = Cmd(c, tx, """
            insert into decisoes_envio (id, tenant_id, conversa_id, versao_estado, tipo, resultado, motivo, detalhe, politica_versao, itens_entregues, fontes_citadas, texto_sha256, tipo_resposta, intencao, assunto_id, orientacoes_entregues)
            values (@id, @t, @c, @v, @tipo, @res, @mot, @det, @pv, @ent::jsonb, @cit::jsonb, @hash, @tr, @int,
                    (select a.id from assuntos a where a.tenant_id = @t and a.chave = @ca), @ori::jsonb)
            """);
        cmd.Parameters.AddWithValue("ori", ChavesJson(orientacoes ?? []));
        cmd.Parameters.Add(new NpgsqlParameter("ca", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)chaveAssunto ?? DBNull.Value });
        cmd.Parameters.AddWithValue("tr", (object?)tipoResposta ?? DBNull.Value);
        cmd.Parameters.AddWithValue("int", (object?)intencao ?? DBNull.Value);
        cmd.Parameters.AddWithValue("hash", textoAprovado is null ? DBNull.Value : HashTexto(textoAprovado));
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("v", versaoEstado);
        cmd.Parameters.AddWithValue("tipo", tipo);
        cmd.Parameters.AddWithValue("res", aprovada ? "aprovada" : "bloqueada");
        cmd.Parameters.AddWithValue("mot", (object?)motivo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("det", (object?)detalhe ?? DBNull.Value);
        cmd.Parameters.AddWithValue("pv", (object?)politicaVersao ?? DBNull.Value);
        cmd.Parameters.AddWithValue("ent", ChavesJson(entregues));
        cmd.Parameters.AddWithValue("cit", ChavesJson(citadas));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Esclarecimentos seguidos da IA no período atual da conversa (decisão 65): conta as respostas aprovadas do tipo
    /// esclarecimento desde a última informativa aprovada ou bloqueio, na mesma versão de estado (assumir ou liberar
    /// reinicia). A social não zera nem conta. Esclarecimento cancelado antes do envio não conta nem interrompe a sequência.
    /// </summary>
    public static async Task<int> ContarEsclarecimentosAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid conversaId, long versaoEstado, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, """
            select d.resultado, d.tipo_resposta from decisoes_envio d
             where d.conversa_id = @c and d.tipo = 'resposta' and d.versao_estado = @v
               and not exists (select 1 from outbox o where o.decisao_id = d.id and o.status = 'cancelada')
               -- Pendente que será cancelado pela decisão 49 (mesmo critério do histórico): o cliente nunca o viu
               -- e não conta, mesmo que o trabalhador de envio ainda não tenha agido (revisão final: guardiao 3).
               and not exists (select 1 from outbox o where o.decisao_id = d.id and o.status = 'pendente'
                                 and exists (select 1 from mensagens n join conversas cv on cv.id = n.conversa_id
                                              where n.conversa_id = o.conversa_id and n.direcao = 'entrada' and n.criada_em > o.criada_em
                                                and n.texto_mascarado <> @reacao
                                                and (cv.liberada_em is null or n.ocorrida_em > cv.liberada_em)
                                                and not exists (select 1 from mensagens_fora_de_operacao x where x.mensagem_id = n.id and x.tenant_id = n.tenant_id)))
             order by d.criada_em desc, d.id desc
             limit 50
            """);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("v", versaoEstado);
        cmd.Parameters.AddWithValue("reacao", ProcessadorMensagemRecebida.TextoReacao);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var total = 0;
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var tipo = r.IsDBNull(1) ? "informativa" : r.GetString(1);
            if (r.GetString(0) != "aprovada" || tipo is "informativa" or "encaminhamento")
            {
                break;
            }

            if (tipo == "esclarecimento")
            {
                total++;
            }
        }

        return total;
    }

    /// <summary>Metadados técnicos de uma chamada ao motor (sem conteúdo), já saneados.</summary>
    public static async Task InserirExecucaoMotorAsync(
        NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid conversaId, Guid mensagemId, Guid? decisaoId,
        MetadadosMotor metadados, TipoFalhaMotor? falha, long duracaoTotalMs, CancellationToken ct)
    {
        var m = metadados.Saneados();
        await using var cmd = Cmd(c, tx, """
            insert into execucoes_motor (id, tenant_id, conversa_id, mensagem_id, decisao_id, provedor, modelo, digest, versao_instrucao,
                                         resultado, falha, tokens_entrada, tokens_saida, duracao_total_ms, duracao_carga_ms, duracao_geracao_ms)
            values (@id, @t, @c, @m, @d, @p, @mod, @dg, @vi, @res, @f, @te, @ts, @dt, @dc, @dge)
            """);
        static object Ms(long? v) => v is null ? DBNull.Value : (int)Math.Min(v.Value, int.MaxValue);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("m", mensagemId);
        cmd.Parameters.AddWithValue("d", (object?)decisaoId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p", m.Provedor);
        cmd.Parameters.AddWithValue("mod", m.Modelo);
        cmd.Parameters.AddWithValue("dg", m.Digest is null ? DBNull.Value : m.Digest.Replace("sha256:", "", StringComparison.Ordinal));
        cmd.Parameters.AddWithValue("vi", (object?)m.VersaoInstrucao ?? DBNull.Value);
        cmd.Parameters.AddWithValue("res", falha is null ? "sucesso" : "falha");
        cmd.Parameters.AddWithValue("f", falha is null ? DBNull.Value : falha.Value.ToString());
        cmd.Parameters.AddWithValue("te", (object?)m.TokensEntrada ?? DBNull.Value);
        cmd.Parameters.AddWithValue("ts", (object?)m.TokensSaida ?? DBNull.Value);
        cmd.Parameters.AddWithValue("dt", (int)Math.Clamp(duracaoTotalMs, 0, int.MaxValue));
        cmd.Parameters.AddWithValue("dc", Ms(m.DuracaoCargaMs));
        cmd.Parameters.AddWithValue("dge", Ms(m.DuracaoGeracaoMs));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public static async Task InserirOutboxAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid conversaId, Guid decisaoId, string texto, DateTimeOffset expiraEm, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, """
            insert into outbox (id, tenant_id, conversa_id, decisao_id, texto, status, expira_em)
            values (@id, @t, @c, @d, @tx, 'pendente', @exp)
            """);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", conversaId);
        cmd.Parameters.AddWithValue("d", decisaoId);
        cmd.Parameters.AddWithValue("tx", texto);
        cmd.Parameters.AddWithValue("exp", expiraEm);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public static async Task InserirEventoAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenantId, Guid? conversaId, string tipo, object dados, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, "insert into eventos_historico (tenant_id, conversa_id, tipo, dados) values (@t, @c, @tipo, @d::jsonb)");
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("c", (object?)conversaId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("tipo", tipo);
        cmd.Parameters.AddWithValue("d", JsonSerializer.Serialize(dados));
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Mesmo cálculo do banco: encode(sha256(convert_to(texto, 'UTF8')), 'hex').</summary>
    internal static string HashTexto(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    internal static string ChavesJson(IEnumerable<ChaveFonte> chaves) =>
        JsonSerializer.Serialize(chaves.Select(k => new { item = k.ItemId, versao = k.Versao }));

    internal static List<ChaveFonte> LerChavesJson(string json) =>
        JsonSerializer.Deserialize<List<ChaveJson>>(json)!.Select(k => new ChaveFonte(k.item, k.versao)).ToList();

    internal static NpgsqlCommand Cmd(NpgsqlConnection c, NpgsqlTransaction tx, string sql) => new(sql, c, tx);

    private static async Task<Conversa?> LerConversaAsync(NpgsqlConnection c, NpgsqlTransaction tx, string filtro, Guid valor, CancellationToken ct)
    {
        await using var cmd = Cmd(c, tx, $"""
            select id, tenant_id, cliente_id, estado, versao_estado, ultima_mensagem_cliente_em, liberada_em, marcada_retomada_humana, numero_empresa
              from conversas where {filtro} for update
            """);
        cmd.Parameters.AddWithValue("x", valor);
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await r.ReadAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        return Conversa.Restaurar(
            r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), Enum.Parse<EstadoConversa>(r.GetString(3)), r.GetInt64(4),
            r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5),
            r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6),
            r.GetBoolean(7),
            r.IsDBNull(8) ? null : r.GetString(8));
    }

    private static async Task<List<FonteConhecimento>> LerFontesAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var fontes = new List<FonteConhecimento>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            fontes.Add(new FonteConhecimento(
                r.GetGuid(0), r.GetInt32(1), r.GetGuid(2), r.GetString(3), r.GetString(4),
                Enum.Parse<StatusConhecimento>(r.GetString(5)),
                new HashSet<Classificacao>(r.GetFieldValue<string[]>(6).Select(Enum.Parse<Classificacao>)),
                new EscopoConhecimento(Enum.Parse<TipoEscopo>(r.GetString(7)), r.IsDBNull(8) ? null : r.GetGuid(8), r.IsDBNull(13) ? null : r.GetString(13)),
                r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9),
                r.GetString(10),
                r.GetBoolean(11),
                r.IsDBNull(12) ? null : r.GetFieldValue<DateTimeOffset>(12))
            {
                Natureza = r.GetString(14) switch
                {
                    "fato" => NaturezaConhecimento.Fato,
                    "orientacao_resposta" => NaturezaConhecimento.OrientacaoResposta,
                    _ => NaturezaConhecimento.Desconhecida,
                },
                ItemPaiId = r.IsDBNull(15) ? null : r.GetGuid(15),
                Finalidade = r.IsDBNull(16) ? null : r.GetString(16),
            });
        }

        return fontes;
    }

    private sealed record ChaveJson(Guid item, int versao);
}
