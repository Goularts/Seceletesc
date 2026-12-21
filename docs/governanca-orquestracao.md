# Governança de orquestração do desenvolvimento

Regras permanentes de como as demandas de desenvolvimento do Seceletesc são planejadas, coordenadas, executadas e concluídas. Valem para todo agente (Claude Code, Codex ou outro) e são aplicadas por mecanismos verificáveis: hooks do portão, CI e memória do Ruflo (seção 6).

**Objetivo:** evitar perguntas repetidas, decisões fragmentadas, retrabalho, PRs corretivos previsíveis e supervisão humana desnecessária, sem reduzir a segurança, a rastreabilidade nem o controle do Victor sobre o que é dele decidir.

Estas regras tratam do **processo de desenvolvimento**. Não alteram nem flexibilizam as regras do produto (`docs/business-rules/`), as invariantes nem as decisões em `docs/project-context.md`.

## 1. Regras obrigatórias

G1. Antes de perguntar ao Victor, consulte as decisões estabelecidas e pendentes (`docs/project-context.md`), as regras (`docs/business-rules/`), as regressões e os registros de revisão. Se a resposta já existe, aplique; se a pergunta já está pendente, não a repita: referencie o item.
G2. Decisão aprovada não se reabre sem justificativa técnica nova ou mudança relevante de contexto, explicada na pergunta.
G3. Questão puramente técnica dentro das regras e autorizações existentes é resolvida pelo agente, registrada no plano e informada no relatório; não vira pergunta.
G4. Antes de implementar um marco, antecipe e agrupe numa única consulta todas as decisões humanas relacionadas (inclusive as consequências previsíveis da mudança: outros números, outras empresas, estados intermediários, reativação, dados antigos). Nada de decisões em série a cada PR.
G5. Antes de desenvolver, identifique dependências, impactos, riscos, casos extremos e critérios de aceitação verificáveis, no plano do marco (seção 3).
G6. Agentes especializados têm responsabilidade definida no plano (seção 5). A coordenação é registrada no Ruflo (tarefa e memória do marco).
G7. A revisão preventiva (arquitetura, regras e segurança, proporcional ao risco) acontece sobre o plano, antes do código; a revisão final acontece sobre a implementação. As duas são registradas.
G8. Omissão previsível não vira PR corretivo: o que a revisão preventiva ou o plano deveriam ter coberto é tratado no mesmo marco, antes do PR.
G9. Todo retrabalho (achado de revisão final que a preventiva deveria ter pegado, decisão que precisou ser pedida depois, PR corretivo) é registrado com a causa e a correção do processo em `docs/desenvolvimento/retrabalho.md`.
G10. Conclusão exige evidência verificável. Antes do PR: testes do portão aprovados sobre o código atual, registro de revisão com a disposição de cada achado e critérios de aceitação marcados. Antes de pedir o merge: CI verde. "Feito" sem evidência não é feito.
G11. Ao Victor só vão as decisões que dependem de autoridade humana (seção 4), consolidadas, com contexto, opções e recomendação.
G12. As etapas são proporcionais ao risco (seção 3): mudança pequena não carrega a burocracia de um marco.
G13. Todo pedido de evolução do produto é confrontado com o backlog de melhorias (`docs/desenvolvimento/backlog-melhorias.md`) antes de virar implementação: duplicado é vinculado, complemento é acrescentado com a origem, conflito é registrado. O backlog é atualizado ao planejar, ao implementar, ao concluir e ao homologar, e nenhum registro é apagado (concluído, incorporado, superado ou adiado continua no arquivo). O backlog versionado é a referência; a memória do Ruflo é só cópia para busca. Melhoria relacionada não é obrigatória no mesmo marco: cada uma avança quando as dependências que ela efetivamente precisa estão atendidas.
G14. A continuidade entre agentes fica no repositório, não na memória de um modelo, no histórico de uma conversa ou no Ruflo. Ao concluir uma entrega (lote, PR, marco) e nos checkpoints durante o trabalho, o agente atualiza `docs/desenvolvimento/ESTADO-ATUAL.md` de forma incremental e só com o que foi verificado. O `docs/desenvolvimento/MAPA-TECNICO.md` muda só quando a arquitetura muda. Procedimento: `docs/desenvolvimento/PROTOCOLO-HANDOFF.md`; entrada para qualquer ferramenta: `docs/CONTEXTO-PARA-AGENTES.md` e `docs/desenvolvimento/PROMPT-RETOMADA.md`.

