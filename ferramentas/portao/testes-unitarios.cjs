'use strict';
// Testes automáticos das funções do portão que não dependem do Ruflo nem de rede (rodam no CI).
// Uso: node ferramentas/portao/testes-unitarios.cjs

const assert = require('node:assert/strict');
const c = require('./comum.cjs');
const estado = require('./estado.cjs');
const impacto = require('./impacto.cjs');
const contexto = require('./contexto.cjs');

const casos = [];
const caso = (nome, fn) => casos.push({ nome, fn });

// Revisão da F4.5, S1: nada que o CMD ou o bash interpretem chega à linha de comando.
caso('seguro() remove metacaracteres de shell e expansões do CMD', () => {
  for (const ataque of ['%X%', '%CMDCMDLINE:~-1%&calc&', '"&calc"', 'a^b', '!VAR!', 'x\r\ny', '`id`', '$(id)', 'a|b', 'a>b', 'a<b', "a'b", 'a;b']) {
    const r = c.seguro(ataque);
    assert.ok(!/[%"&^!`$|<>';\r\n]/.test(r), `sobrou metacaractere em "${ataque}" -> "${r}"`);
  }
  assert.equal(c.seguro('e-mail institucional: atendimento'), 'e-mail institucional: atendimento');
});

// Revisão da F4.5, S2: consulta ao Ruflo sem dados pessoais nem tokens; log só com hash.
caso('semDadosPessoais() tira CPF, e-mail, telefone e tokens', () => {
  const r = c.semDadosPessoais('cpf 529.982.247-25 e-mail joao@x.com fone 48 99999-0000 token abcdefghijklmnopqrstuvwxyz0123456789');
  assert.ok(!/529|joao@|99999|abcdefghijklmnop/.test(r), r);
});

caso('resumoDeTexto() não guarda o texto', () => {
  const r = c.resumoDeTexto('meu CPF é 529.982.247-25');
  assert.deepEqual(Object.keys(r).sort(), ['hash', 'tamanho']);
  assert.ok(!JSON.stringify(r).includes('529'));
});

caso('fim de tarefa: bloqueia sem testes sobre o código atual, libera depois, não entra em laço', () => {
  assert.equal(estado.decidir({ mudancas: ['M src/a.cs'], impressaoAtual: 'b', ultimo: { sucesso: true, impressao: 'a' }, jaBloqueou: false }).bloquear, true);
  assert.equal(estado.decidir({ mudancas: ['M src/a.cs'], impressaoAtual: 'a', ultimo: { sucesso: true, impressao: 'a' }, jaBloqueou: false }).bloquear, false);
  assert.equal(estado.decidir({ mudancas: ['M src/a.cs'], impressaoAtual: 'a', ultimo: { sucesso: false, impressao: 'a' }, jaBloqueou: false }).bloquear, true);
  assert.equal(estado.decidir({ mudancas: [], impressaoAtual: 'a', ultimo: null, jaBloqueou: false }).bloquear, false);
  assert.equal(estado.decidir({ mudancas: ['M src/a.cs'], impressaoAtual: 'b', ultimo: null, jaBloqueou: true }).bloquear, false);
});

caso('impacto do validador traz regras, regressões e revisores do Git', () => {
  const r = impacto.analisar('src/Seceletesc.Dominio/Envio/ValidadorEnvio.cs');
  assert.ok(r.regras.includes('INV-6'));
  assert.ok(r.regressoes.some((g) => g.id === 'REG-001'));
  assert.ok(r.revisores.includes('guardiao-regras'));
});

caso('busca por termos no Git encontra a regressão do e-mail', () => {
  const r = contexto.buscarNoGit('comparação de e-mail da resposta automática conferido por trecho', 10);
  assert.ok(r.some((i) => i.id === 'REG-001'), JSON.stringify(r.map((i) => i.id)));
});

caso('mapa de impacto e registro de regressões são legíveis e coerentes', () => {
  const areas = c.mapaImpacto().areas;
  assert.ok(areas.length > 0);
  const ids = c.regressoes().map((r) => r.id);
  assert.equal(new Set(ids).size, ids.length);
  for (const r of c.regressoes()) assert.match(r.teste, /^[A-Za-z0-9_]+$/, r.id);
});

// ---------------------------------------------------------------- governança de orquestração
const governanca = require('./governanca.cjs');
const autorizacao = require('./autorizacao.cjs');
const fs = require('node:fs');
const path = require('node:path');

const PLANO_OK = `# Marco: teste
Risco: alto

## 1. Contexto consultado
Decisões 34 a 41.
Melhorias: nenhuma
## 2. Dependências
M1c.
## 3. Impactos e casos extremos
Fila, concorrência, pausa.
## 4. Revisão preventiva
arquiteto, seguranca e guardiao-regras revisaram o plano.
## 5. Decisões humanas
Nenhuma.
## 6. Plano e critérios de aceitação
- [x] envio incerto nunca repete
- [x] equidade entre empresas
## 7. Agentes
Principal; testes; seguranca.
## 8. Evidências
515 testes; revisão em docs/desenvolvimento/revisoes/teste.md
## 9. Problemas e retrabalho
Nenhum.
`;
const REVISAO = { existe: (p) => p === 'docs/desenvolvimento/revisoes/teste.md', ler: () => 'seguranca: ... guardiao-regras: ...' };

caso('governança: plano completo passa nas duas fases', () => {
  assert.deepEqual(governanca.validarPlano(PLANO_OK, { fase: 'implementacao' }), []);
  assert.deepEqual(governanca.validarPlano(PLANO_OK, { fase: 'conclusao', revisores: ['seguranca', 'guardiao-regras'], ...REVISAO }), []);
});

caso('governança: sem plano, sem risco ou com seção vazia não implementa', () => {
  assert.deepEqual(governanca.validarPlano(null, { fase: 'implementacao' }), ['plano do marco ausente']);
  assert.ok(governanca.validarPlano(PLANO_OK.replace('Risco: alto', ''), { fase: 'implementacao' }).some((p) => p.includes('Risco')));
  const semImpactos = PLANO_OK.replace('Fila, concorrência, pausa.', '<!-- a preencher -->');
  assert.ok(governanca.validarPlano(semImpactos, { fase: 'implementacao' }).some((p) => p.includes('Impactos')));
  assert.ok(governanca.validarPlano(PLANO_OK.replace('## 2. Dependências\nM1c.\n', ''), { fase: 'implementacao' }).some((p) => p.includes('Dependências')));
});

caso('governança: revisão preventiva proporcional ao risco', () => {
  const soArquiteto = PLANO_OK.replace('arquiteto, seguranca e guardiao-regras revisaram o plano.', 'arquiteto revisou.');
  assert.ok(governanca.validarPlano(soArquiteto, { fase: 'implementacao' }).some((p) => p.includes('risco alto')));
  assert.deepEqual(governanca.validarPlano(soArquiteto.replace('Risco: alto', 'Risco: médio'), { fase: 'implementacao' }), []);
  const dispensada = PLANO_OK.replace('Risco: alto', 'Risco: baixo').replace('arquiteto, seguranca e guardiao-regras revisaram o plano.', 'dispensada: renomeação sem mudança de comportamento');
  assert.deepEqual(governanca.validarPlano(dispensada, { fase: 'implementacao' }), []);
  assert.ok(governanca.validarPlano(dispensada.replace('Risco: baixo', 'Risco: médio'), { fase: 'implementacao' }).some((p) => p.includes('risco médio')));
});

caso('governança: decisão humana pendente impede implementar (G4)', () => {
  const pendente = PLANO_OK.replace('## 5. Decisões humanas\nNenhuma.', '## 5. Decisões humanas\n- Reenvio de status incerto: pendente com o Victor');
  assert.ok(governanca.validarPlano(pendente, { fase: 'implementacao' }).some((p) => p.includes('pendente')));
  const nenhuma = PLANO_OK.replace('## 5. Decisões humanas\nNenhuma.', '## 5. Decisões humanas\nNenhuma decisão pendente.\n- Conversa por número: decidida (decisão 35)');
  assert.deepEqual(governanca.validarPlano(nenhuma, { fase: 'implementacao' }), []);
});

caso('governança: conclusão exige critérios cumpridos, evidências, retrabalho e registro com os revisores', () => {
  const aberto = PLANO_OK.replace('- [x] equidade', '- [ ] equidade');
  assert.deepEqual(governanca.validarPlano(aberto, { fase: 'implementacao' }), []);
  assert.ok(governanca.validarPlano(aberto, { fase: 'conclusao', revisores: ['seguranca'], ...REVISAO }).some((p) => p.includes('critério')));
  const semRetrabalho = PLANO_OK.replace('## 9. Problemas e retrabalho\nNenhum.\n', '## 9. Problemas e retrabalho\n');
  assert.ok(governanca.validarPlano(semRetrabalho, { fase: 'conclusao', revisores: [], ...REVISAO }).some((p) => p.includes('retrabalho')));
  assert.ok(governanca.validarPlano(PLANO_OK, { fase: 'conclusao', revisores: ['seguranca'], existe: () => false, ler: () => '' }).some((p) => p.includes('registro de revisão')));
  assert.ok(governanca.validarPlano(PLANO_OK, { fase: 'conclusao', revisores: ['arquiteto'], ...REVISAO }).some((p) => p.includes('arquiteto')));
});

caso('governança: plano só é exigido para código da aplicação; nome do plano vem da branch', () => {
  assert.equal(governanca.exigePlano(['docs/x.md', 'tests/A.cs', 'ferramentas/portao/x.cjs']), false);
  assert.equal(governanca.exigePlano(['src/Seceletesc.Api/Program.cs']), true);
  assert.equal(path.basename(governanca.arquivoDoPlano('feat/m2-filas')), 'm2-filas.md');
  assert.notEqual(governanca.arquivoDoPlano('feat/a/b'), governanca.arquivoDoPlano('feat/a-b'));
  assert.deepEqual(governanca.revisoresObrigatorios(['src/Seceletesc.Infraestrutura/Banco/Migracoes/0012_x.sql']).sort(), ['guardiao-regras', 'seguranca']);
});

caso('governança: o modelo do plano tem todas as seções que o portão confere', () => {
  const modelo = c.ler(path.join(c.RAIZ, 'docs', 'desenvolvimento', 'marcos', 'MODELO.md'));
  const s = governanca.secoes(modelo);
  for (const x of governanca.SECOES) assert.ok(x.id in s, x.titulo);
  assert.ok(governanca.validarPlano(modelo, { fase: 'implementacao' }).length > 0, 'o modelo vazio não pode passar');
});

caso('autorização: operações da seção 4 pedem confirmação humana; o resto passa', () => {
  for (const cmd of ['gh pr merge 13 --merge', 'git push --force origin feat/x', 'git push -f', 'git push -fu origin feat/x', 'git push origin master',
    'gh api -X PATCH repos/o/r', 'gh api --method=PUT repos/o/r/pulls/1/merge', "gh api graphql -f query='mutation{mergePullRequest(input:{})}'",
    'gh api repos/o/r/issues -f title=x', 'gh secret set X', 'gh auth token', 'gh alias set m "pr merge"',
    'dotnet run --project src\\Seceletesc.Api -- habilitar-envio --tenant x', 'dotnet run -- registrar-credencial', 'dotnet run -- revogar-operacao',
    'dotnet user-secrets set WhatsApp:EnvioHabilitado true', 'curl https://graph.facebook.com/v22.0/x', 'psql -c "drop table mensagens"',
    // Variações do mesmo comando (revisão da governança, S2): caminho, extensão, opções globais do git, refspec.
    'gh.exe pr merge 13', '"C:\\Program Files\\GitHub CLI\\gh.exe" pr merge 13', 'git -C ../outra push --force', 'git --no-pager push origin HEAD:master',
    'git push origin feat/x:master', 'git push origin :master', 'git push --delete origin master', 'git push --mirror',
    'curl -X PUT -H "Authorization: token x" https://api.github.com/repos/o/r/pulls/1/merge', 'Invoke-RestMethod https://api.github.com/repos/o/r']) {
    const k = autorizacao.classificar(cmd);
    assert.ok(k && k.tipo === 'autorizacao', cmd);
  }
  for (const cmd of ['git push -u origin feat/master-x', 'git push origin main-ui', 'gh pr view 13', 'gh pr checks 13', 'git status', 'dotnet test',
    'gh api repos/o/r/pulls', 'dotnet run -- migrar', 'dotnet run -- criar-tenant --nome X']) {
    assert.equal(autorizacao.classificar(cmd), null, cmd);
  }
  assert.equal(autorizacao.classificar('gh pr create --fill').tipo, 'pr');
  assert.equal(autorizacao.classificar('gh pr new --fill').tipo, 'pr');
  assert.equal(autorizacao.classificar('gh api repos/o/r/pulls -f title=x -f head=feat/x -f base=master').tipo, 'pr');
  // S3: abrir PR com uma operação sensível no mesmo comando continua sendo PR (a negação por falta de plano prevalece).
  const misto = autorizacao.classificar('gh pr create --fill && gh pr merge --auto');
  assert.equal(misto.tipo, 'pr');
  assert.ok(misto.sensivel);
});

caso('autorização: todo comando de administração do código está classificado (sensível ou livre)', () => {
  const cs = c.ler(path.join(c.RAIZ, 'src', 'Seceletesc.Api', 'Supervisao', 'ComandosAdministracao.cs'));
  const lista = /Comandos\s*=\s*\[([^\]]+)\]/.exec(cs);
  assert.ok(lista, 'lista de comandos não encontrada em ComandosAdministracao.cs');
  const comandos = [...lista[1].matchAll(/"([a-z-]+)"/g)].map((m) => m[1]);
  assert.ok(comandos.includes('habilitar-envio'));
  for (const cmd of comandos) {
    const sensivel = autorizacao.COMANDOS_SENSIVEIS.includes(cmd);
    const livre = autorizacao.COMANDOS_LIVRES.includes(cmd);
    assert.ok(sensivel !== livre, `comando "${cmd}" sem classificação (ou nas duas listas) em autorizacao.cjs`);
    const k = autorizacao.classificar(`dotnet run --project src/Seceletesc.Api -- ${cmd} --x 1`);
    assert.equal(Boolean(k && k.tipo === 'autorizacao'), sensivel, cmd);
  }
});

// Delegação D-LAB-1 (decisão 55): só o comando exato da ferramenta do laboratório, sozinho e com argumentos simples.
caso('autorização: delegação D-LAB-1 reconhece só a ferramenta do laboratório, sem encadeamento', () => {
  for (const cmd of ['node ferramentas\\laboratorio\\laboratorio.cjs preparar', 'node ferramentas/laboratorio/laboratorio.cjs situacao',
    'node ./ferramentas/laboratorio/laboratorio.cjs iniciar', 'node ferramentas\\laboratorio\\laboratorio.cjs']) {
    const k = autorizacao.classificar(cmd);
    assert.ok(k && k.tipo === 'delegado' && k.delegacao === 'D-LAB-1', cmd);
  }
  for (const cmd of ['node ferramentas\\laboratorio\\laboratorio.cjs preparar && gh pr merge 1',
    'node ferramentas/laboratorio/laboratorio.cjs preparar; dotnet run -- habilitar-envio',
    'node ferramentas/laboratorio/laboratorio.cjs preparar | psql -c "drop table x"',
    'node ferramentas/laboratorio/laboratorio.cjs $(echo habilitar-envio)', 'node ferramentas/laboratorio/laboratorio.cjs --x=1 > saida',
    'node ferramentas/laboratorio/outra.cjs habilitar-envio', 'dotnet run -- habilitar-envio --tenant lab-x',
    'node ferramentas/laboratorio/laboratorio.cjs `id`',
    // Revisão final da F5 (achado 1): quebra de linha encadeia outro comando no shell; argumento fora da lista fechada.
    'node ferramentas/laboratorio/laboratorio.cjs situacao\ngh pr merge 5 --admin',
    'node ferramentas/laboratorio/laboratorio.cjs situacao\r\ndropdb seceletesc',
    'node ferramentas/laboratorio/laboratorio.cjs\ngit push -f origin master',
    'node ferramentas/laboratorio/laboratorio.cjs situacaogh pr merge 5',
    'node ferramentas/laboratorio/laboratorio.cjs situacao\u0085gh pr merge 5',
    'node ferramentas/laboratorio/laboratorio.cjs gh pr merge 5 --admin',
    'node ferramentas/laboratorio/laboratorio.cjs preparar iniciar',
    'node ferramentas/laboratorio/laboratorio.cjs habilitar-envio']) {
    const k = autorizacao.classificar(cmd);
    assert.ok(!k || k.tipo !== 'delegado', `não deveria ser delegado: ${cmd}`);
  }
  assert.equal(autorizacao.classificar('node ferramentas/laboratorio/laboratorio.cjs preparar && gh pr merge 1').tipo, 'autorizacao');
  assert.equal(autorizacao.classificar('dotnet run -- habilitar-envio --tenant lab-x').tipo, 'autorizacao');
  assert.equal(autorizacao.classificar('node ferramentas/laboratorio/laboratorio.cjs situacao\ngh pr merge 5 --admin').tipo, 'autorizacao');
  assert.equal(autorizacao.classificar('node ferramentas/laboratorio/laboratorio.cjs situacao\ngh pr create --draft').tipo, 'pr');
});

// Decisão 82: recriar o banco do laboratório pede autorização a cada vez, em qualquer forma; o resto da D-LAB-1 continua.
caso('autorização: recriar o banco do laboratório pede confirmação, sem mudar o resto da D-LAB-1', () => {
  for (const cmd of ['node ferramentas/laboratorio/laboratorio.cjs recriar', 'node ferramentas\\laboratorio\\laboratorio.cjs recriar',
    'node ./ferramentas/laboratorio/laboratorio.cjs recriar', '  node ferramentas/laboratorio/laboratorio.cjs\trecriar  ',
    'node "C:\\dev\\Seceletesc\\ferramentas\\laboratorio\\laboratorio.cjs" recriar', 'node ferramentas/laboratorio/laboratorio RECRIAR',
    'cd C:\\dev\\Seceletesc && node ferramentas\\laboratorio\\laboratorio.cjs recriar',
    'node ferramentas/laboratorio/laboratorio.cjs situacao; node ferramentas/laboratorio/laboratorio.cjs recriar',
    'node ferramentas/laboratorio/laboratorio.cjs preparar\nnode ferramentas/laboratorio/laboratorio.cjs recriar',
    'node ferramentas/laboratorio/laboratorio.cjs recriar > saida.txt', 'node ferramentas/laboratorio/laboratorio.cjs "recriar"']) {
    const k = autorizacao.classificar(cmd);
    assert.ok(k && k.tipo === 'autorizacao' && /laboratório/.test(k.motivo), `deveria pedir confirmação: ${JSON.stringify(cmd)}`);
  }
  // Negativos: o resto da delegação continua, e palavras parecidas ou outros contextos não pedem confirmação.
  for (const cmd of ['node ferramentas/laboratorio/laboratorio.cjs preparar', 'node ferramentas/laboratorio/laboratorio.cjs iniciar',
    'node ferramentas/laboratorio/laboratorio.cjs situacao', 'node ferramentas/laboratorio/laboratorio.cjs']) {
    assert.equal(autorizacao.classificar(cmd).tipo, 'delegado', cmd);
  }
  for (const cmd of ['git log --grep recriar', 'grep -rn recriar docs', 'node ferramentas/laboratorio/laboratorio.cjs reconhecer',
    'node ferramentas/laboratorio/laboratorio.cjs recriarx', 'node ferramentas/laboratorio/laboratorio.cjs recriar-teste']) {
    const k = autorizacao.classificar(cmd);
    assert.ok(!k || !/recriação/.test(k.motivo || ''), `não deveria ser tratado como recriação: ${cmd}`);
  }
  // Recriar junto de abrir PR: o PR sem plano continua negado, e a recriação fica registrada como sensível.
  const pr = autorizacao.classificar('node ferramentas/laboratorio/laboratorio.cjs recriar && gh pr create --draft');
  assert.equal(pr.tipo, 'pr');
  assert.ok(/laboratório/.test(pr.sensivel));
});

caso('governança: risco mínimo das áreas, proporcionalidade do risco baixo e critério vazio', () => {
  assert.equal(governanca.riscoMinimo(['src/Seceletesc.Infraestrutura/Banco/Migracoes/0012_x.sql']), 'alto');
  assert.equal(governanca.riscoMinimo(['src/Seceletesc.Api/Program.cs']), 'médio');
  const medio = PLANO_OK.replace('Risco: alto', 'Risco: médio');
  assert.ok(governanca.validarPlano(medio, { fase: 'implementacao', minimo: 'alto' }).some((p) => p.includes('abaixo do mínimo')));
  assert.deepEqual(governanca.validarPlano(medio, { fase: 'implementacao', minimo: 'médio' }), []);
  const baixo = '# x\nRisco: baixo\n## 1. Contexto consultado\ndecisão 6\nMelhorias: nenhuma\n## 3. Impactos e casos extremos\nnenhum\n## 6. Plano e critérios de aceitação\n- [ ] renomear sem mudar comportamento\n';
  assert.deepEqual(governanca.validarPlano(baixo, { fase: 'implementacao' }), []);
  assert.ok(governanca.validarPlano(PLANO_OK.replace('- [x] equidade entre empresas', '- [x] '), { fase: 'implementacao' }).some((p) => p.includes('vazio')));
});

caso('governança: na conclusão, o registro de revisão precisa ser da própria branch', () => {
  const r = governanca.validarPlano(PLANO_OK, { fase: 'conclusao', revisores: ['seguranca'], alteradosNaBranch: ['src/a.cs'], ...REVISAO });
  assert.ok(r.some((p) => p.includes('registro de revisão deste marco')), JSON.stringify(r));
  assert.deepEqual(governanca.validarPlano(PLANO_OK, { fase: 'conclusao', revisores: ['seguranca'], alteradosNaBranch: ['docs/desenvolvimento/revisoes/teste.md'], ...REVISAO }), []);
});

caso('autorização: PR de marco exige plano concluído e testes sobre o código atual', () => {
  assert.deepEqual(autorizacao.decidirPr({ sitGovernanca: { problemas: [] }, mudancasCodigo: true, testesOk: true }), []);
  assert.equal(autorizacao.decidirPr({ sitGovernanca: { problemas: [] }, mudancasCodigo: true, testesOk: false }).length, 1);
  assert.equal(autorizacao.decidirPr({ sitGovernanca: { problemas: ['x'] }, mudancasCodigo: true, testesOk: true }).length, 1);
});

caso('governança: pendências, regras e retrabalho são lidos do Git (fonte do Ruflo)', () => {
  assert.ok(c.pendencias().length > 0);
  assert.ok(c.regrasGovernanca().some((g) => g.id === 'G4'));
  assert.ok(c.retrabalhos().some((r) => r.id === 'RT-001'));
  // Pendência estável (retenção e LGPD): o teste não pode depender de uma pendência que vira decisão (G-I2 virou a 54).
  const r = contexto.buscarNoGit('qual a política de retenção, auditoria e LGPD dos dados', 10);
  assert.ok(r.some((i) => i.ns === 'pendencias'), JSON.stringify(r.map((i) => i.id)));
  assert.ok(fs.existsSync(path.join(c.RAIZ, 'docs', 'governanca-orquestracao.md')));
});

// MEL-066: rastreabilidade do plano com o backlog de melhorias. Índice fictício (não depende do conteúdo do backlog).
const IDX = [
  ['MEL-001', 'Planejada'], ['MEL-002', 'Aguardando decisão'], ['MEL-003', 'Superada (decisão 66)'], ['MEL-004', 'Bloqueada'],
  ['MEL-005', 'Em implementação (parcial)'], ['MEL-006', 'Registrada'], ['MEL-007', 'Aguardando homologação'], ['MEL-008', 'Incorporada em MEL-001'],
  ['MEL-009', 'Adiada'], ['MEL-010', 'Pronta'],
].map(([id, s]) => ({ id, titulo: 't', tema: 'GOV', situacaoTexto: s, prioridade: 'P2', origem: 'o',
  situacao: c.SITUACOES_MELHORIA.find((x) => s.toLowerCase().startsWith(x.toLowerCase())) || null }));
const comMel = (linha) => PLANO_OK.replace('Melhorias: nenhuma', linha);
const mel = (texto, fase = 'implementacao', indice = IDX) => governanca.conferirMelhorias(texto, { fase, indice });

caso('melhorias: "nenhuma" e ids válidos passam; relacionados citados fora da linha não viram obrigação', () => {
  assert.deepEqual(mel(PLANO_OK), []);
  assert.deepEqual(mel(comMel('Melhorias: MEL-001, MEL-005 (parcial)')), []);
  assert.deepEqual(mel(comMel('- **Melhorias:** MEL-001')), []);
  // MEL-002 aguarda decisão, mas é só citado como relacionado (seção 2): não bloqueia.
  assert.deepEqual(mel(comMel('Melhorias: MEL-001').replace('M1c.', 'M1c. Relacionada, fora deste marco: MEL-002.')), []);
  assert.deepEqual(governanca.melhoriasDoPlano(comMel('Melhorias: MEL-001, MEL-005, MEL-001')), ['MEL-001', 'MEL-005']);
  assert.deepEqual(governanca.melhoriasDoPlano(PLANO_OK), []);
});

caso('melhorias: linha ausente, vazia ou fora da seção 1 é problema', () => {
  assert.ok(mel(PLANO_OK.replace('Melhorias: nenhuma\n', '')).some((p) => p.includes('sem a linha "Melhorias:')));
  assert.ok(mel(comMel('Melhorias: a definir')).some((p) => p.includes('sem ids')));
  const naSecao2 = PLANO_OK.replace('Melhorias: nenhuma\n', '').replace('M1c.', 'M1c.\nMelhorias: MEL-001');
  assert.ok(mel(naSecao2).some((p) => p.includes('sem a linha "Melhorias:')));
});

caso('melhorias: referência inválida em qualquer parte do plano é problema', () => {
  assert.ok(mel(comMel('Melhorias: MEL-999')).some((p) => p.includes('MEL-999 não existe')));
  assert.ok(mel(PLANO_OK.replace('Fila, concorrência, pausa.', 'Ver MEL-123.')).some((p) => p.includes('MEL-123 não existe')));
  assert.ok(mel(comMel('Melhorias: MEL-1')).some((p) => p.includes('MEL-1 não existe')));
});

caso('melhorias: situação incompatível com implementar bloqueia; desconhecida também', () => {
  for (const [id, trecho] of [['MEL-002', 'decisão do Victor'], ['MEL-003', 'substituída'], ['MEL-004', 'fator externo'], ['MEL-008', 'absorvida'], ['MEL-009', 'adiada'], ['MEL-010', 'não é uma das situações']]) {
    assert.ok(mel(comMel(`Melhorias: ${id}`)).some((p) => p.includes(id) && p.includes(trecho)), id);
  }
});

caso('melhorias: na conclusão, item ainda Registrada ou Planejada é problema; implementada passa', () => {
  assert.ok(mel(comMel('Melhorias: MEL-001'), 'conclusao').some((p) => p.includes('MEL-001 ainda está "Planejada"')));
  assert.ok(mel(comMel('Melhorias: MEL-006'), 'conclusao').some((p) => p.includes('"Registrada"')));
  assert.deepEqual(mel(comMel('Melhorias: MEL-005, MEL-007'), 'conclusao'), []);
  // Na implementação, Planejada e Registrada passam (não há etapa obrigatória antes de começar).
  assert.deepEqual(mel(comMel('Melhorias: MEL-001, MEL-006')), []);
});

caso('melhorias: sem backlog é problema (não libera por ausência); validarPlano aplica a conferência', () => {
  assert.ok(mel(PLANO_OK, 'implementacao', []).some((p) => p.includes('backlog de melhorias')));
  assert.ok(governanca.validarPlano(comMel('Melhorias: MEL-999'), { fase: 'implementacao', indiceMelhorias: IDX }).some((p) => p.includes('MEL-999')));
  assert.deepEqual(governanca.validarPlano(comMel('Melhorias: MEL-001'), { fase: 'implementacao', indiceMelhorias: IDX }), []);
});

caso('melhorias: o backlog real é legível, com ids únicos e situações da seção 2', () => {
  const idx = c.melhorias();
  assert.ok(idx.length >= 68, String(idx.length));
  assert.equal(new Set(idx.map((m) => m.id)).size, idx.length);
  for (const m of idx) assert.ok(m.situacao, `${m.id}: situação "${m.situacaoTexto}" fora da seção 2`);
  const r = contexto.buscarNoGit('vamos implementar o kanban dos atendimentos com colunas', 10);
  assert.ok(r.some((i) => i.ns === 'melhorias'), JSON.stringify(r.map((i) => i.id)));
});

// MEL-067: branches empilhadas. validarBase é pura; os fatos simulam o que baseDaBranch coleta no Git.
const LEGITIMA = {
  candidata: 'feat/base', branch: 'feat/topo', existe: true, ancestral: true, integrada: false, igualAoHead: false,
  srcNaBase: true, problemasPlanoBase: [], planoAtual: '# x\nBase: `feat/base` (PR #1)\n', alvo: null,
};
const vb = (extra) => governanca.validarBase({ ...LEGITIMA, ...extra });

caso('base: branch convencional e ausência da configuração comparam com a master', () => {
  const r = governanca.validarBase({ candidata: null, branch: 'feat/x' });
  assert.equal(r.base, null);
  assert.match(r.motivo, /sem base configurada/);
});

caso('base: branch empilhada legítima usa a base declarada (plano e destino do PR conferem)', () => {
  assert.equal(vb().base, 'feat/base');
  assert.equal(vb({ alvo: 'feat/base' }).base, 'feat/base');
  assert.equal(vb({ alvo: 'origin/feat/base' }).base, 'feat/base');
  assert.equal(governanca.baseDoPlano('# M\n\nBase: `feat/f5-laboratorio` (PR #16, sem merge).'), 'feat/f5-laboratorio');
});

caso('base: branch só de documentos (sem plano) com base legítima não vira marco', () => {
  const r = vb({ planoAtual: null });
  assert.equal(r.base, 'feat/base');
  // Contra a base: só documentos. Contra a master: o src/ da base apareceria e exigiria plano.
  assert.equal(governanca.exigePlano(['docs/desenvolvimento/backlog-melhorias.md', 'ferramentas/portao/comum.cjs']), false);
  assert.equal(governanca.exigePlano(['docs/a.md', 'src/Seceletesc.Api/Program.cs']), true);
});

caso('base: inválida (nome, inexistente, a própria branch, a master) volta para a master', () => {
  for (const extra of [{ candidata: 'qualquer' }, { candidata: 'feat/x;rm -rf' }, { existe: false }, { candidata: 'feat/topo' }, { candidata: 'master' }]) {
    assert.equal(vb(extra).base, null, JSON.stringify(extra));
  }
});

caso('base: não ancestral do HEAD volta para a master', () => {
  const r = vb({ ancestral: false });
  assert.equal(r.base, null);
  assert.match(r.motivo, /não é ancestral/);
});

caso('base: manipulada para esconder alterações volta para a master', () => {
  // Igual ao HEAD: o diff ficaria vazio.
  assert.equal(vb({ igualAoHead: true }).base, null);
  // Base com src/ sem plano válido (ex.: branch criada só para conter as mudanças): o código escaparia do portão.
  const semPlano = vb({ problemasPlanoBase: ['plano do marco ausente'] });
  assert.equal(semPlano.base, null);
  assert.match(semPlano.motivo, /não está coberto/);
  // Base só de documentos não precisa de plano.
  assert.equal(vb({ srcNaBase: false, problemasPlanoBase: ['plano do marco ausente'] }).base, 'feat/base');
  // O plano do marco declara outra base, ou nenhuma: a configuração local sozinha não vale.
  assert.equal(vb({ planoAtual: '# x\nBase: `feat/outra`\n' }).base, null);
  assert.equal(vb({ planoAtual: '# x\nRisco: alto\n' }).base, null);
});

caso('base: revisão da branch anterior não vale como revisão deste marco', () => {
  const plano = PLANO_OK;
  const ler = (p) => (p.endsWith('base.md') ? 'Revisão do marco base: seguranca, guardiao-regras' : 'Revisão do marco topo: seguranca, guardiao-regras');
  const comBase = (registro) => plano.replace('docs/desenvolvimento/revisoes/teste.md', registro);
  const opc = { fase: 'conclusao', revisores: ['seguranca'], marco: 'topo', existe: () => true, ler, alteradosNaBranch: ['docs/desenvolvimento/revisoes/base.md', 'docs/desenvolvimento/revisoes/topo.md'] };
  assert.ok(governanca.validarPlano(comBase('docs/desenvolvimento/revisoes/base.md'), opc).some((p) => p.includes('citando "topo"')));
  assert.deepEqual(governanca.validarPlano(comBase('docs/desenvolvimento/revisoes/topo.md'), opc), []);
});

caso('base: alteração do destino do PR é conferida', () => {
  // Para a master: compara com a master (conservador).
  assert.equal(vb({ alvo: 'master' }).base, null);
  assert.match(vb({ alvo: 'master' }).motivo, /aponta para a master/);
  // Para uma terceira branch: recusada.
  assert.equal(vb({ alvo: 'feat/outra' }).base, null);
  assert.equal(autorizacao.destinoDoPr('gh pr create --draft --base feat/f5-laboratorio --title x'), 'feat/f5-laboratorio');
  assert.equal(autorizacao.destinoDoPr('gh pr create -B feat/a -d'), 'feat/a');
  assert.equal(autorizacao.destinoDoPr('gh pr create --base=feat/b'), 'feat/b');
  assert.equal(autorizacao.destinoDoPr('gh pr create --draft --title x'), 'master');
  assert.equal(autorizacao.destinoDoPr('gh pr ready 5'), null);
});

caso('base: dependência já incorporada à master compara com a master', () => {
  const r = vb({ integrada: true });
  assert.equal(r.base, null);
  assert.match(r.motivo, /já integrada/);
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
console.log(`\n${casos.length - falhas} de ${casos.length} testes do portão OK.`);
process.exitCode = falhas === 0 ? 0 : 1;
