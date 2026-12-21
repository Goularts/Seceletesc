'use strict';
// Antes de um comando de terminal (hook PreToolUse do Claude Code, Bash e PowerShell):
//  1. Operações que exigem autorização explícita do Victor (governanca-orquestracao.md, seção 4) nunca rodam por
//     conta da autonomia: o hook devolve "ask" e o Claude Code pede confirmação a quem está no terminal.
//  2. Abrir PR de um marco exige o plano completo para a fase "conclusao" e testes aprovados sobre o código atual:
//     sem isso, o hook devolve "deny" com a lista do que falta (o agente corrige e tenta de novo).
// Uso manual: node ferramentas/portao/autorizacao.cjs --comando "gh pr merge 13"

const c = require('./comum.cjs');

/**
 * Comandos de administração e da plataforma (src/Seceletesc.Api/Supervisao/ComandosAdministracao.cs e
 * ComandosPlataforma.cs) que mexem em contas, credenciais, envio, chaves, usuários ou permissões. Conferido contra o
 * código por teste (revisão da governança, S1): todo comando novo nesses arquivos entra aqui ou na lista de livres.
 */
const COMANDOS_SENSIVEIS = [
  'habilitar-envio', 'desabilitar-envio', 'autorizar-operacao', 'revogar-operacao', 'conectar-conta', 'desconectar-conta',
  'registrar-credencial', 'registrar-numero', 'gerar-chaves', 'gerar-chave-credenciais', 'criar-supervisor',
  'desativar-supervisor', 'alterar-papel',
];
// banco local: migrações e empresa sem número, credencial nem acesso; consultas do operador só de leitura (M2)
const COMANDOS_LIVRES = ['migrar', 'criar-tenant', 'listar-eventos-recusados', 'listar-ocorrencias'];

