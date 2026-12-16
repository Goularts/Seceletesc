# Marco: QA Lote 01 — cadastro da empresa, assuntos em tags, políticas e conhecimento

Branch: `feat/qa-lote01` (este arquivo: `docs/desenvolvimento/marcos/qa-lote01.md`)
Risco: alto

Base: `docs/backlog-melhorias` (PR #19, empilhada sobre #16 a #18, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores.

## 1. Contexto consultado

Melhorias: MEL-012, MEL-013, MEL-015, MEL-035, MEL-071, MEL-072, MEL-073, MEL-074

Relacionadas, fora deste marco: MEL-014 (aviso por assunto), MEL-017 (esclarecimento por assunto), MEL-023 (escopo por ID controle), MEL-010 (leitura da política por todos os papéis), MEL-031 (linha do tempo).

- Pedido do Victor (2026-12-16), "QA Lote 01", P-LOTE01: implementar **agora** QA-01 a QA-06 sobre a estrutura atual, sem reorganizar o menu e sem iniciar outras ondas, "preferencialmente dentro das branches e PRs existentes, respeitando suas dependências". Antecipa MEL-012/013/015 (onda 4) e MEL-035 (onda 3) por instrução explícita; a dispensa fica registrada no histórico do backlog.
- Supervisor de Melhorias (G13), confronto em 2026-12-16:
  - QA-01 ≈ MEL-035 (decisão 60);
  - QA-02 ≈ MEL-012 (catálogo), MEL-013 (painel por assunto) e MEL-015 (classificação e auditoria);
  - QA-03, QA-04 (caixa do aviso), QA-05 e QA-06 são novos: MEL-071 a MEL-074.
- Decisões que valem: 10 e 19 (propriedades independentes, invariante 19), 14 e 21 a 25 (administrador gerencia a política; piso; INT e RES nunca automáticos), 26, 28 (validade por classificação), 39 e 62 a 64 (escopo de cliente por número; precedência), 60 (operador cria a empresa, administrador completa; nada do perfil vai à IA como conhecimento), 65, 66 e 68 (tipos de resposta; só o aviso aprovado), 69 (data informada pelo backend), 73 (leitura da política), 79 (uma fonte de verdade por regra).
- Diagnóstico do QA-03 (banco do laboratório, só leitura, 2026-12-16): os "assuntos do conhecimento fora das listas" com sufixo numérico ou aleatório ("Sábados 1797279796227", "Prazo de retorno uymfsvnw") foram criados pelo teste e2e `qa-conhecimento.spec.ts`, executado contra o laboratório em 2026-12-14, por orientação interna em atendimentos. O sufixo vem do próprio teste (`Date.now()` e, depois, letras aleatórias), não da tela. Escopos diferentes: "Prazo de retorno" virou cliente no número `lab-…`; "Sábados" ficou como atendimento; "informações de processos" nasceu em atendimento e foi editado para empresa. Hoje nenhum desses assuntos tem ID próprio: só o item de conhecimento tem (`itens_conhecimento.id`).
- Código existente: assuntos são texto livre comparado por `Normalizacao.ParaComparacao` na política (`assuntosAutonomos`, `assuntosExigemHumano`), no conhecimento (`itens_conhecimento.assunto`) e no validador (assunto declarado = assunto da fonte). O motor já classifica o assunto pelo significado e só pode declarar um da lista; o validador recusa o resto.
- Regressões e retrabalho ligados: RT-015 (409 na publicação, rebase preservado), REG-027 a REG-029 (conhecimento), RT-017 (identidade).

## 2. Dependências

- Base `docs/backlog-melhorias` (#19), que contém #16 (laboratório), #17 (motor real e tipos de resposta) e #18 (página de Políticas). Nada é integrado sem merge autorizado.
- Migração nova `0016_qa_lote01.sql`, incremental (o laboratório aplica sem recriar o banco; dados de homologação preservados).
- Depende do Ollama local só para a verificação manual da classificação contextual (QA-02); os testes automatizados usam o motor determinístico.
- Depois deste marco: MEL-014, MEL-017 e MEL-023 passam a ter o catálogo como base.

## 3. Impactos e casos extremos

**Catálogo de assuntos (MEL-012, QA-02 e QA-03)** (revisto pela revisão preventiva, seção 4)
- Tabela `assuntos` (id estável, empresa, nome, chave, criado em, quem cadastrou e como). É a identidade do assunto; o tratamento continua na política versionada e o conteúdo no conhecimento. Ligações explícitas por id: `itens_conhecimento.assunto_id` e `decisoes_envio.assunto_id`, com chave estrangeira composta `(tenant_id, assunto_id)` → `assuntos(tenant_id, id)`.
- **Quem cadastra:** só humanos autorizados, em dois momentos: ao **aprovar** uma versão de conhecimento (supervisor ou administrador, papel conferido no banco) e ao **publicar** a política (administrador). Sugestão, orientação pendente, item rejeitado e o modelo nunca criam assunto. Item ainda não aprovado mostra o nome dentro do próprio item, sem ID de catálogo.
- **Como:** o C# calcula a chave com a mesma `Normalizacao.ParaComparacao` do validador (fonte única da comparação) e chama `garantir_assunto(tenant, nome, chave)`, função `security definer` com `search_path` fixo, `revoke execute from public` e grant só à supervisão, que confere a empresa da sessão e a identidade comprovada na transação. Nenhum papel recebe INSERT, UPDATE ou DELETE em `assuntos`; tabela imutável, sem truncate, RLS forçado com `using` e `with check`.
- `itens_conhecimento.assunto_id`: nulo até a primeira aprovação; um gatilho só deixa mudar de nulo para um valor, junto com a aprovação, e nunca mais.
- **Nome do assunto:** validado nos três pontos de entrada (sugerir, orientar, publicar): até 100 caracteres, sem caracteres de controle ou formatação, sem vírgula (a lista vai ao modelo separada por vírgula) e sem dado protegido (o detector já é aplicado em `SugerirAsync` e `OrientarAsync`; passa a valer também na política). Nomes de pessoas não são detectáveis: limite registrado, mitigado pelo aviso abaixo.
- **Backfill** na migração: assuntos das versões de política e dos itens que já tiveram versão aprovada, em ordem de data e id; chave em SQL (NFKC, sem acentos, `lower` com `collate "pg_c_utf8"`, espaços colapsados), usada só aqui. Antes de fechar o script, os nomes do laboratório foram conferidos (só leitura): todos simples. Teste de integração confere, para todo item ligado, que a chave SQL do backfill é igual à do C#. O gatilho `tg_conhecimento_status` fica desligado só durante o UPDATE do backfill, na mesma transação.
- **Estar no catálogo não concede nada.** A lista que vai ao motor e ao validador continua sendo só a política vigente; teste: assunto do catálogo fora da política não entra na lista de assuntos autorizados enviada ao motor e não passa no validador (o item aprovado continua elegível como antes; quem barra a citação é o validador).
- Publicar a política deduplica pela chave normalizada e recusa o mesmo assunto nas duas listas mesmo com grafia diferente (antes a comparação era exata).
- Sem renomear assunto neste marco (limite).
- **Remoção de tag** = retirar das listas no rascunho da política (só no navegador), publicada como nova versão com o resumo de diferenças; remover de "exige humano" e mover em lote para "responde sozinha" aparecem como ampliação, assunto por assunto. Nada é apagado.
- Tag nova no rascunho aparece como "novo, ainda sem ID"; o ID nasce na publicação.
- **Seção do QA-03** ("Assuntos que a IA responde sozinha cadastrados em atendimento"), só para o administrador (a página de Políticas continua só dele): assuntos do catálogo ligados a itens cuja primeira versão veio de orientação interna em atendimento, com o ID do catálogo, o nome e a situação calculada (autorizado e em uso; autorizado sem conhecimento utilizável; depende de autorização; exige humano). Sugestões ainda pendentes aparecem só como contagem, com link para o Conhecimento. Clicar só abre o painel. Autorizar pede confirmação com aviso explícito de que o nome passa a ir à IA em todas as conversas da empresa, e não amplia o escopo do conhecimento: o item de cliente no número continua valendo só ali (teste).
- **Painel lateral:** identificação, tratamento (editável pelo administrador), situação, necessidade de conhecimento aprovado, itens ligados (a mesma consulta e o mesmo filtro de visibilidade da área Conhecimento, com os mesmos avisos de uso calculados por `ElegibilidadeConhecimento.AvisosDeUso`), escopo, classificações, validade, esclarecimento e aviso aplicáveis (globais hoje; por assunto são MEL-017 e MEL-014) e histórico do tratamento nas versões da política (só administrador). A situação não diz "responde sozinha" quando falta conhecimento utilizável, inclusive com CLI não liberada ou o envio de conhecimento de cliente desligado. Nomes sempre exibidos como texto.
- **Seleção múltipla:** o painel individual some; ficam "mover para…", "remover" (com confirmação) e "limpar seleção".
- **Resposta já na fila:** hoje o envio reconfere a elegibilidade das fontes, mas não se o assunto continua autorizado. Passa a reconferir: fonte de assunto que saiu de "responde sozinha" ou entrou em "exige humano" cancela a resposta não submetida e transfere (bug corrigido, com regressão registrada).

**Classificação contextual e auditoria (MEL-015)**
- A instrução do motor passa a dizer explicitamente que o assunto é identificado pelo significado da mensagem e do contexto elegível, nunca pela palavra exata, e que só vale um assunto da lista (versão da instrução incrementada).
- `decisoes_envio.assunto_id`: procurado só leitura no catálogo pela chave do assunto declarado, e só quando ele está na política usada pelo validador na transação; o texto livre do modelo não é gravado (seguranca 16 do mvp-ia). Decisões antigas ficam sem registro (a tela mostra "sem registro", nunca zero). Teste: decisão bloqueada por assunto fora da lista grava `assunto_id` nulo e não cria assunto. Os conhecimentos entregues e citados já são gravados (`itens_entregues`, `fontes_citadas`).
- Limite: a pertinência entre a mensagem e o assunto escolhido pelo modelo não é verificada de forma determinística (instrução de prompt, não controle); a barreira continua sendo o validador (assunto da lista igual ao da fonte citada).
- A seleção do conhecimento não muda: a cada mensagem, o núcleo relê a política e entrega ao motor todo o conhecimento elegível agora (aprovado, vigente, no escopo, classificação liberada, dentro da validade); o validador confere de novo no envio.

**Cadastro da empresa (MEL-035, QA-01)**
- Tabela `perfis_empresa` com versões imutáveis (nome fantasia, fuso, quem gravou, quando): só o administrador grava, com identidade comprovada (`gravado_por` = usuário comprovado na transação), FK composta para `usuarios_supervisao`, imutável e sem truncate, RLS com `with check`, só leitura para app e worker. A primeira versão é gravada pelo administrador na tela; o laboratório não grava perfil. A empresa (`tenants`) continua criada pelo operador ou pelo laboratório.
- Primeiro uso: o administrador vê o bloco "Cadastro da empresa" até confirmar uma vez (com o nome atual sugerido); os outros papéis veem só um aviso. Sem recadastro a cada acesso.
- Fuso: lista fechada de fusos IANA do Brasil, no C# e num `check` do banco; todos são resolvidos na inicialização (falha ali impede subir, nunca troca silenciosa). Lido na mesma transação que monta o contexto; o mesmo `ContextoTemporal` vai ao motor e ao validador. Precedência: fuso do perfil vigente; sem perfil, o fuso configurado do processo (`America/Sao_Paulo`). Trocar o fuso muda o "hoje" e o "amanhã" informados (decisão 69) e fica na versão do perfil; o vencimento do conhecimento é comparado em instante absoluto (UTC), então trocar o fuso nunca torna utilizável um item vencido (teste). Nada do perfil vai ao modelo como conhecimento; o nome fantasia não entra no contexto.
- Complementares do MEL-035 (razão social, CNPJ, logotipo etc.) ficam para depois.

**Aviso de encaminhamento (MEL-072, QA-04)**
- Campo novo `enviarAvisoTransferencia` na política; ausente = ligado (comportamento atual preservado). A regra fica no validador (`ValidarAvisoTransferencia`, motivo próprio `AvisoDesligado`). Desligado: a conversa é transferida e sinalizada normalmente; a decisão do validador não é gravada como bloqueio (sem ruído) e fica o evento `aviso_transferencia_desligado`. No envio, a política vigente é conferida **antes** da comparação do texto: aviso ainda não submetido é cancelado sem nova transferência; o que já foi submetido à Meta não é tratado como cancelável (decisão 49). Ligado: só o texto aprovado, como hoje.
- Social e esclarecimento continuam as únicas caixas que desligam um tipo; informativa e encaminhamento aparecem só como explicação (desligar o encaminhamento violaria as invariantes 2 e 3).

**Classificações e validade (MEL-073, MEL-074, QA-05 e QA-06)**
- Só tela: nomes completos e ajuda; três grupos: autorizáveis (PUB, TMP), com condições adicionais (CLI, NEG, EXC) e proibidas (INT, RES, mostradas como bloqueio, sem caixa). O conhecimento de cliente aparece num bloco só, com as duas condições que já existem (CLI liberada e "enviar conhecimento de cliente à IA"), sem mudar o significado.
- Validade máxima: seletor com opções em dias, "sem limite próprio" e "outro valor" (inteiro de 1 a 3650, conferido no backend como hoje), com valor vigente e o efeito: o item aprovado acima do novo prazo sai de uso até reavaliação (decisão 32). "Sem limite próprio" não dispensa a validade individual, obrigatória fora de PUB e para NEG e EXC (decisões 22 e 28). Validade individual continua com seletor de data, agora com o máximo permitido indicado.
- Comportamento existente, sem mudança neste marco: aumentar o prazo ou tirá-lo devolve ao uso, sem reavaliação humana, o item que estava fora só pelo prazo. Levado ao Victor como pendência (seção 5).

**Dados e operação**
- Laboratório: a migração entra na próxima subida, sem recriar o banco; os registros de homologação ficam (inclusive os assuntos do e2e).
- Concorrência: publicação continua com `versaoEsperada` (409); perfil também, com versão esperada.

## 4. Revisão preventiva

Revisores: `seguranca`, `guardiao-regras` e `arquiteto`, sobre este plano, em 2026-12-16, antes de qualquer edição em `src/`. Os vereditos foram bloqueado (guardiao), dois altos (seguranca) e quatro bloqueantes (arquiteto). Todos foram incorporados acima. Disposição:

| Achado | Disposição |
|---|---|
| seguranca 1 (qualquer papel cadastraria no catálogo pela sugestão) e guardiao 2 | corrigido no plano: catálogo só na aprovação e na publicação |
| seguranca 2 (nome de assunto de cliente vai ao contexto de todos) e guardiao 3 | corrigido: aviso e confirmação ao autorizar; seção do QA-03 só do administrador; teste de não inclusão; limite do detector registrado |
| seguranca 3, 4 e 9; guardiao 10 | corrigido: função `security definer` fechada, FKs compostas, `assunto_id` imutável depois de definido, perfil com os gatilhos da política |
| seguranca 5; arquiteto 1, 2 e 10 (equivalência da chave) | corrigido: chave calculada em C# (fonte única); SQL só no backfill, com `pg_c_utf8` e teste; domínio do nome restrito |
| seguranca 6 (mesmo assunto nas duas listas com grafia diferente) | corrigido: deduplicação e recusa pela chave normalizada |
| seguranca 7; arquiteto 4, 7, 8 e 9 (gatilhos) | corrigido: sem gatilhos de cadastro; vínculo em C# na transação da aprovação e da publicação |
| seguranca 8 (aviso desligado só no processador) | corrigido: motivo no validador; conferência antes da comparação do texto |
| seguranca 10; arquiteto 14; guardiao 8 (fuso) | corrigido: lista fechada no banco, resolução na inicialização, mesma transação, teste de vencimento |
| seguranca 11; guardiao 1 (visibilidade no painel) | corrigido: mesma consulta e filtro do Conhecimento; histórico e QA-03 só do administrador |
| seguranca 12; arquiteto 11 (`assunto_id` da decisão) | corrigido: só leitura, só na política da transação; nulo = "sem registro" |
| guardiao 4 (resposta na fila com assunto retirado) | corrigido: reconferência no envio (bug existente) |
| guardiao 5, 6, 7 e 9 | corrigido: situação pela `ElegibilidadeConhecimento`; ampliação em lote destacada; limite da pertinência registrado; texto da validade |
| guardiao 11 (texto em `operacao-chatbot.md`) | aceito: a edição pede confirmação do Victor no momento da edição |
| arquiteto 3, 5, 6, 12 e 13 (backfill, RLS, ordem, `gen_random_uuid`, checksum) | corrigido: gatilho de status desligado só no backfill; FORCE retirado e restaurado; ordem explícita; 0016 aplicada no laboratório só na versão final (correção depois vira 0017) |
| seguranca 1, parte "revogar INSERT de `itens_conhecimento` do `seceletesc_app`" | adiado: nenhum caminho do app insere itens hoje, e com o catálogo só na aprovação esse INSERT não cria assunto; mexer em grants fica fora do escopo do lote |
| guardiao, lacuna (aumentar o prazo devolve itens ao uso sem reavaliação) | levado ao Victor (seção 5); comportamento existente não muda |

## 5. Decisões humanas

Nenhuma pendente. O pedido P-LOTE01 já define o que cabia ao Victor:
- implementar agora, antecipando MEL-012/013/015 e MEL-035, sobre a pilha existente;
- o título da seção do QA-03, com a ressalva de que a origem em atendimento não autoriza nada;
- a caixa global do aviso de encaminhamento (só restringe; decisões 7 e 66 preservadas).

A linha em `docs/business-rules/operacao-chatbot.md` sobre a caixa do aviso pede confirmação na edição.

Pendência levada ao Victor no relatório, sem bloquear o marco (comportamento existente, que este lote não muda): aumentar a validade máxima de uma classificação, ou retirá-la, devolve ao uso, sem reavaliação humana, o conhecimento que estava fora só pelo prazo. **Decidida em 2026-12-16 (decisão 80):** deve exigir reavaliação e aprovação humana, com auditoria. A correção fica no backlog (MEL-075), fora deste lote.

## 6. Plano e critérios de aceitação

- [x] A1. Migração 0016: catálogo `assuntos` com backfill, vínculo dos itens (na aprovação) e das decisões, função de cadastro fechada, RLS e grants; `perfis_empresa` com versões, administrador e identidade comprovada. Aplicada no laboratório sem recriar o banco.
- [x] A2. Chave do catálogo calculada pela mesma função do validador; backfill conferido contra o C#; nome de assunto com domínio restrito nos três pontos de entrada; mesmo assunto nas duas listas recusado pela chave.
- [x] A3. Cadastro da empresa: GET e PUT do perfil; só administrador grava; fuso da lista fechada; versão esperada; primeiro uso na tela; fuso usado na data informada ao motor.
- [x] A4. Políticas com tags (autônomos, exigem humano, cadastrados em atendimento e outros), painel lateral com Salvar e Remover, seleção múltipla, confirmação de remoção e link para o conhecimento.
- [x] A5. Painel e Conhecimento leem os mesmos registros (itens com `assuntoId` e os mesmos avisos de uso); aprovação, revogação e vencimento aparecem nos dois.
- [x] A6. Classificação contextual: instrução do motor ajustada; `assunto_id` gravado na decisão; o modelo não cria assunto (teste com assunto fora da lista); sugestão não cria assunto; assunto do catálogo fora da política não entra na lista de assuntos autorizados do contexto nem passa no validador.
- [x] A7. Caixas dos tipos de resposta com ajuda; caixa do aviso de encaminhamento; transferência com e sem aviso e aviso na fila cancelado (testes de integração); resposta na fila com assunto retirado da política cancelada no envio.
- [x] A8. Classificações em três grupos, com INT e RES sem caixa; bloco do conhecimento de cliente.
- [x] A9. Validade máxima com seletor e explicação; validade individual com máximo indicado.
- [x] A10. Isolamento entre empresas no catálogo e no perfil; autorização de assunto não amplia escopo de cliente no número.
- [x] A11. Testes do portão aprovados; e2e no navegador contra o laboratório real; verificação da classificação contextual com o Ollama.
- [x] A12. Revisão final (seguranca, guardiao-regras) registrada com disposição; backlog atualizado (MEL-071 a 074 e complementos); CI verde.

## 7. Agentes

- Principal: plano, migração, backend, tela, testes e coordenação (tarefa do Ruflo `qa-lote01`).
- `supervisor-melhorias`: confronto com o backlog (feito, seção 1).
- `seguranca`, `guardiao-regras` e `arquiteto`: revisão preventiva do plano; `seguranca` e `guardiao-regras` na revisão final.
- Revisão independente: CI.

## 8. Evidências

- **Portão** (`node ferramentas\portao\testar.cjs`, Release, sobre o código final): domínio 364, arquitetura 11, integração 794, todos aprovados. Inclui os 27 testes de `QaLote01Testes` e os de `QaLote01DominioTestes`; regressões REG-035 e REG-036.
- **Painel** (`npx vitest run`): 104 testes aprovados; lint e `tsc` limpos.
- **Migrações:** 0016 ensaiada sobre uma cópia do banco do laboratório num contêiner descartável (17 assuntos, itens aprovados vinculados, rejeitado e pendente sem vínculo) e aplicada pelo `preparar`, sem recriar o banco; 0017 (gatilho do vínculo, revisão final) aplicada da mesma forma. Dados do laboratório preservados.
- **Navegador contra o laboratório real** (`npx playwright test e2e/qa-lote01.spec.ts`): 3/3 (cadastro no primeiro uso na segunda empresa fictícia, leitura pelo atendente, etiquetas com ID, painel lateral, lote, seção do QA-03, aviso, classificações e validade, link para o mesmo item no Conhecimento). Nada publicado: rascunho descartado. Regressão da interface (`e2e/laboratorio.spec.ts`): 12 aprovados, 2 pulados (exigem motor simulado ou interface compilada).
- **Classificação contextual com o Ollama (qwen3:8b):** "Vocês atendem sábado?" classificada como `horario`; `decisoes_envio.assunto_id` gravado com o ID do catálogo; resposta aprovada pelo validador com a fonte aprovada.
- **Mesmos registros nas duas telas:** o item traz `assuntoId` e os mesmos avisos de uso em Conhecimento e Políticas (teste de integração `Orientacao_nao_cadastra_assunto_e_a_aprovacao_cadastra_e_vincula` e e2e com o link `#/conhecimento/<id>`).
- **Regra do produto:** linha do aviso de encaminhamento em `operacao-chatbot.md`, editada com a confirmação de `docs/business-rules/**`.
- **Revisão final:** `docs/desenvolvimento/revisoes/2026-12-16-qa-lote01.md` (guardião APROVADO; seguranca sem alto), todas as disposições registradas.

## 9. Problemas e retrabalho

- Migração 0016 falhava no backfill sob RLS forçado (validação de chave estrangeira sem empresa na sessão): corrigido com o padrão da 0007 antes de aplicar em qualquer banco persistente.
- Achados da revisão final (RT-018): seção do QA-03 com sugestões pendentes, esclarecimento sem reconferência do assunto, gatilho sem a transição da aprovação, entre outros; todos corrigidos antes do PR (0017 para o banco).
- Limites que continuam: não há renomear assunto; o detector não reconhece nome de pessoa; a pertinência da classificação não é determinística (o validador é a barreira); decisões anteriores à migração não têm `assunto_id`; a correspondência nome × chave no vínculo é conferida no C#.
- Decisão 80 (2026-12-16): ampliar ou retirar a validade máxima não pode devolver ao uso sem reavaliação; correção no backlog (MEL-075), fora deste lote.