## 2. Fontes e onde cada coisa fica

| O quê | Onde (fonte de verdade: Git) |
|---|---|
| Decisões estabelecidas e pendentes | `docs/project-context.md` |
| Regras do produto | `docs/business-rules/` |
| Plano de cada marco | `docs/desenvolvimento/marcos/<branch sem prefixo>.md` (modelo em `MODELO.md`) |
| Revisões e disposições | `docs/desenvolvimento/revisoes/` |
| Regressões | `docs/desenvolvimento/regressoes.md` |
| Retrabalho e correção do processo | `docs/desenvolvimento/retrabalho.md` |
| Áreas, regras e revisores por arquivo | `docs/desenvolvimento/mapa-impacto.json` |
| Estado operacional do trabalho e checkpoints de troca de agente | `docs/desenvolvimento/ESTADO-ATUAL.md` (protocolo em `PROTOCOLO-HANDOFF.md`) |
| Melhorias pedidas (situação, homologação, prioridade, duplicidades) | `docs/desenvolvimento/backlog-melhorias.md` (procedimento na seção 1 do próprio arquivo) |

A memória do Ruflo guarda cópias para busca por significado (namespaces `decisoes`, `invariantes`, `regressoes`, `governanca`, `pendencias`, `retrabalho`, `melhorias`) e o ciclo de cada marco (namespace `marcos` e tarefas do Ruflo).

## 3. Processo por marco

**Marco** = mudança de código da aplicação (`src/`). Branch `feat/...` ou `fix/...` (conferido); o plano fica em `docs/desenvolvimento/marcos/<nome da branch sem o prefixo>.md` (barras internas viram `--`). Mudanças só em documentos, testes ou ferramentas não exigem plano.

**PR em rascunho** (`gh pr create --draft`) exige só as seções de implementação, para o CI entrar cedo. Ao sair do rascunho (`gh pr ready`), exige a conclusão.

**Desenvolvimento empilhado** (decisão do Victor, 2026-12-21; substitui a regra do MEL-061 "nenhum marco com código antes do merge do #16"): um marco pode começar sobre uma branch ainda sem merge, desde que:
- a dependência esteja declarada na linha `Base:` do plano e configurada com `git config branch.<branch>.portao-base <base>` (seção 6, "Branches empilhadas");
- o PR aponte para a branch de baixo, e não para a `master`;
- a governança do marco, os testes do portão e a revisão sejam cumpridos como em qualquer marco;
- o CI de cada camada esteja verde antes de pedir o merge.

O merge continua dependendo de autorização explícita do Victor para cada PR, em ordem, de baixo para cima.

| Etapa | O que produz | Quando é conferida |
|---|---|---|
| 1. Consulta ao contexto, às decisões e ao backlog de melhorias | seção 1 do plano, com a linha `Melhorias:` | antes de editar `src/` (hook) |
| 2. Dependências | seção 2 | antes de editar `src/` |
| 3. Impactos e casos extremos | seção 3 | antes de editar `src/` |
| 4. Revisão preventiva de regras e segurança | seção 4 (quem revisou o plano e o que mudou) | antes de editar `src/` |
| 5. Decisões humanas consolidadas | seção 5 (nenhuma pendente) | antes de editar `src/` |
| 6. Plano com critérios de aceitação | seção 6 (itens `- [ ]`) | antes de editar `src/` |
| 7. Distribuição entre agentes | seção 7 | antes de editar `src/` |
| 8. Execução, testes e revisão final | código, testes, registro de revisão | antes do PR (hook) e no CI |
| 9. Evidências, problemas e retrabalho | seções 8 e 9; `retrabalho.md` | antes do PR e no CI |

**Proporcionalidade** (linha `Risco:` do plano):

