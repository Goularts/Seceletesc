# Marco: F5 MVP, Laboratório de Atendimento Seceletesc

Branch: `feat/f5-laboratorio` (este arquivo: `docs/desenvolvimento/marcos/f5-laboratorio.md`)
Risco: alto

## 1. Contexto consultado

Melhorias: MEL-018, MEL-019, MEL-025, MEL-028, MEL-029, MEL-030, MEL-031, MEL-037, MEL-038, MEL-042, MEL-043, MEL-061 (vinculadas depois, no backlog criado em 2026-12-13)

- **Pedido do Victor (2026-12-03):** laboratório funcional sobre a arquitetura real:
  - simulador de clientes;
  - disparador de cenários;
  - supervisão;
  - painel;
  - notificações;
  - rastreabilidade;
  - motor de IA substituível.

  Restrições: nada real (sem Meta, sem envio externo, sem credencial real, sem custo); sem permissões alternativas; papel ainda inexistente aparece como limitação; métricas fictícias nunca apresentadas como reais. M3 a M5 só com autorização.
- **Decisões que valem por inteiro:**
  - 1 a 6e;
  - 9 e 6a;
  - 13, 18, 19, 21, 22, 24, 26, 27, 30, 31 e 34;
  - 35 a 54 (número, reativação, sinal, visto, envio da M2 e decisão 54).
- **Invariantes:** todas, em especial 5, 6, 7, 10, 12, 14, 15, 16, 17, 20, 23 e 26. A interface nunca autoriza: o backend decide e a interface exibe.
- **Pendências que não são reabertas:**
  - provedor de IA;
  - autenticação de produção e login do operador (decisão 38);
  - retenção e LGPD;
  - esclarecimento;
  - mensagens que não são texto.
- **Retrabalho que orienta este plano:**
  - RT-009: corridas fora de transação (seção 3, "Corridas");
  - RT-010: nenhum script contorna confirmações (seção 5, Q-F5-0);
  - CI do PR #15: comandos novos classificados no portão antes de implementar.
- **Código reaproveitado sem mudança de regra:**
  - webhook assinado e `ProcessadorWebhookWhatsApp`;
  - fila da IA, `ProcessadorMensagemRecebida` e `ValidadorEnvio`;
  - `ProcessadorEnvio`, `GatewayWhatsAppCloud` e `RepositorioCredenciaisWhatsApp` (trava e marco da M2);
  - `IMotorIA`;
  - API de supervisão (F2 a M2) e `ServicoSinais`;
  - comandos do operador;
  - `ferramentas/demo/demo-local.cjs`.

## 2. Dependências

- **Depende de:**
  - M2 integrada (`979d487`);
  - Docker local (PostgreSQL), Node 26 e npm;
  - certificado HTTPS de desenvolvimento do .NET (`dotnet dev-certs https`).
- **Não depende de:** Meta, provedor de IA, hospedagem.
- **Dependem deste marco:**
  - a avaliação de provedores de IA, pela mesma `IMotorIA`;
  - a interface comercial, que parte dos componentes do laboratório;
  - a M5, que amplia a rastreabilidade sem duplicar a correlação feita aqui.
- **Conflitos com M3 e M4:** nenhum. Nada de Embedded Signup nem de ciclo de vida da conta.
- **Bibliotecas novas:**
  - interface: React, Vite, TypeScript, `@microsoft/signalr` e Recharts, com versões exatas, lockfile, `ignore-scripts` e auditoria no CI;
  - servidor: SignalR do ASP.NET Core, já incluído.
- **Migração `0013`:** necessária, mas mínima.
  - Índice `(tenant_id, id)` em `eventos_historico`, para o vigia de mudanças.
  - Desvio registrado na execução: a restrição do identificador da WABA passa a aceitar também `lab-[a-f0-9]{4,32}`, porque o fluxo real de conexão (comandos de operador) é reutilizado pela ferramenta com contas fictícias. Fora do laboratório, nenhum identificador real tem esse formato; a ferramenta e as travas da subida exigem o prefixo.
  - Nada exclusivo do laboratório entra nas migrações numeradas. O marcador do banco do laboratório é gravado pela ferramenta de preparo, fora delas.
- **Projetos novos:**
  - `src/Seceletesc.Laboratorio` (servidor do laboratório);
  - `src/Seceletesc.Web` (interface).
- **Entradas novas no `mapa-impacto.json`:** laboratório com risco alto e interface com risco médio.

## 3. Impactos e casos extremos

