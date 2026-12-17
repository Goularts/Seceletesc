# QA Lote 05: pacote de transferência (QA-26)

> Pacote específico do lote 05. A entrada permanente para qualquer agente é `docs/CONTEXTO-PARA-AGENTES.md`, com o estado em `docs/desenvolvimento/ESTADO-ATUAL.md` (MEL-088).

Para quem continua o trabalho (Claude Code, Codex, Grok ou outro agente). Escrito em 2026-12-17, ao fim da implementação do lote 05. Não contém conversas, telefones, chaves nem segredos (decisão 72). Os caminhos foram conferidos no repositório nesta data; confira de novo antes de editar.

## Resumo executivo (cole como primeira mensagem)

> Projeto Seceletesc (C:\dev\Seceletesc): plataforma de atendimento por WhatsApp em .NET 10, PostgreSQL 17 com RLS e React/Vite. Uma secretária virtual (IA local, Ollama) responde só com conhecimento aprovado, e o backend valida tudo antes de enviar. Antes de qualquer coisa, leia `AGENTS.md`, `docs/project-context.md` (decisões 1 a 81), `docs/business-rules/` e `docs/governanca-orquestracao.md`.
>
> O QA Lote 05 está na branch `feat/qa-lote05`, empilhada sobre `feat/qa-lote04` (PR #23), que por sua vez está sobre a pilha #16 a #22. Nada disso foi integrado à `master`: não presuma que a `master` tem o código. Merge, recriação do banco, conexão com a Meta, serviços pagos e envio real exigem autorização explícita do Victor.
>
> O lote entregou quatro coisas:
> - **QA-22, estado em três dimensões.** Conhecimento, autonomia e uso, calculados só no backend por `EstadoOperacional` e mostrados igual no Conhecimento, nas Políticas e no Agrupamento.
> - **QA-23, agrupamento por regras.** Dicionário versionado `agrupamento-v1`, sem IA, mais ajustes humanos (equivalência, associação, separação) que só mudam a apresentação.
> - **QA-24, detalhe do conhecimento em duas partes.** "Conteúdo e orientações" fica em cima; "Detalhes" fica recolhido.
> - **QA-25, orientações de resposta.** Várias por conhecimento, com versão, aprovação e revogação como o conhecimento. Vão à IA como instrução, nunca como fato, e são revalidadas no envio.
>
> Plano e evidências: `docs/desenvolvimento/marcos/qa-lote05.md`. Revisões: `docs/desenvolvimento/revisoes/2026-12-17-qa-lote05.md`. Backlog: MEL-083 a MEL-087 em `docs/desenvolvimento/backlog-melhorias.md`. Antes de concluir qualquer mudança em `src/` ou `tests/`, rode `node ferramentas\portao\testar.cjs`.

## 1. Contexto do produto

- SaaS multi-empresa (decisão 34). Cada empresa tem números de atendimento ("ID controle"). Conversa é por empresa, contato e número (decisão 35).
- A IA só responde sozinha assuntos autorizados na política, com conhecimento aprovado, vigente e no escopo; o resto vai para humano (invariantes 2, 3, 6 a 9, 20).
- Conhecimento tem origem, classificação (PUB, INT, TMP, CLI, NEG, EXC, RES), escopo, validade, status e versão, independentes (invariante 19). Supervisor aprova PUB, INT e TMP; administrador aprova NEG, EXC, RES e CLI (decisão 22).
- Decisão 81 (lote 05):
  - a) as orientações de resposta seguem o conhecimento: mesmo aprovador, mesmo escopo e mesma validade (a regra permite menor; o código exige igual), vão à IA como instrução e não alteram autonomia;
  - b) o agrupamento é só algorítmico, com o Ollama desligado nessa função; os grupos do lote 04 ficam no banco, sem uso;
  - c) supervisor e administrador ajustam o agrupamento só na própria empresa, e só na apresentação.

## 2. Estado atual

