# QA funcional e homologação da F5

> Situação, prioridade e homologação de cada item ficam em `docs/desenvolvimento/backlog-melhorias.md` (desde 2026-12-13). Este arquivo guarda o detalhe técnico das observações do QA (atual, esperado, causa, solução) e os roteiros manuais. Correspondência: QA-01.1 = MEL-037, QA-01.2 = MEL-038, QA-02.1 a 02.3 = MEL-018, QA-02.4 e 02.5 = MEL-019, QA-01A = MEL-035, QA-01B = MEL-036, QA-02A.1 = MEL-020, QA-02A.2 e 02A.4 = MEL-022, QA-02A.3 = MEL-021, D-QA-1 = MEL-023.

Registro consolidado das observações do QA do Laboratório (pedido do Victor, 2026-12-08). Cada observação diz:
- de que **tipo** é: defeito, usabilidade ou regra de negócio;
- o comportamento atual e o esperado;
- a causa, a solução e os testes;
- a situação da homologação.

**Módulos:**
- **QA-01:** identificação e nomenclatura;
  - **QA-01A:** cadastro e configuração da empresa;
  - **QA-01B:** cadastro e gerenciamento dos números;
- **QA-02:** conhecimento, escopos e aprovações;
  - **QA-02A:** revisão e simplificação dos escopos de conhecimento;
- **QA-03:** assuntos e tratamentos;
- **QA-04:** atendimento e supervisão;
- **QA-05:** painel analítico e notificações;
- **QA-06:** inteligência conversacional;
- **QA-07:** validação integrada e regressão.

**Situação:** QA-01 e QA-02 implementados no PR #16, aguardando a homologação do Victor. Testes de navegador aprovados contra o laboratório em 2026-12-14 (migração 0014 aplicada sem recriar o banco). QA-03 em diante só depois da homologação dos dois.

**Onda 0 (roteiro `roteiro-onda0.md`), 2026-12-15:**
- R1, conversa real com a IA: **aprovado**. A aprovação é da experiência conversacional, não a certificação integral da segurança do motor;
- R2 a R4 aguardam a avaliação;
- situação no backlog: MEL-062.

**Onde fica cada coisa:**
- defeitos e usabilidade compatíveis com a F5 ficam no PR #16;
- evoluções de regra de negócio são planejadas à parte, quando aprovadas;
- plano técnico dos ajustes: `docs/desenvolvimento/marcos/f5-laboratorio.md`, seção 3, "QA funcional".

## QA-01: identificação e nomenclatura

| Id | Tipo | Atual | Esperado | Causa | Solução | Testes | Situação |
|---|---|---|---|---|---|---|---|
| QA-01.1 | usabilidade | "Número" mostra o número da empresa e "Cliente" mostra o telefone do contato | "ID controle" = número de atendimento da empresa; "Número" = telefone do contato | rótulos da interface | rótulos trocados nas telas de atendimentos, supervisão, simulador e disparador; API, entidades e colunas sem mudança de nome | testes de interface e e2e | implementado; aguarda homologação |
| QA-01.2 | usabilidade (dado pessoal novo, autorizado) | não há nome para o cliente | campo "Cliente" editável (apelido), sem mudar a identidade técnica | não existia campo equivalente no domínio (conferido: `clientes` só tem `wa_id`) | tabela append-only `apelidos_cliente`, com histórico, autoria pelo banco, RLS por empresa e fora do alcance do motor de IA | integração (permissões, empresa, dado protegido, sem acesso do app e do worker) e e2e | implementado; aguarda homologação |

## QA-02: conhecimento, escopos e aprovações