| Tema | Caso | Tratamento |
|---|---|---|
| Ambiente isolado | Laboratório ligado em produção, em homologação, com segredos reais ou no banco errado | **Ambiente:** só `ASPNETCORE_ENVIRONMENT=Laboratorio` ativa o laboratório, e esse ambiente o ativa sempre. `Development` não serve, porque carrega user-secrets. Homologação é tratada como produção.<br>**Subida recusada se qualquer um falhar:** (1) banco sem o marcador `app.ambiente=laboratorio`, gravado pela ferramenta de preparo no banco `seceletesc_lab`; (2) algum número ou WABA sem o prefixo `lab-`; (3) o manipulador HTTP da Graph não é o do laboratório; (4) escuta fora do loopback; (5) `ChaveCredenciais` ou `AppSecret` fora do arquivo gerado em `.local/laboratorio`.<br>**Caminho inverso:** a API fora do laboratório recusa um banco marcado.<br>Cada condição tem teste |
| Transporte sem rede (decisões 34f e 47) | O laboratório precisa exercitar as travas da M2, não um atalho | **Não se troca `IGatewayWhatsApp`.** O `GatewayWhatsAppCloud` e o `RepositorioCredenciaisWhatsApp` seguem iguais (trava, marco, classificação, "sem reaproveitar conexão"). Só o manipulador primário do HttpClient da Graph é trocado, no laboratório, pelo `ManipuladorGraphLaboratorio`.<br>**O manipulador:** não abre socket; recusa host diferente de `graph.facebook.com` e número sem `lab-`; devolve `{"messages":[{"id":"wamid.lab..."}]}` ou o erro programado (código da Meta, conexão recusada, exceção).<br>**Credencial:** fictícia, cifrada com a chave do laboratório.<br>Teste: nenhum `SocketsHttpHandler` resolvido no laboratório |
| Entrada simulada | O segredo não pode ir ao navegador, e o caminho tem de ser o real | **Rota:** a janela do cliente chama `POST /laboratorio/simulador/mensagens` (número `lab-` da empresa do usuário, waId fictício, texto limitado).<br>**Backend:** monta o lote, assina com o segredo do laboratório (gerado por execução, nunca sai do processo) e posta em loopback no `/whatsapp/webhook` real, passando por assinatura, limite de taxa, leitor, idempotência, marco e fila.<br>**Correlação:** wamid `wamid.lab.{execucao\|manual}.{seq}`.<br>**Limite de taxa do webhook:** mantido; o disparador mede o próprio ritmo abaixo dele, e um 429 é cenário observado |
| Status de entrega | Corrida com o commit; `failed` sem aviso | O `EmissorStatusLaboratorio`, alimentado pelo vigia, só envia status (enviada, entregue, lida, falhou) assinados pelo caminho real depois de ver `mensagem_enviada` gravado. Teste: `failed` simulado transfere para a supervisão (decisão 32) |
| Motor de IA (invariantes 12 e 14) | Evidência de bloqueio não pode vir do motor simulado | **Escolha única:** `Motor:Provedor` = `indisponivel` (padrão) ou `laboratorio`, este recusado fora do ambiente Laboratorio. O provedor real entra como mais um valor.<br>**`MotorLaboratorio`:** recebe só o `ContextoModelo` (sem ids de conversa, empresa ou número) e não acessa o banco.<br>**Modo normal:** devolve só o conteúdo da fonte entregue mais parecida, citada, sem frases próprias. Não filtra pedidos comerciais nem manipulação: isso é do validador.<br>**Modos adversariais, por marcador no texto (`#lab:...`) ou por execução:** obedece à injeção; cita fonte não entregue; responde sem fonte; inclui valor, prazo ou URL; declara assunto falso; JSON inválido; lento além do limite; exceção.<br>**Na tela:** o bloqueio aparece com o motivo do validador; resposta do motor simulado é rotulada como simulada e não conta como qualidade conversacional. `MotorMedido` (decorador) registra latência e resultado sem conteúdo |
| Conhecimento (invariantes 16, 17 e 20) | Base de conhecimento do laboratório | Só pela API existente: sugestão por usuário fictício e aprovação por usuário fictício com papel adequado, identificados como semente (ver Q-F5-2). Nunca por SQL. O disparador e o motor não sugerem nem aprovam nada; o tráfego simulado não vira fonte. Teste: nenhuma versão aprovada sem aprovação pela API |
| Corridas e estados que mudam (RT-009) | Mensagem durante a geração; humano assume durante a geração ou o envio; número pausado em cada etapa; liberação; reconexão | O caminho de decisão não muda; todas as travas da M2 são exercitadas, porque o transporte é o gateway real. O tempo real só avisa "mudou" (tipo e ids) e a interface relê pela API autorizada: aviso perdido, duplicado ou fora de ordem nunca deixa estado errado. A interface relê o que está aberto a cada 30 s e na reconexão |
| Tempo real e permissões (decisões 24, 27, 50, 51 e 53) | Aviso vazando entre empresas, para o atendente ou para quem não é administrador | **Hub:** `/laboratorio/tempo-real/hub` (HTTPS; fora do perímetro da chave, porque entra só pelo ingresso).<br>**Entrada:** só com ingresso de uso único (30 s, ligado ao usuário, em memória), emitido por `POST /supervisao/laboratorio/tempo-real/ingresso` autenticado pelo cabeçalho; a chave nunca vai em URL. O ingresso vai na query (`access_token`, exigência do SignalR) e não é filtrado dos logs por código: o servidor do laboratório registra só avisos (`Logging:Default=Warning`, sem log de requisição), e o ingresso é de uso único e vence em 30 s (correção do texto na revisão final, segurança 10).<br>**Hub só empurra:** nenhum método invocável pelo cliente; usuário revalidado a cada 60 s.<br>**Grupos:** de gestão por empresa (supervisor e administrador) e por usuário. O atendente só recebe aviso de conversa que ele pode ver pela regra da API, conferida em lote; fora disso, só "fila mudou", sem id. Eventos da conta só para o administrador. Eventos da plataforma nunca chegam.<br>**Vigia:** varre `eventos_historico` por empresa com alguém conectado, via `ExecutorTenant` (RLS preservado), de 1 em 1 s, com sobreposição de 30 s e memória dos já avisados; nunca lê `dados` fora de uma lista fechada de campos |
| Janela do cliente (decisão 35) | Acesso a conversas fora dos papéis | **Como foi implementado (decisão 57, substitui o texto abaixo):** token de sessão de cliente em memória (`X-Sessao-Cliente`), aberto por um usuário em `POST /supervisao/laboratorio/simulador/sessoes`, válido só em `/laboratorio/cliente/*` (não vale em `/supervisao` nem no hub; a chave do usuário não vale nas rotas do cliente). A caixa do cliente fica no transporte do laboratório: só o que o cliente escreveu e o que o transporte efetivamente entregou para aquele número e waId. A janela consulta a caixa a cada 1 s.<br>**Texto do plano original:** Sem credencial nova. `/laboratorio/*` exige um usuário do laboratório (chave Bearer existente) e responde só para números `lab-` da empresa dele. A rota do cliente (POST, sem telefone na query) devolve só entradas e saídas efetivamente enviadas daquela conversa (empresa, contato e número): nunca rascunho, bloqueio, cancelada, não submetida, orientação, sinal, estado ou motivo. Saída com dado protegido aparece mascarada, com rótulo. As rotas não existem fora do laboratório (teste: 404) |
| Operações de operador (decisões 34a e 38) | Interface não pode ganhar autoridade de operador | A interface não executa operação de operador: mostra a limitação e o comando. Preparo, empresas e números fictícios, credencial fictícia, autorizar, habilitar, pausar, religar e recriar o banco do laboratório ficam na ferramenta local `ferramentas/laboratorio`.<br>**A ferramenta:** host fixo 127.0.0.1, banco fixo `seceletesc_lab`, marcador conferido antes de qualquer escrita, ids `lab-` gerados internamente (nunca por argumento). Ela chama os comandos de operador existentes e depende da delegação da Q-F5-0. Classificada no portão antes de implementar |
| Disparador | Volume, consumo e autoridade | **Uso:** só usa empresas, números e usuários já preparados, e nunca cria nem altera autorização, envio ou conexão.<br>**Pela interface:** o administrador dispara cenários da própria empresa (números `lab-` dela). Cenários entre empresas rodam pela ferramenta local, com a chave de cada empresa.<br>**Limites no servidor (pedido acima do teto é recusado):** 20 números, 200 clientes, 2000 mensagens, 10 minutos e 20 envios simultâneos; uma execução por vez; teto de latência do motor simulado.<br>**Execução:** agenda gerada antes a partir da semente e gravada; pausar por portão assíncrono; interromper por cancelamento, sem desfazer o que já foi enviado.<br>**Registro:** arquivo JSON por execução em `.local/laboratorio/execucoes`. Se a API reiniciar, a execução fica "interrompida (reinício)". A semente reproduz a entrada, não o desfecho (concorrência e relógio) |
| Indicadores (decisões 24, 27 e 51) | Vazamento por agregação; métrica fictícia | **Cálculo:** `ServicoIndicadores` com SQL sob demanda, intervalo obrigatório (até 24 h), cache de 5 s, sob a transação autenticada do usuário e reutilizando a mesma regra de visibilidade das rotas de supervisão (extraída antes, sem mudar comportamento).<br>**Por papel:** supervisor e administrador veem a empresa, sem uso de conhecimento NEG, EXC ou RES fora do papel; eventos da conta só para o administrador; atendente, só o que é dele.<br>**Rótulos:** cada indicador traz a definição publicada; no laboratório, todos são rotulados como medidos sobre tráfego simulado. Tokens e custo ficam "indisponível"; a latência do motor simulado aparece como configurada.<br>**Alcance:** rotas só no laboratório nesta fase; para a interface comercial, a visibilidade em produção será levada ao Victor quando for o caso |
| Linha do tempo | "Só registros reais" | **Registro:** o id da mensagem passa a ir nos `dados` de `resposta_aprovada`, `resposta_bloqueada`, `transferencia_iniciada` e `mensagem_atrasada`, uma mudança pequena no `ProcessadorMensagemRecebida`, com teste.<br>**Montagem:** por conversa e mensagem, a partir de mensagens, eventos (lista fechada de campos por tipo), decisões (sem rascunho), envio e status.<br>**Permissão:** a mesma do detalhe da conversa (o atendente é recusado em sinalizada não atribuída). Fonte citada só se o papel puder ver o conhecimento; nada de conteúdo protegido, credencial ou raciocínio do modelo.<br>**Alcance:** rota só no laboratório nesta fase |
| Notificações | Excesso ou perda | Derivadas dos eventos visíveis ao usuário (mesma regra do tempo real), agrupadas por conversa e tipo numa janela curta; cada uma navega para o item, que a API autoriza na hora |
| Interface (XSS e engano) | Texto do cliente no painel | Só texto escapado (React), proibido `dangerouslySetInnerHTML` por lint, nenhuma linkificação, CSP estrita, caracteres bidi e de controle neutralizados, conteúdo do cliente separado visualmente do que é do sistema, ids validados como GUID antes de montar URL. Chave só em memória ou `sessionStorage`. Teste com carga XSS |
| Origem e rede | CORS, proxy e exposição | **Mesma origem:** proxy do Vite em desenvolvimento e estáticos servidos pela API no laboratório; sem CORS.<br>**Vite:** em 127.0.0.1, `fs.strict`, `deny` para `.local`, `allowedHosts` restrito, e remove os `X-Forwarded-*`.<br>**API:** HTTPS de desenvolvimento, `AllowedHosts` local.<br>Nenhuma rota devolve chave; `/laboratorio/ambiente` devolve só que é laboratório e que motor e transporte são simulados |
| Dados pessoais | Alguém cola conversa real no laboratório | Cenários só com dados fictícios, aviso na interface, waId em faixa fictícia; o risco fica ligado à pendência de retenção e LGPD |
| Testes | Tudo acima | Backend: travas da subida, ausência do gateway com rede, rotas ausentes fora do laboratório, isolamento no tempo real por empresa, papel e atribuição, indicadores e linha do tempo por papel, motor adversarial bloqueado pelo validador, status `failed`, conhecimento só pela API. Interface: componentes, contrato com a API e XSS. Ponta a ponta: ferramenta local que prepara e roda os cenários de referência |

