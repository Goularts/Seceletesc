'use strict';
// Ferramenta local do Laboratório de Atendimento Seceletesc (F5). Delegação D-LAB-1 (decisão 55): prepara o banco
// exclusivo do laboratório, cria empresas, usuários, contas, credenciais e números FICTÍCIOS e liga o envio só no
// servidor do laboratório (transporte sem rede). Antes de cada operação sensível, confere todas as condições da
// delegação (condicoes.cjs) e para na primeira que falhar. Nenhum identificador vem de argumento.
//
// Uso (CMD ou PowerShell):
//   node ferramentas\laboratorio\laboratorio.cjs preparar    banco, migrações, empresas, números e chaves (idempotente)
//   node ferramentas\laboratorio\laboratorio.cjs iniciar     sobe o servidor do laboratório e a interface em https://127.0.0.1:7443
//   node ferramentas\laboratorio\laboratorio.cjs recriar     apaga e recria SÓ o banco do laboratório registrado
//   node ferramentas\laboratorio\laboratorio.cjs situacao    mostra a instância registrada e as condições
//   node ferramentas\laboratorio\laboratorio.cjs motor laboratorio | motor ollama:qwen3:8b | motor ollama:deepseek-r1:8b
//                                                             escolhe o motor do próximo "iniciar" (decisão 67)
// Tudo o que é gerado fica em .local\laboratorio\ (fora do Git). Chaves de usuário: .local\laboratorio\usuarios.json.
// Com o motor Ollama, o "iniciar" sobe o Ollama portátil de .local\ia (só em 127.0.0.1), aquece o modelo e o encerra
// junto com o servidor. Ver docs\laboratorio\MOTOR-IA.md.

process.noDeprecation = true;
const { spawn, spawnSync } = require('node:child_process');
const crypto = require('node:crypto');
const fs = require('node:fs');
const https = require('node:https');
const path = require('node:path');
const cond = require('./condicoes.cjs');

const RAIZ = path.resolve(__dirname, '..', '..');
const PASTA = path.join(RAIZ, '.local', 'laboratorio');
const SENHA = process.env.SECELETESC_DB_SENHA_LOCAL || 'somente-dev-local'; // padrão do docker-compose (só local)
const PORTA_LAB = 7443;
const URL_LAB = `https://127.0.0.1:${PORTA_LAB}`;
const IA = path.join(RAIZ, '.local', 'ia');
const arq = (nome) => path.join(PASTA, nome);
const ler = (nome) => (fs.existsSync(arq(nome)) ? JSON.parse(fs.readFileSync(arq(nome), 'utf8')) : null);
const gravar = (nome, obj) => fs.writeFileSync(arq(nome), JSON.stringify(obj, null, 2));
const hex = (n) => crypto.randomBytes(n).toString('hex');

function rodar(cmd, args, { env = {}, permitirFalha = false } = {}) {
  const r = spawnSync(cmd, args, { cwd: RAIZ, encoding: 'utf8', env: { ...process.env, ...env }, shell: false });
  if (r.status !== 0 && !permitirFalha) throw new Error(`${cmd} ${args[0]} ${args[1] || ''} falhou:\n${((r.stdout || '') + (r.stderr || '')).slice(0, 2000)}`);
  return { ok: r.status === 0, saida: (r.stdout || '').trim() };
}

// ---------------------------------------------------------------- observação da instância real
function observarInstancia() {
  const conteiner = rodar('docker', ['compose', 'ps', '-q', 'postgres']).saida.split(/\s+/)[0] || '';
  const porta = rodar('docker', ['compose', 'port', 'postgres', '5432']).saida.split(/\s+/)[0] || '';
  const m = /^(.+):(\d+)$/.exec(porta);
  return { conteiner, host: m ? m[1] : '', porta: m ? Number(m[2]) : 0 };
}

function psql(banco, sql, permitirFalha = false) {
  return rodar('docker', ['compose', 'exec', '-T', 'postgres', 'psql', '-U', 'admin_local', '-d', banco, '-v', 'ON_ERROR_STOP=1', '-tAc', sql], { permitirFalha });
}

function observarBanco() {
  const existe = psql('postgres', `select 1 from pg_database where datname = '${cond.BANCO}'`).saida === '1';
  if (!existe) return { existe: false };
  const ambiente = psql(cond.BANCO, "select coalesce(current_setting('app.ambiente', true), '')").saida;
  const marcador = psql(cond.BANCO, 'select string_agg(instancia::text, \',\') from laboratorio.marcador', true);
  return { existe, ambiente, marcador: marcador.ok ? marcador.saida : '' };
}

