# Marco: F5 MVP, Laboratório de Atendimento Seceletesc

Branch: `feat/f5-laboratorio` (este arquivo: `docs/desenvolvimento/marcos/f5-laboratorio.md`)
Risco: alto

## 1. Contexto consultado

- **Pedido do Victor (2026-12-03):**
  - laboratório funcional ligado à arquitetura real: simulador de clientes, disparador de cenários, supervisão, painel, notificações e rastreabilidade, com motor de IA substituível;
  - nada real: sem Meta, sem envio externo, sem credencial real, sem custo;
  - M3 a M5 só com autorização.
- **Decisões que valem por inteiro:**
  - 1 a 6e: conversa natural, backend decide, sem regeneração, sem botões;
  - 9 e 6a: conhecimento só por aprovação humana;
  - 13: isolamento entre empresas;
  - 18 e 22: secretária, não agente comercial;
  - 19 e 26: dados protegidos;
  - 21, 24 e 27: papéis, menor privilégio e atribuição;
  - 30: segurança antes de expor;
  - 31 e 34: nada real e envio desligado;
  - 35 a 54: número, reativação, sinal, visto, envio da M2 e decisão 54.
- **Invariantes:**
  - todas, em especial 5, 6, 7, 10, 14, 16, 17, 20, 23 e 26;
  - a interface nunca é mecanismo de autorização: o backend decide e o cliente só exibe.
- **Pendências que NÃO são reabertas:**
  - provedor de IA (o laboratório usa um motor determinístico identificado como simulado);
  - autenticação de produção e login do operador (decisão 38): em desenvolvimento continua a chave de API por usuário, e o operador age pela linha de comando;
  - retenção e LGPD (sem retenção nova);
  - esclarecimento e mensagens não texto (continuam no padrão do plano).
- **Retrabalho que orienta este plano:**
  - **RT-009:** corridas fora de transação. Ver a seção 3, "Corridas e estados que mudam".
  - **RT-010:** nada de scripts para contornar confirmações.
  - **Achado do CI do PR #15:** comando novo é classificado no portão antes de implementar.
- **Código existente reaproveitado:**
  - webhook assinado (`/whatsapp/webhook`) e `ProcessadorWebhookWhatsApp`;
  - fila da IA (`TrabalhadorIaHospedado`), `ProcessadorMensagemRecebida`, `ValidadorEnvio` e `ProcessadorEnvio` com tudo da M2;
  - `IMotorIA` e `IGatewayWhatsApp`, as duas costuras para o motor e o transporte;
  - API de supervisão (rotas da F2 a M2, papéis no banco), `ServicoSinais` e comandos do operador;
  - `ferramentas/demo/demo-local.cjs`, que sobe banco, migra, semeia e simula o webhook.

## 2. Dependências

