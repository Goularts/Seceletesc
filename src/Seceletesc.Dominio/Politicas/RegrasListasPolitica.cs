using System.Text.RegularExpressions;
using Seceletesc.Dominio.Comum;

namespace Seceletesc.Dominio.Politicas;

/// <summary>
/// Regras de formato das listas da política (QA Lote 04, QA-17, MEL-080), num ponto só: a publicação recusa, o validador
/// do envio ignora o que a regra recusa (falha fechada para políticas gravadas antes) e a tela repete os mesmos textos.
/// Um domínio listado libera também os subdomínios dele, por isso sufixo público (com.br, github.io) é recusado: ele
/// liberaria sites de qualquer pessoa.
/// </summary>
public static partial class RegrasListasPolitica
{
    /// <summary>
    /// Sufixos públicos que não podem ser liberados: categorias do registro.br (segundo nível sob .br) e sufixos de
    /// hospedagem em que qualquer pessoa publica um site. Lista fechada e versionada (revisão preventiva do lote 04,
    /// seguranca 11); domínio de um nível só (sem ponto) já é recusado pelo formato.
    /// </summary>
    public static readonly IReadOnlySet<string> SufixosPublicos = new HashSet<string>(StringComparer.Ordinal)
    {
        // registro.br: categorias
        "adm.br", "adv.br", "agr.br", "am.br", "aparecida.br", "app.br", "arq.br", "art.br", "ato.br", "b.br", "barueri.br",
        "belem.br", "bhz.br", "bib.br", "bio.br", "blog.br", "bmd.br", "boavista.br", "bsb.br", "campinagrande.br",
        "campinas.br", "caxias.br", "cim.br", "cng.br", "cnt.br", "com.br", "contagem.br", "coop.br", "coz.br", "cri.br",
        "cuiaba.br", "curitiba.br", "def.br", "des.br", "det.br", "dev.br", "ecn.br", "eco.br", "edu.br", "emp.br",
        "enf.br", "eng.br", "esp.br", "etc.br", "eti.br", "far.br", "feira.br", "flog.br", "floripa.br", "fm.br", "fnd.br",
        "fortal.br", "fot.br", "foz.br", "fst.br", "g12.br", "geo.br", "ggf.br", "goiania.br", "gov.br", "gru.br", "imb.br",
        "ind.br", "inf.br", "jab.br", "jampa.br", "jdf.br", "joinville.br", "jor.br", "jus.br", "leg.br", "lel.br", "log.br",
        "londrina.br", "macapa.br", "maceio.br", "manaus.br", "maringa.br", "mat.br", "med.br", "mil.br", "morena.br",
        "mp.br", "mus.br", "natal.br", "net.br", "niteroi.br", "nom.br", "not.br", "ntr.br", "odo.br", "ong.br", "org.br",
        "osasco.br", "palmas.br", "poa.br", "ppg.br", "pro.br", "psc.br", "psi.br", "pvh.br", "qsl.br", "radio.br",
        "rec.br", "recife.br", "rep.br", "ribeirao.br", "rio.br", "riobranco.br", "riopreto.br", "salvador.br", "sampa.br",
        "santamaria.br", "santoandre.br", "saobernardo.br", "saogonca.br", "seg.br", "sjc.br", "slg.br", "slz.br",
        "sorocaba.br", "srv.br", "taxi.br", "tc.br", "tec.br", "teo.br", "the.br", "tmp.br", "trd.br", "tur.br", "tv.br",
        "udi.br", "vet.br", "vix.br", "vlog.br", "wiki.br", "zlg.br",
        // estados (sob .br)
        "ac.gov.br", "al.gov.br", "am.gov.br", "ap.gov.br", "ba.gov.br", "ce.gov.br", "df.gov.br", "es.gov.br", "go.gov.br",
        "ma.gov.br", "mg.gov.br", "ms.gov.br", "mt.gov.br", "pa.gov.br", "pb.gov.br", "pe.gov.br", "pi.gov.br", "pr.gov.br",
        "rj.gov.br", "rn.gov.br", "ro.gov.br", "rr.gov.br", "rs.gov.br", "sc.gov.br", "se.gov.br", "sp.gov.br", "to.gov.br",
        // genéricos de segundo nível comuns em outros países
        "co.uk", "org.uk", "ac.uk", "gov.uk", "com.au", "net.au", "org.au", "com.ar", "com.mx", "com.pt", "co.jp", "co.nz",
        "com.co", "com.pe", "com.uy", "com.py", "com.bo", "com.ve", "com.ec", "co.za", "com.es", "com.cn", "co.in",
        // hospedagem em que qualquer pessoa publica (seção privada da Public Suffix List, os mais comuns)
        "github.io", "gitlab.io", "blogspot.com", "blogspot.com.br", "wordpress.com", "wixsite.com", "weebly.com",
        "vercel.app", "netlify.app", "netlify.com", "web.app", "firebaseapp.com", "pages.dev", "workers.dev",
        "herokuapp.com", "appspot.com", "azurewebsites.net", "cloudfront.net", "s3.amazonaws.com", "amazonaws.com",
        "glitch.me", "ngrok.io", "ngrok-free.app", "ngrok.app", "onrender.com", "fly.dev", "repl.co", "replit.app",
        "surge.sh", "neocities.org", "000webhostapp.com", "carrd.co", "notion.site", "webflow.io", "framer.website",
        "my.canva.site", "godaddysites.com", "square.site", "myshopify.com", "tumblr.com", "medium.com", "substack.com",
        "linktr.ee", "googleusercontent.com", "sites.google.com", "translate.goog", "duckdns.org", "no-ip.org", "ddns.net",
    };