/** Todas as condições da D-LAB-1, antes de cada operação sensível; registra o uso da delegação. */
function antesDe(operacao) {
  const registrada = ler('instancia.json');
  cond.conferirInstancia(registrada, observarInstancia());
  cond.conferirMarcador(registrada, observarBanco());
  fs.appendFileSync(arq('delegacao.log'), JSON.stringify({ em: new Date().toISOString(), delegacao: 'D-LAB-1', operacao }) + '\n');
  return registrada;
}

// ---------------------------------------------------------------- banco do laboratório
const conexao = (usuario, reg) => `Host=${cond.HOST};Port=${reg.porta};Database=${cond.BANCO};Username=${usuario};Password=${SENHA}`;

const ESQUEMA_LAB = (marcador) => `
create schema if not exists laboratorio;
create table if not exists laboratorio.marcador (instancia uuid primary key, criado_em timestamptz not null default now());
delete from laboratorio.marcador;
insert into laboratorio.marcador (instancia) values ('${marcador}');
-- Funções de conferência do laboratório (só neste banco, donas do superusuário local do contêiner): leem por cima do
-- RLS apenas identificadores fictícios, para o servidor comprovar o prefixo lab- e emitir status depois do commit.
create or replace function laboratorio.conferencia() returns table (identificadores_fora int)
language sql stable security definer set search_path = public, pg_temp as $$
  select count(*)::int from (select waba_id as id from contas_whatsapp union all select phone_number_id from tenant_numeros_whatsapp) x
  where id !~ '^lab-[a-f0-9]{4,32}$'
$$;
create or replace function laboratorio.numeros() returns table (numero text, tenant_id uuid, waba_id text, operacional boolean)
language sql stable security definer set search_path = public, pg_temp as $$
  select n.phone_number_id, n.tenant_id, coalesce(n.waba_id, ''), (n.operacao_autorizada_em is not null and n.envio_habilitado)
  from tenant_numeros_whatsapp n where n.phone_number_id ~ '^lab-[a-f0-9]{4,32}$'
$$;
create or replace function laboratorio.envio_registrado(p_wamid text) returns boolean
language sql stable security definer set search_path = public, pg_temp as $$
  select exists (select 1 from outbox where wamid = p_wamid)
$$;
revoke all on all functions in schema laboratorio from public;
grant usage on schema laboratorio to seceletesc_worker, seceletesc_app, seceletesc_supervisao;
grant select on laboratorio.marcador to seceletesc_worker, seceletesc_app, seceletesc_supervisao;
grant execute on all functions in schema laboratorio to seceletesc_worker;
`;

function criarBanco(reg) {
  psql('postgres', `create database ${cond.BANCO}`);
  rodar('docker', ['compose', 'exec', '-T', 'postgres', 'psql', '-U', 'admin_local', '-d', cond.BANCO, '-v', 'ON_ERROR_STOP=1', '-f', '/docker-entrypoint-initdb.d/01-papeis.sql']);
  psql('postgres', `alter database ${cond.BANCO} set app.ambiente = 'laboratorio'`);
  psql(cond.BANCO, 'create schema if not exists laboratorio; create table if not exists laboratorio.marcador (instancia uuid primary key, criado_em timestamptz not null default now());'
    + ` insert into laboratorio.marcador (instancia) values ('${reg.marcador}')`);
}

const API_DLL = path.join(RAIZ, 'src', 'Seceletesc.Api', 'bin', 'Debug', 'net10.0', 'Seceletesc.Api.dll');
const LAB_DLL = path.join(RAIZ, 'src', 'Seceletesc.Laboratorio', 'bin', 'Debug', 'net10.0', 'Seceletesc.Laboratorio.dll');

/** Comando de operador existente, sempre precedido da conferência das condições. */
function operador(reg, operacao, ...args) {
  antesDe(operacao);
  for (const a of args) if (/^lab-/.test(a)) cond.conferirIdentificador(a);
  const cfg = ler('configuracao.json');
  return rodar('dotnet', [API_DLL, ...args], {
    env: { SECELETESC_CONEXAO_DONO: conexao('seceletesc_dono', reg), WhatsApp__ChaveCredenciais: cfg.WhatsApp.ChaveCredenciais, DOTNET_ENVIRONMENT: 'Laboratorio' },
  }).saida;
}

