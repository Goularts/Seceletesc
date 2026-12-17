# Protocolo de troca de agente

Como iniciar, interromper e encerrar uma sessão sem perder contexto, em qualquer ferramenta: Claude Code, Codex, Grok ou outra. A continuidade fica no Git, não na memória de um modelo, no histórico de uma conversa ou no Ruflo.

## 1. Ao iniciar uma sessão

1. Leia `AGENTS.md`, que é carregado sozinho pelo Codex e, por meio do `CLAUDE.md`, pelo Claude Code.
2. Leia `docs/CONTEXTO-PARA-AGENTES.md`.
3. Leia `docs/desenvolvimento/ESTADO-ATUAL.md`, principalmente a seção 9 (checkpoint), se houver trabalho interrompido.
4. Confira o Git. Se ele divergir do `ESTADO-ATUAL.md`, vale o Git: corrija o arquivo.

   ```cmd
   git status
   git branch --show-current
   git log --oneline -5
   gh pr list --state open
   ```

5. Abra o plano do marco ativo (`docs/desenvolvimento/marcos/<branch sem prefixo>.md`) e os itens do backlog citados nele.
6. Ache os arquivos da tarefa em `docs/desenvolvimento/MAPA-TECNICO.md`.
7. Consulte as regras e decisões aplicáveis: `node ferramentas\portao\contexto.cjs --consulta "tarefa"`, ou busque em `docs/project-context.md` e `docs/business-rules/`.
8. Continue a tarefa autorizada de onde parou. Não refaça o planejamento já registrado e não peça ao Victor decisão que já está no `project-context.md` (G1, G2).

Se não houver tarefa autorizada no `ESTADO-ATUAL.md` (seção 7) nem no pedido atual, **pergunte ao Victor**. Não invente trabalho.

## 2. Checkpoints durante o trabalho

Nem todo provedor avisa antes de atingir o limite de uso. Por isso, o checkpoint é feito **depois de cada etapa relevante**, não só no fim:
- plano do marco pronto;
- implementação de uma parte;
- testes aprovados;
- revisão registrada;
- PR aberto.

Também é feito **assim que** houver sinal de limite próximo.

**O checkpoint é:**
1. commit do que está consistente (`git add` com os caminhos e `git commit`); nunca deixe o trabalho só na pasta;
2. seção 9 do `ESTADO-ATUAL.md` preenchida com o modelo abaixo, no mesmo commit ou logo depois.

Código que ainda não compila ou não passa nos testes pode ir num commit marcado `wip:`, só na branch do marco, com a situação descrita no checkpoint. Nunca o leve para a `master` nem para o PR pronto.

## 3. Antes de encerrar uma entrega

Atualize o `ESTADO-ATUAL.md`, alterando só as seções que mudaram:
- o que foi feito e os commits (`git log --oneline` da branch);
- os arquivos principais alterados (ou "ver plano do marco");
- os testes executados, com os números (`testar.cjs`, painel, e2e);
- os defeitos corrigidos (com `REG-nnn` quando houver) e as decisões tomadas (com o número no `project-context.md`);
- as pendências, os riscos e as limitações verificadas;
- a próxima ação exata;
- as alterações locais não commitadas (o ideal é nenhuma).

Atualize também, conforme o caso:
- o plano do marco (seções 8 e 9);
- o backlog (situação dos `MEL`);
- o `MAPA-TECNICO.md`, só se a arquitetura mudou;
- o `retrabalho.md` e o `regressoes.md`.

Não reescreva o contexto inteiro: a atualização é incremental.

## 4. Modelo do checkpoint (seção 9 do `ESTADO-ATUAL.md`)

```markdown
## 9. Checkpoint em andamento

- Data e agente: 2026-12-18, Codex (exemplo)
- Tarefa: <pedido do Victor, em uma linha> (backlog: MEL-nnn; plano: docs/desenvolvimento/marcos/<arquivo>.md)
- Branch e último commit: <branch> @ <hash curto>
- Feito nesta sessão: <itens>
- Testes: <comando e resultado, ou "não rodados">
- Não commitado: <arquivos, ou "nada">
- Decisões tomadas (técnicas) e pendentes (do Victor): <itens>
- Próximo passo exato: <comando ou arquivo e o que fazer nele>
- Riscos: <itens, ou "nenhum">
```

Quando a tarefa termina, a seção 9 volta a dizer "nenhum checkpoint em andamento".

## 5. Armadilhas conhecidas (verificadas)

| Situação | O que fazer |
|---|---|
| O laboratório no ar trava as DLLs de Debug | pare o servidor que **você** iniciou antes de `dotnet build` ou dos testes de integração (o `testar.cjs` usa Release e não conflita) |
| Saída do `dotnet build` | filtre os erros com `": error "`; o resumo vem em português ("Erro(s)") |
| e2e: atribuir a conversa logo depois da mensagem do cliente | a API recusa com 409 enquanto a IA processa; repita até aceitar (`qa-lote03.spec.ts`) |
| e2e: trocar de usuário | clique em "sair" antes de `entrar`; ao abrir uma janela do simulador, espere a contagem de janelas aumentar |
| e2e com o Ollama | `evidencias.spec.ts` e o teste adversarial do simulador exigem o motor determinístico (`laboratorio.cjs motor laboratorio`) e ficam pulados com o Ollama |
| Migração | nunca edite uma migração aplicada, nem as do laboratório antes do merge: crie a próxima |
| Fim de linha | vários arquivos usam CRLF; preserve o que o arquivo já usa |
| Comandos do laboratório | cada um sozinho na linha (D-LAB-1); `recriar` só com autorização |
| Windows e Git Bash | não redirecione para `NUL` no Bash; nos comandos para o Victor, use a sintaxe do CMD |
| Ruflo | a CLI 3.80.6 não conclui tarefas, então tarefas de marcos antigos aparecem "pending"; a conclusão vale pelo plano no Git |
| Edição protegida | `docs/business-rules/**`, `.claude/**`, `.github/**`, `ferramentas/portao/**`, `ferramentas/laboratorio/**` e `mapa-impacto.json` pedem confirmação no Claude Code; não contorne por script |

## 6. Em cada ferramenta

| Ferramenta | O que muda |
|---|---|
| Claude Code | hooks automáticos (contexto a cada pedido, bloqueio de edição em `src/` sem plano, confirmação de operações sensíveis, verificação de testes no fim), subagentes de revisão em `.claude/agents/` e Ruflo via MCP. A memória privada do Claude não é fonte: o que importa vai para o Git |
| Codex | lê `AGENTS.md`. Não há hooks: rode à mão `contexto.cjs`, `governanca.cjs --fase implementacao`, `impacto.cjs --arquivo`, `testar.cjs` e `governanca.cjs --fase conclusao`. O CI confere o plano em todo PR |
| Grok e outros | o Victor cola o `docs/desenvolvimento/PROMPT-RETOMADA.md` como primeira mensagem; o resto é igual ao Codex |
| Sem Node ou sem Ruflo | os documentos bastam para entender o projeto. Rode `dotnet test` para testar; o portão completo exige Node |

## 7. Responsabilidades

- **Agente em atividade:** mantém o `ESTADO-ATUAL.md` verdadeiro e faz os checkpoints.
- **Supervisor de Melhorias** (`.claude/agents/supervisor-melhorias.md`): só o backlog. Não decide produto nem cuida da continuidade.
- **Victor:** decisões de produto, homologação e autorizações da seção 4 da governança.

Não há agente, serviço ou banco extra para a continuidade.
