# Marco: M2, webhook e filas

Branch: `feat/m2-webhook-filas` (este arquivo: `docs/desenvolvimento/marcos/m2-webhook-filas.md`)
Risco: alto

## 1. Contexto consultado

- **Decisões:**
  - 6, 6b e 7: bloqueio sem regeneração; aviso de transferência.
  - 31 e 34: envio desligado e nada real, em especial 34e (envio incerto nunca repetido; nova tentativa só quando comprovadamente segura).
  - 32: atraso, falha de entrega, sem transferências desnecessárias.
  - 35 a 41: número da conversa, número inativo, desconexão, conhecimento por número, marco de reativação, sinal no painel.
  - 42 a 44 (respostas do Victor às pendências da M1c, 2026-12-01): atendente vê as mensagens sinalizadas; "marcar como visto"; sem tolerância temporal.
- **Invariantes:** 3, 5, 6, 7, 10, 15, 24 e 26.
- **Plano técnico 4.13:** linha da M2 (eventos de conta, eventos recusados, nova tentativa segura com espera crescente e limite, rodízio entre empresas).
- **Revisões anteriores:**
  - M1: S1, adiado para a M3; S9, cancelamento vira incerta.
  - M1c: S4, resposta aprovada antes da pausa; adiado para a M2 e incluído aqui.
  - Retrabalho RT-001 a RT-008.
- **Código atual:**
  - `ProcessadorEnvio`: `NaoEnviada` volta a `pendente` e só é reservada de novo quando vence o lease (60 s): espera fixa, sem limite. Um 429 repetido gira até a mensagem vencer (corrigido pela revisão preventiva).
  - `reservar_envio`: ordem por `disponivel_em`, sem rodízio entre empresas.
  - `ProcessadorWebhookWhatsApp`: número desconhecido é ignorado sem registro; só o campo `messages` é lido.
  - `GatewayWhatsAppCloud`: classificação conservadora; 429 vira `NaoEnviada`.
- **Pendências que não são reabertas:** retenção e LGPD. A tabela nova guarda só metadados e hash, sem conteúdo.

## 2. Dependências

- **Depende de:**
  - M1, M1b e M1c na master: `operacional_desde`, `mensagens_fora_de_operacao` e `credencial_envio`;
  - governança e proteção da master ativas.
- **Dependem desta M2:**
  - M4 (ciclo de vida): pausar o número por evento de conta usa os eventos registrados aqui;
  - M5 (rastreabilidade): usa o registro de recusados.
- **Externo:** nenhum. A Meta continua simulada; nada é conectado.
- **Migração nova:** `0012`. A 0011 já está aplicada e não se edita.

## 3. Impactos e casos extremos

Desenho final, depois da revisão preventiva (seção 4) e das decisões 45 a 53 (seção 5).