// ---------------------------------------------------------------- dados fictícios
const EMPRESAS = [
  {
    nome: 'Clínica Aurora (fictícia)', numeros: 2,
    politica: { assuntosAutonomos: ['horario', 'endereco', 'agendamento', 'convenios'], textoAvisoTransferencia: 'Vou encaminhar sua mensagem para nossa equipe.' },
    conhecimento: [
      ['horario', 'A Clínica Aurora atende de segunda a sexta, das 8h às 18h, e aos sábados, das 8h às 12h.'],
      ['endereco', 'A Clínica Aurora fica na Rua das Acácias, 120, Centro, Cidade Fictícia.'],
      ['agendamento', 'Para agendar uma consulta, informe o seu nome e a especialidade desejada; a equipe confirma o horário disponível.'],
      ['convenios', 'A Clínica Aurora aceita os convênios Saúde Exemplo e Vida Modelo.'],
    ],
  },
  {
    nome: 'Oficina Boreal (fictícia)', numeros: 1,
    politica: { assuntosAutonomos: ['horario', 'servicos'], textoAvisoTransferencia: 'Vou passar sua mensagem para a equipe da oficina.' },
    conhecimento: [
      ['horario', 'A Oficina Boreal funciona de segunda a sábado, das 7h30 às 17h30.'],
      ['servicos', 'A Oficina Boreal faz revisão, troca de óleo, freios e alinhamento.'],
    ],
  },
];
const PAPEIS = [['Administrador', 'Administrador'], ['Supervisor', 'Supervisor'], ['Atendente 1', 'Atendente'], ['Atendente 2', 'Atendente'],
  ['Semente — sugestão (fictício)', 'Supervisor'], ['Semente — aprovação (fictício)', 'Administrador']];

function prepararDados(reg) {
  if (ler('dados.json')) return ler('dados.json');
  const dados = { empresas: [] };
  const usuarios = [];
  const OP = ['--operador', 'Ferramenta do laboratório (D-LAB-1)'];
  for (const e of EMPRESAS) {
    const tenant = operador(reg, 'criar empresa fictícia', 'criar-tenant', '--nome', e.nome).split('\n').pop().trim();
    const empresa = { tenant, nome: e.nome, numeros: [], waba: 'lab-' + hex(6), usuarios: [] };
    for (const [nome, papel] of PAPEIS) {
      const saida = operador(reg, 'criar usuário fictício', 'criar-supervisor', '--tenant', tenant, '--nome', `${nome} — ${e.nome}`, '--papel', papel);
      const id = /usuario:\s+(\S+)/.exec(saida)[1];
      const chave = /chave:\s+(\S+)/.exec(saida)[1];
      empresa.usuarios.push({ id, nome, papel, semente: nome.startsWith('Semente') });
      usuarios.push({ empresa: e.nome, tenant, id, nome, papel, semente: nome.startsWith('Semente'), chave });
    }
    operador(reg, 'conectar conta fictícia', 'conectar-conta', '--tenant', tenant, '--waba', cond.conferirIdentificador(empresa.waba), ...OP);
    const token = cond.conferirCredencialFicticia('lab-token-ficticio-' + hex(16));
    const arquivoToken = arq('token-temporario.txt');
    fs.writeFileSync(arquivoToken, token);
    try {
      operador(reg, 'registrar credencial fictícia', 'registrar-credencial', '--tenant', tenant, '--waba', empresa.waba, '--arquivo', arquivoToken, ...OP);
    } finally {
      fs.rmSync(arquivoToken, { force: true });
    }
    for (let i = 0; i < e.numeros; i++) {
      const numero = cond.conferirIdentificador('lab-' + hex(6));
      operador(reg, 'registrar número fictício', 'registrar-numero', '--tenant', tenant, '--phone-number-id', numero, '--waba', empresa.waba, ...OP);
      operador(reg, 'autorizar número fictício', 'autorizar-operacao', '--tenant', tenant, '--phone-number-id', numero, ...OP, '--motivo', 'laboratório (D-LAB-1)');
      operador(reg, 'habilitar envio de número fictício', 'habilitar-envio', '--tenant', tenant, '--phone-number-id', numero, ...OP, '--motivo', 'laboratório (D-LAB-1)');
      empresa.numeros.push(numero);
    }
    dados.empresas.push(empresa);
  }
  gravar('usuarios.json', usuarios);
  gravar('dados.json', dados);
  return dados;
}

