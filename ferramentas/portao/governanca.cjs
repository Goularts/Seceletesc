'use strict';
// Governança de orquestração (docs/governanca-orquestracao.md): confere, de forma determinística, o plano do marco
// (docs/desenvolvimento/marcos/<branch>.md) antes de implementar e antes de abrir o PR. Usado pelos hooks do Claude
// Code (impacto.cjs, autorizacao.cjs, contexto.cjs), pelo CI e à mão (Codex e outras ferramentas):
//   node ferramentas/portao/governanca.cjs --fase implementacao
//   node ferramentas/portao/governanca.cjs --fase conclusao
//   node ferramentas/portao/governanca.cjs --ci            (CI: branch do PR, diff contra a branch de destino)

const fs = require('node:fs');
const path = require('node:path');
const { spawnSync, spawn } = require('node:child_process');
const c = require('./comum.cjs');

const MARCOS = path.join(c.RAIZ, 'docs', 'desenvolvimento', 'marcos');
const ESTADO = path.join(c.DADOS, 'marcos.json');
const AGENTES = ['arquiteto', 'desenvolvedor', 'testes', 'seguranca', 'guardiao-regras'];

/** Seções obrigatórias do plano, na ordem do modelo (docs/desenvolvimento/marcos/MODELO.md). */
const SECOES = [
  { id: 'contexto', titulo: '1. Contexto consultado', fase: 'implementacao' },
  { id: 'dependencias', titulo: '2. Dependências', fase: 'implementacao' },
  { id: 'impactos', titulo: '3. Impactos e casos extremos', fase: 'implementacao' },
  { id: 'preventiva', titulo: '4. Revisão preventiva', fase: 'implementacao' },
  { id: 'decisoes', titulo: '5. Decisões humanas', fase: 'implementacao' },
  { id: 'criterios', titulo: '6. Plano e critérios de aceitação', fase: 'implementacao' },
  { id: 'agentes', titulo: '7. Agentes', fase: 'implementacao' },
  { id: 'evidencias', titulo: '8. Evidências', fase: 'conclusao' },
  { id: 'retrabalho', titulo: '9. Problemas e retrabalho', fase: 'conclusao' },
];

const VAZIO = /^(?:_?a preencher_?|\.\.\.|-|tbd|todo)$/i;

