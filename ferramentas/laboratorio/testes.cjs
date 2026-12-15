'use strict';
// Testes das condições da delegação D-LAB-1 (decisão 55) conferidas pela ferramenta local do laboratório.
// Só as funções puras de condicoes.cjs: nada de Docker, banco ou rede.
// Uso: node ferramentas/laboratorio/testes.cjs

const assert = require('node:assert/strict');
const cond = require('./condicoes.cjs');

const casos = [];
const caso = (nome, fn) => casos.push({ nome, fn });
const recusa = (fn, trecho) => assert.throws(fn, (e) => e instanceof cond.CondicaoNaoAtendida && e.message.startsWith('D-LAB-1: ') && e.message.includes(trecho), trecho);

const MARCADOR = '0f8c2a51-3b7e-4d1a-9c6e-2a4b5d6e7f80';
const registrada = () => ({ marcador: MARCADOR, host: '127.0.0.1', porta: 55432, banco: 'seceletesc_lab', conteiner: 'abc123def456' });
const observada = () => ({ conteiner: 'abc123def456', host: '127.0.0.1', porta: 55432 });
const bancoObservado = () => ({ existe: true, ambiente: 'laboratorio', marcador: MARCADOR });
const conexao = (u, mudar = {}) => {
  const p = { Host: '127.0.0.1', Port: 55432, Database: 'seceletesc_lab', ...mudar };
  return `Host=${p.Host};Port=${p.Port};Database=${p.Database};Username=${u};Password=x`;
};
const configuracao = () => ({
  Urls: 'https://127.0.0.1:7443',
  ConnectionStrings: { Supervisao: conexao('supervisao_local'), App: conexao('app_local'), Worker: conexao('worker_local') },
  WhatsApp: { EnvioHabilitado: true, ProcessamentoHabilitado: true, AppSecret: 'lab-' + 'a'.repeat(48), ChaveCredenciais: 'Q'.repeat(44) },
  Motor: { Provedor: 'laboratorio' },
});

// ------------------------------------------------------------------ instância (contêiner, porta, host)

caso('instância registrada igual à observada passa', () => {
  cond.conferirInstancia(registrada(), observada());
});

caso('contêiner diferente do registrado recusa', () => {
  recusa(() => cond.conferirInstancia(registrada(), { ...observada(), conteiner: 'outro999' }), 'contêiner do banco diferente');
  recusa(() => cond.conferirInstancia(registrada(), { ...observada(), conteiner: '' }), 'contêiner do banco diferente');
});

caso('porta observada diferente da registrada recusa', () => {
  recusa(() => cond.conferirInstancia(registrada(), { ...observada(), porta: 5432 }), 'porta do banco diferente');
});

caso('banco publicado fora do loopback recusa', () => {
  for (const host of ['0.0.0.0', '192.168.0.10', 'localhost', '']) {
    recusa(() => cond.conferirInstancia(registrada(), { ...observada(), host }), 'banco publicado fora do loopback');
  }
});

caso('instância registrada com host, banco ou marcador inválidos recusa', () => {
  recusa(() => cond.conferirInstancia({ ...registrada(), host: '10.0.0.1' }, observada()), 'host registrado não é o loopback');
  recusa(() => cond.conferirInstancia({ ...registrada(), banco: 'seceletesc' }, observada()), 'banco registrado diferente');
  recusa(() => cond.conferirInstancia({ ...registrada(), marcador: 'seceletesc_lab' }, observada()), 'marcador registrado inválido');
  recusa(() => cond.conferirInstancia(null, observada()), 'instância do laboratório não registrada');
  recusa(() => cond.conferirInstancia(registrada(), null), 'contêiner do banco diferente');
});

// ------------------------------------------------------------------ marcador e marca do banco

caso('banco com a marca e o marcador registrados passa', () => {
  cond.conferirMarcador(registrada(), bancoObservado());
});

caso('marcador do banco diferente do registrado recusa', () => {
  recusa(() => cond.conferirMarcador(registrada(), { ...bancoObservado(), marcador: '11111111-2222-3333-4444-555555555555' }), 'marcador do banco diferente');
  recusa(() => cond.conferirMarcador(registrada(), { ...bancoObservado(), marcador: '' }), 'marcador do banco diferente');
  // Dois marcadores (string_agg) não casam com o registrado.
  recusa(() => cond.conferirMarcador(registrada(), { ...bancoObservado(), marcador: MARCADOR + ',' + MARCADOR }), 'marcador do banco diferente');
});

caso('banco sem a marca app.ambiente recusa', () => {
  recusa(() => cond.conferirMarcador(registrada(), { ...bancoObservado(), ambiente: '' }), 'sem a marca app.ambiente');
  recusa(() => cond.conferirMarcador(registrada(), { ...bancoObservado(), ambiente: 'producao' }), 'sem a marca app.ambiente');
});

caso('banco inexistente recusa', () => {
  recusa(() => cond.conferirMarcador(registrada(), { existe: false }), 'banco do laboratório não existe');
  recusa(() => cond.conferirMarcador(registrada(), null), 'banco do laboratório não existe');
});