function prepararConfiguracao(reg) {
  const chaves = path.join(PASTA, 'chaves');
  if (!fs.existsSync(path.join(chaves, 'dados-protegidos-publica.pem'))) rodar('dotnet', [API_DLL, 'gerar-chaves', '--pasta', chaves]);
  if (!fs.existsSync(path.join(chaves, 'chave-credenciais-whatsapp.txt'))) rodar('dotnet', [API_DLL, 'gerar-chave-credenciais', '--pasta', chaves]);
  const atual = ler('configuracao.json');
  const cfg = {
    Urls: URL_LAB,
    AllowedHosts: '127.0.0.1;localhost',
    ConnectionStrings: { Supervisao: conexao('supervisao_local', reg), App: conexao('app_local', reg), Worker: conexao('worker_local', reg) },
    WhatsApp: {
      EnvioHabilitado: true, // só neste servidor, com transporte sem rede (D-LAB-1)
      ProcessamentoHabilitado: true,
      AppSecret: atual?.WhatsApp?.AppSecret || 'lab-' + hex(24),
      TokenVerificacao: 'lab-verificacao-' + hex(8),
      ChaveCredenciais: fs.readFileSync(path.join(chaves, 'chave-credenciais-whatsapp.txt'), 'utf8').trim(),
    },
    DadosProtegidos: { ChavePublicaPem: fs.readFileSync(path.join(chaves, 'dados-protegidos-publica.pem'), 'utf8') },
    Motor: motorEscolhido(),
    Logging: { LogLevel: { Default: 'Warning', 'Microsoft.Hosting.Lifetime': 'Information' } },
  };
  cond.conferirConfiguracao(cfg, reg);
  gravar('configuracao.json', cfg);
}

function preparar() {
  fs.mkdirSync(PASTA, { recursive: true });
  rodar('docker', ['compose', 'up', '-d', '--wait']);
  let reg = ler('instancia.json');
  const banco = observarBanco();
  if (!reg) {
    cond.exigir(!banco.existe, `o banco ${cond.BANCO} já existe sem instância registrada pela ferramenta: nada foi feito (apague-o à mão se for seu)`);
    const obs = observarInstancia();
    cond.exigir(obs.host === cond.HOST && obs.conteiner, 'banco local não publicado em 127.0.0.1');
    reg = { marcador: crypto.randomUUID(), host: obs.host, porta: obs.porta, banco: cond.BANCO, conteiner: obs.conteiner, registradaEm: new Date().toISOString() };
    gravar('instancia.json', reg);
    criarBanco(reg);
  } else if (!banco.existe) {
    cond.conferirInstancia(reg, observarInstancia());
    criarBanco(reg);
  }

  antesDe('preparar o banco do laboratório');
  console.log('- banco do laboratório registrado e conferido (marcador, contêiner, porta)');
  rodar('dotnet', ['build', 'src/Seceletesc.Laboratorio', '-v', 'q', '-nologo']);
  antesDe('aplicar migrações no banco do laboratório');
  rodar('dotnet', [API_DLL, 'migrar'], { env: { SECELETESC_CONEXAO_DONO: conexao('seceletesc_dono', reg) } });
  antesDe('funções de conferência do laboratório');
  psql(cond.BANCO, ESQUEMA_LAB(reg.marcador));
  console.log('- migrações e funções de conferência aplicadas');
  prepararConfiguracao(reg);
  const dados = prepararDados(reg);
  console.log(`- ${dados.empresas.length} empresas fictícias, ${dados.empresas.reduce((s, e) => s + e.numeros.length, 0)} números lab- com envio só no laboratório`);
  console.log(`- chaves dos usuários fictícios: ${arq('usuarios.json')}`);
  console.log('Pronto. Próximo passo: node ferramentas\\laboratorio\\laboratorio.cjs iniciar');
}

function recriar() {
  const reg = antesDe('recriar o banco do laboratório');
  psql('postgres', `drop database ${cond.BANCO} with (force)`);
  for (const nome of ['dados.json', 'usuarios.json', 'caixas.json', 'semente.json']) fs.rmSync(arq(nome), { force: true });
  fs.rmSync(arq('execucoes'), { recursive: true, force: true });
  gravar('instancia.json', { ...reg, marcador: crypto.randomUUID(), registradaEm: new Date().toISOString() });
  preparar();
}

