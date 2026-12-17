# Estado atual do trabalho

Registro operacional para a troca de agente. **Atualize ao fim de cada entrega relevante** (lote, PR ou marco) e quando a sessão for interrompida no meio de uma tarefa, conforme `PROTOCOLO-HANDOFF.md`. Escreva só o que foi verificado no Git, no GitHub ou numa execução, sempre com a data.

O Git e o GitHub mandam mais que este arquivo. Antes de agir, confirme:

```cmd
git status
git log --oneline -3
gh pr list --state open
```

Se divergirem, corrija este arquivo e registre a divergência na seção 8.

**Última atualização:** 2026-12-17, ao criar a estrutura de continuidade (branch `docs/continuidade-agentes`).

## 1. Onde o trabalho está

| Informação | Situação verificada |
|---|---|
| Branch de trabalho | `docs/continuidade-agentes` (só documentos), criada a partir de `feat/qa-lote05` (`cafc50c`) |
| Último código | `feat/qa-lote05`, commit `cafc50c` (QA Lote 05) |
| `master` | `979d487`, merge do PR #15 (M2) em 2026-12-03. Nada depois disso foi integrado |
| Pilha | cada PR aponta para o anterior: `master` ← #16 ← #17 ← #18 ← #19 ← #20 ← #21 ← #22 ← #23 ← #24 (← PR desta branch). O merge precisa seguir essa ordem, com autorização |
| Base local do portão | `git config branch.feat/qa-lote05.portao-base feat/qa-lote04` (MEL-067). Toda branch nova com `src/` precisa da sua base configurada e da linha `Base:` no plano |
| Alterações locais não commitadas | nenhuma em `feat/qa-lote05` |

## 2. PRs

Todos abertos, sem merge e com os três checks do CI verdes (conferido em 2026-12-17).

| PR | Branch → destino | Conteúdo | Rascunho |
|---|---|---|---|
| #16 | `feat/f5-laboratorio` → `master` | F5 Laboratório | não (o título ainda diz "rascunho") |
| #17 | `feat/mvp-secretaria-ia` → #16 | secretária com IA real (Ollama) e tipos de resposta | sim |
| #18 | `feat/politicas-painel` → #17 | página de Políticas | sim |
| #19 | `docs/backlog-melhorias` → #18 | backlog, Supervisor de Melhorias, portão com pilha | sim |
| #20 | `feat/qa-lote01` → #19 | QA Lote 01 (migrações 0016 e 0017) | sim |
| #21 | `feat/qa-lote02` → #20 | QA Lote 02 | sim |
| #22 | `feat/qa-lote03` → #21 | QA Lote 03 (0018) | sim |
| #23 | `feat/qa-lote04` → #22 | QA Lote 04 (0019) | sim |
| #24 | `feat/qa-lote05` → #23 | QA Lote 05 (0020) | sim |

## 3. Último lote: QA Lote 05

- **Pedido (2026-12-17):**
  - QA-22, estado coerente entre Políticas e Conhecimento;
  - QA-23, agrupamento por regras, sem IA;
  - QA-24, detalhe do conhecimento em duas partes;
  - QA-25, orientações de resposta;
  - QA-26, pacote de transferência.
- **Decisão nova:** 81 (`docs/project-context.md`).
- **Implementado:** tudo o que foi pedido. Arquivos em `docs/desenvolvimento/qa/qa-lote05-handoff.md`, seção 3.
- **Validado:**
  - portão: domínio 521, arquitetura 16, integração 855;
  - painel: 152 testes;
  - navegador, contra o laboratório com o Ollama: `e2e/qa-lote05.spec.ts` com 4 de 4 e a regressão com 37 aprovados, 7 pulados e 1 falha. A falha era corrida no `qa-lote03`; foi corrigida e passou isolada.
- **Evidências:** `docs/desenvolvimento/marcos/qa-lote05.md`, seção 8; `revisoes/2026-12-17-qa-lote05.md`; capturas em `.local/laboratorio/evidencias/qa-lote05` (fora do Git).
- **Homologação:** pendente; roteiros D a G em `docs/laboratorio/qa-homologacao.md`.

## 4. Implementado × homologado × integrado