| Item | Situação em 2026-12-17 |
|---|---|
| Branch | `feat/qa-lote05`, base `feat/qa-lote04` (`git config branch.feat/qa-lote05.portao-base feat/qa-lote04`; linha `Base:` no plano) |
| PR | rascunho para `feat/qa-lote04` (ver `gh pr list`); PRs #16 a #23 abertos, sem merge |
| Migrações | `0001` a `0020`. A `0020_qa_lote05.sql` só acrescenta: colunas `natureza`, `item_pai_id` e `finalidade` em `itens_conhecimento`; gatilhos das orientações; tabela `ajustes_agrupamento`; coluna `decisoes_envio.orientacoes_entregues`. Migração aplicada não se edita: crie a `0021` |
| Laboratório | banco `seceletesc_lab` preservado. A `0020` é aplicada com `node ferramentas\laboratorio\laboratorio.cjs preparar`, que não recria o banco |
| Motor | Ollama local `qwen3:8b` (decisão 67), versão do prompt `secretaria-v5` |
| Grupos do lote 04 | tabelas `grupos_solicitacao` e associadas continuam no banco, sem uso na tela (decisão 81 b). As rotas antigas foram desmapeadas e respondem 404 |

Limitações verificadas:
- A orientação não pode trazer números, datas, links, valores, pedidos de dado protegido nem termos de compromisso da política. Um fato sem números escrito numa orientação ("atendemos só com agendamento") não é detectável pelo filtro. A mitigação é a aprovação humana com o aviso na tela, e a orientação nunca é citável como fonte.
- Sinônimos fora do dicionário não agrupam; o ajuste humano de equivalência cobre esses casos.
- Uma palavra de 8 letras minúsculas sem vogal pronunciável no fim de um título é tratada como sufixo artificial e sai do título legível. O nome gravado continua visível.
- As validações 10 e 11 do pedido (a IA só usa o aprovado; o validador bloqueia) têm prova em testes de integração, não no navegador: exigiriam publicar política no laboratório.
- "Regra geral × exceção" não é reconhecida pelo dicionário.
- Código do agrupamento do lote 04 continua sem uso (remoção anotada no MEL-082).
- O estado do assunto nas Políticas reflete a política **publicada**. O rascunho mostra "vale só ao publicar".

## 3. Referências do repositório

Legenda da última coluna: qual QA pode mexer no arquivo em trabalho futuro. "todos" significa compartilhado: coordenar antes.