// ---------------------------------------------------------------- servidor e semente de conhecimento
function chamar(metodo, rota, { chave, corpo } = {}) {
  return new Promise((ok, erro) => {
    const dados = corpo === undefined ? undefined : JSON.stringify(corpo);
    const req = https.request(URL_LAB + rota, {
      method: metodo, rejectUnauthorized: false, // só 127.0.0.1, certificado de desenvolvimento local
      headers: { 'Content-Type': 'application/json', ...(chave ? { Authorization: 'Bearer ' + chave } : {}) },
    }, (res) => {
      let t = '';
      res.on('data', (d) => { t += d; });
      res.on('end', () => { let json = null; try { json = JSON.parse(t); } catch { /* sem JSON */ } ok({ status: res.statusCode, json }); });
    });
    req.on('error', erro);
    if (dados) req.write(dados);
    req.end();
  });
}

/** Conhecimento de semente (decisão 56): sugestão e aprovação pela API, por usuários fictícios marcados como semente. */
async function semear() {
  if (ler('semente.json')) return;
  const usuarios = ler('usuarios.json');
  const registro = [];
  for (const e of EMPRESAS) {
    const doTenant = usuarios.filter((u) => u.empresa === e.nome);
    const admin = doTenant.find((u) => u.papel === 'Administrador' && !u.semente);
    const sugere = doTenant.find((u) => u.semente && u.papel === 'Supervisor');
    const aprova = doTenant.find((u) => u.semente && u.papel === 'Administrador');
    const pol = await chamar('PUT', '/supervisao/politica', { chave: admin.chave, corpo: { versaoEsperada: 0, conteudo: e.politica } });
    for (const [assunto, conteudo] of e.conhecimento) {
      const s = await chamar('POST', '/supervisao/conhecimento', { chave: sugere.chave, corpo: { assunto, conteudo } });
      const a = s.json?.id ? await chamar('POST', `/supervisao/conhecimento/${s.json.id}/aprovar`, { chave: aprova.chave, corpo: { versaoProposta: 1, permissoes: { classificacoes: ['Publico'], escopoTipo: 'Empresa' } } }) : { status: 0 };
      registro.push({ empresa: e.nome, assunto, item: s.json?.id, sugeridoPor: sugere.id, aprovadoPor: aprova.id, sugestao: s.status, aprovacao: a.status, politica: pol.status });
    }
  }
  gravar('semente.json', { origem: 'semente do laboratório (decisão 56)', em: new Date().toISOString(), itens: registro });
  console.log(`- conhecimento de semente: ${registro.filter((r) => r.aprovacao === 200).length}/${registro.length} aprovados pela API (usuários de semente)`);
}

/** Data da alteração mais recente entre os arquivos (recursivo), ignorando pastas geradas. */
function maisRecente(caminhos) {
  let maior = 0;
  const visitar = (p) => {
    if (!fs.existsSync(p)) return;
    const st = fs.statSync(p);
    if (st.isDirectory()) {
      for (const n of fs.readdirSync(p)) if (n !== 'node_modules' && n !== 'dist') visitar(path.join(p, n));
    } else if (st.mtimeMs > maior) maior = st.mtimeMs;
  };
  caminhos.forEach(visitar);
  return maior;
}

/**
 * Compila a interface quando não existe ou está mais velha que o código (QA, 2026-12-10: a compilação de 03/12 era
 * reaproveitada). Falha na compilação para a ferramenta: o servidor nunca sobe com uma interface desatualizada.
 */
function construirInterface() {
  const web = path.join(RAIZ, 'src', 'Seceletesc.Web');
  if (!fs.existsSync(path.join(web, 'package.json'))) return;
  const indice = path.join(web, 'dist', 'index.html');
  const fontes = ['src', 'public', 'index.html', 'package.json', 'package-lock.json', 'tsconfig.json', 'tsconfig.app.json', 'vite.config.ts']
    .map((n) => path.join(web, n));
  const compilada = fs.existsSync(indice) ? fs.statSync(indice).mtimeMs : 0;
  if (compilada > 0 && compilada >= maisRecente(fontes)) {
    console.log('- interface já compilada e em dia com o código');
    return;
  }
  console.log(compilada > 0 ? '- interface desatualizada: compilando de novo' : '- interface ainda não compilada: compilando');
  const npm = process.platform === 'win32' ? 'npm.cmd' : 'npm';
  const opcoes = { cwd: web, encoding: 'utf8', shell: process.platform === 'win32', stdio: 'inherit' };
  const dependencias = path.join(web, 'node_modules', '.package-lock.json');
  const precisaInstalar = !fs.existsSync(dependencias)
    || fs.statSync(path.join(web, 'package-lock.json')).mtimeMs > fs.statSync(dependencias).mtimeMs;
  const passos = [...(precisaInstalar ? [['ci', '--ignore-scripts', '--no-audit', '--no-fund']] : []), ['run', 'build']];
  for (const args of passos) {
    const r = spawnSync(npm, args, opcoes);
    cond.exigir(r.status === 0, `a interface não compilou (npm ${args.join(' ')}); corrija o erro acima. O laboratório não sobe com interface desatualizada`);
  }
  cond.exigir(fs.existsSync(indice) && fs.statSync(indice).mtimeMs >= maisRecente(fontes), 'a compilação terminou, mas a interface continua mais velha que o código');
}

