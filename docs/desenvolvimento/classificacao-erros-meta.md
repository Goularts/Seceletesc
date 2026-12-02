# Classificação dos erros da Meta no envio (decisão 48)

Fonte de verdade do código: `src/Seceletesc.Infraestrutura/WhatsApp/ClassificacaoErroMeta.cs`. Este documento registra a fundamentação de cada linha.

## Fontes consultadas (2026-12-02)

- Códigos de erro da Cloud API: https://developers.facebook.com/docs/whatsapp/cloud-api/support/error-codes
- Tratamento de erros da Graph API: https://developers.facebook.com/docs/graph-api/guides/error-handling
- Vazão (throughput): https://developers.facebook.com/docs/whatsapp/throughput

As páginas não mostram data de atualização. Reconferir antes da M3 (conexão real) e a cada mudança de versão da Graph API.

## O que a documentação diz, e o que não diz

- "Build your app's error handling around error codes instead of subcodes or HTTP response status codes." Por isso a classificação é pelo código, não pelo HTTP. Nenhum código tem status HTTP associado na documentação.
- Nenhuma das três páginas diz que uma requisição que devolveu erro certamente não foi processada. O campo `is_transient` não aparece.
- Os erros podem chegar na resposta, no webhook ou nos dois ("sometimes through both methods").
- Só dois códigos dizem explicitamente que a mensagem não saiu: 130472 ("Message was not sent as part of an experiment.") e 131049 ("This message was not delivered to maintain healthy ecosystem engagement.").
- Códigos com orientação de "tente de novo" (4, 80007, 130429, 131000, 131016, 131056 e outros) não dizem que a mensagem não saiu.

## Regra aplicada

| Situação | Quando | Efeito |
|---|---|---|
| Não submetida (`NaoEnviada`) | Evidência do próprio sistema: conexão não estabelecida (recusada, host não encontrado, rede inalcançável), falha antes de qualquer chamada HTTP, pausa ativa, ou número mudou de situação entre a validação e a leitura da credencial | Volta à fila com espera crescente (até 5 tentativas), revalidada por completo; esgotada, cancela e aciona a supervisão |
| Rejeição documentada (`FalhaDefinitiva`) | 130472, 131049 | Cancela, registra, aciona a supervisão. Nunca repete |
| Incerta | Qualquer outra resposta de erro da Meta, inclusive HTTP 429 e códigos desconhecidos; resposta 2xx sem identificador; exceção depois de iniciar a chamada | Marca incerta, aciona a supervisão para conferir se chegou. Nunca repete |

A ausência de identificador da mensagem nunca é evidência de não envio.

## Controle preventivo (pausa)

A pausa não muda a situação da mensagem que recebeu o erro (ela é incerta). Ela protege as mensagens ainda não submetidas do mesmo escopo, que esperam na fila sem gastar tentativa e sem virar incertas.

| Código | Texto da documentação (resumido) | Orientação documentada | Escopo da pausa | Tipo |
|---|---|---|---|---|
| 4 | "The app has reached its API call rate limit." | "try again later or reduce the frequency..." | app (todas as empresas: o limite é do app da plataforma) | limite |
| 80007 | "The WhatsApp Business Account has reached its rate limit." | "Try again later or reduce the frequency..." | WABA | limite |
| 130429 | "Cloud API message throughput has been reached." | "Try again later or reduce the frequency..." | número | limite |
| 131056 | "Too many messages sent from the sender phone number to the same recipient phone number in a short period of time." | "Wait and retry the operation..." | conversa (par número e cliente; o telefone não é guardado) | limite (4^n segundos) |
| 131048 | "Message failed to send because there are restrictions on how many messages can be sent from this phone number." | nenhuma | número | limite |
| HTTP 429 sem código | não documentado | nenhuma | número | limite |
| 0, 3, 10, 190, 200 a 299 | autenticação, permissão, token vencido | corrigir token ou permissão | WABA | configuração (5 min) |
| 368, 131031 | WABA restrita ou bloqueada por política | nenhuma | WABA | configuração |
| 131042 | erro no método de pagamento | nenhuma | WABA | configuração |
| 33 | número apagado | nenhuma | número | configuração |
| 131045, 133010 | erro de registro / número não registrado | "Register the phone number before trying again." | número | configuração |
| 131057 | conta em manutenção | nenhuma | número | configuração |

Espera do tipo limite: cresce a cada ocorrência no mesmo escopo dentro de 15 minutos. Número: 2 s, dobrando, até 120 s. Conversa: 4^n s, até 300 s. WABA e app: 60 s, dobrando, até 15 min. Configuração: 5 minutos fixos. A espera nunca leva uma mensagem além da sua validade (`expira_em`); vencida, a regra existente cancela e aciona a supervisão.

Os demais códigos (100, 131000, 131005, 131008, 131009, 131016, 131021, 131026, 131047, 131051 a 131053, 130497, 132000, 133000, 133004, 135000 e desconhecidos) são incertos e não pausam nada.

## Mudanças em relação à M1

- HTTP 429 era "não enviada" e voltava à fila: agora é incerta, com pausa do número.
- 4xx era "falha definitiva": agora só 130472 e 131049. Os demais 4xx são incertos (mesmo desfecho para o cliente: sem repetição e com supervisão; muda o registro, que pede para conferir se chegou).