| Risco | Quando | Seções exigidas | Revisão preventiva exigida |
|---|---|---|---|
| alto | toca invariantes, envio, isolamento, dados protegidos, conhecimento, migrações, autenticação | todas | `seguranca` e `guardiao-regras` (e `arquiteto` se for estrutural) |
| médio | lógica nova sem tocar as áreas acima | todas | ao menos um revisor |
| baixo | correção pontual, refatoração sem mudança de comportamento | 1, 3, 6 (e 8, 9 na conclusão) | revisor ou "dispensada: <motivo>" |

O risco declarado não pode ficar abaixo do mínimo das áreas alteradas (campo `riscoMinimo` do `mapa-impacto.json`): quase todo `src/` é alto, e a API é ao menos médio.

As seções podem ser curtas; o que se exige é que existam e sejam verdadeiras.

## 4. Limites de autonomia

**O agente decide sozinho** o que é técnico e respeita o escopo e as regras aprovadas: arquitetura interna, código, testes, refatoração, ferramentas locais, ordem de trabalho, abertura de PR.

Esta é a única lista do que precisa de confirmação no desenvolvimento (`qualidade.md`, seção 2, aponta para cá).

**O agente pede autorização** para mudanças materiais. "Material" é o que muda o que o produto faz para clientes ou empresas, o que expõe ou move dados, o que custa, ou o que não se desfaz. Exemplos: um novo dado pessoal guardado, um novo papel ou permissão, um serviço externo, um mecanismo de autenticação. Escolhas internas (estrutura de classes, índice, biblioteca já aprovada, ordem de migrações) não são materiais. As categorias:

- comportamento do chatbot ou regras em `docs/business-rules/`;
- segurança, privacidade ou dados pessoais;
- custos, contratação ou infraestrutura externa;
- permissões e acessos;
- escopo do marco ou da etapa;
- arquitetura além do plano aprovado;
- operações irreversíveis.

**Nunca autorizadas implicitamente** (exigem autorização explícita do Victor para cada caso, salvo delegação futura específica e registrada):

- merge de PR;
- conexão real com a Meta;
- ativação de envio;
- alteração em produção;
- uso de credenciais reais;
- revogação de acessos;
- mudança nas invariantes do projeto;
- recriar o banco do laboratório (sempre, independentemente da D-LAB-1), contratar ou usar serviço pago, force push, reescrita de histórico e exclusão de branches (decisão 82).

Uma autorização vale para a operação pedida, não para as seguintes.

**Delegações registradas** (autorização explícita do Victor que cobre uma classe de operações, com escopo fechado):

| Id | Data | Quem executa | O que cobre | Condições (todas, antes de cada operação) | Como é aplicada |
|---|---|---|---|---|---|
| D-LAB-1 | 2026-12-03 (decisão 55, Q-F5-0) | só `node ferramentas\laboratorio\laboratorio.cjs` | conectar contas fictícias, registrar credenciais fictícias, autorizar e habilitar números fictícios, ligar o envio geral só no servidor do laboratório, criar e preparar o banco do laboratório, preparar dados de simulação (recriar saiu pela decisão 82) | ambiente `Laboratorio`; banco `seceletesc_lab`; marcador do banco igual ao da instância registrada em `.local/laboratorio/instancia.json` (contêiner, host de loopback, porta); prefixo `lab-` em números e contas, gerado pela própria ferramenta; credencial fictícia gerada pela ferramenta; servidor do laboratório com transporte sem rede e escuta só em loopback; segredos gerados em `.local/laboratorio` | o portão (`autorizacao.cjs`) reconhece só esse comando, sozinho na linha, como delegado e registra o uso; qualquer outra operação sensível no mesmo comando continua pedindo confirmação. A ferramenta confere as condições antes de cada operação e para na primeira que falhar. Testes positivos e negativos no portão e na ferramenta |

Decisão 82 (2026-12-17; ampliada em 2026-12-21): `recriar` sai da D-LAB-1 e exige autorização explícita do Victor a cada vez, independentemente de delegações anteriores; `preparar`, `iniciar` e `situacao` continuam delegados. Desde 2026-12-21 o portão aplica: `autorizacao.cjs` pede confirmação para `laboratorio.cjs recriar` em qualquer forma (sozinho, com caminho absoluto, encadeado, em outra linha), com testes positivos e negativos em `testes-unitarios.cjs`.