    /// <summary>
    /// Provedores de infraestrutura em que os níveis abaixo também são compartilhados (buckets, contas, regiões:
    /// s3.us-east-1.amazonaws.com, blob.core.windows.net, storage.googleapis.com). Recusados com qualquer subdomínio
    /// (revisão final do lote 04, seguranca 1). Lista fechada: não substitui a Public Suffix List completa.
    /// </summary>
    public static readonly IReadOnlySet<string> InfraestruturaCompartilhada = new HashSet<string>(StringComparer.Ordinal)
    {
        "amazonaws.com", "cloudfront.net", "windows.net", "azureedge.net", "googleapis.com", "appspot.com", "r2.dev",
        "r2.cloudflarestorage.com", "pythonanywhere.com", "hf.space", "digitaloceanspaces.com", "backblazeb2.com",
        "wasabisys.com", "oraclecloud.com", "firebasestorage.app", "supabase.co", "linodeobjects.com", "storage.yandexcloud.net",
    };

    /// <summary>Motivo da recusa do domínio, ou nulo se ele pode ser liberado.</summary>
    public static string? ProblemaDominio(string? dominio)
    {
        if (string.IsNullOrWhiteSpace(dominio))
        {
            return "domínio vazio";
        }

        if (dominio.Length > 253 || !FormatoDominio().IsMatch(dominio))
        {
            return "use só o nome do site, como exemplo.com.br: letras minúsculas sem acento, dígitos, hífen e pontos (sem https://, caminho, porta ou *)";
        }

        if (dominio.Split('.').Any(r => r.StartsWith("xn--", StringComparison.Ordinal)))
        {
            return "domínio internacionalizado (xn--) não é aceito";
        }

        var chave = Normalizacao.ParaComparacao(dominio).Trim('.');
        if (SufixosPublicos.Contains(chave))
        {
            return "sufixo público: liberaria qualquer site terminado nele";
        }

        if (InfraestruturaCompartilhada.Any(p => chave == p || chave.EndsWith("." + p, StringComparison.Ordinal)))
        {
            return "endereço de infraestrutura compartilhada (armazenamento ou hospedagem de terceiros): liberaria conteúdo de qualquer pessoa";
        }

        return null;
    }

    /// <summary>CEP institucional: exatamente 8 dígitos ASCII (a tela tira o hífen).</summary>
    public static string? ProblemaCep(string? cep) =>
        cep is not null && Cep().IsMatch(cep) ? null : "o CEP precisa ter 8 dígitos";

    /// <summary>Termo adicional: não pode ficar vazio depois da normalização usada na comparação do envio.</summary>
    public static string? ProblemaTermo(string? termo) =>
        string.IsNullOrWhiteSpace(termo) || Normalizacao.ParaComparacao(termo).Length == 0 ? "termo vazio" : null;

    [GeneratedRegex(@"^(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))+$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex FormatoDominio();

    [GeneratedRegex(@"^[0-9]{8}$", RegexOptions.CultureInvariant, 200)]
    private static partial Regex Cep();
}