// ------------------------------------------------------------------ identificadores e credencial

caso('identificador lab- gerado pela ferramenta passa', () => {
  for (const id of ['lab-abcd', 'lab-0123456789ab', 'lab-' + 'f'.repeat(32)]) assert.equal(cond.conferirIdentificador(id), id);
});

caso('identificador sem lab- recusa', () => {
  for (const id of ['123456789012345', 'demo-abcd1234', 'LAB-abcd1234', 'lab-ABCD', 'lab-abc', 'lab-' + 'a'.repeat(33), 'lab-abcd;drop', ' lab-abcd', 'xlab-abcd', '', null, undefined, 1234]) {
    recusa(() => cond.conferirIdentificador(id), 'identificador sem o prefixo lab-');
  }
});

caso('credencial fictícia da ferramenta passa', () => {
  const t = 'lab-token-ficticio-' + '0123456789abcdef'.repeat(2);
  assert.equal(cond.conferirCredencialFicticia(t), t);
});

caso('credencial não fictícia recusa', () => {
  for (const t of ['EAAG' + 'x'.repeat(100), 'lab-token-ficticio-' + 'a'.repeat(31), 'lab-token-ficticio-' + 'A'.repeat(32), 'lab-token-' + 'a'.repeat(32), '', null]) {
    recusa(() => cond.conferirCredencialFicticia(t), 'credencial não é a fictícia');
  }
});

// ------------------------------------------------------------------ configuração do servidor

caso('configuração gerada pela ferramenta passa', () => {
  cond.conferirConfiguracao(configuracao(), registrada());
});

caso('URL fora do loopback ou sem HTTPS recusa', () => {
  for (const Urls of ['https://0.0.0.0:7443', 'https://*:7443', 'https://+:7443', 'https://localhost:7443', 'http://127.0.0.1:7443', 'https://192.168.0.5:7443', 'https://127.0.0.1:7443;https://0.0.0.0:7444', 'https://127.0.0.1.exemplo.invalid:7443', '']) {
    recusa(() => cond.conferirConfiguracao({ ...configuracao(), Urls }, registrada()), 'servidor fora do loopback ou sem HTTPS');
  }
});

caso('motor comercial, indisponível ou ausente recusa', () => {
  for (const Motor of [{ Provedor: 'openai' }, { Provedor: 'indisponivel' }, { Provedor: 'OLLAMA' }, {}, undefined]) {
    recusa(() => cond.conferirConfiguracao({ ...configuracao(), Motor }, registrada()), 'motor diferente do simulado ou do Ollama local');
  }
});

caso('Ollama local em loopback com modelo aprovado passa', () => {
  for (const Modelo of ['qwen3:8b', 'deepseek-r1:8b']) {
    for (const Endereco of ['http://127.0.0.1:11434', 'http://[::1]:11434']) {
      cond.conferirConfiguracao({ ...configuracao(), Motor: { Provedor: 'ollama', Ollama: { Endereco, Modelo } } }, registrada());
    }
  }
});

caso('Ollama fora do loopback literal recusa', () => {
  for (const Endereco of ['http://localhost:11434', 'https://127.0.0.1:11434', 'http://0.0.0.0:11434', 'http://192.168.0.5:11434', 'http://127.0.0.1:11434/', 'http://127.1:11434', 'http://user@127.0.0.1:11434', 'http://127.0.0.1', '', undefined]) {
    recusa(() => cond.conferirConfiguracao({ ...configuracao(), Motor: { Provedor: 'ollama', Ollama: { Endereco, Modelo: 'qwen3:8b' } } }, registrada()), 'endereço do Ollama fora do loopback literal');
  }
});

caso('modelo fora da lista aprovada recusa', () => {
  for (const Modelo of ['llama3:70b', 'qwen3:8b ', 'QWEN3:8B', 'toString', '__proto__', '', undefined]) {
    recusa(() => cond.conferirConfiguracao({ ...configuracao(), Motor: { Provedor: 'ollama', Ollama: { Endereco: 'http://127.0.0.1:11434', Modelo } } }, registrada()), 'modelo do Ollama fora da lista aprovada');
  }
});

caso('configuração do Ollama junto com o motor simulado recusa', () => {
  recusa(() => cond.conferirConfiguracao({ ...configuracao(), Motor: { Provedor: 'laboratorio', Ollama: { Endereco: 'http://127.0.0.1:11434', Modelo: 'qwen3:8b' } } }, registrada()), 'configuração do Ollama presente');
});

caso('AppSecret sem lab- recusa', () => {
  for (const AppSecret of ['segredo-real-do-app', 'LAB-x', '', undefined]) {
    recusa(() => cond.conferirConfiguracao({ ...configuracao(), WhatsApp: { ...configuracao().WhatsApp, AppSecret } }, registrada()), 'segredo do webhook não é o do laboratório');
  }
});

