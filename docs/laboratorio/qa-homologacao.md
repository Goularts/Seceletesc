# QA funcional e homologação da F5

Registro consolidado das observações do QA do Laboratório (pedido do Victor, 2026-12-08). Cada observação diz:
- de que **tipo** é: defeito, usabilidade ou regra de negócio;
- o comportamento atual e o esperado;
- a causa, a solução e os testes;
- a situação da homologação.

**Módulos:**
- **QA-01:** identificação e nomenclatura;
- **QA-02:** conhecimento, escopos e aprovações;
- **QA-03:** assuntos e tratamentos;
- **QA-04:** atendimento e supervisão;
- **QA-05:** painel analítico e notificações;
- **QA-06:** inteligência conversacional;
- **QA-07:** validação integrada e regressão.

**Situação:** QA-01 e QA-02 em andamento. QA-03 em diante só depois da homologação dos dois.

**Onde fica cada coisa:**
- defeitos e usabilidade compatíveis com a F5 ficam no PR #16;
- evoluções de regra de negócio são planejadas à parte, quando aprovadas;
- plano técnico dos ajustes: `docs/desenvolvimento/marcos/f5-laboratorio.md`, seção 3, "QA funcional".

## QA-01: identificação e nomenclatura

| Id | Tipo | Atual | Esperado | Causa | Solução | Testes | Situação |
|---|---|---|---|---|---|---|---|
| QA-01.1 | usabilidade | "Número" mostra o número da empresa e "Cliente" mostra o telefone do contato | "ID controle" = número de atendimento da empresa; "Número" = telefone do contato | rótulos da interface | rótulos trocados nas telas de atendimentos, supervisão, simulador e disparador; API, entidades e colunas sem mudança de nome | testes de interface e e2e | em implementação |
| QA-01.2 | usabilidade (dado pessoal novo, autorizado) | não há nome para o cliente | campo "Cliente" editável (apelido), sem mudar a identidade técnica | não existia campo equivalente no domínio (conferido: `clientes` só tem `wa_id`) | tabela append-only `apelidos_cliente`, com histórico, autoria pelo banco, RLS por empresa e fora do alcance do motor de IA | integração (permissões, empresa, dado protegido, sem acesso do app e do worker) e e2e | em implementação |

## QA-02: conhecimento, escopos e aprovações

| Id | Tipo | Atual | Esperado | Causa | Solução | Testes | Situação |
|---|---|---|---|---|---|---|---|
| QA-02.1 | usabilidade | v1 e v2 com o mesmo texto, uma aprovada e outra não, parecendo dois conhecimentos | uma configuração por item, agrupada por assunto, com as versões no histórico | **não é duplicação:** a aprovação grava uma versão nova com as permissões de quem aprova (v1 = proposta, v2 = aprovada), conferido no banco do laboratório; a tela mostrava as versões soltas | lista por assunto; cada configuração com conteúdo, abrangência, situação e ações; histórico com rótulo, autor, aprovador e datas | testes de interface e e2e | em implementação |
| QA-02.2 | usabilidade | não há edição pela tela; autores aparecem como GUID | editar, revisões pendentes, aprovar ou rejeitar, revogar (arquivar), histórico com nomes | tela incompleta; a API já tinha `editar` | formulário de edição (nova versão pendente, a vigente continua); filtro de pendentes; nomes de autor e aprovador pelo backend; grupo "Arquivados"; sem exclusão física | integração (nomes só da própria empresa) e e2e | em implementação |
| QA-02.3 | usabilidade e regra | abrangência difícil de entender; `Proposta` oferecido | escolher entre toda a empresa, um ID controle, um cliente num ID controle | só existem `Empresa`, `Cliente` + número e `Atendimento`; `Proposta` está fora de uso (decisão 18) | oferecidos os três existentes, por extenso; `Proposta` removido. **"Todos os clientes de um ID controle" não existe:** ver decisões abaixo | testes de interface | em implementação |
| QA-02.4 | usabilidade | "Referência do escopo (GUID)" digitada à mão | seletores com apelido, número e ID controle | interface | seletores a partir das conversas visíveis ao usuário; o backend continua validando | testes de interface e e2e | em implementação |
| QA-02.5 | **defeito** | aprovação recusada: "Regra não atendida (422): cliente do escopo não encontrado" | aprovar no escopo do cliente da conversa de origem | **interface:** o escopo `Cliente` exige o id interno do cliente (que a tela não mostrava) e o número da empresa; o rótulo "Número do escopo (cliente)" levava a digitar o telefone. A validação do backend está correta e foi mantida. A tentativa recusada não gravou nada (conferido) | seletores e a opção "este cliente neste ID controle", resolvida a partir da conversa de origem | integração (aprovação válida; outra empresa, número errado, `Proposta` recusados) e e2e pela interface | em implementação |

## Decisões para a consulta consolidada

Não bloqueiam QA-01 nem QA-02.

- **D-QA-1 (decidida em 2026-12-08: planejar com o QA-03, decisão 59): abrangência "um ID controle".** Hoje o conhecimento vale para a empresa toda, para um cliente num número ou para uma conversa. Um conhecimento que valha só para um número da empresa (por exemplo, a unidade de outra cidade) é **escopo novo**, e muda o que a IA pode usar. *Recomendação:* aprovar como evolução, planejada com o QA-03 (assuntos por número), com precedência explícita, na ordem conversa → cliente no número → número → empresa, e com teste de não ampliação.

## Como repetir os testes manualmente

Ao concluir o QA-01 e o QA-02, este documento recebe o roteiro de homologação e as evidências.