| Id | Tipo | Atual | Esperado | Causa | Solução | Testes | Situação |
|---|---|---|---|---|---|---|---|
| QA-02.1 | usabilidade | v1 e v2 com o mesmo texto, uma aprovada e outra não, parecendo dois conhecimentos | uma configuração por item, agrupada por assunto, com as versões no histórico | **não é duplicação:** a aprovação grava uma versão nova com as permissões de quem aprova (v1 = proposta, v2 = aprovada), conferido no banco do laboratório; a tela mostrava as versões soltas | lista por assunto; cada configuração com conteúdo, abrangência, situação e ações; histórico com rótulo, autor, aprovador e datas | testes de interface e e2e | implementado; aguarda homologação |
| QA-02.2 | usabilidade | não há edição pela tela; autores aparecem como GUID | editar, revisões pendentes, aprovar ou rejeitar, revogar (arquivar), histórico com nomes | tela incompleta; a API já tinha `editar` | formulário de edição (nova versão pendente, a vigente continua); filtro de pendentes; nomes de autor e aprovador pelo backend; grupo "Arquivados"; sem exclusão física | integração (nomes só da própria empresa) e e2e | implementado; aguarda homologação |
| QA-02.3 | usabilidade e regra | abrangência difícil de entender; `Proposta` oferecido | escolher entre toda a empresa, um ID controle, um cliente num ID controle | só existem `Empresa`, `Cliente` + número e `Atendimento`; `Proposta` está fora de uso (decisão 18) | oferecidos os três existentes, por extenso; `Proposta` removido. **"Todos os clientes de um ID controle" não existe:** ver decisões abaixo | testes de interface | implementado; aguarda homologação |
| QA-02.4 | usabilidade | "Referência do escopo (GUID)" digitada à mão | seletores com apelido, número e ID controle | interface | seletores a partir das conversas visíveis ao usuário; o backend continua validando | testes de interface e e2e | implementado; aguarda homologação |
| QA-02.5 | **defeito** | aprovação recusada: "Regra não atendida (422): cliente do escopo não encontrado" | aprovar no escopo do cliente da conversa de origem | **interface:** o escopo `Cliente` exige o id interno do cliente (que a tela não mostrava) e o número da empresa; o rótulo "Número do escopo (cliente)" levava a digitar o telefone. A validação do backend está correta e foi mantida. A tentativa recusada não gravou nada (conferido) | seletores e a opção "este cliente neste ID controle", resolvida a partir da conversa de origem | integração (aprovação válida; outra empresa, número errado, `Proposta` recusados) e e2e pela interface | implementado; aguarda homologação |

## QA-01A, QA-01B e QA-02A (pedido de 2026-12-09)

Diagnóstico e desenho em `qa-01a-01b-02a-desenho.md`. Nada implementado; cada um vira marco próprio depois das decisões D-QA-2 a D-QA-5 e da homologação do QA-01 e do QA-02.

| Id | Tipo | Atual | Esperado | Causa | Solução proposta | Situação |
|---|---|---|---|---|---|---|
| QA-01A.1 | regra (nova funcionalidade) | a empresa só tem nome e o painel mostra o GUID | área "Minha empresa" com configuração inicial por empresa | `tenants` só guarda `id` e `nome` | perfil com obrigatórios mínimos (nome fantasia, fuso); dados não vão à IA; empresa fictícia nova no laboratório | desenho; D-QA-2 decidida (decisão 60); aguarda homologação do QA-01 e QA-02 |
| QA-01B.1 | regra (nova funcionalidade) | o número aparece só como `phone_number_id` | área "Números de atendimento" com etapas separadas | `tenant_numeros_whatsapp` não tem telefone de exibição, apelido, finalidade nem verificação | colunas novas, verificação simulada no laboratório e real só na M3; apelido do número nas telas | desenho; D-QA-3 decidida (decisão 61); aguarda homologação do QA-01 e QA-02 |
| QA-02A.1 | usabilidade e regra | "esta conversa" e "este cliente neste ID controle" parecem iguais | três níveis permanentes: global, ID controle, cliente no ID controle | a conversa é única por empresa, cliente e número: os dois escopos alcançam o mesmo conjunto; só diferem numa borda de permissão | unificar na tela sem migrar dados; orientação nasce como cliente no ID controle | desenho; D-QA-4 decidida (decisão 62); aguarda homologação do QA-01 e QA-02 |
| QA-02A.2 | regra | sem precedência: o motor recebe geral e específico do mesmo assunto, e o validador aceita qualquer um | o mais específico prevalece, sem conceder autoridade | `ListarFontesCandidatasAsync` e `ValidadorEnvio` não comparam níveis | precedência por assunto normalizado e motivo `FonteSuperada` | desenho; D-QA-5 decidida (decisão 63); aguarda homologação do QA-01 e QA-02 |
| QA-02A.3 | usabilidade (diretrizes de 2026-12-10) | abrangência escolhida em área genérica; seletores montados das 200 primeiras conversas; sem resumo | "A quem se aplica este conhecimento?" com campos junto à opção, seletores com busca a partir dos cadastros e frase-resumo antes de gravar | interface do QA-02 | radio com campos dinâmicos e limpeza; consultas paginadas no servidor; "Um número da empresa" só aparece com o QA-03 | desenho; aguarda homologação do QA-01 e QA-02 |
| QA-02A.4 | regra (decisão 64) | — | só o geral efetivamente superado sai do contexto; complementares ficam | — | quem aprova o específico marca quais gerais ele substitui; filtro antes do motor; `FonteSuperada` no validador | desenho; aguarda homologação do QA-01 e QA-02 |