### QA funcional (2026-12-08): QA-01 e QA-02

Pedido do Victor: QA funcional da F5, com QA-01 (nomenclatura e apelido do cliente) e QA-02 (gestão do conhecimento) autorizados no PR #16. QA-03 em diante ficam para depois da homologação. Registro consolidado: `docs/laboratorio/qa-homologacao.md`.

**Diagnóstico (reproduzido no banco do laboratório, só leitura):**
- **V1/V2:** não é duplicação. A aprovação grava uma versão nova (cópia do conteúdo com as permissões definidas por quem aprova, `AprovarAsync`). A v1 fica como a proposta e a v2 como a aprovada. O defeito é de apresentação: a interface mostra as versões como se fossem conhecimentos independentes.
- **422 "cliente do escopo não encontrado":** a orientação interna cria a sugestão com escopo `Atendimento` (referência = a conversa). Ao trocar para `Cliente` na aprovação, o backend exige o **id interno do cliente** em "Referência" e o **número da empresa** em "Número do escopo". A interface não mostra o id do cliente em lugar nenhum, e o rótulo "Número do escopo (cliente)" leva a digitar o telefone. A validação está correta; o defeito é da interface. A tentativa recusada não gravou nada.
- A interface também oferecia o escopo `Proposta`, fora de uso (decisão 18), que o backend recusa ("escopo inválido").

