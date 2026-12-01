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

Desenho revisto depois da revisão preventiva (seção 4). O que é técnico já está decidido aqui. O que depende do Victor está marcado "Q" e vai na consulta da seção 5.

| Tema | Caso | Tratamento |
|---|---|---|
| Nova tentativa: o que é seguro | A documentação da Meta (lida em 2026-12-01) não diz qual status HTTP vem no limite de taxa nem que a mensagem recusada não foi processada; só orienta "espere e tente de novo" (130429, 131056, 4, 80007) | Comprovadamente seguro, sem depender da Meta: nenhuma conexão estabelecida (recusada, host não encontrado, rede inalcançável) e falha antes de qualquer HTTP (leitura da credencial). Códigos de limite: **Q4**. Hoje o HTTP 429 já volta para a fila; isso passa a seguir a resposta da Q4. 5xx, 131000, 131016, resposta sem wamid e lease vencido continuam `Incerta`, nunca repetidos. Guardar só o código numérico, nunca a mensagem de erro |
| Nova tentativa: escopo | O limite da Meta vale por número (ou par número e cliente), não por mensagem | Pausa por número (`pausa_envio_numero`), sem gastar tentativa de cada mensagem. Tentativas por mensagem só para as falhas próprias da mensagem. Espera crescente calculada no banco, por função mínima, com teto e sem passar de `expira_em` |
| Nova tentativa: esgotada ou vencida | A mensagem não sairá | Cancela; registro e supervisão, como a decisão 32 já prevê para falha de entrega. Nunca gera aviso de transferência nem nova geração. A mensagem humana que não sai aparece para o autor no painel (S15) |
| Hoje | `NaoEnviada` já volta à fila com espera fixa de cerca de 60 s (lease), sem limite | Correção do diagnóstico inicial deste plano |
| Ordem por conversa | A espera pode inverter mensagens da mesma conversa; dois trabalhadores também | `reservar_envio` não reserva um item se houver item mais antigo e não terminal na mesma conversa. `conversa_id` e número passam a constar em `fila_envio` (preenchidos por empresa na migração) |
| Rodízio entre empresas | Empresa com muitas mensagens não atrasa as outras; empresa nova entra primeiro | Empresa servida há mais tempo primeiro; dentro dela, a mensagem mais antiga disponível e destravada; recua para a próxima empresa se a primeira estiver toda travada ou pausada. Índices em `fila_envio`. Teste com 1000 itens de uma empresa e concorrência sem reserva dupla |
| S4: respostas e avisos aprovados antes da reativação | Uma resposta ainda válida sairia depois da reativação | Conferido de forma atômica com a leitura da credencial (`credencial_envio` recebe a criação da mensagem e exige `criada_em >= operacional_desde` do número da conversa), nos três motivos de pausa (envio desligado, autorização revogada, conta desconectada). A pausa do número A não afeta o número B. O que acontece com a conversa: **Q1**. Critério (criação da resposta ou da mensagem que a originou): **Q3** |
| S4: mensagem humana criada antes da reativação | Antes ou durante a pausa | **Q2** |
| Interruptor geral | Itens acumulados com o interruptor desligado sairiam ao ligar | Teto técnico para a validade da mensagem automática na política (só restringe) e o trabalhador cancela o que vence. Informado ao Victor |
| Resposta desatualizada | O cliente manda nova mensagem enquanto a resposta espera | **Q5** |
| Eventos de conta | `account_update`, `phone_number_quality_update` e `account_alerts` chegam sem `phone_number_id` e eram descartados pelo leitor | Leitor e eventos novos. Empresa resolvida pela WABA cadastrada (função mínima, só para o papel da aplicação), mesmo desconectada. Tabela própria com RLS, idempotente, imutável, só com valores enumerados (sem texto livre). Sem efeito no envio até a M4. Quem vê: **Q7** |
| Divergência de WABA | `phone_number_id` de uma empresa com `entry.id` de outra WABA | Registrada como divergência, sem bloquear: o significado do `entry.id` não está confirmado (revisão da M1, S1). Não presumido |
| Eventos recusados (sem empresa) | Número desconhecido, carga inválida assinada, campo não suportado | Tabela da plataforma, sem empresa. Guarda só campo, tipo, `phone_number_id` ou WABA, motivo enumerado e horário; nunca wamid, wa_id, nome nem texto. Idempotência por HMAC (segredo de configuração) de cada `change`. Gravação por função mínima; nenhum papel da aplicação lê; leitura só pelo dono (comando de operação). Nada é gravado antes de conferir a assinatura. JSON inválido assinado passa a ser registrado e responde 200, para a Meta não reenviar por 7 dias |
| Evento de cliente de empresa identificada que não entra na conversa | Erro de dado, ou número não cadastrado de uma WABA cadastrada | **Q6**. Nunca na tabela sem empresa. Erros guardam só o SQLSTATE |
| Marco (decisão 44) | Mesmo segundo do marco; relógios da Meta e do banco podem divergir | Ambígua quando não for claramente posterior ao marco, com margem conservadora de alguns segundos (só aumenta o que fica sinalizado, sem processamento). Mensagem ambígua fica fora do contexto da IA também na próxima resposta |
| Visto (decisão 43) | Corrida entre a tela e o clique; webhook atrasado | Uma visualização por mensagem sinalizada (o cliente informa as mensagens exibidas); "sinal pendente" é mensagem sinalizada sem visualização. Autoria e horário vêm do banco (usuário comprovado), append-only, com RLS. Abrir a conversa não conta como visto. Compartilhado ou individual e filtro: **Q8** |
| Atendente (decisão 42) | Conversa sinalizada não atribuída | **Q9** |
| Desligamento do trabalhador | `NaoEnviada` durante o desligamento ficava "enviando" e virava incerta | A transação final não usa o token de desligamento |
| Testes existentes | Fila esvaziada até `FilaVazia`; `NaoEnviada` devolvida; número desconhecido "ignorado sem gravar nada"; leitor do webhook; filtro `foraDeOperacao` | Ajustados sem retirar asserção de regra; novo resultado de ciclo "adiada"; utilitário de teste que antecipa a espera (sem esperas reais com relógio falso); identificadores únicos nos testes da tabela sem empresa |
| Permissões | Funções novas para o trabalhador, a aplicação e a supervisão | Concessões mínimas na 0012 e testes negativos em `TravasDoBancoTestes` (aplicação não reserva nem adia; ninguém lê recusados) |
| Documentos e demonstração | Regras, matriz, guia, OpenAPI, simulador | Decisões 42 a 44 nos documentos (feito nesta branch); `governanca-conhecimento.md` 3a (visibilidade do atendente) conforme Q9; comando para listar recusados e eventos de conta; cargas simuladas de conta |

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