Fora do escopo de uma delegação, tudo acima continua valendo. Delegação não se estende por analogia a outros comandos nem a ambientes reais.

## 5. Agentes e responsabilidades

| Agente (`.claude/agents/`) | Responsabilidade | Quando entra |
|---|---|---|
| `arquiteto` | abordagem, dependências e impacto estrutural | revisão preventiva de marcos estruturais |
| `guardiao-regras` | aderência às regras A e B, lacunas funcionais | revisão preventiva (risco alto) e final |
| `seguranca` | isolamento, dados, envio indevido, injeção | revisão preventiva (risco alto) e final |
| `testes` | testes de regra e adversariais | junto com a implementação, quando há benefício |
| `desenvolvedor` | implementação e correções | quando a divisão de trabalho compensa |
| `supervisor-melhorias` | backlog de melhorias: registro, duplicidades, conflitos, dependências, prioridade, pendências esquecidas, evidências e homologação. Só leitura: entrega propostas, sem autoridade sobre decisões de produto, requisitos, operações sensíveis ou merge | pedido de evolução longo, planejamento e conclusão de marco, revisão periódica do backlog |

O agente principal coordena: abre a tarefa do marco no Ruflo, distribui o que compensa distribuir, consolida achados e responde pela evidência. Revisões de subagentes do mesmo modelo não substituem o CI (qualidade.md, seção 5).

## 6. Como as regras são aplicadas

| Mecanismo | O que garante |
|---|---|
| `CLAUDE.md` importa este documento | o Claude Code carrega estas regras em toda sessão |
| `AGENTS.md` | o Codex e outras ferramentas recebem as regras e os comandos do portão |
| Hook `UserPromptSubmit` (`contexto.cjs`) | a cada pedido: decisões, pendências, regras de governança, retrabalho e melhorias do backlog relacionados (Ruflo + Git) e a situação do plano da branch, com as melhorias que ele cita |
| Hook `PreToolUse` em edições (`impacto.cjs`) | **bloqueia** editar `src/` pelas ferramentas de edição sem plano pronto para implementar (inclui o risco mínimo da área), na master ou fora de branch `feat/`/`fix/` |
| Hook `PreToolUse` em comandos (`autorizacao.cjs`) | **pede confirmação humana** nos comandos que fazem as operações da seção 4 (merge, push forçado ou na master, alteração no GitHub pela `gh api` ou REST, comandos de administração de contas, credenciais, envio, chaves e acessos, chave global de envio, API da Meta, destruição no banco); **bloqueia** abrir PR sem plano concluído e testes aprovados sobre o código atual |
| `permissions.ask` em `.claude/settings.json` | confirmação para `gh pr merge`, para editar `docs/business-rules/**` e para alterar o próprio portão (`.claude/**`, `ferramentas/portao/**`, `.github/**`, `mapa-impacto.json`) e a ferramenta delegada pela D-LAB-1 (`ferramentas/laboratorio/**`), para a delegação não cobrir o que o arquivo passar a fazer depois |
| Hook `Stop` (`verificar.cjs`) | bloqueia encerrar com código sem testes aprovados |
| CI (`governanca.cjs --ci`) | o PR de um marco não passa sem plano concluído, criado ou atualizado no próprio PR, independentemente da ferramenta usada; o validador executado é o da branch de destino |
| Branches empilhadas (`governanca.cjs`, MEL-067) | localmente, a comparação usa a branch de dependência configurada (`git config branch.<branch>.portao-base <base>`) só quando ela for validada. As condições são:<br>- ser ancestral do HEAD;<br>- ser diferente do HEAD;<br>- não estar integrada na `master`;<br>- ter o código coberto pelo plano dela;<br>- ser a mesma da linha `Base:` do plano do marco, quando ele existe;<br>- ser o destino do `gh pr create`, quando informado.<br>Qualquer falha volta para a `master`, como antes. Na conclusão, só conta o registro de revisão que cita o próprio marco. No CI, a base é o destino do PR, e o plano que declara uma base não pode ir para uma terceira branch |
| Rastreabilidade das melhorias (`governanca.cjs`, nas duas fases, no hook e no CI) | a seção 1 do plano tem a linha `Melhorias:` (ids ou "nenhuma"); todo `MEL` citado no plano existe no backlog; os itens da linha não estão aguardando decisão, bloqueados, adiados, superados ou incorporados; antes do PR, já saíram de "Registrada" e "Planejada". Relacionados e dependências não são conferidos como obrigação |
| Ruflo (memória `marcos` + tarefas) | ciclo de cada marco registrado em segundo plano (sem atrasar o hook): planejado e concluído |