// ---------------------------------------------------------------- motor (decisão 67)

/** Seção Motor da configuração, conforme a escolha gravada pelo comando "motor" (padrão: o simulado). */
function motorEscolhido() {
  const escolha = ler('motor.json');
  const motor = escolha && escolha.Provedor === 'ollama'
    ? { Provedor: 'ollama', Ollama: { Endereco: cond.OLLAMA.endereco, Modelo: escolha.Modelo } }
    : { Provedor: 'laboratorio' };
  cond.conferirMotor(motor);
  return motor;
}

function motor() {
  const valor = String(process.argv[3] || '');
  const modelo = valor.startsWith('ollama:') ? valor.slice('ollama:'.length) : null;
  cond.exigir(valor === 'laboratorio' || (modelo && Object.prototype.hasOwnProperty.call(cond.OLLAMA.modelos, modelo)),
    `motor desconhecido; use laboratorio ou ollama:<modelo> (${Object.keys(cond.OLLAMA.modelos).join(', ')})`);
  fs.mkdirSync(PASTA, { recursive: true });
  gravar('motor.json', modelo ? { Provedor: 'ollama', Modelo: modelo } : { Provedor: 'laboratorio' });
  console.log(`Motor do próximo "iniciar": ${modelo ? 'Ollama local, modelo ' + modelo : 'simulado (determinístico)'}.`);
}

/** Chamada ao Ollama local (só 127.0.0.1, sem proxy). */
function ollama(metodo, rota, corpo, limiteMs = 5000) {
  const http = require('node:http');
  return new Promise((resolve, reject) => {
    const dados = corpo ? JSON.stringify(corpo) : null;
    const req = http.request({ host: '127.0.0.1', port: 11434, path: rota, method: metodo, timeout: limiteMs, agent: false,
      headers: dados ? { 'content-type': 'application/json', 'content-length': Buffer.byteLength(dados) } : {} }, (res) => {
      let texto = '';
      res.setEncoding('utf8');
      res.on('data', (c) => { if (texto.length < 1024 * 1024) texto += c; });
      res.on('end', () => resolve({ status: res.statusCode, texto }));
    });
    req.on('timeout', () => req.destroy(new Error('tempo esgotado')));
    req.on('error', reject);
    if (dados) req.write(dados);
    req.end();
  });
}

/**
 * Sobe o Ollama portátil do projeto com ambiente limpo, só em loopback, confere o binário e o modelo e o aquece.
 * Devolve o processo, que só esta ferramenta encerra. Qualquer falha encerra o que foi iniciado e para.
 */