caso('chave das credenciais ausente ou curta recusa', () => {
  recusa(() => cond.conferirConfiguracao({ ...configuracao(), WhatsApp: { ...configuracao().WhatsApp, ChaveCredenciais: 'curta' } }, registrada()), 'chave das credenciais');
});

caso('conexão fora da instância registrada recusa', () => {
  for (const [nome, mudar] of [['Supervisao', { Host: '10.0.0.5' }], ['App', { Port: 5432 }], ['Worker', { Database: 'seceletesc' }]]) {
    const cfg = configuracao();
    cfg.ConnectionStrings[nome] = conexao('x', mudar);
    recusa(() => cond.conferirConfiguracao(cfg, registrada()), `conexão ${nome} fora da instância registrada`);
  }
  const semWorker = configuracao();
  delete semWorker.ConnectionStrings.Worker;
  recusa(() => cond.conferirConfiguracao(semWorker, registrada()), 'conexão Worker fora da instância registrada');
});

caso('conexão com chave repetida, apelido ou formato ambíguo recusa', () => {
  const base = conexao('x');
  for (const c of [
    base + ';Host=10.0.0.5', // a última chave vence no driver
    base + ';Server=10.0.0.5', // apelido de Host
    base + ';Database=seceletesc', // banco repetido
    base + ';DB=seceletesc', // apelido de Database
    'Host=10.0.0.5;Port=55432;Database=seceletesc_lab;Username=x;Password=x;XHost=127.0.0.1;', // substring enganosa
    base + ';port=5432', // sem diferença de maiúsculas
    'Host=127.0.0.1;Port=55432;Database=seceletesc_lab_outro;Username=x',
    'Host=127.0.0.1;Port=55432;Username=x', // sem banco
    'Host=127.0.0.1;Port=55432;Database=seceletesc_lab;lixo', // parte sem =
  ]) {
    const cfg = configuracao();
    cfg.ConnectionStrings.App = c;
    recusa(() => cond.conferirConfiguracao(cfg, registrada()), 'conexão App fora da instância registrada');
  }
  assert.deepEqual(cond.lerConexao(' host = 127.0.0.1 ; PORT=55432;Database=seceletesc_lab;'), { host: '127.0.0.1', port: '55432', database: 'seceletesc_lab' });
});

// ------------------------------------------------------------------ reconhecimento humano de contêiner recriado
const recriado = () => ({ ...observada(), conteiner: 'fed987cba654' });

caso('reconhecimento: contêiner recriado com o mesmo banco e marcador passa', () => {
  cond.conferirReconhecimento(registrada(), recriado(), bancoObservado());
  // A conferência normal da delegação continua recusando até a pessoa reconhecer.
  recusa(() => cond.conferirInstancia(registrada(), recriado()), 'contêiner do banco diferente do registrado');
});

caso('reconhecimento: recusa banco, marca, marcador, porta ou host diferentes', () => {
  recusa(() => cond.conferirReconhecimento(registrada(), recriado(), { ...bancoObservado(), marcador: '11111111-2222-3333-4444-555555555555' }), 'marcador do banco diferente');
  recusa(() => cond.conferirReconhecimento(registrada(), recriado(), { ...bancoObservado(), ambiente: '' }), 'sem a marca app.ambiente');
  recusa(() => cond.conferirReconhecimento(registrada(), recriado(), { existe: false }), 'banco do laboratório não existe');
  recusa(() => cond.conferirReconhecimento(registrada(), { ...recriado(), porta: 5432 }), 'porta do banco diferente');
  recusa(() => cond.conferirReconhecimento(registrada(), { ...recriado(), host: '0.0.0.0' }), 'fora do loopback');
  recusa(() => cond.conferirReconhecimento({ ...registrada(), banco: 'seceletesc' }, recriado(), bancoObservado()), 'banco registrado diferente');
  recusa(() => cond.conferirReconhecimento(null, recriado(), bancoObservado()), 'instância do laboratório não registrada');
});

caso('reconhecimento: recusa contêiner igual, ausente ou com identificador inválido', () => {
  recusa(() => cond.conferirReconhecimento(registrada(), observada(), bancoObservado()), 'nada a reconhecer');
  for (const conteiner of ['', 'x', 'abc;rm -rf', undefined]) {
    recusa(() => cond.conferirReconhecimento(registrada(), { ...recriado(), conteiner }, bancoObservado()), 'contêiner do banco não encontrado');
  }
});

caso('configuração ausente recusa', () => {
  recusa(() => cond.conferirConfiguracao(null, registrada()), 'configuração do laboratório ausente');
});

let falhas = 0;
for (const { nome, fn } of casos) {
  try {
    fn();
    console.log('OK    ' + nome);
  } catch (e) {
    falhas++;
    console.log('FALHA ' + nome + '\n      ' + e.message);
  }
}
console.log(`\n${casos.length - falhas} de ${casos.length} testes da ferramenta do laboratório OK.`);
process.exitCode = falhas === 0 ? 0 : 1;