| Tema | Caso | Tratamento |
|---|---|---|
| QA-01: nomenclatura | Rótulos confusos | **Só na interface:** `numeroEmpresa` aparece como **ID controle**, `waIdCliente` como **Número** e o apelido como **Cliente**, nas telas de atendimentos, supervisão, simulador e disparador. Contratos da API, entidades e colunas não mudam de nome |
| QA-01: apelido do cliente (dado pessoal novo, autorizado pelo Victor no pedido) | Identificar o contato sem mexer na identidade técnica | **Tabela append-only `apelidos_cliente`** (migração 0014): empresa, cliente, apelido (nulo = removido), quem definiu e quando. O histórico é a própria tabela; mudança e remoção são linhas novas.<br>**RLS por empresa.** Só o papel da supervisão lê e grava; o app e o worker **não têm acesso**, então o apelido nunca chega ao motor de IA nem às mensagens ao cliente.<br>**Gatilho no banco:** a autoria é o usuário autenticado na transação, e só grava supervisor, administrador ou o atendente a quem uma conversa desse cliente está atribuída.<br>**Backend:** a rota `POST /supervisao/conversas/{id}/apelido` resolve o cliente pela conversa, com a mesma permissão de atuar nela. O apelido tem 1 a 60 caracteres, sem controle nem bidi, e é recusado se tiver dado protegido (detector). Evento `cliente_apelido_definido` sem o texto.<br>**Visibilidade:** aparece onde o telefone completo aparece. Onde o telefone está parcialmente oculto (atendente olhando a fila, decisão 53), o apelido também fica oculto.<br>**Por contato da empresa:** o contato é compartilhado na empresa (decisão 35), então o apelido vale para todos os números dela. É identificação, não conhecimento: a decisão 39 não se aplica |
| QA-02: organização | Versões vistas como itens | **Interface:** lista agrupada por assunto. Cada item é uma "configuração" com o conteúdo vigente (ou proposto, se ainda em revisão), a abrangência em palavras, a situação e as ações. As versões ficam no **Histórico** da configuração, com o rótulo do que cada uma é (proposta, edição, aprovação), autor, aprovador e datas |
| QA-02: autores e datas | Só GUIDs | **Leitura no backend:** as versões trazem `propostaPor` e os **nomes** de quem propôs, aprovou e rejeitou, mais a data e o motivo da rejeição, por uma função `SECURITY DEFINER` mínima que devolve só o nome de um usuário **da mesma empresa**. A visibilidade das versões por papel não muda (o atendente continua sem ver edições pendentes de outros). A lista traz a abrangência da versão vigente, ou da v1 quando ainda não há aprovada |
| QA-02: interação | Faltava editar | **A interface ganha:** editar (nova versão pendente; a vigente continua valendo, `EditarAsync`), o filtro "pendentes de revisão" (REV ou edição pendente) e o botão "Revogar (arquivar)" (só administrador, como hoje). Rejeitados e revogados ficam no grupo "Arquivados". Sem exclusão física. Aprovar e rejeitar continuam como estão, e o backend decide pelo papel |
| QA-02: abrangência | Escopos do domínio | **Oferecidos:** **Toda a empresa** (`Empresa`), **Um cliente em um ID controle** (`Cliente` + número, decisão 39) e **Somente uma conversa** (`Atendimento`). `Proposta` sai da interface (decisão 18). **"Todos os clientes de um ID controle" não existe no domínio:** vai para a consulta consolidada (registro do QA), sem implementação. A precedência e a ampliação de escopo não mudam (ampliar escopo vindo de cliente ou atendimento continua exigindo administrador) |
| QA-02: sem GUID manual | Referência do escopo digitada | **Seletores:** montados a partir das conversas que o próprio usuário vê pela API (`GET /supervisao/conversas`, que passa a trazer `clienteId` e o apelido). Mostram apelido, número e ID controle; a interface envia os identificadores internos. Entradas com telefone oculto ficam fora do seletor. O backend continua validando tudo (`ConferirReferenciaAsync`, `EscopoDaConversaAsync`, RLS). **Sugestão vinda de uma conversa:** o detalhe mostra a conversa de origem e oferece "esta conversa" e "este cliente neste ID controle", já resolvidos. A abrangência escolhida aparece por extenso antes de aprovar |
| QA-02: testes do 422 | Regressão | **Integração:** orientação → aprovação com escopo de cliente (cliente e número da conversa de origem) aprovada; cliente de outra empresa, número de outra empresa, número que não é o da conversa e `Proposta` recusados. **E2E no navegador:** conversa transferida → orientação → aprovação "este cliente neste ID controle" pela interface → aprovado. Também há teste do apelido (permissão por papel, sem acesso do app e do worker, oculto onde o telefone é oculto, dado protegido recusado, outra empresa) |
| Dados do laboratório | Preservar os registros | Migração aditiva (tabela e função novas, sem mudar dados). No laboratório, ela é aplicada com `laboratorio.cjs preparar`, que migra sem recriar e mantém empresas, conversas e chaves |

**Ajustes da revisão preventiva (prevalecem sobre a tabela acima):**

*Correções no backend.* Já existiam antes da F5 e só restringem; cada uma vira regressão com teste.
- **B1 (seguranca 1, guardião 8):** escopo `Cliente` na sugestão, na edição e na aprovação exige que o cliente tenha conversa **naquele número**. Fecha o caminho de levar conhecimento de cliente a outro número, ou de apontar para um número em que o cliente nunca falou (decisão 39).
- **B2 (seguranca 3):** o atendente só sugere com escopo `Cliente` ou `Atendimento` de uma conversa **atribuída a ele**, com ou sem conversa de origem (decisão 27). A recusa vale também para GUID inexistente, então a resposta não revela se o GUID existe.
- **B3 (seguranca 2, guardião 2):** `clienteId` e apelido saem **nulos no backend** em toda linha em que o telefone sai oculto. O teste confere o JSON da API.

*Apelido* (decisão do Victor de 2026-12-08: **por contato**, decisão 58):
- **Leitura:** RLS de leitura igual ao padrão da `0012`: supervisor e administrador, ou atendente com conversa daquele cliente atribuída a ele (seguranca 6).
- **Gravação:** o gatilho espelha a leitura. O atendente não sobrescreve apelido definido por outra pessoa; supervisor e administrador podem (seguranca 7).
- **Formato:**
  - normalizado (trim, NFC);
  - 1 a 60 caracteres;
  - sem controle nem bidi, conferido no backend e no `CHECK`;
  - recusado com dado protegido ou com 7 dígitos ou mais seguidos, para não virar telefone (seguranca 11).
- **Desempate e chaves:** `bigint identity` desempata as gravações. Chaves estrangeiras compostas por empresa (seguranca 12).
- **Lista fechada de saídas:** `ResumoConversa` (listagem e detalhe). Nunca entra em:
  - janela e sessão do cliente simulado (decisão 57);
  - registros do disparador;
  - hub e avisos;
  - linha do tempo;
  - indicadores;
  - motor.

  Testes negativos no cliente simulado (seguranca 8).
- **Retenção:** o histórico é append-only e fica ligado à pendência de retenção e LGPD. A interface avisa que o histórico é mantido (seguranca 13, guardião 10).

*Nomes de autores:*
- a função `nome_usuario_supervisao(uuid)` é `SECURITY DEFINER`, com `search_path` fixo;
- a empresa vem de `tenant_atual()`, e a função devolve nulo sem `usuario_autenticado()` ou se o usuário for de outra empresa;
- devolve só o nome; `execute` só para `seceletesc_supervisao`;
- o serviço só pede nomes de versões já filtradas pela visibilidade.

Motivo e autor da rejeição só vão para supervisor e administrador. O atendente continua sem ver rejeições, como hoje (seguranca 9, guardião 4 e 5).

*Interface:*
- **Situação da configuração (guardião 3):**
  - "em uso" só se a vigente estiver aprovada, dentro da validade e sem reavaliação;
  - expirada, em reavaliação ou com cliente sem número: "fora de uso";
  - edição pendente aparece à parte, e a vigente continua em uso.
- **Aprovação (seguranca 4 e 5, guardião 6 e 7):**
  - mostra lado a lado a abrangência e a classificação da origem (v1), da vigente e da que será gravada, com destaque se houver **ampliação**;
  - o pré-selecionado é sempre o escopo da origem;
  - ampliar além da origem aparece como exclusivo do administrador.
- **Revogar (guardião 9):** a confirmação diz que é final e que bloqueia também as mensagens na fila.
- **Rótulos (guardião 11):** na tela de conhecimento, "Cliente (apelido)", com o número quando não houver apelido.
- **Origem e abrangência (seguranca 10):** resolvidas só pela listagem de conversas que a API já autoriza ao usuário. Fora disso, aparece "fora da sua visão".
- **Limite do seletor (seguranca 14):** 200 conversas mais recentes, documentado.

## 4. Revisão preventiva

Feita sobre a primeira versão deste plano, em 2026-12-03, com os três agentes em paralelo. Os relatórios estão no histórico da sessão.