| Entrega | Implementada e testada | Homologada pelo Victor | Na `master` |
|---|---|---|---|
| F0 a M2 (PRs #1 a #15) | sim | não há registro de homologação separado; o merge foi autorizado pelo Victor | **sim** |
| F5 Laboratório, MVP da IA, Políticas (PRs #16 a #18) | sim | não registrada | não |
| Backlog e portão com pilha (PR #19) | sim | MEL-068 homologado (aceite, decisão 72); os outros não | não |
| QA Lotes 01 a 05 (PRs #20 a #24) | sim | **não**: todos os MEL ainda "Aguardando homologação" | não |
| Continuidade entre agentes (este trabalho, MEL-088) | documentos | não | não |

A situação de cada melhoria (`MEL-nnn`) está no índice de `docs/desenvolvimento/backlog-melhorias.md`. Em divergência, vale o backlog.

## 5. Pendências

- **Homologação do Victor:** QA Lotes 01 a 05 e QA-01/QA-02 da F5. Roteiros em `docs/laboratorio/qa-homologacao.md`.
- **Merge da pilha #16 a #24,** em ordem, só com autorização.
- **Decisões funcionais em aberto:** `docs/project-context.md`, "Decisões pendentes". Exemplos: retenção e LGPD (MEL-047), autenticação de produção (MEL-046), mídia e áudio.
- **Anotado e sem implementação** (backlog, histórico de 2026-12-17):
  - remover o código sem uso do agrupamento do lote 04 (MEL-082);
  - ler o agrupamento numa transação só e reconhecer "regra geral × exceção" (MEL-084);
  - teste de natureza mais forte (MEL-086).
- **Limites conhecidos** (lote 05): `qa-lote05-handoff.md`, seção 2.

## 6. Bloqueios

| Bloqueio | Depende de |
|---|---|
| merge de qualquer PR | autorização explícita do Victor |
| M3, número real, Meta e envio real | autorização do Victor (decisões 31 e 34) |
| ondas 3 e 4 do backlog (cadastros, configuração da IA) | homologação do QA-01 e QA-02 e desenho de UX (backlog, seção 8) |
| e2e `evidencias` e o teste adversarial do simulador | exigem o motor determinístico; com o Ollama ficam pulados (limite do ambiente) |

## 7. Próxima ação

1. **Nenhum lote novo** sem pedido do Victor. A última instrução dele foi concluir esta estrutura de continuidade antes de qualquer QA.
2. Ao receber o retorno da homologação:
   - corrigir na branch do lote correspondente, ou numa branch nova empilhada;
   - atualizar o backlog (`Homologada` ou de volta a `Em implementação`);
   - atualizar este arquivo.
3. Com autorização de merge, integrar em ordem (#16 primeiro), retargetar cada PR seguinte para a `master` e conferir o CI a cada passo.

## 8. Divergências encontradas

Verificadas em 2026-12-17, ao criar este arquivo.

| Divergência | Onde | Correção |
|---|---|---|
| `docs/setup/estado-do-projeto.md`, que o README chamava de "estado real", parou em 2026-12-14 | `docs/setup/`, `README.md` | o README e o próprio arquivo apontam para cá; o retrato antigo fica como histórico |
| caminho com TAB no lugar de `\t` (`ferramentas\portao<TAB>estar.cjs`, `<TAB>estes-unitarios.cjs`) | `README.md`, `docs/desenvolvimento/portao.md` | corrigido |
| PR #16 não é rascunho, mas o título diz "(rascunho)" | GitHub | não alterado: mudar o título é ação no GitHub; fica para o Victor decidir |
| tarefas do Ruflo dos marcos qa-lote01 a qa-lote04 continuam "pending" | `.swarm/` (local) | limitação conhecida da CLI do Ruflo (governança, seção 7); a conclusão vale pelo plano no Git |
| o backlog (MEL-061, onda 0) diz "nenhum marco com código antes do merge do #16", mas os lotes 01 a 05 foram empilhados | `backlog-melhorias.md`, seção 8 | cada lote foi pedido explicitamente pelo Victor (P-LOTE01 a P-LOTE05). A regra do backlog não foi alterada; cabe ao Victor confirmar se ela continua |
| `tests/Seceletesc.Adversarial.Testes` não tem testes; os adversariais ficam em `Integracao.Testes/Laboratorio/MotorAdversarialTestes.cs` e no domínio | `tests/` | registrado no mapa técnico; sem mudança de código nesta tarefa |
| informações operacionais (armadilhas do e2e, do build e do Windows) só existiam na memória privada do Claude | memória local do agente | copiadas para `PROTOCOLO-HANDOFF.md`, seção 5 |
| o banco do laboratório tem conhecimentos de teste "Teste e2e: …" criados pelos e2e | `seceletesc_lab` | esperado; nada é apagado (decisão de preservar os dados de homologação) |

## 9. Checkpoint em andamento

Nenhum checkpoint em andamento. O modelo está em `PROTOCOLO-HANDOFF.md`, seção 4.
