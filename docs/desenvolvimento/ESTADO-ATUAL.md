# Estado atual do trabalho

Registro operacional para a troca de agente. **Atualize ao fim de cada entrega relevante** (lote, PR ou marco) e quando a sessão for interrompida no meio de uma tarefa, conforme `PROTOCOLO-HANDOFF.md`. Escreva só o que foi verificado no Git, no GitHub ou numa execução, sempre com a data.

O Git e o GitHub mandam mais que este arquivo. Antes de agir, confirme:

```cmd
git status
git log --oneline -3
gh pr list --state open
```

Se divergirem, corrija este arquivo e registre a divergência na seção 8.

**Última atualização:** 2026-12-21, ao resolver as três divergências da seção 8 (P-DIV): portão com `recriar` sob confirmação, desenvolvimento empilhado permitido e título do PR #16. MEL-088 aprovado pelo Victor. Confira o commit com `git log -1`.

## 1. Onde o trabalho está

| Informação | Situação verificada |
|---|---|
| Branch de trabalho | `docs/continuidade-agentes` (só documentos, MEL-088), criada a partir de `feat/qa-lote05` (`cafc50c`), com PR em rascunho para `feat/qa-lote05` (seção 2). Não precisa de plano de marco nem de base do portão, porque não altera `src/` |
| Último código | `feat/qa-lote05`, commit `cafc50c` (QA Lote 05) |
| `master` | `979d487`, merge do PR #15 (M2) em 2026-12-03. Nada depois disso foi integrado |
| Pilha | cada PR aponta para o anterior: `master` ← #16 ← #17 ← #18 ← #19 ← #20 ← #21 ← #22 ← #23 ← #24 ← #25 (continuidade). O merge precisa seguir essa ordem, com autorização |
| Base local do portão | `git config branch.feat/qa-lote05.portao-base feat/qa-lote04` (MEL-067). Toda branch nova com `src/` precisa da sua base configurada e da linha `Base:` no plano |
| Alterações locais não commitadas | nenhuma, nem em `feat/qa-lote05` nem em `docs/continuidade-agentes` (conferir com `git status`) |

## 2. PRs

Todos abertos, sem merge e com os três checks do CI verdes (conferido em 2026-12-17 com `gh pr checks <número>`, um por um).

| PR | Branch → destino | Conteúdo | Rascunho |
|---|---|---|---|
| #16 | `feat/f5-laboratorio` → `master` | F5 Laboratório (título corrigido em 2026-12-21: "F5 MVP: Laboratório de Atendimento") | não |
| #17 | `feat/mvp-secretaria-ia` → #16 | secretária com IA real (Ollama) e tipos de resposta | sim |
| #18 | `feat/politicas-painel` → #17 | página de Políticas | sim |
| #19 | `docs/backlog-melhorias` → #18 | backlog, Supervisor de Melhorias, portão com pilha | sim |
| #20 | `feat/qa-lote01` → #19 | QA Lote 01 (migrações 0016 e 0017) | sim |
| #21 | `feat/qa-lote02` → #20 | QA Lote 02 | sim |
| #22 | `feat/qa-lote03` → #21 | QA Lote 03 (0018) | sim |
| #23 | `feat/qa-lote04` → #22 | QA Lote 04 (0019) | sim |
| #24 | `feat/qa-lote05` → #23 | QA Lote 05 (0020) | sim |
| #25 | `docs/continuidade-agentes` → #24 | estrutura de continuidade entre agentes (só documentos) | sim |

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
  - navegador, contra o laboratório com o Ollama: `src/Seceletesc.Web/e2e/qa-lote05.spec.ts` com 4 de 4. A regressão completa deu 37 aprovados, 7 pulados e 1 falha (corrida no `qa-lote03`, corrigida). Repetida depois da correção, deu 38 aprovados, 7 pulados e nenhuma falha.
- **Evidências:** `docs/desenvolvimento/marcos/qa-lote05.md`, seção 8; `revisoes/2026-12-17-qa-lote05.md`; capturas em `.local/laboratorio/evidencias/qa-lote05` (fora do Git).
- **Homologação:** pendente; roteiros D a G em `docs/laboratorio/qa-homologacao.md`.

