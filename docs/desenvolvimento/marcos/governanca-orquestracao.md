# Marco: governança de orquestração do desenvolvimento

Branch: `chore/governanca-orquestracao` (sem mudança em `src/`: o plano não é exigido pelo portão; foi feito para aplicar o processo à própria mudança)
Risco: médio

## 1. Contexto consultado

- Pedido do Victor de 2026-11-30.
- Decisões 15 (Ruflo coordena), 17 (CI, sem aprovação manual), 33 (Ruflo não sai) e 34 (envio desligado, nada real).
- `qualidade.md`, que ainda autorizava merge com CI verde: contradiz o pedido e foi corrigido.
- `portao.md` e scripts do portão; `.claude/settings.json`; `.mcp.json`; Ruflo 3.80.6 instalado (`node_modules`).
- Revisões M1, M1b e M1c; tarefas e swarm do Ruflo; log do portão; históricos de sessão.

## 2. Dependências

- Portão existente (hooks `SessionStart`, `UserPromptSubmit`, `PreToolUse`, `Stop`) e CI. Nenhuma dependência nova.
- PR #13 (M1c) aberto, anterior à governança. O CI de um PR roda o workflow da própria branch, então o #13 não é afetado enquanto não receber a master. Se receber, precisa de um plano, declarado como retroativo.
- A M2 vai usar este processo.

## 3. Impactos e casos extremos

- **Bloqueio de edição em `src/`:** não pode travar o trabalho sem plano. Testes e documentos ficam livres, a mensagem do bloqueio diz o que falta e o modelo do plano é curto.
- **Edição na master:** bloqueada para `src/`.
- **Falha de Git ou do Ruflo dentro do hook:** o Ruflo é só registro (falha não bloqueia). A ausência do Git deixa a lista de alterados vazia, e aí o plano não é exigido; o CI continua cobrindo.
- **Operações sensíveis:** pedem confirmação, não são negadas. O Victor continua podendo autorizar no momento.
- **Comando comum** (`git push` de branch, `gh pr view`): não pode pedir confirmação. Isso é coberto por teste.
- **CI de PR sem `src/`:** passa sem plano. Isenção nova é recusada.
- **Regras do produto:** nada muda em `docs/business-rules/` nem nas invariantes.

## 4. Revisão preventiva

- Não houve revisão de `arquiteto` nem de `seguranca` sobre o desenho antes da implementação. As duas revisões foram feitas sobre o mecanismo pronto, antes do PR (seção 8).
- É o mesmo padrão que a auditoria aponta; está registrado em RT-008.

## 5. Decisões humanas

Nenhuma pendente. O pedido do Victor definiu o escopo, os limites de autonomia e as restrições (sem M2, M3, merge ou conexão real).

## 6. Plano e critérios de aceitação

- [x] `docs/governanca-orquestracao.md` com as regras G1 a G12, processo por marco proporcional ao risco e limites de autonomia
- [x] Regras carregadas pelo ambiente: `CLAUDE.md` importa o documento e o `AGENTS.md` o resume, com os comandos
- [x] Hook bloqueia editar `src/` sem plano pronto, comprovado no próprio Claude Code (edição recusada nesta sessão)
- [x] Hook pede confirmação humana nas operações da seção 4 e bloqueia PR sem plano concluído e testes
- [x] CI confere o plano em todo PR com `src/`
- [x] Ruflo registra o ciclo do marco (memória `marcos` e tarefa) e indexa governança, pendências e retrabalho
- [x] Auditoria dos PRs #11 a #13 com evidências; registro de retrabalho iniciado
- [x] Testes do portão (unitários e mutação) e prova com as verificações da governança

## 7. Agentes

- **Principal:** desenho, implementação e auditoria.
- **`arquiteto` e `seguranca`:** revisão do mecanismo antes do PR.
- **Ruflo:** memória (governança, pendências, retrabalho, marcos) e tarefa do marco de prova.

## 8. Evidências

- Testes do portão: 20 de 20, inclusive o que confere todo comando de `ComandosAdministracao.cs`.
- Mutação: 16 de 16 mutantes mortos.
  - Primeira rodada: risco alto, decisão pendente, critérios abertos, sem risco, revisor no registro, exige plano, merge, testes antes do PR.
  - Depois da revisão: risco mínimo, registro da branch, critério vazio, proporcionalidade, normalização do `git -C`, PR prevalece, `habilitar-envio`, chave global.
- CI simulado localmente:
  - nesta branch, passa (sem `src/`);
  - na branch da M1c (10 arquivos em `src/`, sem plano), falha com "plano ausente" e "plano não criado neste PR".
- Testes .NET: não rodaram nesta máquina, porque o Docker estava parado. Esta mudança não toca `src/` nem `tests/`; o CI roda a suíte completa.
- Prova: `node ferramentas\portao\prova.cjs`, 16 de 16, sendo 5 da governança.
- Hook real: edição de `src/Seceletesc.Api/Program.cs` recusada pelo Claude Code nesta branch sem plano de marco.
- Ruflo:
  - tarefa `implementation` "Marco feat/prova-governanca" em `ruflo task list`;
  - memória `marcos` com o estado "planejado".
- Revisão: `docs/desenvolvimento/revisoes/2026-11-30-governanca.md`.

## 9. Problemas e retrabalho

- A CLI do Ruflo recusa o tipo de tarefa `feature`, que é o tipo usado pelo MCP na F0–F3. Corrigido para `implementation`; a prova pegou a falha.
- Heredoc do Bash converteu `\n` em quebra de linha em dois scripts. Corrigido com edição direta; a armadilha já estava na memória.
- Revisão preventiva ausente: RT-008.