| Caminho | Finalidade | QA |
|---|---|---|
| `src/Seceletesc.Dominio/Conhecimento/EstadoOperacional.cs` | estado em três dimensões (`DoItem`, `DoAssunto`, `Tratamento`; `Combinar` para grupos, com `misto` onde os registros divergem) | QA-22 |
| `src/Seceletesc.Dominio/Conhecimento/ElegibilidadeConhecimento.cs` | `Avaliar`, `AvisosDeUso`, `AvaliarOrientacao`, motivos `NaoFactual` e `OrientacaoDivergente` | todos |
| `src/Seceletesc.Dominio/Conhecimento/FonteConhecimento.cs` | `FonteConhecimento` com `Natureza`, `ItemPaiId`, `Finalidade` | todos |
| `src/Seceletesc.Dominio/Conhecimento/RegrasOrientacao.cs` | conteúdo permitido da orientação (`Problema`), finalidades, `PedeDadoVetado` (usado também pelo validador), `RespostaCopiaOrientacao` | QA-25 |
| `src/Seceletesc.Dominio/Assuntos/AgrupadorAssuntos.cs` | dicionário `agrupamento-v1`: `Chave`, `ChaveConhecida`, `Compativeis`, `Titulo` | QA-23 |
| `src/Seceletesc.Dominio/Envio/ValidadorEnvio.cs` | validação antes do envio; `MotivoBloqueio.CopiaOrientacao` | todos (risco alto) |
| `src/Seceletesc.Dominio/Contratos/IMotorIA.cs` | `ContextoModelo.Orientacoes`, `OrientacaoContexto` | QA-25 |
| `src/Seceletesc.MotorIA/MontadorPrompt.cs` | prompt `secretaria-v5`; orientações dentro do item `[Fn]` | QA-25 |
| `src/Seceletesc.Infraestrutura/Nucleo/ProcessadorMensagemRecebida.cs` | contexto da IA; `OrientacoesAsync` (até 5 por item, 15 no total) | QA-25 |
| `src/Seceletesc.Infraestrutura/Nucleo/ProcessadorEnvio.cs` | revalidação no envio; `OrientacoesAindaValemAsync`; cancelamento `orientacao_inelegivel` | QA-25 |
| `src/Seceletesc.Infraestrutura/Nucleo/RepositorioNucleo.cs` | leituras do núcleo (`ListarFontesCandidatasAsync` só `fato`; `ListarOrientacoesCandidatasAsync`; `InserirDecisaoAsync`) | todos |
| `src/Seceletesc.Infraestrutura/Supervisao/ServicoConhecimento.cs` | conhecimento da supervisão; `FiltroVisivel`; `ResumoConhecimento.Estado` e `AssuntoTitulo` | QA-22, QA-24 |
| `src/Seceletesc.Infraestrutura/Supervisao/ServicoConhecimento.Orientacoes.cs` | sugerir, editar, aprovar, rejeitar e revogar (em lote, tudo ou nada) | QA-25 |
| `src/Seceletesc.Infraestrutura/Supervisao/ServicoAgrupamentoAssuntos.cs` | painel do agrupamento, estado dos assuntos, ajustes | QA-22, QA-23 |
| `src/Seceletesc.Infraestrutura/Supervisao/ServicoAgrupamento.cs` | agrupamento do lote 04 (sem rota; mantido para os dados) | nenhum |
| `src/Seceletesc.Infraestrutura/Banco/Migracoes/0020_qa_lote05.sql` | esquema e gatilhos do lote | nenhum (criar `0021`) |
| `src/Seceletesc.Api/Supervisao/EndpointsSupervisao.cs` | rotas de conhecimento, orientações e `/politica/assuntos-estado` | QA-22, QA-25 |
| `src/Seceletesc.Api/Supervisao/EndpointsAgrupamento.cs` | rotas `/agrupamento-assuntos` | QA-23 |
| `src/Seceletesc.Laboratorio/HostLaboratorio.cs` | servidor do laboratório (sem classificador no agrupamento) | nenhum |
| `src/Seceletesc.Web/src/componentes/EstadoOperacional.tsx` | textos e cores do estado (`SelosEstado`, `SeloUso`) | QA-22 |
| `src/Seceletesc.Web/src/telas/Conhecimento.tsx` | tabela e detalhe (parte A e "Detalhes") | QA-22, QA-24 |
| `src/Seceletesc.Web/src/telas/Orientacoes.tsx` | seção de orientações, seleção com Ctrl, revogação em lote | QA-25 |
| `src/Seceletesc.Web/src/telas/PoliticasPaineis.tsx` | assuntos da política com o estado do backend | QA-22 |
| `src/Seceletesc.Web/src/telas/Agrupamento.tsx` | tela "Assuntos agrupados" | QA-23 |
| `src/Seceletesc.Web/src/api/supervisao.ts`, `api/tipos.ts` | cliente e tipos da API | todos |
| `src/Seceletesc.Web/src/util/rotas.ts` | menu ("Assuntos agrupados") | todos |
| `tests/Seceletesc.Dominio.Testes/QaLote05Testes.cs` | estado, orientação, agrupamento (domínio) | QA-22, QA-23, QA-25 |
| `tests/Seceletesc.Integracao.Testes/Conhecimento/QaLote05Testes.cs` | fluxo das orientações, envio, gatilhos, papéis, rotas | QA-22, QA-23, QA-25 |
| `tests/Seceletesc.Integracao.Testes/Supervisao/QaLote04AgrupamentoTestes.cs` | rotas antigas respondem 404 | QA-23 |
| `tests/Seceletesc.Arquitetura.Testes/NaturezaConhecimentoTestes.cs` | toda consulta a `itens_conhecimento` filtra a natureza | todos |
| `tests/Seceletesc.Arquitetura.Testes/FronteirasTestes.cs` | agrupamento sem IA nem envio | QA-23 |
| `src/Seceletesc.Web/src/testes/orientacoes.test.tsx`, `agrupamento.test.tsx`, `conhecimento-tabela.test.tsx`, `politicas.test.tsx` | testes da interface | QA-22 a QA-25 |
| `src/Seceletesc.Web/e2e/qa-lote05.spec.ts` | validação no navegador contra o laboratório | QA-22 a QA-25 |