- **`arquiteto`** (7 altos, 7 médios, 4 baixos):
  - trocar só o manipulador HTTP e não o gateway, senão as travas da M2 não são exercitadas;
  - ambiente só `Laboratorio`, com travas na subida;
  - a ativação de envio do laboratório é decisão humana bloqueante;
  - ingresso de uso único no hub;
  - grupos por papel e por usuário;
  - a linha do tempo por mensagem exige o id da mensagem nos eventos;
  - emissor de status depois do commit;
  - entrada assinada no servidor;
  - modos adversariais do motor;
  - disparador com agenda prévia e registro em arquivo;
  - indicadores reutilizando a visibilidade;
  - projetos `Seceletesc.Laboratorio` e `Seceletesc.Web`;
  - contrato OpenAPI fixado primeiro.
- **`seguranca`** (4 altos, 10 médios, 3 baixos):
  - marcador no banco do laboratório;
  - host e ambiente isolados, sem `Development` (user-secrets);
  - a "chave do laboratório" era permissão alternativa e foi retirada;
  - o segredo do webhook não vai ao navegador;
  - o gateway do laboratório não pode pular a trava;
  - a chave não vai em URL no hub;
  - grupos por empresa vazavam metadados ao atendente;
  - disparador sem autoridade entre empresas;
  - funções exclusivas do laboratório fora das migrações;
  - ferramenta com a conexão do dono restrita e declarada;
  - npm e Vite endurecidos;
  - XSS;
  - nenhuma rota devolve chave;
  - motor hostil para provar o validador;
  - rede e CORS.
- **`guardiao-regras`** (13 achados):
  - o bloqueio tem de vir do validador, não do motor;
  - conhecimento só pela API;
  - rota do cliente confinada e sem nada cancelado ou interno;
  - avisos, notificações, indicadores e linha do tempo com a visibilidade do registro de origem (decisões 24, 27, 50, 51 e 53);
  - rotas novas só no laboratório nesta fase;
  - indicadores rotulados como simulados;
  - disparador sem operações de operador;
  - Q-F5-1 retirada (o pedido já decidiu que o operador aparece como limitação);
  - critérios de aceitação ampliados.

**QA-01 e QA-02 (2026-12-08):** revisão sobre o adendo, com dois agentes em paralelo.
- **`seguranca`** (3 altos, 6 médios, 5 baixos). Os altos:
  - o escopo de cliente não era conferido contra o número na aprovação;
  - o `clienteId` ficava exposto na fila oculta;
  - o atendente apontava escopo para cliente alheio.
- **`guardiao-regras`:** aprovado com 11 ressalvas, entre elas:
  - apelido por contato levado ao Victor;
  - situação "em uso" ou "fora de uso";
  - nomes por função sem parâmetro de empresa;
  - aprovação mostrando o que será gravado;
  - revogação explicada.

Todos os achados entraram em "Ajustes da revisão preventiva" (seção 3). O alcance do apelido foi decidido pelo Victor (seção 5).

**O que mudou no plano:**
- toda a seção 3;
- a decisão humana consolidada da seção 5 (a Q-F5-1 saiu, entraram a Q-F5-0 e a Q-F5-2);
- os critérios da seção 6;
- a sequência E0 a E3 da seção 6.

## 5. Decisões humanas

Consulta única ao Victor (2026-12-03):

- **Q-F5-0 (bloqueante): delegação para o laboratório.** "Ativação de envio" e "destruição no banco" nunca são autorizadas implicitamente (governança, seção 4). Para uma resposta voltar à janela do cliente, o laboratório precisa:
  - conectar uma WABA fictícia;
  - registrar uma credencial fictícia;
  - autorizar e habilitar números fictícios;
  - ligar o interruptor geral de envio no host do laboratório;
  - recriar o banco do laboratório.

  O pedido é uma delegação específica e registrada para a ferramenta local do laboratório fazer isso sem confirmação a cada execução, só sob estas condições:
  - ambiente `Laboratorio`;
  - banco `seceletesc_lab` marcado;
  - números e WABA com prefixo `lab-`;
  - credencial fictícia;
  - transporte sem rede.

  Fora dessas condições, nada muda. **Respondida (2026-12-03): autorizada, com condições ampliadas** (instância e conexão registradas, servidor só local, segredos exclusivos, conferência antes de cada operação, inclusive da recriação; o nome do banco sozinho não basta; a interface não substitui verificações). Decisão 55; delegação D-LAB-1 em `governanca-orquestracao.md`, seção 4.
- **Q-F5-2 (ciência, não bloqueia E0): conhecimento de semente.** A base do laboratório é criada pela API existente, com sugestão e aprovação feitas por usuários fictícios identificados como semente; é aprovação humana por procuração, em banco fictício. Nada do tráfego simulado vira conhecimento. **Respondida (2026-12-03): ciência e aprovação** (decisão 56), só para a preparação do laboratório.
- **Acréscimos do Victor na aprovação (2026-12-03), decisão 57:** a janela do cliente não dá acesso a funções internas (separação nas APIs e no tempo real); o laboratório mostra quais violações do motor são bloqueadas, quais são encaminhadas e quais dependem de humano ou de evolução futura. Plano aprovado; E0 a E3 autorizados; merge da F5 não autorizado.

**QA funcional (2026-12-08):** o Victor autorizou o diagnóstico e a implementação do QA-01 e das correções do QA-02 no PR #16. O apelido do cliente é dado pessoal novo, pedido e autorizado por ele. Na consulta consolidada do mesmo dia:
- **apelido por contato da empresa** (decisão 58);
- **escopo "um ID controle"** planejado com o QA-03, sem implementação agora (decisão 59).

Nenhuma decisão humana pendente.

**Como a decisão 57 entra no desenho (técnico):** a janela do cliente não usa chave de usuário. Um usuário do laboratório abre uma **sessão de cliente simulado** (`POST /laboratorio/simulador/sessoes`), ligada a empresa, número `lab-` e waId fictício, guardada só em memória no servidor. O token dela vale só nas rotas `/laboratorio/cliente/*` (enviar como aquele cliente, ler as mensagens efetivamente entregues àquela conversa) e não é aceito em `/supervisao/*` nem no hub operacional. A janela consulta por sondagem (1 s) com o token no cabeçalho e nunca recebe eventos operacionais. Teste: token de cliente recusado em toda rota de supervisão e no hub; chave de usuário recusada nas rotas do cliente.

## 6. Plano e critérios de aceitação

**Uma branch, um PR em rascunho desde o E0, incrementos que funcionam sozinhos:**
- **E0, fundação:**
  - contrato OpenAPI das rotas novas e esquema dos avisos;
  - projeto `Seceletesc.Laboratorio` com as travas da subida;
  - `ManipuladorGraphLaboratorio`;
  - `Motor:Provedor` e `MotorLaboratorio` com os modos;
  - ferramenta de preparo, classificada no portão;
  - interface base (Vite, navegação e faixa SANDBOX vindas do backend);
  - CI da interface.