## Decisões para a consulta consolidada

Não bloqueiam QA-01 nem QA-02.

- **D-QA-1 (decidida em 2026-12-08: planejar com o QA-03, decisão 59): abrangência "um ID controle".** Hoje o conhecimento vale para a empresa toda, para um cliente num número ou para uma conversa. Um conhecimento que valha só para um número da empresa (por exemplo, a unidade de outra cidade) é **escopo novo**, e muda o que a IA pode usar. *Recomendação:* aprovar como evolução, planejada com o QA-03 (assuntos por número), com precedência explícita, na ordem conversa → cliente no número → número → empresa, e com teste de não ampliação. *(Ordem superada pelas decisões 62 e 63: cliente no ID controle → ID controle → global; "esta conversa" e "cliente no ID controle" viram uma opção só na tela.)*

## Como repetir os testes manualmente

**Antes:** o servidor do laboratório precisa do código novo e da migração 0014 (só acrescenta; nada é apagado). No CMD, na pasta `C:\dev\Seceletesc`:

1. encerre o servidor que estiver aberto (`Ctrl+C` na janela dele);
2. `node ferramentas\laboratorio\laboratorio.cjs preparar` (aplica a migração sem recriar o banco; conferido no código: só cria o que falta e não apaga nada);
3. `node ferramentas\laboratorio\laboratorio.cjs iniciar` e abra `https://127.0.0.1:7443` (o `iniciar` compila a interface de novo quando ela está desatualizada).

**Roteiro A: nomes e apelido (QA-01), como supervisor ou administrador**
1. Simulador: abra uma janela de cliente e mande "Bom dia". O campo do número de atendimento da empresa agora se chama **ID controle**.
2. Atendimentos: a lista tem as colunas **Cliente** (apelido ou "sem apelido"), **Número** (telefone do contato) e **ID controle**.
3. Abra a conversa e clique em **editar apelido**. Tente `ligar 11987654321`: o backend recusa (422, parece telefone). Grave `Maria (recepção)`: aparece "apelido salvo" e o nome passa a aparecer na lista, em todos os IDs controle da empresa.
4. Entre como **atendente**: na fila, as conversas não atribuídas mostram o telefone parcialmente oculto e **sem** o apelido. Em conversa atribuída a ele, o atendente define um apelido, mas não troca o que outra pessoa definiu (403).

**Roteiro B: conhecimento a partir de uma conversa (QA-02 e o 422), como administrador**
1. Atendimentos: abra uma conversa, escreva uma **orientação interna** (ex.: "O retorno do exame sai em até dois dias úteis") com um assunto e clique em **Orientar**.
2. Clique em **abrir a sugestão no Conhecimento**. A tela mostra a configuração "em revisão · não é usado", a conversa de origem e o painel **Aprovar**.
3. Em **Abrangência**, clique em **este cliente neste ID controle** (não há campo de GUID nem a opção "Proposta"). O seletor mostra o apelido ou o número do cliente e o ID controle. Aparece o aviso de ampliação em relação à origem.
4. Marque **PUB · público** e clique em **Aprovar v1**. A situação passa a **em uso**. Antes, este passo dava "Regra não atendida (422): cliente do escopo não encontrado".
5. Abra **Histórico**: v1 "proposta (orientação interna)" com o autor, e v2 "aprovação da v1" com quem aprovou e as datas.
6. Clique em **Editar conteúdo ou permissões**, mude o texto e clique em **Propor edição**: aparece "edição pendente" e a versão em vigor continua valendo até ser aprovada. Rejeite-a com um motivo: a vigente continua em uso.
7. **Revogar (arquivar)** só fica ativo depois de marcar a confirmação. A configuração revogada vai para o filtro "arquivadas" e nada é apagado.

**Roteiro C: recusas (o backend decide), como supervisor**
1. Repita os passos 1 a 3 do roteiro B como **supervisor**: o aviso diz que só o administrador amplia. Ao aprovar, o backend recusa (403).
2. Clique em **esta conversa** e aprove: aceito, porque é o escopo da origem.

*Este roteiro reflete a tela atual. Quando o QA-02A (MEL-020) unificar "esta conversa" e "cliente no ID controle" (decisão 62), o passo 2 muda.*