## 4. Contratos, dependências e arquivos compartilhados

**Contratos da API** (todas as rotas em `/supervisao`, chave no cabeçalho `Authorization`):

| Rota | Quem | Corpo e resposta |
|---|---|---|
| `GET /conhecimento`, `GET /conhecimento/{id}` | todos os papéis, conforme a visibilidade | `ResumoConhecimento` com `estado {conhecimento, autonomia, uso, motivos}`, `assuntoTitulo`, `orientacoesAprovadas` |
| `GET /conhecimento/{id}/orientacoes` | quem vê o conhecimento (404 se não vê) | `OrientacaoResposta[]` (`situacao`: em_uso, suspensa, em_revisao, rejeitada, revogada) |
| `POST /conhecimento/{id}/orientacoes` | todos (o atendente só sugere) | `{finalidade, texto}`; 422 para conteúdo recusado |
| `POST /orientacoes/{id}/editar` | supervisor ou administrador | `{versaoBase, texto}` |
| `POST /orientacoes/{id}/aprovar`, `/rejeitar` | o aprovador do conhecimento | `{versaoProposta}` ou `{motivo}` |
| `POST /orientacoes/revogar` | o aprovador do conhecimento | `{orientacoes: [ids] (até 50), motivo}`; tudo ou nada |
| `GET /politica/assuntos-estado` | todos os papéis, com os itens que veem | `EstadoAssunto[]` |
| `GET /agrupamento-assuntos` | supervisor e administrador | `PainelAgrupamentoAssuntos` |
| `POST /agrupamento-assuntos/ajustes`, `/ajustes/{id}/desfazer` | supervisor e administrador | `{tipo: equivalencia, associacao ou separacao, chaveOrigem?, chaveDestino?, alvoTipo?: item ou mensagem, alvoId?}` |

**Invariantes do código que não podem quebrar:**
- toda consulta a `itens_conhecimento` diz a natureza (teste de arquitetura);
- orientação nunca entra em `ListarFontesCandidatasAsync` nem é citável;
- `ValidadorEnvio` continua com a última palavra antes do envio;
- os gatilhos da `0020` impedem orientação de pai não aprovado, escopo ou classificação diferentes e validade maior que a do pai; só a supervisão, com pessoa autenticada, insere versão de orientação;
- mudar a validade, o escopo ou a classificação do conhecimento suspende as orientações até nova aprovação;
- o envio trava também o conhecimento das orientações entregues, mesmo não citado;
- ajuste do agrupamento só aceita chave que o algoritmo produz no momento.

**Arquivos compartilhados entre frentes:** `ServicoConhecimento.cs`, `EndpointsSupervisao.cs`, `api/supervisao.ts`, `api/tipos.ts`, `Conhecimento.tsx`, `ValidadorEnvio.cs`. Quem mexer neles avisa as outras frentes e roda a suíte inteira.

**Dependências:** QA-25 depende do QA-22 (estado do pai) e da elegibilidade. QA-23 depende do QA-22 (estado do grupo). QA-24 é só interface sobre o QA-22 e o QA-25.

## 5. Divisão em frentes