/** Operações sensíveis: nenhuma regra de autonomia as autoriza implicitamente. */
const SENSIVEIS = [
  { re: /\bgh\s+pr\s+merge\b/i, motivo: 'merge de PR' },
  { re: /\bgh\s+api\b[^\n]*(?:mergePullRequest|\/merge\b)/i, motivo: 'merge de PR pela API' },
  { re: /\bgit\s+push\b[^\n]*(?:\s--force\b|\s--force-with-lease\b|\s-[a-z]*f[a-z]*\b|\s\+\S|\s--mirror\b|\s--delete\b|\s-d\b)/i, motivo: 'push forçado, espelhado ou que apaga branch (reescreve histórico publicado)' },
  { re: /\bgit\s+push\b[^\n]*(?:\s|:|refs\/heads\/)(?:master|main)(?![\w-])/i, motivo: 'push direto na master' },
  { re: /\bgit\s+(?:filter-branch|filter-repo)\b/i, motivo: 'reescrita de histórico' },
  { re: /\bgh\s+api\b[^\n]*(?:(?:-X|--method)[\s=]*(?:POST|PUT|PATCH|DELETE)\b|\s-[fF]\s|\s--(?:raw-)?field\b|\s--input\b)/i, motivo: 'alteração no GitHub pela API' },
  { re: /\b(?:curl|wget|Invoke-RestMethod|Invoke-WebRequest|irm|iwr)\b[^\n]*api\.github\.com/i, motivo: 'chamada direta à API do GitHub' },
  { re: /\bgh\s+(?:repo\s+(?:edit|delete|rename|archive)|secret|variable|ruleset|release\s+(?:create|delete)|alias\s+set|auth\s+(?:token|login|logout|refresh))\b/i, motivo: 'configuração, publicação ou credencial do GitHub' },
  { re: new RegExp(`(?:^|[\\s"'])(?:${COMANDOS_SENSIVEIS.join('|')})(?![\\w-])`, 'i'), motivo: 'operação da plataforma sobre contas, credenciais, envio, chaves ou acessos' },
  { re: /EnvioHabilitado/i, motivo: 'chave global de envio do WhatsApp' },
  { re: /\bgraph\.facebook\.com\b/i, motivo: 'chamada à API da Meta' },
  { re: /\b(?:drop\s+(?:database|schema|table)|truncate\s+table)\b/i, motivo: 'operação destrutiva no banco' },
  // Decisão 82: recriar o banco do laboratório apaga os dados de homologação e exige autorização a cada vez, em
  // qualquer forma (sozinho, com argumentos, encadeado ou por outro caminho até a ferramenta). Fora da D-LAB-1.
  { re: /laboratorio(?:\.cjs)?["']?[^\n]*?(?:^|[\s"'=,;(])recriar(?![\w-])/i, motivo: 'recriação do banco do laboratório (apaga os dados de homologação; decisão 82)' },
];

/**
 * Delegações registradas (governanca-orquestracao.md, seção 4). Só o comando exato, sozinho na linha e com argumentos
 * simples (letras, dígitos e hífen: sem encadeamento, redirecionamento nem substituição), é reconhecido. A própria
 * ferramenta confere as condições da delegação antes de cada operação sensível. Qualquer outra forma segue as regras.
 */
const DELEGADOS = [
  // Só espaço e tabulação (nunca quebra de linha, que o shell executa como outro comando) e no máximo um argumento,
  // da lista fechada de comandos da ferramenta (revisão final da F5, achado de segurança 1). `recriar` saiu da lista
  // pela decisão 82 e pede confirmação (SENSIVEIS).
  { re: /^[ \t]*node[ \t]+(?:\.[\\/])?ferramentas[\\/]laboratorio[\\/]laboratorio\.cjs(?:[ \t]+(?:preparar|iniciar|situacao))?[ \t]*$/, delegacao: 'D-LAB-1' },
];

/** Quebras de linha e separadores de linha Unicode: um comando com qualquer um deles nunca é delegado. */
const QUEBRA = /[\r\n\u0085]/;

const ABRIR_PR =/\bgh\s+pr\s+(?:create|new|ready)\b|\bgh\s+api\b[^\n]*\/pulls\b[^\n]*(?:\s-[fF]\s|--field|--input|-X\s*POST|--method[\s=]*POST)/i;

/**
 * Normaliza variações comuns que não mudam o comando (revisão da governança, S2): binário com caminho ou extensão
 * (gh.exe, "C:\...\gh.exe") e opções globais do git antes do subcomando (git -C dir, git -c k=v, git --no-pager).
 */
function normalizar(comando) {
  return String(comando || '')
    .replace(/"[^"\n]*[\\/](gh|git)(?:\.exe)?"/gi, '$1')
    .replace(/\S*[\\/](gh|git)(?:\.exe)?(?=\s)/gi, '$1')
    .replace(/\b(gh|git)\.exe\b/gi, '$1')
    .replace(/\bgit((?:\s+-[cC]\s+\S+|\s+--[\w-]+(?:=\S+)?)+)(?=\s+[a-z])/gi, 'git');
}

/**
 * Abrir PR sem plano é negado mesmo quando o mesmo comando também tem uma operação sensível (S3): a negação
 * prevalece sobre o pedido de confirmação, para o humano não aprovar o PR achando que confirma outra coisa.
 */
function classificar(comando) {
  const texto = normalizar(comando);
  const bruto = String(comando || '');
  const d = QUEBRA.test(bruto) ? null : DELEGADOS.find((x) => x.re.test(bruto));
  if (d) return { tipo: 'delegado', delegacao: d.delegacao };
  const s = SENSIVEIS.find((x) => x.re.test(texto));
  if (ABRIR_PR.test(texto)) return { tipo: 'pr', sensivel: s ? s.motivo : null };
  if (s) return { tipo: 'autorizacao', motivo: s.motivo };
  return null;
}

/** Decisão para abrir PR (pura, testável): plano completo e testes sobre o código atual. */
/** Destino declarado no `gh pr create` (--base X, --base=X, -B X). Sem ele, o gh usa a branch padrão (master). */
function destinoDoPr(comando) {
  const n = normalizar(comando);
  if (!/\bgh\s+pr\s+(?:create|new)\b/i.test(n)) return null;
  const m = /(?:\s--base[=\s]+|\s-B\s+)["']?([A-Za-z0-9._/-]+)/.exec(n);
  return m ? m[1] : 'master';
}

function decidirPr({ sitGovernanca, mudancasCodigo, testesOk }) {
  const faltas = [...sitGovernanca.problemas];
  if (mudancasCodigo && !testesOk) faltas.push('testes de regressão não aprovados sobre o código atual (rode node ferramentas/portao/testar.cjs)');
  return faltas;
}

function main() {
  const i = process.argv.indexOf('--comando');
  const manual = i >= 0;
  const entrada = manual ? { tool_input: { command: process.argv.slice(i + 1).join(' ') } } : c.lerEntrada();
  const comando = entrada.tool_input && entrada.tool_input.command;
  const k = classificar(comando);
  if (!k) return 0;
  const origem = manual ? 'manual' : (process.env.CLAUDE_PROJECT_DIR ? 'hook' : 'stdin-sem-claude');
  if (k.tipo === 'delegado') {
    // Uso registrado da delegação; a ferramenta confere as condições antes de cada operação.
    c.registrar({ acao: 'autorizacao', origem, tipo: 'delegado', delegacao: k.delegacao, decisao: 'allow' });
    if (manual) console.log(`ALLOW: delegação ${k.delegacao} (governanca-orquestracao.md, seção 4).`);
    return 0;
  }

  let decisao;
  let razao;
  if (k.tipo === 'autorizacao') {
    decisao = 'ask';
    razao = `Governança: ${k.motivo} exige autorização explícita do Victor (docs/governanca-orquestracao.md, seção 4). A autonomia técnica não cobre esta operação; confirme só se ele autorizou esta operação específica.`;
  } else {
    const g = require('./governanca.cjs');
    const e = require('./estado.cjs');
    // PR em rascunho (A9): só a fase de implementação, para o CI entrar cedo; "pronto para revisão" exige a conclusão.
    const rascunho = /\s--draft\b|\s-d\b/.test(normalizar(comando)) && !/\bgh\s+pr\s+ready\b/i.test(normalizar(comando));
    const fasePr = rascunho ? 'implementacao' : 'conclusao';
    // MEL-067: o destino do PR (--base) entra na validação da base da branch empilhada.
    const sit = g.situacao({ fase: fasePr, alvo: destinoDoPr(comando) });
    const ultimo = e.ultimoTeste();
    const faltas = decidirPr({ sitGovernanca: sit, mudancasCodigo: sit.exige && !rascunho, testesOk: Boolean(ultimo && ultimo.sucesso && ultimo.impressao === e.impressao()) });
    if (faltas.length === 0 && !k.sensivel) {
      if (!rascunho) g.registrarEmSegundoPlano('conclusao');
      c.registrar({ acao: 'autorizacao', origem, tipo: 'pr', decisao: 'allow' });
      return 0;
    }
    if (faltas.length === 0) {
      decisao = 'ask';
      razao = `Governança: o comando abre o PR e também faz ${k.sensivel}, que exige autorização explícita do Victor (seção 4).`;
    } else {
      decisao = 'deny';
      razao = ['Governança: o PR do marco ainda não pode ser aberto:', ...faltas.map((f) => '- ' + f),
        `Plano: ${sit.plano || '(nenhum)'}; modelo em docs/desenvolvimento/marcos/MODELO.md.`].join('\n');
    }
  }
  c.registrar({ acao: 'autorizacao', origem, tipo: k.tipo, motivo: k.motivo, decisao });
  if (manual) {
    console.log(`${decisao.toUpperCase()}: ${razao}`);
  } else {
    process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'PreToolUse', permissionDecision: decisao, permissionDecisionReason: razao } }));
  }
  return 0;
}

if (require.main === module) process.exitCode = main();
module.exports = { classificar, decidirPr, normalizar, destinoDoPr, SENSIVEIS, COMANDOS_SENSIVEIS, COMANDOS_LIVRES, DELEGADOS };
