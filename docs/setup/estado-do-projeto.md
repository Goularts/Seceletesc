# Estado real do projeto (auditoria de 2026-11-25, F4.5)

> **Estado atual: `docs/desenvolvimento/ESTADO-ATUAL.md`** (desde 2026-12-17). Este arquivo fica como retrato histórico.
>
> **Retrato histórico.** Desde então vieram o laboratório com interface (F5, PR #16) e o motor real local (Ollama). O estado atual de cada funcionalidade está em `docs/desenvolvimento/backlog-melhorias.md`.

## Atualização de 2026-12-14 (MEL-067)

Só o que tem evidência no Git, no CI ou numa execução registrada. O retrato de 2026-11-25 continua abaixo, sem alteração.

| Pergunta | Resposta em 2026-12-14 | Evidência |
|---|---|---|
| O que está na `master`? | até a M2 (PR #15, `979d487`) | histórico do Git |
| O que está pronto e sem merge? | F5 Laboratório (PR #16), MVP da secretária com IA (PR #17), página de Políticas (PR #18), backlog e portão (PR #19), empilhados nessa ordem | PRs com CI verde em 2026-12-14; merge aguarda autorização |
| Roda localmente? | **sim**: laboratório local em `https://127.0.0.1:7443`, só na máquina, com transporte sem rede | `node ferramentas\laboratorio\laboratorio.cjs situacao` |
| Banco | PostgreSQL local do laboratório, migrações até 0015 aplicadas sem recriar | `preparar` em 2026-12-14 |
| Interface web | **sim**, no laboratório (React): atendimentos, simulador, disparador, supervisão, conhecimento, políticas, eventos, visão geral, configurações | e2e de 2026-12-14: 21 aprovados, 1 pulado de propósito |
| Motor de IA | **real e local**: Ollama com `qwen3:8b`, só em 127.0.0.1, sem serviço pago (decisão 67); motor simulado para testes | `/laboratorio/ambiente`; MEL-001 e MEL-002 |
| WhatsApp real | **não**: nenhum número real, nenhum envio externo, M3 não iniciada | decisões 31, 34 e 55 |
| Hospedagem | **nenhuma** | — |
| Autenticação de produção | **não**: chaves de desenvolvimento por linha de comando | MEL-046, MEL-069 |
| Testes | domínio 292, arquitetura 11, integração 767, interface 80, portão 37 | `testar.cjs` e CI de 2026-12-14 |

Situação de cada funcionalidade e próximos passos: `docs/desenvolvimento/backlog-melhorias.md` (ondas 0 a 5).

---

Testes automatizados não são disponibilidade em produção. Abaixo, o que foi **executado de verdade** na máquina local, sem serviços externos (`node ferramentas\demo\demo-local.cjs`).

## Resumo

| Pergunta | Resposta |
|---|---|
| Roda localmente agora? | **Sim.** Backend .NET + PostgreSQL em Docker. Demonstração de ponta a ponta executada. |
| Banco operacional? | **Sim, localmente** (PostgreSQL 17 em Docker, porta 55432). Migrações 0001 a 0006 aplicadas. Não há banco online. |
| Swagger/OpenAPI? | **OpenAPI sim** (`/openapi/v1.json`, só em desenvolvimento, 17 rotas). Não há tela Swagger UI; dá para abrir o JSON em qualquer visualizador OpenAPI ou usar o arquivo `docs/setup/api-local.http`. |
| Interface web? | **Não.** Só backend (API). O painel é a F6. |
| Hospedagem online? | **Nenhuma.** Nada publicado. |
| Envia mensagens ao WhatsApp? | **Não.** O envio real existe no código, mas está desligado e sem credenciais. |

## O que funciona (executado na demonstração local)

| Item | Situação |
|---|---|
| API de supervisão (`/supervisao/...`): conversas, fila, atribuição, assumir, liberar, responder, orientar, política, conhecimento | **Funciona** localmente com chave de API de desenvolvimento |
| Webhook do WhatsApp (`/whatsapp/webhook`): verificação, assinatura, registro, idempotência | **Funciona** com mensagens **simuladas** (assinadas pelo script) |
| Dados protegidos: CPF mascarado no histórico e cifrado | **Funciona** (visto na demo: "meu CPF é [DADO PROTEGIDO:CPF]") |
| Fila da IA e decisão do backend | **Funciona**, mas o motor de IA é um **substituto que nunca responde**: toda mensagem vai para supervisão |
| Resposta humana pela API | **Fica na fila**, não sai (envio desligado) |
| Governança do conhecimento (sugerir, aprovar, revogar, papéis) | **Funciona** |
| Testes automatizados | 450 testes passam (domínio, arquitetura, integração com PostgreSQL real) |

## Real × simulado

| Integração | Situação |
|---|---|
| PostgreSQL | **Real** (local, Docker) |
| WhatsApp Cloud API (receber) | **Simulado**: o script assina e envia o webhook como a Meta faria |
| WhatsApp Cloud API (enviar) | **Código real, desligado**, sem token, sem número; testado só com HTTP falso |
| Coexistência (app + API) | **Não verificada**: depende do cadastro do número real |
| Motor de IA | **Não existe** (F5): substituto que falha fechado |
| Autenticação | **Desenvolvimento**: chave de API por usuário, criada por linha de comando. Não serve para produção |
| Painel web | **Não existe** (F6) |

## O que falta para o primeiro atendimento de ponta a ponta

1. **Motor de IA (F5):** escolher o provedor e implementar o adaptador. Sem isso, nenhuma resposta automática sai; tudo vai para humano.
2. **Conteúdo do piloto:** assuntos autônomos, conhecimento aprovado e textos (decisão funcional).
3. **WhatsApp real:** conta Meta, número de teste, app, token, webhook público com HTTPS (ver `GUIA-ADMINISTRADOR.md`).
4. **Hospedagem com HTTPS** e banco gerenciado.
5. **Autenticação de produção** da API de supervisão.
6. **Painel (F6)** ou, até lá, operação pela API (ferramenta como o arquivo `.http`).

Com os itens 1 e 2, já dá para demonstrar respostas automáticas localmente, ainda simulando o WhatsApp.
