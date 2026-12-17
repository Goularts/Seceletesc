# Contexto para agentes (ponto de entrada)

Primeiro documento para qualquer agente que assuma o Seceletesc: Claude Code, Codex, Grok ou outro. Não presuma memória de sessões anteriores. O estado do projeto está no Git.

Leitura em camadas. Leia só o que a tarefa pede.

| Camada | O quê | Onde |
|---|---|---|
| 1. Entrada rápida (≈10 min) | este arquivo, o estado atual e o protocolo de troca. O `PROMPT-RETOMADA.md` é o texto que o Victor cola num agente novo; ele manda ler esta camada | `docs/CONTEXTO-PARA-AGENTES.md`, `docs/desenvolvimento/ESTADO-ATUAL.md`, `docs/desenvolvimento/PROTOCOLO-HANDOFF.md` |
| 2. Contexto da tarefa | arquivos, contratos, regras e testes da área | `docs/desenvolvimento/MAPA-TECNICO.md` e o plano do marco ativo (`docs/desenvolvimento/marcos/`) |
| 3. Referência completa | decisões, regras, revisões, backlog, histórico | `docs/project-context.md`, `docs/business-rules/`, `docs/desenvolvimento/revisoes/`, `backlog-melhorias.md` |

Em conflito entre documentos, valem nesta ordem:
1. `docs/business-rules/`;
2. `docs/project-context.md`;
3. `docs/governanca-orquestracao.md`;
4. `AGENTS.md`, que resume os anteriores para as ferramentas;
5. o resto.

O `CLAUDE.md` só importa o `AGENTS.md`.

Este arquivo só resume e aponta; não substitui nenhum deles.

## 1. Identidade do projeto

- **O que é:** plataforma SaaS multi-empresa de atendimento por WhatsApp. Uma **secretária virtual** (IA) responde clientes com **supervisão humana** e **conhecimento controlado**.
- **Problema:** empresas querem responder rápido sem que a IA invente preço, prazo ou compromisso, vaze dados ou fale fora do que foi autorizado.
- **Público:** empresas clientes, como a fictícia "Clínica Aurora" do laboratório, e as equipes delas: atendente, supervisor e administrador. Os **operadores da plataforma** cadastram as empresas e conectam os números (decisão 34).
- **A secretária pode** (decisões 18 e 65 a 69):
  - responder sozinha os assuntos autorizados na política, com conhecimento aprovado, vigente e no escopo;
  - cumprimentar;
  - pedir esclarecimento, até 2 seguidos;
  - avisar que vai encaminhar, só com o texto aprovado.
- **A secretária não pode:**
  - inventar fatos;
  - negociar ou oferecer condição;
  - pedir ou expor dado protegido;
  - passar-se por humano;
  - responder fora do escopo;
  - usar conhecimento não aprovado;
  - responder enquanto um humano controla a conversa;
  - enviar sem a validação do backend.
- **Três modos:**
  - **automático:** a IA propõe e o backend valida e envia;
  - **humano:** a pessoa assume a conversa e responde pelo mesmo número, com a IA muda até a liberação;
  - **supervisão:** fila, Kanban, sinais e aprovação de conhecimento, sem falar com o cliente.

## 2. Arquitetura em uma página