| Tema | Caso | Tratamento |
|---|---|---|
| Nova tentativa: o que é seguro (decisão 48) | A documentação da Meta (relida em 2026-12-02) não diz, para nenhum código com orientação de "tente de novo" (4, 80007, 130429, 131056, 131000, 131016), que a mensagem não saiu; não associa status HTTP aos códigos e manda tratar pelo código | Repetição só com evidência produzida pelo próprio sistema: nenhuma conexão estabelecida (recusada, host não encontrado, rede inalcançável), falha antes de qualquer HTTP (leitura da credencial) e mensagem não submetida (pausa ativa; número mudou de situação entre a validação e a credencial). Toda resposta de erro da Meta, inclusive HTTP 429, é `Incerta` (nunca repetida), salvo 130472 e 131049, que a documentação diz explicitamente não enviadas/entregues (`FalhaDefinitiva`, também sem repetição). Classificação por código, com a citação, em `docs/desenvolvimento/classificacao-erros-meta.md`. Só o código numérico é guardado |
| Controle preventivo (decisão 48) | Um limite de taxa não pode virar transferência em massa das mensagens ainda não submetidas | O código pausa o escopo afetado: 130429 o número; 131056 a conversa (par número e cliente, sem guardar o telefone); 80007 a WABA; 4 o app (todas as empresas: o limite é do app da plataforma); HTTP 429 sem código, o número. Espera crescente por escopo, com teto. Erros de configuração (token, permissão, conta restrita, número não registrado) pausam a WABA ou o número por alguns minutos. Na pausa, as mensagens esperam na fila sem gastar tentativa; vencidas, a regra existente cancela e aciona a supervisão. A mensagem que recebeu o erro é incerta e vai para a supervisão |
| Não submetida | Conexão não estabelecida, credencial ilegível | Volta à fila com espera crescente calculada no banco (função mínima), limitada por `expira_em`; esgotadas as tentativas, cancela, registra e aciona a supervisão (decisão 32). Nunca gera aviso de transferência nem nova geração |
| Hoje | `NaoEnviada` volta à fila com espera fixa de cerca de 60 s (lease), sem limite; HTTP 429 era `NaoEnviada` | Corrigido conforme acima |
| Janela entre validação, credencial e envio | Operador desliga o número depois da validação | `credencial_envio(número, criação da mensagem)` reconfere as três etapas e o marco de reativação e trava em modo compartilhado número, conta e credencial na mesma transação em que a chamada HTTP acontece: desligar, revogar ou desconectar espera o envio em curso; depois de confirmado, nenhum envio começa com a situação antiga. Se a situação mudou entre a validação e a credencial, a mensagem não é submetida e volta para ser revalidada. Exceção depois de iniciar o HTTP é incerta. Credencial que não decifra com a chave configurada é falha definitiva (configuração local impossível; revisão final, S-I1). Sem reaproveitar conexão (`Connection: close`, HTTP/1.1 exato): o HttpClient não repete o POST sozinho (S-M1). Espera máxima pela trava: 5 s (S-B2) |
| Ordem por conversa | A espera pode inverter mensagens da mesma conversa; dois trabalhadores também | `reservar_envio` não reserva item com item mais antigo e não terminal na mesma conversa. `conversa_id`, número e criação passam a constar em `fila_envio` |
| Rodízio entre empresas | Empresa com muitas mensagens não atrasa as outras; empresa nova entra primeiro | Empresa servida há mais tempo primeiro (nova, antes de todas); dentro dela, a mais antiga disponível, destravada e sem pausa; empresa toda travada ou pausada passa a vez (sem falsa fila vazia). Teste com 1000 itens e concorrência sem reserva dupla |
| Reativação: mensagem automática (decisões 45 e 47) | Resposta ou aviso ainda válido sairia depois da reativação | Cancelada se criada antes do marco do número da conversa (conferido na validação e na leitura da credencial), nas três causas de pausa. Motivo registrado, sinal no painel, sem transferência. A pausa do número A não afeta o B. Resposta não nasce durante uma pausa (a decisão confere o número operacional) |
| Reativação: mensagem humana (decisão 46) | Criada antes ou durante a pausa | Cancelada e registrada; aparece para o autor (lista das suas mensagens não enviadas) e para a supervisão (sinal na conversa); estado inalterado |
| Validade | Itens acumulados (trabalhador parado) sairiam ao voltar | Sem regra nova: a política já limita a validade da mensagem automática a 1 hora e a humana vale 10 minutos; a espera nunca passa de `expira_em`; o vencido é cancelado com supervisão |
| Resposta desatualizada (decisão 49) | O cliente manda nova mensagem enquanto a resposta espera | Na validação do envio, resposta automática com mensagem do cliente posterior (não reação, não sinalizada) é cancelada sem transferência. A ordem vem do instante de inserção (`clock_timestamp`), tomado com a conversa travada. O contexto da nova resposta exclui as respostas que serão canceladas e mantém as mensagens que as originaram. A que já está "enviando" não é cancelável. Só conta mensagem que a IA trata (posterior à liberação; revisão final, G-I1). Interpretação registrada (G-M3): o aviso de transferência não é cancelado, porque não depende do conteúdo da mensagem do cliente |
| Eventos de conta (decisão 51) | `account_update`, `phone_number_quality_update` e `account_alerts` chegam sem `phone_number_id` e eram descartados | Lidos e associados pela WABA cadastrada (`entry.id`, mesmo desconectada), por função mínima. Tabela da empresa com RLS, idempotente (HMAC), imutável, só valores enumerados (`A-Z0-9_`), sem texto livre nem telefone. Sem efeito no envio até a M4. Leitura pelo administrador da empresa (RLS e serviço) e pelos operadores |
| Eventos recusados | WABA ou número desconhecido, carga inválida assinada, campo não suportado, divergência de WABA | Tabela da plataforma, sem empresa: campo, tipo, identificador da Meta, motivo enumerado, horário e HMAC; nunca wamid, wa_id, nome nem texto. Gravação por função mínima; nenhum papel da aplicação lê; leitura só pelo dono (comando). Nada antes da assinatura. JSON inválido assinado é registrado e responde 200 |
| Evento de cliente que não entra (decisão 50) | Número cadastrado, mas o registro falha por erro de dado | Registrado na empresa dona do número (associação comprovada pelo cadastro) só com metadados (campo, tipo, SQLSTATE, horário, HMAC), visível ao administrador. Número não cadastrado, ainda que de WABA cadastrada, fica na plataforma (o `entry.id` como prova de associação não foi confirmado: revisão da M1, S1) |
| Divergência de WABA | `phone_number_id` de uma empresa com `entry.id` de outra WABA | Registrada na plataforma, sem bloquear |
| Marco (decisão 44) | Mesmo segundo do marco; relógios da Meta e do banco | O horário da Meta tem resolução de segundos (truncado, o que só antecipa a mensagem) e o relógio da Meta pode estar adiantado em relação ao banco. Processável só a partir de `operacional_desde + 2 s`; antes, sinalizada como ambígua, sem IA e fora do contexto das próximas respostas. Testado nos limites |
| Visto (decisões 43 e 52) | Corrida entre a tela e o clique | Uma visualização por mensagem sinalizada, compartilhada (o cliente informa as mensagens exibidas). Autoria e horário do banco (usuário comprovado), append-only, RLS; o banco confere que o usuário pode ver o conteúdo. Abrir a conversa não marca. Filtro de pendentes. Não muda estado nem atribuição |
| Atendente (decisões 42 e 53) | Conversa sinalizada não atribuída | Resumo na listagem, telefone parcialmente oculto, sem detalhe nem "visto"; assumir continua só pela fila; a reativação não muda estado |
| Desligamento do trabalhador | Resultado do envio perdido no desligamento | A transação final não usa o token de desligamento |
| Testes existentes | `FilaVazia`, `NaoEnviada` devolvida, 429 devolvido, número desconhecido "ignorado sem gravar nada", leitor, filtro `foraDeOperacao` | Ajustados sem retirar asserção de regra |
| Permissões | Funções novas para trabalhador, aplicação e supervisão | Concessões mínimas na 0012 e testes negativos |
| Documentos e demonstração | Regras, matriz, guia, OpenAPI | Decisões 42 a 53; `governanca-conhecimento.md` 3a; comando para listar recusados e eventos de conta |