Consulta única ao Victor (2026-12-01). Pendente até a resposta:

- Q1 a Q9: pendente (texto completo no relatório da consulta).

## 6. Plano e critérios de aceitação

- [ ] Nova tentativa só nos casos comprovadamente seguros (conexão não estabelecida, credencial) e nos códigos da Q4 conforme a resposta; `Incerta` nunca repetida, com testes de cada caso e cargas no formato da Meta
- [ ] Pausa por número com espera crescente no banco, limitada por `expira_em`; esgotada, cancela, registra e aciona a supervisão sem aviso nem nova geração
- [ ] Ordem por conversa preservada com espera e com dois trabalhadores
- [ ] Rodízio: empresa B servida em poucos ciclos com A tendo 1000 itens; sem reserva dupla; empresa travada não gera falsa fila vazia
- [ ] S4 atômico em `credencial_envio`, nas três causas de pausa, por número; teste com e sem espera; Q1, Q2 e Q3 aplicadas
- [ ] Q5 aplicada (resposta desatualizada)
- [ ] Teto da validade automática na política
- [ ] Eventos de conta lidos, associados à WABA cadastrada, idempotentes, sem texto livre; Q7 aplicada
- [ ] Recusados: número desconhecido, carga inválida assinada e campo não suportado registrados só com metadados e HMAC, idempotentes, sem leitura pelos papéis da aplicação; nada antes da assinatura; Q6 aplicada
- [ ] Decisão 44: mesmo segundo e margem conservadora sinalizados, sem IA e fora do contexto da próxima resposta
- [ ] Decisão 43 e Q8: visto por mensagem, autoria do banco, nova mensagem exige nova visualização, histórico preservado
- [ ] Decisão 42 e Q9 aplicadas, com teste de menor privilégio
- [ ] Permissões mínimas da 0012 com testes negativos
- [ ] Documentos: regras, matriz, plano 4.13, guia, OpenAPI, demonstração
- [ ] Revisão final (`seguranca`, `guardiao-regras`) registrada com disposição de cada achado; retrabalho registrado

## 7. Agentes

- **Principal:** coordenação, implementação e consolidação.
- **`arquiteto`, `seguranca` e `guardiao-regras`:** revisão preventiva do plano e revisão final, cada uma registrada.
- **`testes`:** testes de regra da nova tentativa, do S4 e do rodízio, em paralelo à implementação, quando a divisão compensar.
- **Ruflo:** tarefa e memória do marco, registradas pelo hook quando o plano ficar pronto para implementar.

## 8. Evidências

## 9. Problemas e retrabalho