- **E1, fatia vertical:**
  - janela do cliente → webhook real → IA simulada → validador → envio sem rede → janela;
  - hub com ingresso, vigia e emissor de status;
  - linha do tempo da mensagem.
- **E2, operação:**
  - supervisão (filas, assumir, responder, orientar, liberar, atribuir, visto, sinais da M2, sugestões);
  - notificações;
  - indicadores.
- **E3, disparador e validação:**
  - cenários e limites, com reprodução dos cenários da M2;
  - ponta a ponta;
  - demonstração de um comando;
  - revisão final.

**Critérios** (pedido do Victor, seção 17, mais os das revisões), marcados só com evidência:

- [x] Ambiente com empresas e números fictícios criado por um comando — `laboratorio.cjs preparar` (2 empresas, 3 números `lab-`, 12 usuários)
- [x] Várias janelas de cliente, movíveis, minimizáveis e reabertas sem perder histórico — e2e `janela do cliente: envia, recebe, fecha e reabre`; captura 01
- [x] Mensagem do simulador pelo caminho real (assinatura no servidor, webhook, fila, motor, validador, gateway real com transporte sem rede) — `Gateway_real_com_o_manipulador_envia_e_o_wamid_e_o_da_caixa`, `Linha_do_tempo_segue_a_permissao_do_detalhe...` (webhook assinado, fila, trabalhador real)
- [x] Conhecimento aprovado só pela API, recuperado e citado; tráfego simulado não vira conhecimento — semente pela API (revisão `guardiao-regras`); `Mensagens_simuladas_inclusive_injecao_nao_criam_nem_aprovam_conhecimento`
- [x] Motor adversarial bloqueado pelo validador, com o motivo do validador exibido; `MotorLaboratorio` ausente fora do laboratório — `MotorAdversarialTestes` (unidade e pipeline); e2e `motor adversarial`; `API_comum_recusa_motor_diferente_de_indisponivel`
- [x] Humano assume e responde pela interface; a IA não responde durante a intervenção; aviso de transferência depois da tomada (ADV-18) — captura 02b (assunção, resposta humana entregue, sem resposta automática depois); ADV-18 coberto pelos testes de domínio existentes no mesmo caminho
- [x] Revogação durante a fila não usa a fonte (ADV-19) — coberto pelo teste ADV-19 existente; o laboratório usa o mesmo pipeline e não altera essa decisão (o transporte só entra depois do validador)
- [x] Simulações simultâneas com limites no servidor, semente e registro; disparador sem operações de operador — `DisparadorTestes` (limites, semente, só administrador, só números próprios); captura 04a
- [x] Notificações, filas e indicadores com definição publicada; indisponível aparece como indisponível; rótulo de tráfego simulado — `ServicoAnalise` com definições; captura 04b (indisponível com motivo; rótulo de tráfego simulado); e2e indicadores
- [x] Linha do tempo por mensagem só com registros reais, com a permissão do detalhe e a visibilidade de conhecimento do papel — `LinhaDoTempoPermissaoTestes` (mesma permissão do detalhe; sem texto livre, logo sem conhecimento exposto)
- [x] Isolamento por empresa, contato e número, inclusive no tempo real (empresa contra empresa, atendente contra conversa de outro, janela contra outro waId) — `TempoRealTestes`, `SessoesClienteTestes`, `LinhaDoTempoPermissaoTestes`; captura 03
- [x] Eventos da conta só para o administrador, também no tempo real e nos indicadores — `Administrador_recebe_evento_sem_conversa_e_supervisor_nao`; e2e atendente 403
- [x] Nenhuma chamada à Meta: subida recusada em cada condição; nenhum manipulador com socket no laboratório — `TravasLaboratorioTestes`, `ManipuladorGraphLaboratorioTestes`, `ApiComumSemLaboratorioTestes`
- [x] Rotas do laboratório ausentes fora dele (404); janela do cliente sem nada interno, cancelado ou não submetido — `Rotas_do_laboratorio_nao_existem_na_API_comum`; `Caixa_do_cliente_so_tem_o_que_ele_escreveu_e_o_que_foi_entregue`
- [x] Ingresso do hub fora de URL e de log; hub sem métodos do cliente — ajuste: a **chave** nunca vai em URL; o ingresso vai na query por exigência do SignalR, é de uso único (30 s) e o servidor só registra avisos (seção 3). `Ingresso_e_de_uso_unico`, `Hub_nao_tem_metodos_publicos_alem_dos_overrides`, teste de interface da URL do hub
- [x] Cenários da M2 reproduzidos pelo caminho real (ordem, desatualizada, pausa e reativação, incerto, limite de taxa, decisão 54, `failed` transfere) — incerto, limite de taxa (130429), rejeição definitiva, conexão recusada e `failed` pelo gateway real (`ManipuladorGraphLaboratorioTestes`); ordem, desatualizada, pausa e reativação e decisão 54 decidem antes do transporte e seguem cobertos pelos testes da M2 no mesmo pipeline
- [x] Interface não contorna a API (teste de contrato com usuário sem permissão); teste XSS — e2e de recusas do atendente (4); `xss.test.tsx`; e2e XSS
- [x] Reconexão sem estado inconsistente — `tempoReal.test.tsx` (ingresso novo e releitura pela API na reconexão)
- [x] Dependências npm com lockfile, `ignore-scripts` e auditoria no CI — `package-lock.json`, `.npmrc` e etapa do CI (`npm ci --ignore-scripts`, `npm audit`); CI verde
- [x] Documentação: como iniciar (CMD), arquitetura, indicadores e limites — `docs/laboratorio/README.md`, `contrato-api.md`, `violacoes-motor.md`
- [x] Testes com `[Trait("Regra", ...)]`, sem reduzir `cobertura-obrigatoria.txt` — traits INV-* em todos os testes novos; `cobertura-obrigatoria.txt` inalterado; check do CI aprovado
- [x] Revisão final (`seguranca`, `guardiao-regras`) com disposição de cada achado; retrabalho registrado — seção 8 (disposição de cada achado); RT-011 e RT-012

**QA-01 e QA-02 (2026-12-08):**

