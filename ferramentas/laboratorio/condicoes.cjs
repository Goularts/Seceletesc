'use strict';
// Condições da delegação D-LAB-1 (decisão 55; docs/governanca-orquestracao.md, seção 4). Conferidas pela ferramenta do
// laboratório ANTES DE CADA operação sensível (conectar conta, credencial, número, autorização, envio, recriar o banco).
// Qualquer condição ausente, inconsistente ou que não se consegue comprovar lança erro e nada é feito.
// Funções puras separadas das que consultam o Docker, para os testes positivos e negativos.

const BANCO = 'seceletesc_lab';
const HOST = '127.0.0.1';
const PREFIXO = /^lab-[a-f0-9]{4,32}$/;
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

class CondicaoNaoAtendida extends Error {}

function exigir(cond, mensagem) {
  if (!cond) throw new CondicaoNaoAtendida('D-LAB-1: ' + mensagem);
}

/** Identificador fictício gerado pela própria ferramenta (nunca vem de argumento). */
function conferirIdentificador(id) {
  exigir(typeof id === 'string' && PREFIXO.test(id), `identificador sem o prefixo lab- (${String(id).slice(0, 40)})`);
  return id;
}

/** Credencial fictícia gerada pela ferramenta: prefixo próprio, nunca um token da Meta. */
function conferirCredencialFicticia(token) {
  exigir(typeof token === 'string' && /^lab-token-ficticio-[a-f0-9]{32}$/.test(token), 'credencial não é a fictícia gerada pela ferramenta');
  return token;
}

/**
 * Instância registrada (instancia.json) e a instância real observada (Docker). Puras: recebem os dados.
 * @param {object} registrada conteúdo de instancia.json
 * @param {{conteiner: string, host: string, porta: number}} observada
 */
function conferirInstancia(registrada, observada) {
  exigir(registrada && typeof registrada === 'object', 'instância do laboratório não registrada');
  exigir(registrada.banco === BANCO, 'banco registrado diferente de seceletesc_lab');
  exigir(registrada.host === HOST, 'host registrado não é o loopback');
  exigir(UUID.test(String(registrada.marcador)), 'marcador registrado inválido');
  exigir(observada && observada.conteiner && observada.conteiner === registrada.conteiner,
    'contêiner do banco diferente do registrado (se o Docker recriou o contêiner, uma pessoa confirma com: node ferramentas\\laboratorio\\laboratorio.cjs reconhecer)');
  exigir(observada.host === HOST, 'banco publicado fora do loopback');
  exigir(Number(observada.porta) === Number(registrada.porta), 'porta do banco diferente da registrada');
}

/** O banco observado tem o marcador e a marca de ambiente iguais aos da instância registrada. */
function conferirMarcador(registrada, banco) {
  exigir(banco && banco.existe, 'banco do laboratório não existe');
  exigir(banco.ambiente === 'laboratorio', 'banco sem a marca app.ambiente=laboratorio');
  exigir(banco.marcador === registrada.marcador, 'marcador do banco diferente do registrado (o nome do banco sozinho não autoriza)');
}

/**
 * Reconhecimento humano de um contêiner recriado (o Docker recriou o contêiner e o volume sobreviveu). Exige todas as
 * condições da instância registrada, menos a igualdade do contêiner, e exige que o banco observado seja o mesmo
 * banco do laboratório (marca e marcador iguais). Não é delegado: só roda com confirmação digitada por uma pessoa.
 */
function conferirReconhecimento(registrada, observada, banco) {
  exigir(registrada && typeof registrada === 'object', 'instância do laboratório não registrada (use preparar)');
  exigir(registrada.banco === BANCO, 'banco registrado diferente de seceletesc_lab');
  exigir(registrada.host === HOST, 'host registrado não é o loopback');
  exigir(UUID.test(String(registrada.marcador)), 'marcador registrado inválido');
  exigir(observada && typeof observada.conteiner === 'string' && /^[a-f0-9]{12,64}$/.test(observada.conteiner), 'contêiner do banco não encontrado');
  exigir(observada.conteiner !== registrada.conteiner, 'o contêiner já é o registrado: nada a reconhecer');
  exigir(observada.host === HOST, 'banco publicado fora do loopback');
  exigir(Number(observada.porta) === Number(registrada.porta), 'porta do banco diferente da registrada');
  conferirMarcador(registrada, banco);
}