- **Depende de:**
  - M2 integrada (PR #15, `979d487`);
  - Docker local para o PostgreSQL (`docker-compose.yml`);
  - Node 26 e npm (já usados pelo Ruflo).
- **Não depende de:** Meta, provedor de IA, hospedagem.
- **Dependem deste marco:**
  - avaliação de provedores de IA: o motor real entra pela mesma `IMotorIA`;
  - interface comercial futura, que evolui a partir dos componentes do laboratório;
  - M5 (rastreabilidade): o laboratório usa os registros existentes e não cria um sistema de correlação paralelo; a M5 completa depois.
- **Conflitos com M3 e M4:** nenhum. O laboratório não toca Embedded Signup nem ciclo de vida da conta. O cadastro de empresas e números fictícios usa as funções de operador que já existem.
- **Bibliotecas novas** (gratuitas, de código aberto, só de desenvolvimento ou empacotadas no build da interface):
  - React, Vite e TypeScript;
  - cliente do SignalR (`@microsoft/signalr`) e Recharts;
  - no servidor, o SignalR já vem no ASP.NET Core, sem pacote novo.
- **Migração nova:** `0013`, só se necessária: funções de leitura para tempo real e indicadores. Nenhuma tabela de negócio nova.

## 3. Impactos e casos extremos

| Tema | Caso | Tratamento |
|---|---|---|
| Ambiente isolado | O laboratório não pode falar com a Meta nem ser ligado em produção | Modo `Laboratorio:Habilitado` só aceito com `ASPNETCORE_ENVIRONMENT=Laboratorio` ou `Development`; a API recusa subir com ele em `Production`. Em modo laboratório o transporte é o `GatewayLaboratorio`: o `GatewayWhatsAppCloud` não é registrado, nenhum HttpClient para a Graph API existe, e números e WABA têm de ser fictícios (prefixo `demo-`/`lab-`), senão o gateway recusa. Banco próprio (`seceletesc_lab` no contêiner local), chaves geradas por execução em `.local/laboratorio` (fora do Git). Faixa permanente "SANDBOX" na interface, vinda do backend (`/laboratorio/ambiente`), não de constante do cliente |
| Entrada simulada | Mensagens do simulador precisam percorrer o caminho real | O simulador assina o webhook com o App Secret do laboratório e faz POST em `/whatsapp/webhook`: assinatura, leitor, idempotência, número, marco, fila da IA, todos reais. Nenhum atalho para o banco |
| Saída simulada | Resposta precisa voltar à janela do cliente | O `GatewayLaboratorio` implementa `IGatewayWhatsApp`: devolve um wamid de laboratório e avisa o tempo real; o `ProcessadorEnvio` grava a mensagem de saída como hoje. A janela do cliente lê só as mensagens de entrada e saída daquela conversa, em rota exclusiva do laboratório. Status (enviada, entregue, lida) volta como webhook de status assinado, pelo caminho real |
| Falhas injetadas | Cenários de limite de taxa, incerto, falha definitiva e não submetida | O `GatewayLaboratorio` aceita, só em modo laboratório, uma programação de próximos resultados por número (código de erro da Meta, incerta, sem conexão). O resultado passa por `ClassificacaoErroMeta` e pelo `ProcessadorEnvio` reais |
| Motor de IA | Sem provedor aprovado | `MotorLaboratorio : IMotorIA`, determinístico e marcado como simulado: escolhe o conhecimento entregue pelo backend que melhor casa com a mensagem e devolve o rascunho com a fonte citada; sem casamento, pedido comercial ou tentativa de manipulação, devolve rascunho vazio (o validador bloqueia e a supervisão é acionada). Latência e indisponibilidade configuráveis para cenários. Não conta como evidência de qualidade conversacional |
| Corridas e estados que mudam (RT-009) | Mensagem do simulador enquanto a IA gera; humano assume durante a geração ou o envio; número pausado durante a geração ou o envio; liberação; reconexão do navegador | Nada novo no caminho da decisão: tudo passa pelas travas da M2 (conversa travada, marco antes e depois da geração, credencial travada durante o envio). O tempo real só avisa "mudou algo" (tipo e ids); a interface sempre relê pela API autorizada, então um aviso perdido, duplicado ou fora de ordem nunca deixa estado errado. Na reconexão, a interface relê tudo do que está aberto |
| Tempo real e permissões | Aviso de uma empresa chegando a outra; atendente recebendo aviso de conversa que não pode ver | Hub SignalR autenticado pela chave do usuário (validada no banco). Grupo por empresa; os avisos levam só tipo e ids, nunca conteúdo. Ao reler, a API aplica papel e atribuição (404/403 como hoje). Janela de cliente do simulador: grupo do laboratório, só com ids das próprias conversas |
| Simulador e dados | Janela do cliente não pode mostrar nada interno | Rota `/laboratorio/cliente/conversa?numero=&waId=` (só em modo laboratório, chave do laboratório): devolve apenas os textos trocados (entrada e saída) daquela conversa, sem estado, política, conhecimento nem supervisão. Saída com dado protegido aparece mascarada (o histórico guarda só o mascarado), com rótulo |
| Cadastro fictício e operações de operador | Criar empresas e números, autorizar, ligar, pausar e religar | Pelos comandos de operador que já existem, chamados pela ferramenta local `ferramentas/laboratorio` com a conexão do dono, como na demo. A interface mostra o que existe e como executar, mas não executa operação de operador: não há login de operador (decisão 38) e o laboratório não simula essa autoridade. Cenários de pausa e reativação rodam pela ferramenta local e aparecem no painel |
| Disparador | Volume, concorrência e consumo | Execução no backend, só em modo laboratório, com limites: até 5 empresas, 20 números, 200 clientes, 2000 mensagens, 10 minutos e 20 envios simultâneos ao webhook. Semente registrada, intervalos fixos, aleatórios ou simultâneos, e pausar ou interromper sem desfazer o que já foi processado. Configuração, identificador, semente e resultado gravados por execução. As janelas visuais abrem só para as conversas escolhidas |
| Supervisão | Interface não pode criar permissão nova | Telas usando as rotas existentes (assumir, responder, orientar, liberar, atribuir, visto, sugestões de conhecimento, política, ocorrências). Papel do usuário vem do backend; botões que o papel não pode usar aparecem desabilitados com o motivo, e a API recusa de qualquer forma. Operador da plataforma: indisponível, identificado como tal |
| Indicadores | Métricas não podem ser fictícias | Rota de indicadores calculados no banco a partir de eventos, decisões, fila e mensagens, cada um com a definição publicada. Supervisor e administrador: a empresa; atendente: só o que é dele (decisões 24 e 27). Tokens, custo e latência do provedor: "indisponível" com o motor simulado. Separação por execução do disparador, simulação e operação |
| Rastreabilidade | Linha do tempo por mensagem | Montada só com registros existentes: mensagem, eventos do histórico, fila, decisão e envio. Mesma permissão do detalhe da conversa. Sem conteúdo protegido, sem credencial, sem raciocínio do modelo. Correlação pelo id da mensagem e da conversa; a M5 amplia depois, sem duplicar |
| Notificações | Excesso ou perda | Derivadas dos eventos do histórico (transferência, bloqueio, sinal, cancelamento, incerto, motor indisponível, execuções), agrupadas por conversa e tipo numa janela curta; cada uma navega para o item, que a API autoriza na hora |
| Crescimento | Banco do laboratório cresce | Banco separado e descartável; comando para recriar. Sem política de retenção nova |
| Testes | Frontend e backend | Backend: testes de integração do modo laboratório (recusa em produção, gateway fictício, rotas ausentes fora do laboratório, isolamento no tempo real, indicadores por papel, linha do tempo). Interface: testes de componentes e de contrato com a API. Ponta a ponta: ferramenta local que sobe tudo e roda os cenários de referência |
| Comandos e operações novas | Achado do CI do PR #15 | Classificados no portão (`autorizacao.cjs`) antes de implementar: comando de semear o laboratório é livre (só dados fictícios, banco do laboratório); nenhum comando novo toca Meta, credencial real ou envio real |

## 4. Revisão preventiva

(preenchida depois das revisões de `arquiteto`, `seguranca` e `guardiao-regras` sobre este plano)

## 5. Decisões humanas

Nenhuma bloqueante. Ponto aberto para o Victor, sem bloquear o marco:

- **Q-F5-1:** autorizar, só no modo laboratório e só com dados fictícios, que a interface execute operações de operador da plataforma (criar empresa e número fictício, pausar e religar), antes de existir o login do operador? Até lá, essas operações ficam na ferramenta local de linha de comando.

## 6. Plano e critérios de aceitação

Entregas em uma branch e um PR, em incrementos que funcionam sozinhos:

- **E1, fatia vertical:** modo laboratório protegido, `GatewayLaboratorio`, `MotorLaboratorio`, ferramenta de semear, rota do cliente, hub de tempo real, interface com navegação, faixa SANDBOX, simulador com janelas e linha do tempo da mensagem.
- **E2, supervisão e operação:** filas, assumir e responder, liberar, orientar, visto, sinais da M2, sugestões; notificações; indicadores.
- **E3, disparador e validação:** cenários, limites, execuções registradas e reprodução dos cenários da M2; testes de ponta a ponta; demonstração local de um comando.

Critérios (seção 17 do pedido, com evidência):

- [ ] Ambiente com empresas e números fictícios criado por um comando
- [ ] Várias janelas de cliente abertas, movíveis, minimizáveis, restauráveis e reabertas sem perder o histórico
- [ ] Mensagem do simulador processada pelo caminho real (webhook assinado, fila, motor, validador, envio)
- [ ] Conhecimento aprovado recuperado e citado; fora dele, bloqueio e supervisão
- [ ] Resposta pelo motor configurado (determinístico, identificado como simulado)
- [ ] Política validada antes da entrega simulada
- [ ] Humano assume e responde pela interface; a IA não responde durante a intervenção
- [ ] Simulações simultâneas com limites, semente e registro
- [ ] Notificações, filas e indicadores com definição publicada; indisponível aparece como indisponível
- [ ] Linha do tempo de cada mensagem só com registros reais
- [ ] Isolamento entre empresas, contatos e números comprovado por teste (inclusive no tempo real)
- [ ] Nenhuma chamada à Meta: teste prova que o gateway real não existe no modo laboratório e que a API não sobe em produção com ele
- [ ] Cenários da M2 reproduzidos (ordem, desatualizada, pausa e reativação, incerto, limite de taxa, decisão 54)
- [ ] Painel respeita o papel; a interface não contorna a API (teste de contrato com usuário sem permissão)
- [ ] Reconexão do navegador sem estado inconsistente
- [ ] Documentação: como iniciar o laboratório (CMD), arquitetura, indicadores, limites
- [ ] Revisão final (`seguranca`, `guardiao-regras`) com disposição de cada achado; retrabalho registrado

## 7. Agentes

- **Principal:** coordenação, backend do laboratório e integração.
- **`arquiteto`, `seguranca` e `guardiao-regras`:** revisão preventiva deste plano e revisão final.
- **`desenvolvedor`:** interface React, por componentes, em paralelo ao backend, quando o contrato da API estiver fixado.
- **`testes`:** testes do modo laboratório, de isolamento no tempo real e de ponta a ponta.
- **Ruflo:** tarefas E1, E2 e E3 com dependências; memória do marco; registro de participação e achados.

## 8. Evidências

## 9. Problemas e retrabalho