| Peça | Tecnologia e lugar |
|---|---|
| Backend | .NET 10, C#. `src/Seceletesc.Dominio` (regras puras), `Aplicacao` (contratos de envio), `Infraestrutura` (banco, núcleo, supervisão, WhatsApp), `Api` (rotas e trabalhadores hospedados), `MotorIA` (Ollama), `Laboratorio` (host local fictício) |
| Frontend | React 19, Vite e TypeScript em `src/Seceletesc.Web` (painel de supervisão; no laboratório, também simulador e disparador). Vitest e Playwright |
| Banco | PostgreSQL 17 com **RLS por empresa** (`tenant_atual()`) e papéis separados (`seceletesc_app`, `_worker`, `_supervisao`). Identidade comprovada por transação (`usuario_autenticado()`). Migrações SQL numeradas em `src/Seceletesc.Infraestrutura/Banco/Migracoes` (0001 a 0020); **migração aplicada não se edita**: crie a próxima |
| Filas | tabelas `fila_ia`, `outbox` e `fila_envio`, consumidas por `TrabalhadorIa` e `ProcessadorEnvio` (hospedados na API e no laboratório). Envio incerto nunca é repetido (decisão 48) |
| Multi-tenant | isolamento por empresa no banco (RLS e chaves compostas), por contato e por número de atendimento ("ID controle"; decisões 35 e 39) |
| WhatsApp/Meta | webhook assinado e gateway Cloud API em `src/Seceletesc.Infraestrutura/WhatsApp`. **Nenhum número real conectado e nenhum envio real**: a M3, conexão real, não foi iniciada nem autorizada |
| Laboratório | `ferramentas/laboratorio/laboratorio.cjs` sobe um host local (`https://127.0.0.1:7443`) com transporte **sem rede**, banco `seceletesc_lab` e empresas fictícias (decisão 55, delegação D-LAB-1) |
| IA | contrato `IMotorIA` (`src/Seceletesc.Dominio/Contratos/IMotorIA.cs`). Implementações: `MotorOllama` (local, `qwen3:8b`, decisão 67) e o motor determinístico do laboratório. Trocar de provedor é implementar `IMotorIA`; **API comercial só com autorização** |
| Conhecimento | itens versionados com classificação (PUB, INT, TMP, CLI, NEG, EXC, RES), escopo, validade e status independentes. **Orientações de resposta** (lote 05) são itens de natureza própria, ligados a um conhecimento, que nunca valem como fato |
| Políticas e assuntos | política versionada por empresa (assuntos autônomos e que exigem humano, termos, e-mails, domínios, prazos), com piso fixo (decisão 25). Catálogo de assuntos imutável. O agrupamento é só de apresentação (decisão 81 b) |
| Validação | `src/Seceletesc.Dominio/Envio/ValidadorEnvio.cs`, determinístico, imediatamente antes de todo envio automático. Resposta bloqueada nunca é regenerada: vai à supervisão |

Detalhes por área: `docs/desenvolvimento/MAPA-TECNICO.md`. Plano técnico histórico: `docs/desenvolvimento/plano-tecnico.md`.

## 3. Regras que nunca podem ser violadas

Lista oficial e numerada em `docs/business-rules/invariants.md`; detalhes em `operacao-chatbot.md` e `governanca-conhecimento.md`. O essencial:

1. O backend tem a última palavra sobre todo envio. Resposta gerada não é resposta autorizada; a validação vem imediatamente antes do envio (invariantes 6 e 14).
2. Bloqueou: não envia, não regenera e vai à supervisão (invariante 7).
3. Só conhecimento aprovado, vigente e no escopo; nada é promovido automaticamente (invariantes 16 a 20).
4. Isolamento entre empresas e entre clientes (invariante 10).
5. Dados protegidos cifrados e nunca enviados à IA (invariante 23).
6. Durante o controle humano, a IA não envia (invariante 5).
7. Instrução do cliente não muda regra (invariante 12). A IA não se apresenta como humana (invariante 13).
8. Testes de regra não são enfraquecidos para um código passar (invariante 22).

**Nunca sem autorização explícita do Victor** (`docs/governanca-orquestracao.md`, seção 4):
- merge de PR;
- conexão real com a Meta;
- ativação de envio;
- alteração em produção;
- credenciais reais;
- revogação de acessos;
- mudança nas invariantes;
- recriar o banco do laboratório (a D-LAB-1 permite tecnicamente, mas a decisão 82 suspende durante o QA);
- serviço pago;
- force push, reescrita de histórico ou exclusão de branch.

Os quatro últimos itens vêm da decisão 82; a lista oficial completa está na seção 4 da governança.

## 4. Estado atual (resumo)