/**
 * Interpreta a conexão (chave=valor;...) como o driver: chaves sem diferença de maiúsculas, apelidos de host, porta e
 * banco. Chave repetida ou desconhecida entre as que apontam o destino torna a conexão inválida (nulo).
 */
function lerConexao(texto) {
  const apelidos = { host: 'host', server: 'host', port: 'port', database: 'database', db: 'database' };
  const r = {};
  for (const parte of String(texto || '').split(';')) {
    if (!parte.trim()) continue;
    const i = parte.indexOf('=');
    if (i <= 0) return null;
    const chave = parte.slice(0, i).trim().toLowerCase().replace(/\s+/g, '');
    const nome = apelidos[chave];
    if (!nome) continue;
    if (Object.prototype.hasOwnProperty.call(r, nome)) return null;
    r[nome] = parte.slice(i + 1).trim();
  }
  return r.host && r.port && r.database ? r : null;
}

/**
 * Ollama portátil do projeto (decisão 67): binário com hash versionado, só em loopback, só modelos aprovados.
 * Os digests repetem src/Seceletesc.MotorIA/ModelosAprovados.cs (o servidor confere de novo).
 */
const OLLAMA = {
  sha256: '38f6f442525d79d538e2902a2c879de299ca055c7d586d59eb5f8c26473de73e', // ollama.exe v0.40.21 (windows-amd64)
  endereco: 'http://127.0.0.1:11434',
  modelos: {
    'qwen3:8b': '500a1f067a9f782620b40bee6f7b0c89e17ae61f686b92c24933e4ca4b2b8b41',
    'deepseek-r1:8b': '6995872bfe4c521a67b32da386cd21d5c6e819b6e0d62f79f64ec83be99f5763',
  },
};

/** Motor do laboratório: o simulado, ou o Ollama local em loopback literal com modelo aprovado. Nada mais. */
function conferirMotor(motor) {
  const m = motor || {};
  const provedor = String(m.Provedor);
  exigir(provedor === 'laboratorio' || provedor === 'ollama', 'motor diferente do simulado ou do Ollama local');
  if (provedor === 'laboratorio') {
    exigir(m.Ollama === undefined, 'configuração do Ollama presente com o motor simulado');
    return;
  }
  const o = m.Ollama || {};
  exigir(typeof o.Endereco === 'string' && /^http:\/\/(127\.0\.0\.1|\[::1\]):\d{2,5}$/.test(o.Endereco), 'endereço do Ollama fora do loopback literal');
  exigir(typeof o.Modelo === 'string' && Object.prototype.hasOwnProperty.call(OLLAMA.modelos, o.Modelo), 'modelo do Ollama fora da lista aprovada');
}

/** Configuração do servidor: ambiente, banco, loopback, motor, transporte e segredos exclusivos da pasta. */
function conferirConfiguracao(cfg, registrada) {
  exigir(cfg && typeof cfg === 'object', 'configuração do laboratório ausente');
  for (const nome of ['Supervisao', 'App', 'Worker']) {
    const c = lerConexao((cfg.ConnectionStrings || {})[nome]);
    exigir(c && c.host === HOST && c.port === String(registrada.porta) && c.database === BANCO, `conexão ${nome} fora da instância registrada`);
  }
  const urls = String(cfg.Urls || '').split(';').filter(Boolean);
  exigir(urls.length > 0 && urls.every((u) => /^https:\/\/127\.0\.0\.1:\d+$/.test(u)), 'servidor fora do loopback ou sem HTTPS');
  conferirMotor(cfg.Motor);
  const w = cfg.WhatsApp || {};
  exigir(typeof w.AppSecret === 'string' && w.AppSecret.startsWith('lab-'), 'segredo do webhook não é o do laboratório');
  exigir(typeof w.ChaveCredenciais === 'string' && w.ChaveCredenciais.length >= 40, 'chave das credenciais do laboratório ausente');
}

module.exports = { BANCO, HOST, PREFIXO, OLLAMA, CondicaoNaoAtendida, exigir, lerConexao, conferirIdentificador, conferirCredencialFicticia, conferirInstancia, conferirMarcador, conferirReconhecimento, conferirMotor, conferirConfiguracao };