## 4. Implementado × homologado × integrado

| Entrega | Implementada e testada | Homologada pelo Victor | Na `master` |
|---|---|---|---|
| F0 a M2 (PRs #1 a #15) | sim | não há registro de homologação separado; o merge foi autorizado pelo Victor | **sim** |
| F5 Laboratório, MVP da IA, Políticas (PRs #16 a #18) | sim | não registrada | não |
| Backlog e portão com pilha (PR #19) | sim | MEL-068 homologado (aceite, decisão 72); os outros não | não |
| QA Lotes 01 a 05 (PRs #20 a #24) | sim | **não**: todos os MEL ainda "Aguardando homologação" | não |
| Continuidade entre agentes (MEL-088) e resolução das divergências (P-DIV) | documentos e portão (testes do portão 38 de 38) | **sim**, aprovada em 2026-12-21 | não |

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
  - A validade da orientação precisa ser **igual** à do conhecimento. A regra (decisão 81 a) aceita "menor ou igual"; o código é mais restritivo. Não há contradição, mas uma orientação com validade menor seria recusada. Se o Victor quiser a validade menor, é ajuste no código.
- **Portão × decisão 82:** resolvido em 2026-12-21. `autorizacao.cjs` pede confirmação para `laboratorio.cjs recriar` em qualquer forma; `preparar`, `iniciar` e `situacao` continuam delegados.
- **Testes com data fixa (encontrado em 2026-12-21):** dois testes de `PosF3Testes` (validade máxima por classificação, decisão 28) calculavam a validade pelo relógio falso parado em 2026-11-25, enquanto o servidor conta o prazo pelo `now()` do banco. A partir de 2026-12-18 passaram a falhar no CI. O produto está correto. Corrigidos **só nesta branch** (PR #25), para usar a hora do banco, com as mesmas asserções. Os PRs #16 a #24 (e a `master`) têm o mesmo teste: o CI deles falha se rodar de novo, e a proteção da `master` exige CI verde no merge. Recomendação: levar o mesmo commit à `feat/f5-laboratorio` (#16) e propagar pela pilha com merge comum antes de pedir o merge do #16.
- **Projeto vazio:** `tests/Seceletesc.Adversarial.Testes` não tem testes. Remover ou passar os adversariais para ele é decisão técnica (G3), ainda não tomada. Não está no backlog porque não é melhoria do produto.
- **Título do PR #16:** resolvido em 2026-12-21 (`gh pr edit 16 --title`), sem outra alteração no PR.

## 6. Bloqueios

| Bloqueio | Depende de |
|---|---|
| merge de qualquer PR | autorização explícita do Victor |
| M3, número real, Meta e envio real | autorização do Victor (decisões 31 e 34) |
| ondas 3 e 4 do backlog (cadastros, configuração da IA) | homologação do QA-01 e QA-02 e desenho de UX (backlog, seção 8) |
| e2e `evidencias` e o teste adversarial do simulador | exigem o motor determinístico; com o Ollama ficam pulados (limite do ambiente) |

## 7. Próxima ação

1. **MEL-088, continuidade:** aprovado pelo Victor em 2026-12-21, com as divergências resolvidas na mesma branch (PR #25). Falta só o merge, que segue a pilha.
2. **Nenhum lote novo** sem pedido do Victor.
3. Ao receber o retorno da homologação:
   - corrigir na branch do lote correspondente, ou numa branch nova empilhada;
   - atualizar o backlog (`Homologada` ou de volta a `Em implementação`);
   - atualizar este arquivo.
4. Com autorização de merge, integrar em ordem (#16 primeiro), retargetar cada PR seguinte para a `master` e conferir o CI a cada passo.
5. Marcos novos podem ser empilhados sobre a pilha (decisão de 2026-12-21, `governanca-orquestracao.md`, seção 3, "Desenvolvimento empilhado"), com `Base:` no plano e `portao-base` configurado.

## 8. Divergências encontradas

Verificadas em 2026-12-17, ao criar este arquivo.

| Divergência | Onde | Correção |
|---|---|---|
| `docs/setup/estado-do-projeto.md`, que o README chamava de "estado real", parou em 2026-12-14 | `docs/setup/`, `README.md` | o README e o próprio arquivo apontam para cá; o retrato antigo fica como histórico |
| caminho com TAB no lugar de `\t` (`ferramentas\portao<TAB>estar.cjs`, `<TAB>estes-unitarios.cjs`) | `README.md`, `docs/desenvolvimento/portao.md` | corrigido |
| PR #16 não é rascunho, mas o título diz "(rascunho)" | GitHub | resolvido em 2026-12-21 a pedido do Victor: título "F5 MVP: Laboratório de Atendimento"; nada mais mudou no PR |
| tarefas do Ruflo dos marcos qa-lote01 a qa-lote04 continuam "pending" | `.swarm/` (local) | limitação conhecida da CLI do Ruflo (governança, seção 7); a conclusão vale pelo plano no Git |
| o backlog (MEL-061, onda 0) diz "nenhum marco com código antes do merge do #16", mas os lotes 01 a 05 foram empilhados | `backlog-melhorias.md`, seção 8 | resolvido em 2026-12-21: o Victor permitiu o desenvolvimento empilhado (com dependências, governança, testes e revisão; merge só com autorização). Regra antiga riscada no backlog, nova regra na governança, seção 3 |
| `tests/Seceletesc.Adversarial.Testes` não tem testes; os adversariais ficam em `Integracao.Testes/Laboratorio/MotorAdversarialTestes.cs` e no domínio | `tests/` | registrado no mapa técnico; sem mudança de código nesta tarefa |
| informações operacionais (armadilhas do e2e, do build e do Windows) só existiam na memória privada do Claude | memória local do agente | copiadas para `PROTOCOLO-HANDOFF.md`, seção 5 |
| `recriar` era permitido pela D-LAB-1 e proibido pelas instruções dos pedidos de QA | `governanca-orquestracao.md`, `project-context.md` | resolvido: decisão 82 (ampliada em 2026-12-21) e o portão aplica desde 2026-12-21 (`autorizacao.cjs`, testes positivos e negativos em `testes-unitarios.cjs`) |
| o banco do laboratório tem conhecimentos de teste "Teste e2e: …" criados pelos e2e | `seceletesc_lab` | esperado; nada é apagado (decisão de preservar os dados de homologação) |

## 9. Checkpoint em andamento

Nenhum checkpoint em andamento. O modelo está em `PROTOCOLO-HANDOFF.md`, seção 4.

## 10. Teste de transferência (MEL-088)

Feito em 2026-12-17. Um agente novo (Claude Code, subagente de uso geral, sem acesso a esta conversa) recebeu só o local do repositório e o `PROMPT-RETOMADA.md`, no modo "só consulta". Codex e Grok não estão instalados nesta máquina, então **não houve teste entre fornecedores diferentes**.

**Resultado:** respondeu corretamente aos 10 itens, citando os arquivos de origem:
- finalidade;
- arquitetura;
- regras;
- branch e PRs;
- último QA;
- o que falta homologar;
- arquivos principais;
- como iniciar o laboratório;
- como rodar os testes;
- próxima tarefa.

Não alterou nada.

**Lacunas apontadas e corrigidas:**
- contradição sobre `recriar` (decisão 82);
- itens da lista de autorização fora da governança;
- `AGENTS.md` mandando ler todo o `project-context.md` antes da entrada em camadas;
- posição do `AGENTS.md` na ordem de prevalência;
- papel do `PROMPT-RETOMADA.md`;
- PR e alterações locais desta branch;
- critério de conclusão do MEL-088;
- comando para conferir o CI;
- como testar sem ler as chaves;
- regressão e2e não repetida (repetida: 38 aprovados, nenhuma falha);
- validade igual × menor.

**Registradas como pendências na seção 5:**
- o portão ainda aplica o `recriar` como delegado (resolvido em 2026-12-21);
- projeto `Adversarial.Testes` vazio;
- título do PR #16 (resolvido em 2026-12-21).
