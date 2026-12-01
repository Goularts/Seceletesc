# Auditoria da orquestração: PRs #11, #12 e #13 (M1, M1b, M1c)

Feita em 2026-11-30 para fundamentar `docs/governanca-orquestracao.md`. Fontes, todas reais e consultáveis:

- PRs no GitHub (`gh pr view 11|12|13`);
- registros de revisão `revisoes/2026-11-27-m1.md`, `2026-11-29-m1b.md` e `2026-11-29-m1c.md` (este último e a migração 0011 estão no PR #13, ainda não integrado);
- tarefas do Ruflo (`.claude-flow/tasks/store.json`) e estado do swarm (`.claude-flow/swarm/swarm-state.json`);
- log do portão (`.claude-flow/data/portao.log`);
- chamadas a subagentes e às ferramentas do Ruflo extraídas dos históricos de sessão do Claude Code (locais, fora do repositório; os números dos PRs vêm do GitHub).

Nenhum benefício é atribuído sem uma dessas evidências. As conclusões sobre o que "teria sido evitado" são avaliação, não fato.

## 1. Quem participou

| PR | Data | Tamanho | Subagentes chamados | Ruflo |
|---|---|---|---|---|
| #11 M1 | 27–28/11 | 1 commit, +1618/−143 | `seguranca`, `guardiao-regras` (27/11 22:49, depois da implementação) | hooks do portão; nenhuma tarefa nem swarm |
| #12 M1b | 28–29/11 | 1 commit, +372/−92 | `seguranca`, `guardiao-regras` (28/11 15:01, depois da implementação) | hooks do portão; nenhuma tarefa nem swarm |
| #13 M1c | 29/11 | 1 commit, +791/−129 | `guardiao-regras`, `seguranca` (29/11 14:35, depois da implementação) | hooks do portão; uma leitura de memória (`estado-projeto`, chave inexistente) |

Fatos verificados:

- O registro de tarefas do Ruflo tem 6 tarefas, todas de F0 a F3 (até 25/11 12:45, `task_create`/`task_complete` pelo MCP). **Não há tarefa da M1, M1b nem M1c.**
- O swarm iniciado em 25/11 (`star`, até 3 agentes) tem `agents: []` e `tasks: []`.
- `arquiteto`, `testes` e `desenvolvedor` não foram chamados em nenhum dos três PRs. O `arquiteto` só aparece nas revisões das regras e do plano técnico (25/11).
- O portão rodou de verdade:
  - 55 eventos entre 27 e 29/11: consultas antes da tarefa, impacto antes de editar, verificação no fim, testes;
  - 2 bloqueios do `Stop` que obrigaram a rodar os testes, ambos registrados na sessão.

**Conclusão:** nos três PRs, o Ruflo forneceu contexto (decisões e regressões a cada pedido), mostrou o impacto ao editar e cobrou testes ao final. Ele **não coordenou** o desenvolvimento: não houve plano registrado nele, distribuição de tarefas nem revisão antes do código. A coordenação foi do agente principal, sem registro, e as revisões foram só depois da implementação.

## 2. O que foi antecipado e o que só apareceu depois

| Item | Antecipado? | Evidência |
|---|---|---|
| Separação das três etapas (conexão, autorização, envio) e envio desligado | sim, no plano 4.13 aprovado antes da M1 | decisão 34 |
| Validação de chave sob RLS e sessão do pool (P1, P2 da M1) | não; os testes pegaram durante a implementação | revisão da M1, REG-019 |
| Empresa com vários números: conversa e número de saída (G1 da M1) | não; a revisão final apontou como lacuna funcional | virou as decisões 35 e 38 e o PR #12 inteiro |
| Mensagem em número inativo (G2 e S6 da M1) | não | virou a decisão 36, no PR #12 |
| Desconectar a conta mantém a autorização (S4 da M1) | não | virou a decisão 37 |
| Conhecimento do cliente entre números (S1 da M1b) | não; consequência direta da decisão 35 | virou a decisão 39 e o PR #13 |
| Contexto e sinal no painel na reativação (S2, S3 e G2 da M1b) | não; consequência direta da decisão 36 | viraram as decisões 40 e 41, no PR #13 |
| Número desligado durante a geração (S4 da M1b) | não; a revisão final pegou | corrigido no #12 antes do merge |
| Mensagem já na fila descartada depois da reativação (G2 da M1c) | não; a revisão final pegou um defeito introduzido | corrigido no #13 antes do PR |
| Oráculo entre empresas por função da supervisão (S1 da M1c) | não | migração extra 0011 no mesmo PR |

## 3. Decisões que poderiam ter sido agrupadas

As decisões 35 a 41 nasceram de uma única premissa da decisão 34: cada empresa tem vários números. Foram pedidas ao Victor em três rodadas:

1. 35 a 38, depois da M1;
2. 39 a 41, depois da M1b;
3. três novas pendências depois da M1c.

Avaliação: uma análise antecipada dos casos de "vários números" provavelmente teria levantado na preparação da M1:

- conversa por número;
- número inativo;
- desconexão;
- conhecimento por número;
- reativação;
- sinal no painel.

Isso cabia numa só consulta, antes de qualquer código.

## 4. Retrabalho evitável

- **PR #12** existiu para aplicar decisões que poderiam ter sido tomadas antes do #11. A M1 implementou a saída "pelo último número" (migração 0007 e trigger), e a M1b desfez isso: trocou a restrição na 0009, removeu `AtualizarNumeroDaConversaAsync` e reescreveu 12 testes de webhook.
- **PR #13** existiu para três consequências diretas das decisões 35 e 36.
- **Migrações de ajuste no mesmo marco** (0008 e 0011). Parte vem da regra de nunca editar migração já aplicada no banco local; parte, de achados que uma revisão preventiva do desenho poderia ter antecipado (S4 e S7 da M1, S1 da M1c). A falha de validação de chave sob RLS (P1) foi pega pelos testes, como deve ser.
- **Testes reescritos em série:**
  - os helpers `NumeroAsync` e `NumeroPadrao` (M1b) e o alinhamento de relógio (M1c) surgiram como correções depois de falhas;
  - não havia revisão do impacto nos testes existentes antes de implementar.

## 5. Melhorias necessárias para a M2

1. Plano do marco antes do código, com casos extremos de filas e reenvio:
   - envio com resultado incerto;
   - concorrência entre trabalhadores;
   - equidade entre empresas;
   - eventos de conta da Meta;
   - eventos recusados;
   - pausa e reativação;
   - resposta aprovada antes da pausa (S4 da M1c, adiado para a M2).
2. Revisão preventiva do plano por `arquiteto`, `seguranca` e `guardiao-regras`, porque o risco é alto (envio).
3. Uma consulta ao Victor, consolidada, com tudo o que a M2 exige dele, antes de implementar.
4. Tarefa e ciclo do marco no Ruflo (memória `marcos`), para que a coordenação fique registrada.
5. `testes` escrevendo os testes de regra das filas em paralelo ao `desenvolvedor`, quando houver benefício.
6. Registro de retrabalho ao final, com a causa de cada achado tardio.