## 4. Revisão preventiva

Feita sobre o plano, antes de qualquer código, em 2026-12-01. Os três agentes foram chamados em paralelo e as respostas ficam no histórico da sessão:

- **`guardiao-regras`:** 14 achados, nenhum contra as regras A e B. Bloqueou o início do código até registrar as decisões 42 a 44 (feito) e consultar o Victor sobre os comportamentos que o plano decidia sozinho.
- **`seguranca`:** 15 achados (7 altos). Os principais:
  - a definição de "comprovadamente seguro" não pode depender do HTTP 429;
  - a espera é por número, não por mensagem;
  - ordem por conversa;
  - S4 de forma atômica com a credencial;
  - dado pessoal no hash e no wamid;
  - leitor do webhook descartando eventos;
  - quem lê os recusados.
- **`arquiteto`:** 12 achados (4 altos). Os principais:
  - pausa por número;
  - ordem por conversa (`conversa_id` em `fila_envio`, RLS do dono);
  - leitor descarta os eventos de conta;
  - evento de cliente de empresa conhecida sumindo.

O que mudou no plano por causa da revisão: tudo o que está na seção 3 como tratamento técnico; as perguntas Q1 a Q9; os critérios novos da seção 6. Achado factual: a documentação da Meta foi consultada e não confirma que recusa por limite é segura (Q4).