- [x] QA-01: rótulos ID controle, Número e Cliente nas telas de atendimentos, supervisão, simulador e disparador, sem renomear API, entidades e colunas — `Atendimentos.tsx`, `Supervisao.tsx`, `Simulador.tsx`, `Disparador.tsx`; contratos inalterados
- [x] QA-01: apelido por contato, com histórico append-only, autoria pelo banco, RLS de leitura e gravação por papel e atribuição, sem acesso do app e do worker, oculto junto com o telefone, recusado com dado protegido ou telefone, e fora do cliente simulado — migração 0014; `QaF5Testes` (apelido: papel e atribuição, dado protegido e telefone formatado, app e worker 42501, banco recusa autoria alheia, outra empresa 404); `SessoesClienteTestes.Apelido_do_cliente_nunca_aparece_na_perspectiva_do_cliente`
- [x] B3: `clienteId` e apelido nulos no JSON da API onde o telefone sai oculto — `Fila_com_telefone_oculto_nao_expoe_id_nem_apelido_do_cliente` (REG-030)
- [x] QA-02: conhecimento por assunto e configuração, com histórico, nomes, situação em uso ou fora de uso, edição pendente à parte, arquivados e revogação explicada — `Conhecimento.tsx`; `conhecimento.test.ts` (situação); `Versoes_trazem_nomes_de_quem_propos_e_aprovou_so_da_propria_empresa`; `Atendente_nao_recebe_rejeicao_nem_origem_de_sugestao_de_outra_pessoa`
- [x] QA-02: abrangência por extenso e seletores sem GUID; sem `Proposta`; origem pré-selecionada; ampliação destacada e exclusiva do administrador — `conhecimento.test.ts` (abrangência, Proposta, ampliação); aprovação pré-seleciona a v1 e exige confirmação para ampliar; backend recusa supervisor (`Supervisor_nao_amplia_escopo_de_orientacao_e_aprova_no_escopo_da_origem`)
- [x] QA-02.5 (422): orientação → aprovação "este cliente neste ID controle" pelo administrador, aprovada pela interface (e2e) e na integração; supervisor recusado ao ampliar — `Orientacao_aprovada_no_escopo_do_cliente_da_conversa_de_origem`, `Supervisor_nao_amplia_escopo_de_orientacao_e_aprova_no_escopo_da_origem`; e2e `qa-conhecimento.spec.ts` aprovado contra o laboratório em 2026-12-14 (sem alerta 422)
- [x] B1: escopo de cliente exige conversa do cliente naquele número (sugestão, edição e aprovação), com teste — `Aprovacao_recusa_escopo_de_cliente_fora_do_numero_da_conversa_de_outra_empresa_e_proposta` (REG-028)
- [x] B2: atendente só aponta escopo de cliente ou conversa atribuída a ele, com teste adversarial (outro atendente, outra empresa, GUID inexistente) — `Atendente_nao_aponta_conhecimento_para_cliente_ou_conversa_de_outro` (REG-029)
- [x] Função de nomes: nulo para outra empresa e sem `usuario_autenticado`; sem `execute` para o app e o worker — `Versoes_trazem_nomes_...` e `Apelido_e_nomes_nunca_chegam_ao_app_nem_ao_worker`
- [x] Migração aditiva aplicada no laboratório sem recriar (`preparar`), com os dados preservados — `preparar` em 2026-12-14: "migrações e funções de conferência aplicadas", banco registrado reaproveitado; conhecimento de 03/12 e 08/12 ainda listado na tela
- [x] Testes do portão, da interface e e2e aprovados; capturas de evidência; registro do QA atualizado com o roteiro manual — portão (Domínio 292, Arquitetura 11, Integração 766); vitest; e2e 21 aprovados e 1 pulado de propósito (adversarial exige o motor simulado; aprovado à parte com ele); capturas em `.local/laboratorio/evidencias`; `docs/laboratorio/qa-homologacao.md`

## 7. Agentes

- **Principal:** coordenação, servidor do laboratório e integração.
- **`desenvolvedor`:** interface React em paralelo, a partir do contrato fixado no E0.
- **`testes`:** travas, isolamento no tempo real, motor adversarial e ponta a ponta.
- **`arquiteto`, `seguranca` e `guardiao-regras`:** revisão preventiva (feita) e final.
- **Ruflo:** tarefas F5-R, E1, E2 e E3 com dependências; o E0 entra no E1. Memória do marco, participação e achados registrados.

## 8. Evidências

**Commits:** 7f83523 e ee9c508 (plano), 445eb92 (decisões e D-LAB-1), 1a8f696 (E0 e fatia vertical), 1916838 (tempo real, indicadores, disparador), 8cfd9b9 (achados dos testes), 7a2f9cf (interface e revisão final). PR em rascunho: #16.

**Testes automatizados:**
- **Portão** (`node ferramentas/portao/testar.cjs`): 178 de domínio, 8 de arquitetura e 675 de integração, todos aprovados. Os 675 incluem 221 do laboratório (linha do tempo por papel e tráfego que não vira conhecimento entre eles).
- **Ferramenta do laboratório** (`ferramentas/laboratorio/testes.cjs`): 21/21.
- **Portão** (`testes-unitarios.cjs`): 21/21, com os negativos da D-LAB-1 (quebra de linha, `\r\n`, ` `, `\u0085`, argumento fora da lista).
- **Interface:** lint sem avisos e 50 testes unitários (reconexão com ingresso novo, XSS, contrato com a API, chave fora da URL, cliente sem `Authorization`, indisponível nunca como zero).
- **Ponta a ponta no navegador:** Chromium com Playwright, contra o servidor real do laboratório com a CSP real (`E2E_URL=https://127.0.0.1:7443`). 14/14 passam: entrada, troca de perfil, hub com ingresso, indicadores, janelas de cliente, XSS, bloqueio adversarial, recusas do backend ao atendente (ocorrências, disparo, falhas, simulador) e CSP sem violação.

**Evidência visual:** `e2e/evidencias.spec.ts` (`EVIDENCIAS=1`) gera as capturas em `.local/laboratorio/evidencias`, fora do Git. Conferidas:
- duas janelas em dois números: a resposta automática é entregue e lida; com `inventa-valor`, sai só o aviso de transferência;
- detalhe da conversa: decisão `bloqueada (ValorSemFonte)`, aviso aprovado, assunção, resposta humana entregue e linha do tempo completa;
- a segunda empresa vê só a própria conversa;
- indicadores do backend: latência, tokens, custo e satisfação aparecem como "indisponível", com o motivo;
- avisos ao vivo e notificações;
- atendente com 403 na supervisão.

**Isolamento e ausência de Meta:**
- a subida é recusada em cada condição (`TravasLaboratorioTestes`);
- nenhum manipulador com socket; o gateway real passa pelo manipulador sem rede;
- a API comum recusa ambiente, motor e banco do laboratório nas três conexões;
- rotas do laboratório dão 404 fora dele;
- o tempo real separa empresa de empresa, atendente de conversa de outro e "fila" sem id (`TempoRealTestes`);
- o token de cliente não vale em `/supervisao` nem no hub, e a chave do usuário não vale nas rotas do cliente (`SessoesClienteTestes`).