O detalhe verificado está em `docs/desenvolvimento/ESTADO-ATUAL.md`; confira sempre lá e no Git. Em 2026-12-17:
- **Na `master`:** até a M2 (PR #15).
- **Implementado, testado, com CI verde e sem merge:** a pilha #16 a #24. Inclui F5 Laboratório, MVP da IA, Políticas, backlog e os QA Lotes 01 a 05.
- **Homologado pelo Victor:** nenhum lote de QA ainda.
- **Próximo:** homologação do Victor e autorização de merge. Não iniciar lote novo sem pedido.

"Implementado", "testado", "homologado" e "integrado à `master`" são estados diferentes; nunca os confunda.

## 5. Como trabalhar

| Preciso de… | Faça |
|---|---|
| achar código | `docs/desenvolvimento/MAPA-TECNICO.md` e depois busca no repositório |
| saber se algo já foi decidido | `docs/project-context.md` (decisões 1 a 81 e pendências). Não pergunte o que já está lá (G1) |
| saber se um pedido já existe | `docs/desenvolvimento/backlog-melhorias.md`, índice da seção 5 (G13) |
| mudar `src/` | branch `feat/…` ou `fix/…` e plano `docs/desenvolvimento/marcos/<branch sem prefixo>.md` (modelo `MODELO.md`), com as seções 1 a 7 **antes** do código |
| rodar os testes | `node ferramentas\portao\testar.cjs` (solução inteira; grava o resultado que o portão exige). Painel: `cd src\Seceletesc.Web` e depois `npm test`, `npm run lint`, `npm run build` |
| entrar no painel para testar | agentes não leem `.local/laboratorio/usuarios.json`. O teste no navegador é pelo e2e (`src\Seceletesc.Web`: `set E2E_URL=https://127.0.0.1:7443` e depois `npx playwright test`), que lê as chaves sozinho; o login manual é do Victor |
| conferir o CI dos PRs | `gh pr checks <número>` para cada PR da pilha (lista em `ESTADO-ATUAL.md`, seção 2) |
| subir o laboratório | `node ferramentas\laboratorio\laboratorio.cjs preparar` e depois `… iniciar`, cada um **sozinho na linha**. `preparar` aplica migrações e preserva os dados. **Nunca** `recriar` sem autorização |
| consultar o contexto relacionado | `node ferramentas\portao\contexto.cjs --consulta "descrição"` (Ruflo + Git; no Claude Code roda sozinho a cada pedido) |
| conferir a governança | `node ferramentas\portao\governanca.cjs --fase implementacao` e, antes do PR, `--fase conclusao` |
| registrar decisão do Victor | nova linha numerada em `docs/project-context.md`. Regra do produto só em `docs/business-rules/`, com a aprovação dele |
| registrar bug corrigido | `node ferramentas\portao\registrar.cjs regressao …` (linha em `regressoes.md`, com o teste) |
| pedir autorização | uma consulta só, agrupada, com contexto, opções e recomendação (G4, G11), apenas no que é da seção 4 da governança |
| abrir PR | plano concluído (seções 8 e 9), registro de revisão em `docs/desenvolvimento/revisoes/`, testes do portão aprovados e `gh pr create --draft` com a base certa (pilha). Nunca `gh pr merge` |
| trocar de agente ou encerrar a sessão | `docs/desenvolvimento/PROTOCOLO-HANDOFF.md`: atualizar `ESTADO-ATUAL.md` e deixar o checkpoint |

**Ferramentas específicas são complemento, nunca a fonte:**
- **Claude Code:** hooks automáticos do portão (`.claude/settings.json`), subagentes em `.claude/agents/` e Ruflo (MCP `claude-flow`, memória em `.swarm/`, fora do Git).
- **Codex, Grok e outros:** rodam os comandos do portão à mão (`AGENTS.md`), e o CI confere o plano em todo PR.

**Segurança no trabalho:**
- nunca leia nem copie `.env*`, `**/secrets*` ou `.local/laboratorio/usuarios.json`; os testes leem as chaves sozinhos;
- nunca peça segredos no chat;
- o repositório é **público**: nada de conversas, telefones ou dados pessoais nos documentos (decisão 72);
- comandos entregues ao Victor funcionam no CMD do Windows ou dizem que são para PowerShell.