async function iniciarOllama(modelo) {
  const exe = path.join(IA, 'ollama', 'ollama.exe');
  cond.exigir(fs.existsSync(exe), 'Ollama portátil não encontrado em .local\\ia\\ollama (ver docs\\laboratorio\\MOTOR-IA.md)');
  const hash = crypto.createHash('sha256').update(fs.readFileSync(exe)).digest('hex');
  cond.exigir(hash === cond.OLLAMA.sha256, 'ollama.exe com hash diferente do versionado; nada foi iniciado');
  let ocupada = false;
  try { ocupada = (await ollama('GET', '/api/version')).status > 0; } catch { /* porta livre */ }
  cond.exigir(!ocupada, 'a porta 11434 já está em uso (outro Ollama?); encerre-o antes de iniciar o laboratório com o motor real');

  // Ambiente limpo: só o necessário ao Windows e à GPU, mais as variáveis do Ollama; nada de proxy, origens ou nuvem.
  const herdar = new Set(['SYSTEMROOT', 'WINDIR', 'PATH', 'TEMP', 'TMP', 'USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'HOMEDRIVE', 'HOMEPATH',
    'NUMBER_OF_PROCESSORS', 'PROCESSOR_ARCHITECTURE', 'CUDA_VISIBLE_DEVICES']);
  const env = Object.fromEntries(Object.entries(process.env).filter(([n]) => herdar.has(n.toUpperCase())));
  Object.assign(env, {
    OLLAMA_HOST: '127.0.0.1:11434', OLLAMA_MODELS: path.join(IA, 'modelos'), OLLAMA_NUM_PARALLEL: '1', OLLAMA_MAX_LOADED_MODELS: '1',
    OLLAMA_NO_CLOUD: '1', OLLAMA_DEBUG: '0', OLLAMA_KEEP_ALIVE: '30m',
  });
  const proc = spawn(exe, ['serve'], { cwd: IA, shell: false, env, stdio: 'ignore', windowsHide: true });
  try {
    let versao = null;
    for (let i = 0; i < 30 && !versao; i++) {
      try { const r = await ollama('GET', '/api/version'); if (r.status === 200) versao = JSON.parse(r.texto).version; } catch { /* subindo */ }
      if (!versao) await new Promise((r) => setTimeout(r, 1000));
    }
    cond.exigir(versao && proc.exitCode === null, 'o Ollama iniciado pela ferramenta não respondeu');
    const tags = JSON.parse((await ollama('GET', '/api/tags')).texto);
    const instalado = (tags.models || []).find((m) => m.name === modelo);
    cond.exigir(instalado, `modelo ${modelo} não está instalado em .local\\ia\\modelos (ver MOTOR-IA.md)`);
    cond.exigir(instalado.digest === cond.OLLAMA.modelos[modelo], `modelo ${modelo} instalado é diferente do aprovado (digest)`);
    console.log(`- Ollama ${versao} no ar em 127.0.0.1:11434; aquecendo ${modelo} (a primeira carga pode levar mais de 1 minuto)...`);
    const inicio = Date.now();
    const aquecimento = await ollama('POST', '/api/generate', { model: modelo, prompt: '', keep_alive: '30m' }, 240000);
    cond.exigir(aquecimento.status === 200, `o modelo ${modelo} não carregou (HTTP ${aquecimento.status})`);
    console.log(`- modelo carregado em ${Math.round((Date.now() - inicio) / 1000)} s; motor real disponível`);
    return proc;
  } catch (e) {
    encerrarArvore(proc);
    throw e;
  }
}

// Encerra o processo que esta ferramenta iniciou e os filhos dele (o runner do Ollama carrega o modelo num processo
// filho, que no Windows sobrevive a proc.kill()). Só o PID que a própria ferramenta criou (revisão final, seguranca 9).
function encerrarArvore(proc) {
  if (!proc || proc.exitCode !== null) return;
  if (process.platform === 'win32') {
    spawnSync('taskkill', ['/T', '/F', '/PID', String(proc.pid)], { stdio: 'ignore', windowsHide: true });
  } else {
    proc.kill();
  }
}

async function iniciar() {
  const reg = antesDe('ligar o envio no servidor do laboratório');
  const cfg = ler('configuracao.json');
  cond.exigir(cfg, 'configuração do laboratório ausente; rode "preparar" antes');
  cfg.Motor = motorEscolhido();
  cond.conferirConfiguracao(cfg, reg);
  gravar('configuracao.json', cfg);
  construirInterface();
  rodar('dotnet', ['build', 'src/Seceletesc.Laboratorio', '-v', 'q', '-nologo']);
  // Revisão final da F5 (segurança 13): as chaves dos usuários fictícios só vão para o processo que esta ferramenta
  // inicia. Se algo já responde na porta antes de subir, não é o nosso servidor: recusa.
  let ocupada = false;
  try { ocupada = (await chamar('GET', '/laboratorio/ambiente')).status > 0; } catch { /* porta livre */ }
  cond.exigir(!ocupada, `outro processo já escuta em ${URL_LAB}; encerre-o antes de iniciar o laboratório`);
  // Motor real: o Ollama sobe antes do servidor e cai junto com ele. Indisponível não troca de motor (decisão 67).
  const procOllama = cfg.Motor.Provedor === 'ollama' ? await iniciarOllama(cfg.Motor.Ollama.Modelo) : null;
  const encerrarOllama = () => encerrarArvore(procOllama);
  process.on('exit', encerrarOllama);
  process.on('SIGINT', () => { encerrarOllama(); });
  if (procOllama) procOllama.on('exit', (c) => console.log(`Ollama encerrado (código ${c}); o motor real fica indisponível e as mensagens vão para a supervisão.`));
  const servidor = spawn('dotnet', [LAB_DLL], {
    cwd: RAIZ, shell: false, stdio: ['ignore', 'inherit', 'inherit'],
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Laboratorio', DOTNET_ENVIRONMENT: 'Laboratorio' },
  });
  servidor.on('exit', (c) => { console.log(`Servidor do laboratório encerrado (código ${c}).`); encerrarOllama(); process.exit(c || 0); });
  for (let i = 0; i < 60; i++) {
    try { if ((await chamar('GET', '/laboratorio/ambiente')).status === 200) break; } catch { /* subindo */ }
    await new Promise((r) => setTimeout(r, 1000));
  }
  cond.exigir(servidor.exitCode === null && !servidor.killed, 'o servidor iniciado pela ferramenta não está no ar');
  antesDe('preparar o conhecimento de semente');
  await semear();
  console.log(`\nLaboratório: ${URL_LAB}  (entre com uma chave de ${arq('usuarios.json')})`);
  console.log('Ctrl+C encerra.');
}