Verificação de que tudo isso está ativo: `node ferramentas\portao\prova.cjs`.

## 7. Limites conhecidos

O portão é controle de processo contra omissão e deslize, não barreira contra um agente que queira contorná-lo.

- **Forma, não mérito.** O conteúdo do plano é conferido na forma (seções, risco, revisores, critérios, registros). A qualidade da análise depende do agente e da revisão.
- **Revisão declarada.** "Revisão preventiva feita" é declarada no plano. O portão confere que o revisor exigido está nomeado, não que a revisão aconteceu; o histórico da sessão e o registro de revisão são a evidência auxiliar.
- **Edição pelo terminal.** O bloqueio "antes do código" vale para as ferramentas de edição. Escrita em `src/` por comando de terminal (`Set-Content`, `sed -i`, `git apply`, scripts) não passa pelo hook; antes do PR e no CI, o plano é exigido de qualquer forma.
- **Cobertura dos comandos.** O pedido de confirmação reconhece os comandos e as variações comuns listados no teste (`gh`, `git` com opções globais, REST e GraphQL do GitHub, comandos de administração, Meta). Não reconhece script escrito e executado depois, aliases do shell nem ferramentas do MCP que acessem o GitHub. Alteração em produção e uso de credenciais reais não têm comando próprio hoje; seguem só pela regra.
- **O PR pode mudar o portão.** O CI usa o validador da branch de destino, mas lê o `mapa-impacto.json` e os planos do próprio PR. Editar o portão pede confirmação no Claude Code, e a mudança aparece no diff.
- **Proteção da `master`** (configurada em 2026-12-01, autorizada pelo Victor; comprovada por um push direto recusado com `GH006`, mesmo com conta de administrador):
  - PR obrigatório, sem exigir aprovação de outro usuário;
  - os três checks do CI obrigatórios, com a branch atualizada (`strict`);
  - conversas de revisão resolvidas;
  - force push e exclusão bloqueados;
  - administradores incluídos (`enforce_admins`).
  O passo "Plano do marco" está dentro do check obrigatório "proteção das regras não diminui". A recusa de force push e de exclusão está configurada, mas não foi testada à parte: o push direto já é recusado antes. Testar a exclusão poderia apagar a `master` se a proteção falhasse.
- **Antes da proteção (histórico).** O passo do CI só bloqueia o merge se for exigido por uma regra da branch `master`. Configurar isso é infraestrutura externa e depende do Victor.
- **Modos sem confirmação.** Em execução não interativa ou com as permissões dispensadas, o "ask" não chega a uma pessoa: a operação é recusada ou segue conforme o modo. Esses modos não devem ser usados neste projeto.
- **Ferramentas sem hooks.** O Codex e outras ferramentas dependem de rodar os comandos do `AGENTS.md`; para elas, a garantia automática é o CI.
- **Tarefas do Ruflo.** A CLI 3.80.6 cria e cancela tarefas, mas não as conclui; pelas ferramentas MCP (`task_complete`, `task_update`) a conclusão funciona (conferido em 2026-12-14). Os hooks usam a CLI, então a conclusão do marco fica na memória `marcos`, e a tarefa é atualizada pelo agente com a evidência. O registro é local (`.swarm`, `.claude-flow`, fora do Git); a evidência que vale para todos é o plano no Git.
- **Ids de pendência.** `PEND-xxxxxx` deriva do texto: se o texto de uma pendência mudar, o id muda.
