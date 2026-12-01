# Revisão da governança de orquestração: disposição dos achados

Mudança: `docs/governanca-orquestracao.md` e mecanismos do portão (branch `chore/governanca-orquestracao`). Revisores: `arquiteto` (1 bloqueante) e `seguranca` (1 bloqueante, o mesmo). As duas revisões foram feitas sobre o mecanismo pronto, não sobre o desenho (RT-008).

**Disposições possíveis:** corrigido (com evidência), aceito como risco (com motivo), adiado (com etapa), rejeitado (com motivo), pendente de decisão do Victor.

## Segurança

| # | Achado | Disposição |
|---|---|---|
| S1 | **Bloqueante.** A regra de ativação de envio procurava `alterar-envio`, que não existe (os comandos reais são `habilitar-envio`, `desabilitar-envio` e outros). O teste validava o comando inexistente | **Corrigido.** Lista `COMANDOS_SENSIVEIS` com os comandos reais (envio, autorização, contas, credenciais, chaves, supervisores, papéis) e a chave global `EnvioHabilitado`. Teste novo lê a lista de comandos de `ComandosAdministracao.cs` e falha se algum comando ficar sem classificação |
| S2 | Variações que escapavam do pedido de confirmação | **Corrigido em parte.** Cobertos e testados: `gh.exe` e caminho completo; `git -C`, `-c`, `--no-pager`; `-fu`; `--mirror`; `--delete`; refspec `x:master` e `:master`; `gh api` com `-f`/`--input`/`--method=`; GraphQL `mergePullRequest`; REST com `curl`/`Invoke-RestMethod`; `gh auth token`; `gh alias set`. **Aceito e documentado** (seção 7): scripts escritos e executados depois, aliases do shell, ferramentas do MCP |
| S3 | Comando com PR e operação sensível recebia "ask" em vez de "deny" | **Corrigido.** A negação por falta de plano prevalece; com o plano completo, a parte sensível ainda pede confirmação. Testado |
| S4 | No CI, erro do git virava "sem código, sem plano" | **Corrigido.** `gitObrigatorio` falha o passo |
| S5 | Plano reaproveitado pelo nome da branch; isenção pelo nome | **Corrigido.** No CI, o plano precisa ser criado ou atualizado no próprio PR. Barras internas viram `--` (sem colisão). Lista de isenções removida: o PR #13 roda o CI da própria branch e não é afetado enquanto não receber a master |
| S6 | O PR pode alterar o próprio portão | **Corrigido em parte.** O CI executa o validador da branch de destino. Editar o portão pede confirmação (`permissions.ask`). **Aceito e documentado**: o PR ainda fornece `mapa-impacto.json` e os planos, e o check não é obrigatório no GitHub sem regra da `master` (decisão do Victor, ver relatório) |
| S7 | `SRC/` em maiúsculas; edição pelo terminal | **Corrigido** (maiúsculas). **Aceito e documentado** (terminal) |
| S8 | Detecção de "pendente" fraca | **Corrigido em parte.** Também "a definir", "em aberto" e "aguardando"; "nenhum" só no começo da linha. O resto continua sendo conferência de forma (seção 7) |
| S9 | Falha aberta, tempo do hook, HEAD destacado, modos sem confirmação | **Corrigido**: registro no Ruflo em segundo plano, fora do caminho do hook, com nova tentativa se falhar; mensagem própria para HEAD destacado. **Aceito e documentado**: modos sem confirmação e falha aberta por exceção (o CI cobre o PR) |
| S10 | Segredos e logs | Sem achado. O log grava motivo e decisão, nunca o comando |

## Arquitetura

| # | Achado | Disposição |
|---|---|---|
| A1 | Igual a S1 | Ver S1 |
| A2 | Portão editável sem confirmação; CI roda a versão do PR | Ver S6 |
| A3 | "Antes do código" vale só para ferramentas de edição | **Aceito e documentado** (seção 7) |
| A4 | Registro de revisão antigo satisfazia a conclusão | **Corrigido.** O registro precisa ter sido criado ou alterado na branch. Testado |
| A5 | Isenção reutilizável | Ver S5 (isenção removida) |
| A6 | Ruflo síncrono no hook, falha silenciosa, registro pouco usado | **Corrigido**: segundo plano, nova tentativa, arquivo editado passado ao registro (a prova pegou o defeito de registro sem `src/`). **Aceito**: a CLI não conclui tarefas, então a conclusão fica na memória; o registro é local e a evidência que vale para todos é o plano no Git (seção 7) |
| A7 | A prova poluía o Ruflo e deixava de exercitar o registro | **Corrigido.** A prova limpa estado, memória e tarefa antes e depois, e registra em primeiro plano |
| A8 | Proporcionalidade declarada mas não aplicada; risco autodeclarado | **Corrigido.** Risco baixo exige só as seções 1, 3 e 6 (mais 8 e 9 na conclusão). Novo campo `riscoMinimo` no mapa de impacto: o risco declarado não fica abaixo dele. Testado |
| A9 | Rascunho bloqueado; CI só no fim | **Corrigido.** `--draft` exige a fase de implementação; o CI usa o estado de rascunho; `ready_for_review` acrescentado aos gatilhos |
| A10 | Incoerências: fluxo de `qualidade.md`, duas listas de confirmação, G10 impossível, prefixo não conferido | **Corrigido.** Fluxo obrigatório em `qualidade.md`; lista única na seção 4, com o que é "material"; G10 separa o antes do PR e o antes do merge; prefixo `feat/`/`fix/` conferido |
| A11 | `gh pr new`, `--method=`, refspec, falso positivo `master-x`, comando composto | **Corrigido** (testado) |
| A12 | `GITHUB_HEAD_REF` aceito fora do CI | **Corrigido.** Só com `GITHUB_ACTIONS=true` |
| A13 | Ids `PEND-n` posicionais | **Corrigido.** Id pelo conteúdo |
| A14 | Critério vazio aceito | **Corrigido.** O resto é conferência de forma (seção 7) |
| A15 | Passo no job de cobertura; check não obrigatório | **Aceito**: o job tem o histórico completo de que o passo precisa. Exigir o check na `master` depende do Victor |
| A16 | Ressalvas da auditoria (M1c no PR #13, contrafactual, RT-002, RT-004) | **Corrigido** na auditoria e no registro de retrabalho |