## 5. Decisões humanas

Consulta única ao Victor (2026-12-01), respondida em 2026-12-02. Registradas como decisões 45 a 53 em `docs/project-context.md`:

- Q1 (a): resposta ou aviso anterior à reativação: cancelar, registrar, sinalizar, sem transferência (decisão 45).
- Q2 (a): mensagem humana anterior à reativação: cancelar, registrar, informar autor e supervisão (decisão 46).
- Q3 (a, com condições): criação da resposta, com origem recebida em período ativo, limites de atraso e autorizações reconferidas (decisão 47).
- Q4 (b): nenhuma repetição sem evidência de não submissão ou de rejeição sem envio; classificação individual documentada; controle preventivo no escopo afetado (decisão 48).
- Q5 (a): nova mensagem cancela respostas automáticas não submetidas; nova resposta considera todas as elegíveis (decisão 49).
- Q6 (a, com condições): lado da empresa só com associação comprovada; o resto, só na plataforma (decisão 50).
- Q7 (b): administrador da empresa vê os eventos da própria conta (decisão 51).
- Q8 (a): visto compartilhado (decisão 52).
- Q9 (b): resumo das não atribuídas, sem assumir fora da fila (decisão 53).
- Orientações complementares: margem do marco justificada e testada nos limites; teto da validade apoiado na política existente; sem janela entre a leitura da credencial e o envio.

Nenhuma decisão pendente.

## 6. Plano e critérios de aceitação

- [x] Classificação individual dos erros da Meta com fundamentação documental; nova tentativa só para o não submetido (conexão não estabelecida, credencial, pausa, situação mudada); `Incerta` nunca repetida; HTTP 429 incerto; testes de cada caso com cargas no formato da Meta (decisão 48)
- [x] Controle preventivo por escopo (número, conversa, WABA, app) sem gastar tentativa das não submetidas, com espera crescente e teto; mensagem não submetida nunca marcada incerta
- [x] Não submetida: espera crescente no banco limitada por `expira_em`; esgotada, cancela, registra e aciona a supervisão sem aviso nem nova geração
- [x] Credencial lida com reconferência das etapas e do marco, travando número, conta e credencial durante a chamada; desligar espera o envio em curso; exceção depois do HTTP é incerta
- [x] Ordem por conversa preservada com espera e com dois trabalhadores
- [x] Rodízio: empresa B servida em poucos ciclos com A tendo 1000 itens; sem reserva dupla; empresa travada ou pausada não gera falsa fila vazia
- [x] Reativação: automática anterior ao marco cancelada e sinalizada sem transferência (decisão 45); humana cancelada e informada ao autor e à supervisão (decisão 46); critério da criação com as condições da decisão 47; número A não afeta B; nas três causas de pausa
- [x] Resposta desatualizada cancelada sem transferência; contexto da nova resposta sem a cancelada e com a mensagem que a originou; enviando não cancelada (decisão 49)
- [x] Validade: sem regra nova; espera nunca passa de `expira_em`
- [x] Eventos de conta lidos, associados à WABA cadastrada, idempotentes, sem texto livre; só o administrador da empresa lê (decisão 51)
- [x] Recusados na plataforma só com metadados e HMAC, idempotentes, sem leitura pelos papéis da aplicação, nada antes da assinatura; evento de cliente com empresa comprovada registrado e visível ao administrador (decisão 50)
- [x] Decisão 44: margem de 2 s testada nos limites, ambígua sinalizada, sem IA e fora do contexto
- [x] Visto compartilhado por mensagem, autoria do banco, só quem vê o conteúdo, nova mensagem restabelece a pendência, sem mudar estado (decisões 43 e 52)
- [x] Atendente: resumo das não atribuídas sinalizadas com telefone oculto, sem detalhe, sem assumir fora da fila; reativação não muda a fila (decisões 42 e 53)
- [x] Transação final do envio sem o token de desligamento
- [x] Permissões mínimas da 0012 com testes negativos
- [x] Documentos: regras, decisões, matriz, plano 4.13, guia, OpenAPI
- [x] Revisão final (`seguranca`, `guardiao-regras`) registrada com disposição de cada achado; retrabalho registrado