function git(args) {
  const r = spawnSync('git', args, { cwd: c.RAIZ, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  return r.status === 0 ? r.stdout.trim() : '';
}

/** No CI, erro do git falha o passo (revisão da governança, S4): lista vazia por erro não pode virar "sem código". */
function gitObrigatorio(args) {
  const r = spawnSync('git', args, { cwd: c.RAIZ, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  if (r.status !== 0) throw new Error(`git ${args.join(' ')} falhou: ${(r.stderr || '').trim().slice(0, 300)}`);
  return r.stdout.trim();
}

/** No CI, a branch do PR; fora dele, a do Git (a variável do CI não vale localmente: revisão da governança, A12). */
function branchAtual() {
  return (process.env.GITHUB_ACTIONS === 'true' && process.env.GITHUB_HEAD_REF) || git(['rev-parse', '--abbrev-ref', 'HEAD']);
}

/** feat/m2-filas -> docs/desenvolvimento/marcos/m2-filas.md (barras internas viram "--", sem colisão com hífen). */
function arquivoDoPlano(branch) {
  const nome = String(branch).replace(/^[^/]+\//, '').replace(/\//g, '--').replace(/[^A-Za-z0-9._-]/g, '-');
  return path.join(MARCOS, nome + '.md');
}

function refMaster() {
  return git(['rev-parse', '--verify', '--quiet', 'origin/master']) ? 'origin/master' : 'master';
}

const NOME_BASE = /^(?:feat|fix|docs|chore)\/[A-Za-z0-9._/-]+$/;
/** "Base: `feat/x`" no cabeçalho do plano (branch de dependência declarada pelo marco). */
function baseDoPlano(texto) {
  const m = /^Base:\s*`?([^`\s(]+)`?/m.exec(String(texto || ''));
  return m ? m[1] : null;
}

/**
 * Branch empilhada (MEL-067): decide, de forma pura, se a base declarada localmente vale no lugar da master.
 * Conservador: qualquer condição falhando ou não comprovada devolve a master, que é o comportamento anterior.
 * A ancestralidade sozinha não basta; também é preciso:
 * - a base não estar integrada;
 * - a base ser diferente do HEAD;
 * - o código da base estar coberto pelo plano dela;
 * - o plano do marco, quando existe, declarar a mesma base;
 * - o destino do PR, quando conhecido, ser essa base.
 * fatos: { candidata, branch, existe, ancestral, integrada, igualAoHead, srcNaBase, problemasPlanoBase,
 *          planoAtual (texto ou null), alvo (destino do PR ou null) }
 */
function validarBase(f) {
  const master = { base: null, empilhada: false };
  if (!f.candidata) return { ...master, motivo: 'sem base configurada: compara com a master' };
  const recusa = (m) => ({ ...master, motivo: `base "${f.candidata}" recusada (${m}): compara com a master` });
  if (!NOME_BASE.test(f.candidata) || f.candidata === f.branch) return recusa('nome inválido');
  if (f.alvo && /^(?:origin\/)?(?:master|main)$/.test(f.alvo)) return { ...master, motivo: 'o PR aponta para a master' };
  if (!f.existe) return recusa('branch inexistente');
  if (f.integrada) return { ...master, motivo: `base "${f.candidata}" já integrada na master` };
  if (!f.ancestral) return recusa('não é ancestral do HEAD');
  if (f.igualAoHead) return recusa('igual ao HEAD: esconderia todas as alterações');
  if (f.srcNaBase && f.problemasPlanoBase && f.problemasPlanoBase.length > 0) {
    return recusa(`o código da base não está coberto pelo plano dela: ${f.problemasPlanoBase[0]}`);
  }
  if (f.planoAtual !== null && f.planoAtual !== undefined && baseDoPlano(f.planoAtual) !== f.candidata) {
    return recusa(`o plano do marco declara "Base: ${baseDoPlano(f.planoAtual) || '(nenhuma)'}"`);
  }
  if (f.alvo && f.alvo.replace(/^origin\//, '') !== f.candidata) return recusa(`o PR aponta para "${f.alvo}"`);
  return { base: f.candidata, empilhada: true, motivo: `branch empilhada sobre "${f.candidata}" (base validada)` };
}

/** Coleta no Git os fatos para validarBase (configuração local: git config branch.<branch>.portao-base <base>). */
function baseDaBranch(branch, { alvo = null } = {}) {
  const candidata = branch && branch !== 'HEAD' ? git(['config', '--get', `branch.${branch}.portao-base`]) || null : null;
  if (!candidata || !NOME_BASE.test(candidata)) return validarBase({ candidata, branch, alvo });
  const master = refMaster();
  const existe = Boolean(git(['rev-parse', '--verify', '--quiet', `refs/heads/${candidata}`]));
  const ehAncestral = (a, b) => spawnSync('git', ['merge-base', '--is-ancestor', a, b], { cwd: c.RAIZ }).status === 0;
  let srcNaBase = false;
  let problemasPlanoBase = [];
  if (existe) {
    const daBase = git(['diff', '--name-only', `${master}...refs/heads/${candidata}`]).split('\n').filter(Boolean);
    srcNaBase = exigePlano(daBase);
    if (srcNaBase) {
      const rel = path.relative(c.RAIZ, arquivoDoPlano(candidata)).split(path.sep).join('/');
      const texto = git(['show', `refs/heads/${candidata}:${rel}`]) || null;
      // A regra da linha "Melhorias:" é posterior aos planos antigos: aqui se confere a cobertura do código da base.
      problemasPlanoBase = validarPlano(texto, { fase: 'implementacao', minimo: riscoMinimo(daBase), conferirMel: false });
    }
  }
  const arquivo = arquivoDoPlano(branch);
  return validarBase({
    candidata, branch, alvo, existe, srcNaBase, problemasPlanoBase,
    ancestral: existe && ehAncestral(`refs/heads/${candidata}`, 'HEAD'),
    integrada: existe && ehAncestral(`refs/heads/${candidata}`, master),
    igualAoHead: existe && git(['rev-parse', `refs/heads/${candidata}`]) === git(['rev-parse', 'HEAD']),
    planoAtual: fs.existsSync(arquivo) ? c.ler(arquivo) : null,
  });
}

/** Arquivos alterados na branch (contra a base) e no working tree. Sem base explícita, a base validada da branch. */
function alterados(base, { alvo = null } = {}) {
  const validada = base ? null : baseDaBranch(branchAtual(), { alvo });
  const ref = base || (validada && validada.base ? `refs/heads/${validada.base}` : refMaster());
  const lista = new Set();
  for (const l of git(['diff', '--name-only', `${ref}...HEAD`]).split('\n')) if (l) lista.add(l);
  for (const l of git(['status', '--porcelain']).split('\n')) {
    const arq = l.slice(3).trim().replace(/^"|"$/g, '');
    if (arq) lista.add(arq.includes(' -> ') ? arq.split(' -> ')[1] : arq);
  }
  return [...lista];
}

/** Proporcionalidade: só mudança de código da aplicação (src/) é marco com plano obrigatório. */
function exigePlano(arquivos) {
  return arquivos.some((a) => /^src\//i.test(a.replace(/\\/g, '/')));
}

const NIVEIS = { baixo: 0, 'médio': 1, alto: 2 };

/** Risco mínimo que o plano deve declarar, pelas áreas alteradas (mapa de impacto, campo riscoMinimo; A8). */
function riscoMinimo(arquivos) {
  let min = null;
  for (const a of arquivos) for (const area of c.mapaImpacto().areas) {
    if (area.riscoMinimo && a.replace(/\\/g, '/').startsWith(area.padrao) && (min === null || NIVEIS[area.riscoMinimo] > NIVEIS[min])) min = area.riscoMinimo;
  }
  return min;
}

/** Revisores obrigatórios pelos arquivos alterados (mapa de impacto, o mesmo do PreToolUse). */
function revisoresObrigatorios(arquivos) {
  const areas = c.mapaImpacto().areas;
  const r = new Set();
  for (const a of arquivos) for (const area of areas) if (a.replace(/\\/g, '/').startsWith(area.padrao)) area.revisores.forEach((x) => r.add(x));
  return [...r];
}

/** Separa o plano em seções "## n. Título". */
function secoes(texto) {
  const mapa = {};
  const partes = String(texto).replace(/\r\n/g, '\n').split(/^## /m).slice(1);
  for (const p of partes) {
    const quebra = p.indexOf('\n');
    const titulo = (quebra < 0 ? p : p.slice(0, quebra)).trim();
    const corpo = (quebra < 0 ? '' : p.slice(quebra + 1))
      .split('\n').filter((l) => !/^\s*<!--.*-->\s*$/.test(l)).join('\n').trim();
    const s = SECOES.find((x) => titulo.toLowerCase().startsWith(x.titulo.toLowerCase()));
    if (s) mapa[s.id] = corpo;
  }
  return mapa;
}

function preenchida(corpo) {
  if (corpo === undefined) return false;
  const util = corpo.replace(/<!--[\s\S]*?-->/g, '').trim();
  return util.length > 0 && !VAZIO.test(util);
}

function risco(texto) {
  const m = /^Risco:\s*(alto|médio|medio|baixo)\b/im.exec(texto);
  return m ? m[1].toLowerCase().replace('medio', 'médio') : null;
}

const LINHA_MELHORIAS = /^[\s>*-]*\**Melhorias\**\s*:\**\s*(.*)$/im;
// Situação no backlog incompatível com implementar o item (backlog-melhorias.md, seção 2) e o que fazer.
const BLOQUEIAM_IMPLEMENTAR = {
  'Aguardando decisão': 'depende de decisão do Victor: consolide a consulta (G4) e atualize o backlog antes de implementar',
  Bloqueada: 'depende de fator externo: resolva o bloqueio e atualize o backlog antes de implementar',
  Adiada: 'foi adiada: só volta com nova decisão registrada no backlog',
  Superada: 'foi substituída por decisão posterior: cite o registro que vale',
  Incorporada: 'foi absorvida por outro registro: cite o registro de destino',
};
const AINDA_NAO_IMPLEMENTADA = new Set(['Registrada', 'Planejada']);

/** Ids citados na linha "Melhorias:" da seção 1 (vazio se a linha faltar ou disser "nenhuma"). */
function melhoriasDoPlano(texto) {
  const m = LINHA_MELHORIAS.exec(secoes(texto).contexto || '');
  return m ? [...new Set(m[1].match(/MEL-\d{3}/g) || [])] : [];
}

/**
 * Rastreabilidade com o backlog de melhorias (MEL-066). Pura: recebe o texto do plano e o índice do backlog.
 * - a seção 1 tem a linha "Melhorias: MEL-nnn, ..." ou "Melhorias: nenhuma";
 * - todo MEL citado no plano existe no backlog (referência inválida é problema);
 * - os MEL da linha não estão numa situação incompatível com implementar (decisão pendente, bloqueio, adiamento,
 *   superação, incorporação);
 * - na conclusão, os MEL da linha já saíram de "Registrada" e "Planejada" (o backlog acompanhou o marco).
 * Melhorias relacionadas ou dependências não viram obrigação: só o que o plano cita é conferido.
 */
function conferirMelhorias(texto, { fase, indice }) {
  const problemas = [];
  if (indice.length === 0) return ['backlog de melhorias (docs/desenvolvimento/backlog-melhorias.md) ausente ou sem índice: atualize a branch com a master'];
  const porId = new Map(indice.map((m) => [m.id, m]));
  const linha = LINHA_MELHORIAS.exec(secoes(texto).contexto || '');
  if (!linha) {
    problemas.push('seção "1. Contexto consultado" sem a linha "Melhorias: MEL-nnn, ..." (ou "Melhorias: nenhuma") que liga o marco ao backlog de melhorias');
  } else if (!/MEL-\d{3}/.test(linha[1]) && !/^\W*nenhum[a]?\b/i.test(linha[1].trim())) {
    problemas.push('linha "Melhorias:" sem ids MEL-nnn nem "nenhuma"');
  }
  for (const id of new Set(String(texto).match(/MEL-\d+/g) || [])) {
    if (!porId.has(id)) problemas.push(`referência inválida: ${id} não existe no backlog de melhorias`);
  }
  for (const id of melhoriasDoPlano(texto)) {
    const mel = porId.get(id);
    if (!mel) continue;
    if (!mel.situacao) {
      problemas.push(`${id}: situação "${mel.situacaoTexto}" não é uma das situações da seção 2 do backlog`);
    } else if (BLOQUEIAM_IMPLEMENTAR[mel.situacao]) {
      problemas.push(`${id} está "${mel.situacao}" no backlog: ${BLOQUEIAM_IMPLEMENTAR[mel.situacao]}`);
    } else if (fase === 'conclusao' && AINDA_NAO_IMPLEMENTADA.has(mel.situacao)) {
      problemas.push(`${id} ainda está "${mel.situacao}" no backlog: atualize a situação (Em implementação, Aguardando homologação...) antes do PR`);
    }
  }
  return problemas;
}

/**
 * Confere o plano. Puro (testável): recebe o texto e o contexto e devolve a lista de problemas.
 * fase 'implementacao': antes de editar src/. fase 'conclusao': antes de abrir o PR.
 */
function validarPlano(texto, {
  fase, revisores = [], minimo = null, alteradosNaBranch = null,
  existe = (p) => fs.existsSync(path.join(c.RAIZ, p)), ler = (p) => c.ler(path.join(c.RAIZ, p)),
  indiceMelhorias = null, conferirMel = true, marco = null,
} = {}) {
  const problemas = [];
  if (texto === null || texto === undefined) return ['plano do marco ausente'];
  const nivel = risco(texto);
  if (!nivel) problemas.push('linha "Risco: alto | médio | baixo" ausente');
  // O risco declarado não pode ficar abaixo do que as áreas alteradas exigem (A8).
  if (nivel && minimo && NIVEIS[nivel] < NIVEIS[minimo]) problemas.push(`risco declarado "${nivel}" abaixo do mínimo "${minimo}" das áreas alteradas (mapa de impacto)`);
  const s = secoes(texto);
  // Proporcionalidade (G12): risco baixo exige só contexto, impactos e critérios (e, na conclusão, evidências e retrabalho).
  const doBaixo = new Set(['contexto', 'impactos', 'criterios', 'evidencias', 'retrabalho']);
  const exigidas = SECOES.filter((x) => (x.fase === 'implementacao' || fase === 'conclusao') && (nivel !== 'baixo' || doBaixo.has(x.id)));
  for (const x of exigidas) if (!preenchida(s[x.id])) problemas.push(`seção "${x.titulo}" vazia ou ausente`);

  // Revisão preventiva proporcional ao risco (governanca-orquestracao.md, seção 3).
  const prev = s.preventiva || '';
  const nomeados = AGENTES.filter((a) => new RegExp(`\\b${a}\\b`).test(prev));
  if (preenchida(prev)) {
    if (nivel === 'alto' && !(nomeados.includes('seguranca') && nomeados.includes('guardiao-regras'))) {
      problemas.push('risco alto: a revisão preventiva precisa de seguranca e guardiao-regras');
    } else if (nivel === 'médio' && nomeados.length === 0) {
      problemas.push('risco médio: a revisão preventiva precisa de ao menos um agente revisor');
    } else if (nivel === 'baixo' && nomeados.length === 0 && !/dispensad[ao]\s*:/i.test(prev)) {
      problemas.push('risco baixo: nomeie o revisor preventivo ou escreva "dispensada: <motivo>"');
    }
  }

  // Decisões humanas consolidadas ANTES de implementar: nada pendente.
  // "Nenhuma (decisão) pendente" não conta; qualquer outra linha com pendente, a definir, em aberto ou aguardando conta (S8).
  const pendentes = String(s.decisoes || '').split('\n')
    .filter((l) => /\b(?:pendentes?|a definir|em aberto|aguardando|aguarda)\b/i.test(l) && !/^\W*nenhum[a]?\b/i.test(l.trim()));
  if (pendentes.length > 0) problemas.push('há decisão humana pendente na seção 5: consolide e peça ao Victor antes de implementar');

  const itens = [...String(s.criterios || '').matchAll(/^\s*[-*] \[( |x|X)\](.*)$/gm)];
  if (itens.length === 0) problemas.push('critérios de aceitação sem itens verificáveis ("- [ ] ...")');
  if (itens.some((m) => m[2].trim().length === 0)) problemas.push('critério de aceitação vazio ("- [ ]" sem texto)');

  if (conferirMel) problemas.push(...conferirMelhorias(texto, { fase, indice: indiceMelhorias || c.melhorias() }));

  if (fase === 'conclusao') {
    const abertos = itens.filter((m) => m[1] === ' ').length;
    if (abertos > 0) problemas.push(`${abertos} critério(s) de aceitação ainda não marcados como cumpridos`);
    const registros = [...String(s.evidencias || '').matchAll(/docs\/desenvolvimento\/revisoes\/[\w.-]+\.md/g)].map((m) => m[0]);
    if (revisores.length > 0) {
      // O registro precisa ser deste marco: criado ou alterado na própria branch (A4), não um registro antigo.
      // MEL-067: numa pilha, o registro da branch de baixo também aparece no diff; só conta o que cita este marco.
      const existentes = registros.filter(existe).filter((r) => !alteradosNaBranch || alteradosNaBranch.includes(r))
        .filter((r) => !marco || ler(r).includes(marco));
      if (existentes.length === 0) {
        problemas.push(`evidências sem registro de revisão deste marco em docs/desenvolvimento/revisoes/, alterado na branch${marco ? ` e citando "${marco}"` : ''} (revisores obrigatórios: ${revisores.join(', ')})`);
      } else {
        const conteudo = existentes.map(ler).join('\n');
        for (const r of revisores) if (!conteudo.includes(r)) problemas.push(`registro de revisão não menciona o revisor obrigatório ${r}`);
      }
    }
  }
  return problemas;
}

/** Situação da branch atual para uma fase. */
function situacao({ fase, base, arquivos, alvo = null } = {}) {
  const branch = branchAtual();
  // Base da comparação (MEL-067): a explícita (CI: destino do PR) ou a validada da branch; na dúvida, a master.
  const validada = base ? { base, empilhada: false, motivo: `base do PR: ${base}` } : baseDaBranch(branch, { alvo });
  const lista = arquivos || alterados(base || (validada.base ? `refs/heads/${validada.base}` : refMaster()));
  const infoBase = { base: validada.base || base || refMaster(), empilhada: validada.empilhada, motivoBase: validada.motivo };
  if (!exigePlano(lista)) return { branch, exige: false, problemas: [], plano: null, ...infoBase };
  if (branch === 'master' || branch === 'main') {
    return { branch, exige: true, plano: null, problemas: ['código da aplicação muda só em branch de marco (feat/..., fix/...), nunca direto na master'] };
  }
  if (branch === 'HEAD') {
    return { branch, exige: true, plano: null, problemas: ['HEAD destacado (rebase, bisect): volte para a branch do marco antes de editar src/'] };
  }
  const arquivo = arquivoDoPlano(branch);
  const rel = path.relative(c.RAIZ, arquivo).split(path.sep).join('/');
  const texto = fs.existsSync(arquivo) ? c.ler(arquivo) : null;
  const problemas = validarPlano(texto, {
    fase, revisores: fase === 'conclusao' ? revisoresObrigatorios(lista) : [], minimo: riscoMinimo(lista), alteradosNaBranch: lista,
    marco: path.basename(arquivo, '.md'),
  });
  if (!/^(?:feat|fix)\//.test(branch)) problemas.unshift(`branch de marco começa com feat/ ou fix/ (atual: ${branch})`);
  // Coerência com o destino do PR: o plano que declara uma base não pode ir para uma terceira branch.
  const declarada = baseDoPlano(texto);
  const destino = (base || alvo || '').replace(/^(?:refs\/heads\/|origin\/)/, '');
  if (declarada && destino && destino !== declarada && !/^(?:master|main)$/.test(destino)) {
    problemas.push(`o plano declara "Base: ${declarada}", mas a comparação é com "${destino}": ajuste o destino do PR ou o plano`);
  }
  return { branch, exige: true, plano: rel, problemas, risco: texto ? risco(texto) : null, melhorias: texto ? melhoriasDoPlano(texto) : [], ...infoBase };
}

/**
 * Ciclo do marco na memória e nas tarefas do Ruflo (mecanismos nativos da 3.80.6): ao ficar pronto para implementar,
 * cria a tarefa e grava "planejado"; ao ficar pronto para o PR, grava "concluido". Só grava em transição (estado local).
 */
function registrarNoRuflo(sit, fase) {
  if (!sit.exige || sit.problemas.length > 0 || !sit.plano) return null;
  let estado = {};
  try { estado = JSON.parse(fs.readFileSync(ESTADO, 'utf8')); } catch { /* primeiro uso */ }
  const chave = sit.branch;
  const status = fase === 'conclusao' ? 'concluido' : 'planejado';
  const ja = estado[chave];
  if (ja && ja.memoria && (ja.status === status || (ja.status === 'concluido' && status === 'planejado'))) return ja;
  const valor = c.seguro(`${status}; plano ${sit.plano}; risco ${sit.risco}; ${new Date().toISOString()}`, 300);
  // Tempos curtos: o registro roda dentro do hook (limite de 60 s) e é só registro; falha não bloqueia (S9).
  const mem = c.ruflo(['memory', 'store', '-n', 'marcos', '-k', c.seguro(chave, 120), '--value', valor, '--tags', 'marco,' + status, '--provenance', 'system_observation'], 20000);
  let tarefa = estado[chave] && estado[chave].tarefa;
  if (status === 'planejado' && !tarefa) {
    const t = c.ruflo(['task', 'create', '-t', 'implementation', '-d', c.seguro(`Marco ${chave}: plano ${sit.plano}`, 200), '--format', 'json'], 20000);
    const j = c.jsonDaSaida(t.saida);
    tarefa = (j && (j.id || j.taskId || (j.task && j.task.id))) || (t.ok ? 'criada' : null);
  }
  // Falha do Ruflo não grava o estado como feito: a próxima transição tenta de novo (A6).
  estado[chave] = { status, tarefa, memoria: mem.ok, em: new Date().toISOString() };
  if (mem.ok) {
    fs.mkdirSync(c.DADOS, { recursive: true });
    fs.writeFileSync(ESTADO, JSON.stringify(estado, null, 2));
  }
  c.registrar({ acao: 'marco', branch: chave, status, memoria: mem.ok, tarefa: Boolean(tarefa) });
  return estado[chave];
}

/**
 * Registro no Ruflo fora do caminho do hook (A6): processo destacado, sem esperar. O hook decide só com o Git.
 */
function registrarEmSegundoPlano(fase, arquivo) {
  if (process.env.PORTAO_SEM_REGISTRO === '1') return; // a prova registra em primeiro plano para conferir
  try {
    const filho = spawn(process.execPath, [__filename, '--registrar', fase, ...(arquivo ? ['--arquivo', arquivo] : [])], { cwd: c.RAIZ, detached: true, stdio: 'ignore', windowsHide: true });
    filho.unref();
  } catch { /* registro é complemento; nunca bloqueia */ }
}

function formatar(sit, fase) {
  if (!sit.exige) return 'governança: sem mudança de código da aplicação; plano de marco não exigido.';
  if (sit.problemas.length === 0) return `governança: plano ${sit.plano} OK para a fase "${fase}".`;
  return [`governança: plano ${sit.plano || '(nenhum)'} NÃO atende à fase "${fase}":`, ...sit.problemas.map((p) => '- ' + p),
    'Modelo: docs/desenvolvimento/marcos/MODELO.md. Regras: docs/governanca-orquestracao.md.'].join('\n');
}

function main() {
  const r = process.argv.indexOf('--registrar');
  if (r >= 0) {
    const faseR = process.argv[r + 1] === 'conclusao' ? 'conclusao' : 'implementacao';
    const a = process.argv.indexOf('--arquivo');
    const extra = a >= 0 ? [process.argv[a + 1]] : [];
    registrarNoRuflo(situacao({ fase: faseR, arquivos: [...alterados(), ...extra] }), faseR);
    return 0;
  }
  const ci = process.argv.includes('--ci');
  const i = process.argv.indexOf('--fase');
  // PR em rascunho (A9): no CI, só a fase de implementação; o PR pronto para revisão exige a conclusão.
  const fase = i >= 0 ? process.argv[i + 1] : (ci && process.env.PR_RASCUNHO !== 'true' ? 'conclusao' : 'implementacao');
  const base = ci && process.env.GITHUB_BASE_REF ? 'origin/' + process.env.GITHUB_BASE_REF : undefined;
  let arquivos;
  try {
    // No CI, a evidência local dos testes não existe: os testes rodam no próprio CI. Erro do git falha o passo (S4).
    arquivos = ci ? gitObrigatorio(['diff', '--name-only', `${base || 'origin/master'}...HEAD`]).split('\n').filter(Boolean) : undefined;
  } catch (e) {
    console.log('governança: ' + e.message);
    return 1;
  }
  const sit = situacao({ fase, base, arquivos });
  if (!ci) registrarNoRuflo(sit, fase);
  // Plano reaproveitado (S5): no CI, o plano do marco precisa ser criado ou atualizado no próprio PR; um plano já
  // concluído de outra branch com o mesmo nome não serve.
  if (ci && sit.exige && sit.plano && !arquivos.includes(sit.plano)) sit.problemas.push(`o plano ${sit.plano} não foi criado nem atualizado neste PR`);
  console.log(formatar(sit, fase));
  return sit.problemas.length === 0 ? 0 : 1;
}

if (require.main === module) process.exitCode = main();
module.exports = {
  SECOES, arquivoDoPlano, exigePlano, revisoresObrigatorios, riscoMinimo, validarPlano, situacao, formatar, registrarNoRuflo,
  registrarEmSegundoPlano, secoes, risco, branchAtual, alterados, conferirMelhorias, melhoriasDoPlano,
  validarBase, baseDaBranch, baseDoPlano,
};