| Frente | Escopo | Arquivos principais | Ordem de integração |
|---|---|---|---|
| A. Estado (QA-22) | regras de estado e textos | `EstadoOperacional.cs`, `EstadoOperacional.tsx`, `PoliticasPaineis.tsx` | 1ª (as outras leem o estado) |
| B. Orientações (QA-25) | domínio, banco, envio e tela | `RegrasOrientacao.cs`, `ServicoConhecimento.Orientacoes.cs`, `ProcessadorEnvio.cs`, `Orientacoes.tsx` | 2ª, depois da A; risco alto (envio) |
| C. Agrupamento (QA-23) | dicionário, ajustes e tela | `AgrupadorAssuntos.cs`, `ServicoAgrupamentoAssuntos.cs`, `Agrupamento.tsx` | 3ª, independente de B |
| D. Detalhe (QA-24) | layout do detalhe | `Conhecimento.tsx` | por último (usa A e B) |

Cada frente segue o processo de marco (`docs/governanca-orquestracao.md`, seção 3): plano em `docs/desenvolvimento/marcos/`, revisão preventiva, testes e o portão. O Supervisor de Melhorias (`.claude/agents/supervisor-melhorias.md`) confere o backlog. Não há processo paralelo.

## 6. Critérios de aceitação

**QA-22**
- Conhecimento, autonomia e uso aparecem separados, sempre com texto. Verde só com a condição dita, amarelo para pendente, vermelho com o motivo, cinza para neutro.
- "Aguardando autorização da IA" aparece só quando autorizar o assunto levaria ao uso; INT, RES e NEG sem categoria não aparecem assim.
- Conhecimento e Políticas mostram o mesmo estado, vindo da mesma rota do backend.

**QA-23**
- "Horário de atendimento aos sábados" e as variações dele ficam juntos, assim como "Prazo de resultados de exames" e as variações dele.
- "Prazo de retorno de uma solicitação" fica fora de "prazo de resultado de exame".
- Nada é juntado entre empresas, e nenhum registro muda de id, versão, aprovação ou escopo.
- Mesmo resultado com ou sem o Ollama.

**QA-24**
- A parte A mostra o assunto legível, o conteúdo, a abrangência, o estado, as orientações e as ações.
- A parte B fica recolhida, com validade, autoria, origem, ID controle e escopo, id, versão, datas e histórico.

**QA-25**
- Várias orientações por conhecimento, cada uma com id, finalidade, situação, versão e histórico.
- O atendente só sugere. A aprovação segue a classificação do conhecimento.
- Revogação em lote confirmada e atômica; seleção com Ctrl + clique.
- O conteúdo proibido é recusado. A IA só recebe orientações aprovadas, vigentes e aplicáveis, e a revogação entre a geração e o envio cancela a resposta.

## 7. Comandos

No CMD, na pasta `C:\dev\Seceletesc`:

```cmd
node ferramentas\portao\testar.cjs
dotnet test tests\Seceletesc.Dominio.Testes
dotnet test tests\Seceletesc.Integracao.Testes --filter "FullyQualifiedName~QaLote05"
cd src\Seceletesc.Web && npm test && npm run lint && npm run build
node ferramentas\portao\governanca.cjs --fase implementacao
node ferramentas\portao\governanca.cjs --fase conclusao
```

Laboratório (só a ferramenta delegada, sozinha na linha, D-LAB-1):

```cmd
node ferramentas\laboratorio\laboratorio.cjs preparar
node ferramentas\laboratorio\laboratorio.cjs iniciar
```

Navegador, com o laboratório no ar (PowerShell: `$env:E2E_URL='https://127.0.0.1:7443'; npx playwright test e2e/qa-lote05.spec.ts`; CMD: `set E2E_URL=https://127.0.0.1:7443` e depois `npx playwright test e2e/qa-lote05.spec.ts`, dentro de `src\Seceletesc.Web`).

Os testes de integração usam Testcontainers e precisam do Docker. Com o laboratório no ar, as DLLs ficam travadas: pare o servidor antes de compilar os testes.

Proibido sem autorização do Victor: `gh pr merge`, push forçado, recriar o banco do laboratório, conectar números reais ou a Meta, ligar envio real, usar serviço pago ou credencial real.