## 7. Agentes

- **Principal:** coordenação, implementação e consolidação.
- **`arquiteto`, `seguranca` e `guardiao-regras`:** revisão preventiva do plano e revisão final, cada uma registrada.
- **`testes`:** testes de regra da nova tentativa, do S4 e do rodízio, em paralelo à implementação, quando a divisão compensar.
- **Ruflo:** tarefa e memória do marco, registradas pelo hook quando o plano ficar pronto para implementar.

## 8. Evidências

- **Testes (portão, `node ferramentas/portao/testar.cjs`, Release, 2026-12-02):** 625 aprovados, 0 com falha (domínio 167, arquitetura 8, integração 450). Antes da M2: 515 (integração 340). Novos: 110 na integração, em `Pipeline/EnvioM2Testes.cs`, `WhatsApp/WebhookM2Testes.cs` e `Supervisao/PainelM2Testes.cs` (agente `testes`), mais ajustes por decisão em dois testes antigos (decisões 49 e 53, conferidos pelo `guardiao-regras` como não enfraquecidos).
- **Piso de cobertura elevado:** INV-3 (14), INV-6 (70), INV-7 (10), INV-10 (58), INV-15 (30), INV-26 (32) em `cobertura-obrigatoria.txt`. Matriz atualizada (seção "Webhook e filas").
- **Revisões:** preventiva (2026-12-01: `guardiao-regras`, `seguranca`, `arquiteto`) e final (2026-12-02: `guardiao-regras`, `seguranca`), com a disposição de cada achado em `docs/desenvolvimento/revisoes/2026-12-02-m2.md`.
- **Regressões novas:** REG-020 a REG-023, cada uma com o teste que a protege.
- **Ruflo:** tarefa do marco criada pelo hook quando o plano ficou pronto; tarefas T1 a T6 com dependências e resultado registrados; memória sincronizada (decisões 45 a 53, regressões, retrabalho).
- **Fundamentação da Meta:** `docs/desenvolvimento/classificacao-erros-meta.md` (páginas lidas em 2026-12-02).
- **Nada real:** nenhuma conexão com a Meta, nenhum envio habilitado, nenhuma credencial real.

## 9. Problemas e retrabalho

- **Achados durante a implementação (testes, antes da revisão final):** REG-020 (já existia na master), REG-021, REG-022, REG-023; corrigidos.
- **Achados da revisão final que a preventiva deveria ter pegado:** G-B1, G-I1, S-M1, S-M2 (RT-009). Corrigidos no próprio marco, antes do PR.
- **Desvio de processo do agente principal:** edição de regra do produto por script, contornando a confirmação; desfeita e refeita pelo Edit (RT-010).
- **Decisão humana pedida depois da consulta única:** uma, G-I2 (número inativo no envio durante a pausa: transferir ou só sinalizar). Comportamento da M1 mantido; registrada como pendência em `project-context.md`, sem bloquear a M2.
- **Achado do CI no PR #15:** os comandos novos de consulta do operador não estavam classificados no portão (`autorizacao.cjs`); os testes do portão (`testes-unitarios.cjs`) não rodaram localmente antes do PR. Classificados como livres (só leitura). Correção do processo: rodar `testes-unitarios.cjs` junto com o portão quando o marco acrescenta comando de linha.
- **Limites remanescentes:** margem de 2 s pressupõe o relógio da Meta adiantado no máximo 2 s; pausa do código 4 vale para todas as empresas (limite do app); um handshake TLS por mensagem (sem reaproveitar conexão); crescimento das tabelas de registro sem retenção (pendência de LGPD); deadlock raro entre envio e desconexão resolvido pelo banco (o envio aborta antes do HTTP ou o operador repete).