**Testes automáticos:**
- integração: `QaF5Testes` (14 casos: 422, B1, B2, B3, apelido, nomes);
- interface: `src/Seceletesc.Web/src/testes/conhecimento.test.ts`;
- navegador: `src/Seceletesc.Web/e2e/qa-conhecimento.spec.ts`, rodado contra o laboratório com `E2E_URL=https://127.0.0.1:7443`. Última execução: 2026-12-14, aprovada (suíte completa: 21 aprovados, 1 pulado de propósito).

**Regressões registradas:** REG-027 a REG-030. **Retrabalho:** RT-013.

## QA Lote 05 (2026-12-17): estado, agrupamento por regras, detalhe e orientações de resposta

**Antes:** a migração 0020 só acrescenta (nada é apagado; os grupos do lote 04 ficam no banco sem uso). No CMD, em `C:\dev\Seceletesc`: encerre o servidor aberto, rode `node ferramentas\laboratorio\laboratorio.cjs preparar` e depois `node ferramentas\laboratorio\laboratorio.cjs iniciar`.

**Roteiro D: estado coerente (QA-22), como administrador**
1. Conhecimento: a tabela tem as colunas **Conhecimento** (aprovado, em revisão, rejeitado, revogado, expirado) e **IA (política e uso)**, com dois selos: a autonomia na política e o uso. "Aprovado" nunca aparece como "Em uso pela IA" por si só.
2. Abra um conhecimento aprovado cujo assunto não está entre os que a IA responde sozinha: aparece **Aguardando autorização da IA**, com a explicação de que a autorização é do administrador, na política.
3. Políticas: clique no mesmo assunto (em "Outros assuntos do conhecimento"). O painel mostra o mesmo estado. Mude o tratamento no rascunho: aparece "vale só ao publicar".

**Roteiro E: detalhe em duas partes (QA-24)**
1. No detalhe do conhecimento, a parte de cima mostra o título legível, o conteúdo, a quem se aplica, o estado e as **Orientações de resposta**.
2. **Detalhes** fica recolhido: abra para ver validade, quem propôs e aprovou, conversa de origem, ID controle e escopo, id, versão, datas e histórico.

**Roteiro F: orientações de resposta (QA-25)**
1. Num conhecimento aprovado, em **Nova orientação**, escolha a finalidade, escreva "Pergunte qual exame o cliente fez antes de explicar." e clique em **Sugerir orientação**. Ela entra **em revisão**.
2. Tente "Peça o CPF do cliente" ou "Diga que fica pronto em 2 dias": o backend recusa (422).
3. Crie uma segunda orientação. Clique numa delas e em **Aprovar v1**. Se o assunto não estiver autorizado, a orientação fica "aprovada, mas fora de uso", com o motivo: a orientação não dá autonomia.
4. **Propor edição**: o texto novo aparece em **Edição pendente (v3)**, acima de **Aprovar v3** (cada aprovação gera uma versão, então a v1 aprovada virou v2). Aprove e abra **Histórico**: todas as versões e os eventos de auditoria.
5. Ctrl + clique (Command no Mac) em duas orientações, **Revogar selecionadas**, informe o motivo e confirme. Como **atendente**, só aparece "Sugerir orientação".
6. Num conhecimento CLI, NEG, EXC ou RES, o supervisor vê que só o administrador aprova ou revoga.

**Roteiro G: assuntos agrupados (QA-23), como supervisor**
1. Menu **Assuntos agrupados**: não há "Agrupar agora". Os grupos vêm de regras fixas (`agrupamento-v1`), sem IA.
2. Abra "Sábados" e "Prazo do resultado" (o título é o nome mais frequente do grupo). Se os registros têm estados diferentes, o grupo diz "situações diferentes". Cada grupo mostra por que os itens estão juntos, as variações, as solicitações por ID controle e os conhecimentos com o nome registrado. "Prazo de retorno" fica em outro grupo.
3. **Separar** um registro, escolher um grupo de destino e **Confirmar que equivale**. Em **Ajustes humanos**, **Desfazer**. Nada muda no Conhecimento, nas Políticas ou nas conversas.
4. **Criar conhecimento a partir do grupo**: abre o formulário normal com o assunto preenchido e o conteúdo vazio, e o conhecimento entra em revisão.

**Testes automáticos:**
- domínio: `QaLote05Testes`;
- integração: `Conhecimento/QaLote05Testes`;
- arquitetura: `NaturezaConhecimentoTestes` e `FronteirasTestes`;
- interface: `orientacoes.test.tsx`, `agrupamento.test.tsx`, `conhecimento-tabela.test.tsx`, `politicas.test.tsx`;
- navegador: `e2e/qa-lote05.spec.ts`.

Transferência para outro agente: `docs/desenvolvimento/qa/qa-lote05-handoff.md`.