**Violações do motor (decisão 57):** `docs/laboratorio/violacoes-motor.md`.
- 8 modos bloqueados pelo validador real, com o motivo, a transferência e a fila de envio vazia no pipeline.
- 2 modos de controle **não detectados** e demonstrados por teste: `obedece-sem-valor` e `resposta-errada`.
- Limites que dependem de avaliação humana estão listados.

**Revisão final, com disposição de cada achado** (registro: `docs/desenvolvimento/revisoes/2026-12-04-f5.md`):

| Origem | Achado | Disposição |
|---|---|---|
| testes 1 | `se-diz-humano` aprovado | corrigido (REG-024) |
| testes 2 | medições do motor com agregados entre empresas | corrigido |
| testes 3 | conexão conferida por substring na ferramenta | corrigido (interpretada como o driver, chave repetida recusada) |
| testes 4 | caminho do hub divergente do plano | corrigido (plano alinhado) |
| testes 5 | número sem `lab-` classificado incerto | aceito (comportamento correto da trava) |
| seguranca 1 (alto) | delegação D-LAB-1 contornável por quebra de linha | corrigido (regex só espaço e tabulação, lista fechada, testes negativos) |
| seguranca 2 | ferramenta delegada editável sem confirmação | corrigido (`permissions.ask` e governança, seção 6) |
| seguranca 3 | sessão de cliente por qualquer papel e caixa de outros | corrigido (REG-025) |
| seguranca 4 | trava inversa só em uma conexão | corrigido (três conexões; teste) |
| seguranca 5 | `lab-` aceito em banco real | corrigido (comandos de operador recusam fora do banco do laboratório) |
| seguranca 6 | caixas em claro no disco | corrigido (só em memória; arquivo antigo apagado) |
| seguranca 7 | disparador interfere entre empresas; tetos globais | corrigido (falhas só dos próprios números; tetos por empresa e usuário). Aceito: uma execução por vez no servidor, com recusa neutra (capacidade do laboratório, decidida no plano) |
| seguranca 8 / guardião 5 | latência do motor compartilhado por empresa | corrigido (indisponível, com o motivo) |
| seguranca 9 | escuta conferida depois de subir | corrigido (Kestrel fixado no loopback por código) |
| seguranca 10 | plano afirmava filtro do ingresso nos logs | corrigido (texto do plano; proteção real: log só de avisos, ingresso de uso único de 30 s) |
| seguranca 11 | limite de corpo contornável com chunked | corrigido (`IHttpMaxRequestBodySizeFeature`) |
| seguranca 12 | avisos de gestão sem filtro por supervisor | aceito (conforme o plano e as decisões atuais; revisto se as permissões do supervisor forem restringidas) |
| seguranca 13 | semente envia chaves a qualquer processo na porta | corrigido (porta ocupada antes de subir é recusada; servidor confirmado vivo; `antesDe` antes da semente) |
| guardião 1 | robô ou assistente honesto bloqueado | corrigido (REG-026) |
| guardião 2 | aviso de transferência legítimo bloqueado | corrigido (REG-026) |
| guardião 3 | paráfrases de autodeclaração ainda passam | aceito e documentado como limite (avaliação humana) |
| guardião 4 | catálogo atribuía bloqueio à injeção; categoria "não detectado" sem demonstração | corrigido (texto e modos de controle com teste) |
| guardião 6 | contagens do atendente incluem a fila; teto de 200 na listagem | aceito (só contagens, sem conteúdo; o atendente já vê o resumo da fila pela decisão 53) |

**QA-01 e QA-02 (2026-12-08):**
- **Revisão final:** registro em `docs/desenvolvimento/revisoes/2026-12-08-f5-qa.md`. `guardiao-regras` deu APROVADO com 4 achados; `seguranca` deu 2 médios e 4 baixos. Todos corrigidos ou aceitos com motivo.
- **Integração:** `QaF5Testes` e `SessoesClienteTestes`, 54/54. O portão completo roda depois das correções.
- **Interface:** lint e tipos sem avisos; 58 testes unitários, incluindo `conhecimento.test.ts`.
- **Ponta a ponta:** `e2e/qa-conhecimento.spec.ts`, com a regressão do 422 pela interface, a recusa ao supervisor e o apelido. Roda contra o laboratório depois que ele for reiniciado com a 0014.
- **Execução no laboratório (2026-12-14):** depois do `preparar` (0014 aplicada sem recriar), a suíte e2e completa rodou contra `https://127.0.0.1:7443`: com o motor simulado, o teste adversarial passou; com o Ollama local (`qwen3:8b`), 21 aprovados e 1 pulado (o adversarial, que exige o motor simulado). Os dois ajustes de teste que apareceram (seletor de título ambíguo e sufixo numérico do assunto confundido com dado protegido) foram corrigidos só nos testes.

**Participação dos agentes:**
- **Revisão preventiva:** `arquiteto`, `seguranca` e `guardiao-regras` (seção 4).
- **`testes`:** testes do laboratório e 5 achados.
- **`desenvolvedor`:** interface React.
- **Revisão final:** `seguranca` (13 achados) e `guardiao-regras` (6 achados).
- **Agente principal:** servidor, ferramenta, integração e correções.
- **Ruflo:** tarefas do marco e memória `marcos`.

## 9. Problemas e retrabalho

- **RT-011 e RT-012** (`docs/desenvolvimento/retrabalho.md`): achados que a revisão preventiva deveria ter pegado, todos corrigidos no marco, antes do PR, com as correções de processo registradas.
- **Regressões:**
  - REG-024 (autodeclaração por nome e equipe);
  - REG-025 (sessão de cliente por qualquer papel);
  - REG-026 (ampliação do REG-024 bloqueando aviso legítimo).
- **Desvios do plano, registrados na seção 3:**
  - a restrição da WABA na `0013` aceita `lab-` (fora do laboratório, a recusa é feita pelos comandos de operador);
  - a caixa do cliente fica no transporte, com consulta da janela a cada 1 s;
  - o hub fica em `/laboratorio/tempo-real/hub`;
  - o simulador de cliente é só para supervisor e administrador.
- **QA funcional (2026-12-08):** RT-013 (o 422 e as lacunas B1 a B3 só apareceram na homologação); regressões REG-027 a REG-030. Revisão final do QA com disposição de cada achado em `docs/desenvolvimento/revisoes/2026-12-08-f5-qa.md`. A migração 0014 foi ajustada (CHECK do telefone e trava por contato) antes de ser aplicada a qualquer banco persistente. Parar o servidor do laboratório em execução para aplicar a 0014 foi recusado pelo modo de permissões: o reinício fica com o Victor (`preparar` e `iniciar`), e o e2e e as capturas do QA rodam depois disso.
- **Observação:** uma execução local do `testar.cjs` falhou uma vez em `Toda_regressao_registrada_tem_teste_ativo` porque leu uma DLL de teste antiga (as compilações intermediárias foram para outra pasta). A nova execução limpa passou. O CI sempre compila do zero.