function situacao() {
  const reg = ler('instancia.json');
  console.log('Instância registrada:', reg ? `${reg.host}:${reg.porta}/${reg.banco} (contêiner ${String(reg.conteiner).slice(0, 12)})` : 'nenhuma');
  try {
    antesDe('consultar situação');
    console.log('Condições da D-LAB-1: atendidas');
  } catch (e) {
    console.log('Condições da D-LAB-1: NÃO atendidas: ' + e.message);
  }
}

/**
 * Reconhecimento HUMANO de um contêiner recriado pelo Docker (mesmo volume, mesmo banco, mesmo marcador).
 * Não faz parte da D-LAB-1: exige um terminal interativo e a palavra "sim" digitada por uma pessoa. Sem terminal
 * (agente, script, redirecionamento), recusa. Confere tudo o mais antes de perguntar e registra o reconhecimento.
 */
async function reconhecer() {
  cond.exigir(process.stdin.isTTY && process.stdout.isTTY, 'reconhecer exige uma pessoa num terminal interativo (sem redirecionamento)');
  const registrada = ler('instancia.json');
  const observada = observarInstancia();
  cond.conferirReconhecimento(registrada, observada, observarBanco());
  console.log('O contêiner do banco foi recriado; banco, marca, marcador, porta e loopback conferem com a instância registrada.');
  console.log(`  contêiner registrado: ${String(registrada.conteiner).slice(0, 12)}`);
  console.log(`  contêiner atual:      ${observada.conteiner.slice(0, 12)}  (${observada.host}:${observada.porta}/${cond.BANCO})`);
  const readline = require('node:readline/promises');
  const rl = readline.createInterface({ input: process.stdin, output: process.stdout });
  const resposta = (await rl.question('Reconhecer o contêiner atual como a instância autorizada do laboratório? Digite "sim": ')).trim();
  rl.close();
  cond.exigir(resposta === 'sim', 'reconhecimento não confirmado; nada foi alterado');
  // Confere de novo depois da resposta (o estado pode ter mudado enquanto a pessoa lia).
  const agora = observarInstancia();
  cond.exigir(agora.conteiner === observada.conteiner, 'o contêiner mudou durante a confirmação; nada foi alterado');
  cond.conferirReconhecimento(registrada, agora, observarBanco());
  gravar('instancia.json', { ...registrada, conteiner: agora.conteiner, reconhecidaEm: new Date().toISOString() });
  fs.appendFileSync(arq('delegacao.log'), JSON.stringify({ em: new Date().toISOString(), operacao: 'reconhecimento humano do contêiner', anterior: registrada.conteiner, atual: agora.conteiner }) + '\n');
  antesDe('conferência depois do reconhecimento');
  console.log('Contêiner reconhecido. Próximo passo: node ferramentas\\laboratorio\\laboratorio.cjs iniciar');
}

const comandos = { preparar, recriar, iniciar, situacao, reconhecer, motor };
const nome = process.argv[2] || 'situacao';
if (!comandos[nome] || process.argv.length > (nome === 'motor' ? 4 : 3)) {
  console.error('Uso: node ferramentas\\laboratorio\\laboratorio.cjs preparar|iniciar|recriar|situacao|reconhecer|motor <laboratorio|ollama:modelo>');
  process.exitCode = 2;
} else {
  Promise.resolve().then(comandos[nome]).catch((e) => { console.error('\nLaboratório: ' + e.message); process.exitCode = 1; });
}
