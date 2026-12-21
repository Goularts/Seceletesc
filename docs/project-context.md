# Contexto do Projeto

## Objetivo

Plataforma de atendimento inteligente por WhatsApp (Seceletesc), em C#/.NET e PostgreSQL, com WhatsApp Cloud API, motor de IA desacoplado, API e painel de supervisão humana, histórico estruturado e governança de conhecimento. SaaS multi-tenant (decisão 34): cada empresa cliente conecta a própria conta do WhatsApp (WABA) e os próprios números, com a Seceletesc operando como Independent Tech Provider da Meta.

**O objetivo:** autonomia no desenvolvimento e controle rigoroso do comportamento do chatbot ao atender clientes reais. O projeto pode evoluir tecnicamente; o chatbot não pode inventar, vazar informações, extrapolar autorizações ou responder fora do contexto.

## Organização das regras

| Parte | Documento | Controla |
|---|---|---|
| A. Operação do chatbot | `docs/business-rules/operacao-chatbot.md` | o que o chatbot diz, que dados usa, quando responde e quando transfere |
| B. Conhecimento | `docs/business-rules/governanca-conhecimento.md` | aprovação humana para publicar conhecimento reutilizável |
| C. Desenvolvimento | `docs/desenvolvimento/qualidade.md` | Ruflo coordenando desenvolvimento, revisão, testes e segurança, com autonomia técnica |

Resumo numerado das regras A e B: `docs/business-rules/invariants.md`.

**Aprovação humana** é exigida para conhecimento e comportamento do chatbot em produção, **não** para mudanças no software.

## Decisões estabelecidas

1. Atendimento conversacional e natural, sem menus ou URA.
2. A IA responde autonomamente só com informação e autorização suficientes.
3. Sem informação, autorização ou segurança contextual, a automação é interrompida e um humano é acionado pela API de supervisão.
4. O humano responde pelo mesmo número de WhatsApp ou orienta internamente a IA.
5. Durante o controle humano, a IA não envia mensagens; retoma só após liberação explícita, com contexto atualizado. Isso vale também após orientação interna.
6. O backend tem autoridade final sobre o envio, com controles determinísticos. Resposta bloqueada nunca é regenerada; vai para supervisão, salvo quando a política permitir pedir esclarecimento.
6a. Orientação interna não vira fonte direta: entra como sugestão (REV) e só é usada após avaliação e classificação humana.
6b. Após bloqueio, nunca há nova geração; aguarda-se a supervisão.
6c. Sem elementos interativos (botões, listas) nas mensagens ao cliente.
6d. Sem templates pela API. Fora da janela de 24h, a conversa é marcada no painel (status + resumo interno) e retomada por humano pelo celular.
6e. Telefone e texto das conversas ficam no histórico e a IA lê o texto. Dados sensíveis enviados pelo cliente são criptografados e nunca vão à IA.
7. Aviso de transferência ao cliente é permitido quando pertinente, sem prometer prazo ou disponibilidade não confirmados.
8. Histórico estruturado, auditável e persistente, separado da base de conhecimento publicada.
9. A IA sugere conhecimento; só humano autorizado aprova, edita, rejeita, restringe ou revoga. Nada é promovido automaticamente.
10. Classificações: PUB, INT, TMP, CLI, NEG, EXC, RES. REV é status de revisão, não classificação. Classificação, escopo, validade, autorização e status são propriedades independentes.
11. Escopo de conhecimento: empresa, cliente, proposta ou atendimento.
12. EXC só é reutilizada dentro do escopo expressamente autorizado. PUB pode ter validade indefinida, mas permite revisão e revogação.
13. Isolamento obrigatório entre empresas (tenants) e entre clientes.
14. Painel de supervisão com as funções listadas em `governanca-conhecimento.md`, inclusive controle dos assuntos que o agente responde sozinho e dos que exigem humano.
15. O Ruflo coordena agentes de desenvolvimento, revisão, testes e segurança. Os agentes têm autonomia técnica; o Ruflo não substitui os controles do backend.
16. Regras A e B protegidas por testes automatizados (inclusive adversariais, verificando a decisão do backend), CI e controles de repositório.
17. Repositório público no GitHub (`Goularts/Seceletesc`); CI no GitHub Actions. Sem aprovação manual de PR nem conta separada para agentes neste momento.
18. Escopo inicial (2026-11-25): o chatbot funciona como **secretária de atendimento**, não como agente comercial. Não negocia nem trata propostas; conhecimento com escopo "proposta" continua fora de uso.
19. Dados protegidos (2026-11-25, revista na autorização da F3): tratamento proporcional ao risco, igual para respostas automáticas e humanas pela API. Dado comum (e-mail, CEP) só quando necessário, autorizado e pertinente: na resposta automática, só se constar numa fonte aprovada citada; na humana, o humano autoriza; o histórico guarda só o texto mascarado e o valor cifrado. Dado de identificação (CPF etc.) exige finalidade definida e acesso restrito; sem esse mecanismo, não sai em mensagem. Dado financeiro (cartão completo) nunca é reproduzido nem guardado em claro. Dados de outros clientes ou empresas: proibidos. A proteção cobre entrada, armazenamento, logs e auditoria. Detalhes em `operacao-chatbot.md`, seção 3a.
20. Termos de compromisso (2026-11-25): a lista padrão fica como está. Ela só restringe (na dúvida, transfere) e cada empresa a ajusta pela política, na API de supervisão. A calibragem é feita no piloto, olhando os bloqueios por motivo. *(Substituída em parte pela decisão 25: os termos padrão não podem ser removidos, só ampliados.)*
21. Papéis humanos (2026-11-25, F3): atendente, supervisor e administrador, conforme `governanca-conhecimento.md`, seção 3a. Toda autorização é validada pelo backend; o modelo não concede permissões.
22. Permissões comerciais (2026-11-25, F3): negociações, descontos, propostas especiais e exceções comerciais não são oferecidos autonomamente. Só o administrador aprova NEG, EXC, RES e CLI e altera a política que os libera; NEG e EXC exigem cliente ou atendimento definido e validade. Nenhuma funcionalidade de negociação é implementada.
23. Pendência de retomada pelo celular (2026-11-25, F3): ativa até encerramento explícito por supervisor ou administrador, com responsável, data e motivo; liberar a conversa não a encerra; enquanto ativa, a IA não afirma que o assunto foi resolvido.
24. Visibilidade (2026-11-25, pós-F3): menor privilégio. Atendente não vê conhecimento restrito, interno confidencial nem dados de clientes fora da sua autorização; supervisor respeita as permissões específicas. Detalhe em `governanca-conhecimento.md`, seção 3a.
25. Políticas fundamentais (2026-11-25, pós-F3): um piso de proibições que nem o administrador desativa (vazamento de dados, conhecimento não aprovado, compromissos comerciais não autorizados, respostas fora do escopo). A política só acrescenta restrições. Regras estruturadas, não só palavras proibidas. Detalhe em `operacao-chatbot.md`, seção 3.
26. Documentos pessoais (2026-11-25, pós-F3): CPF e equivalentes ficam bloqueados no MVP até existir fluxo seguro com finalidade, autorização, controle de acesso e retenção.
27. Atribuição de conversas (2026-11-25, pós-F3): atendente vê as conversas atribuídas a ele e a fila de atendimentos disponíveis; supervisor e administrador gerenciam a fila da empresa.
28. Validade (2026-11-25, pós-F3): obrigatória para conhecimento não público, com prazos máximos configuráveis por classificação na política. PUB pode ser indefinida, sempre sujeita a revisão e revogação.
29. Orientações e dados pessoais (2026-11-25, pós-F3): dado pessoal nunca é promovido a conhecimento; só e-mails institucionais listados na política são da empresa.
30. Segurança antes da exposição externa (2026-11-25, pós-F3): autenticação confiável, controle de identidade, autorização e HTTPS antes de disponibilizar a API fora do ambiente local. O banco não confia na identidade informada pela API.
31. WhatsApp (2026-11-25, pós-F3): não presumir coexistência (app + Cloud API); alternativa é o atendimento humano pelo painel ligado à API, sempre com o mesmo número. Nenhum número real conectado nem mensagem externa enviada sem autorização do Victor.
32. Decisões da F4 (2026-11-25, F4.5): sem coexistência, nada é enviado fora da janela até existir fluxo de templates autorizado (aguarda o cliente); INT e RES nunca divulgados automaticamente; atendente assume pela fila ou por atribuição autorizada; liberar não apaga histórico nem pendências externas; conhecimento aprovado é reavaliado pela nova política de validade, sem exclusão silenciosa; endereço institucional pode ser PUB aprovado, endereço de cliente é protegido; mensagens consecutivas podem ser agrupadas; fora de ordem são reconciliadas, ambiguidades vão à supervisão; atraso gera monitoramento e escalonamento com limites configuráveis; falha de entrega gera registro e supervisão; reações são registradas sem intervenção. Sem regras que gerem transferências desnecessárias.
33. Ambiente (2026-11-25, F4.5): nada contratado por enquanto; demonstração local e checklist de configuração (`docs/setup/GUIA-ADMINISTRADOR.md`). O Ruflo faz parte da estratégia e não deve ser removido.
34. SaaS multi-tenant como Independent Tech Provider (2026-11-27): cada empresa cliente tem a própria WABA, os próprios números e a própria credencial (business token), isolados por empresa. A verificação empresarial da Meta corre em paralelo e não bloqueia o desenvolvimento. (a) No início, só **operadores da plataforma** cadastram e ativam clientes; autocadastro fica para depois. (b) Coexistência com o WhatsApp Business App continua desligada, sem impedir a implementação futura. (c) Todo número fica com o envio **desligado** até autorização explícita de um operador. (d) Conexão da WABA, autorização operacional e ativação do envio são etapas separadas. (e) Envio com resultado incerto nunca é repetido; só há nova tentativa quando a repetição é comprovadamente segura. (f) Nenhuma conexão ou envio real durante o desenvolvimento. Plano em `docs/desenvolvimento/plano-tecnico.md`, seção 4.13.
35. Conversa por número (2026-11-28, revisão da M1): a conversa é separada por empresa, contato e número do WhatsApp. O contato pode ser compartilhado dentro da empresa, mas cada número tem histórico, estado, contexto e janela próprios, e a resposta sai sempre pelo número da conversa. O último número usado nunca é critério para misturar conversas.
36. Número inativo (2026-11-28): mensagem recebida em número sem autorização operacional, com envio desligado ou com a conta desconectada é registrada (auditoria e supervisão), mas não é processada pela IA e não gera resposta automática.
37. Desconexão da WABA (2026-11-28): revoga a autorização operacional e desliga o envio dos números; a reconexão exige de novo a autorização e a ativação.
38. Operador autenticado (2026-11-28): login autenticado do operador da plataforma é obrigatório antes de conectar qualquer número real. Nenhuma ação administrativa sensível depende só de um nome informado manualmente.
39. Conhecimento do cliente por número (2026-11-29): o conhecimento específico do cliente fica isolado por empresa, contato e número do WhatsApp. O conhecimento geral da empresa continua compartilhado conforme a aprovação. Nada específico é compartilhado automaticamente entre números.
40. Reativação do número (2026-11-29): mensagens recebidas durante a inatividade ficam no histórico e na auditoria, mas não entram automaticamente no contexto da IA depois da reativação. A reativação é registrada como marco, e nada anterior a ele é processado retroativamente.
41. Sinal de número inativo (2026-11-29): o painel sinaliza as mensagens recebidas em números inativos, sem transferência automática, sem resposta ao cliente e sem acionar a IA. A consulta humana fica preservada.
42. Sinal para o atendente (2026-12-01, pendência G1 da M1c): atendentes podem visualizar as mensagens sinalizadas de números inativos, respeitando suas permissões e atribuições, sem assumir automaticamente a conversa.
43. Marcar como visto (2026-12-01, G4 da M1c): a mensagem sinalizada pode ser marcada como vista, com operador e horário registrados. Nova mensagem sinalizada exige nova visualização. Histórico e auditoria preservados.
44. Sem tolerância no marco de reativação (2026-12-01, G5 da M1c): nenhuma tolerância temporal que permita processar mensagem potencialmente anterior à reativação. Mensagem temporalmente ambígua é registrada e sinalizada, sem processamento automático.
45. Mensagem automática anterior à reativação (2026-12-02, Q1 da M2): resposta ou aviso aprovados antes da reativação do número são cancelados, com o motivo registrado e sinal no painel, sem transferência automática.
46. Mensagem humana anterior à reativação (2026-12-02, Q2 da M2): cancelada, registrada e informada ao autor e à supervisão; o humano cria nova mensagem se ainda for pertinente.
47. Critério da reativação (2026-12-02, Q3 da M2): vale o momento de criação da resposta, desde que a mensagem de origem tenha sido recebida em período ativo, respeite os limites de atraso e contexto e todas as autorizações operacionais sejam verificadas de novo no envio. Resposta gerada durante uma pausa nunca fica elegível depois da reativação.
48. Nova tentativa de envio (2026-12-02, Q4 da M2): só com evidência de que a requisição não foi submetida ou foi rejeitada sem envio; ausência de identificador da mensagem não é evidência. Cada código de erro da Meta, inclusive HTTP 429, é classificado individualmente com a fundamentação documental registrada. Limite de taxa leva a um controle preventivo no escopo afetado, para as mensagens ainda não submetidas esperarem em vez de virarem incertas. Mensagem não submetida não se confunde com envio incerto.
49. Resposta desatualizada (2026-12-02, Q5 da M2): nova mensagem relevante do cliente cancela as respostas automáticas ainda não submetidas da mesma conversa; a nova resposta considera todas as mensagens elegíveis, inclusive as que originaram as canceladas. Requisição já submetida à Meta não é tratada como cancelável.
50. Evento de cliente que não entra na conversa (2026-12-02, Q6 da M2): metadados registrados e sinalizados no painel da empresa só quando a associação à empresa está comprovada; associação desconhecida ou ambígua fica restrita à plataforma. Sem dados pessoais, conteúdo protegido ou dados de outras empresas.
51. Eventos da conta do WhatsApp (2026-12-02, Q7 da M2): o administrador da empresa vê os eventos operacionais da própria WABA e dos próprios números; informações internas da plataforma, credenciais e dados de outras empresas continuam restritos.
52. Visto compartilhado (2026-12-02, Q8 da M2): o "visto" vale para todos, com registro de quem marcou e quando; só quem pode ver o conteúdo marca; nova mensagem sinalizada restabelece a pendência; marcar como visto não assume, não resolve nem encerra o atendimento.
53. Atendente e conversas sinalizadas (2026-12-02, Q9 da M2): o atendente vê as sinalizadas atribuídas a ele e o resumo das não atribuídas (telefone parcialmente oculto); as atribuídas a outros continuam fora. Não assume conversa sinalizada fora da fila enquanto o número estiver inativo, e a reativação não as coloca na fila.
54. Número inativo no envio (2026-12-03, G-I2 da M2): resposta automática que encontra o número inativo na etapa de envio é cancelada, registrada e sinalizada no painel, sem transferência automática para a supervisão, quer o trabalhador a processe durante a pausa, quer depois da reativação. Continuam encaminhando a um humano: envio incerto, falha efetiva de entrega e as demais hipóteses legítimas já previstas.
55. Delegação do laboratório (2026-12-03, Q-F5-0 da F5): a ferramenta local do laboratório (`ferramentas/laboratorio`) pode, sem confirmação a cada execução, conectar contas fictícias, registrar credenciais fictícias, autorizar e habilitar números fictícios, ligar o envio geral só no servidor do laboratório, criar, recriar e preparar o banco exclusivo do laboratório e preparar os dados das simulações. Vale só com todas as condições comprovadas antes de **cada** operação sensível (inclusive antes de recriar o banco), não só na subida: ambiente `Laboratorio`; banco `seceletesc_lab`; banco marcado como do laboratório; instância e conexão registradas como autorizadas para o laboratório; números e contas com prefixo `lab-`; credenciais fictícias; transporte sem rede; servidor só na máquina local; segredos e configuração exclusivos do laboratório. O nome do banco, sozinho, não autoriza nada; condição ausente, inconsistente ou não comprovável bloqueia a operação; parâmetros da interface não substituem as verificações. Sem exceção genérica para comandos destrutivos ou ativação de envio; fora do laboratório, nada muda. Registro em `docs/governanca-orquestracao.md`, seção 4 (D-LAB-1).
56. Conhecimento de semente do laboratório (2026-12-03, Q-F5-2 da F5): criado pela API existente, com sugestão, revisão e aprovação por usuários fictícios identificados como semente, só na preparação do laboratório. Não autoriza aprovação automática em ambiente real. A semente é identificada e rastreável; as permissões valem; nada do tráfego simulado vira conhecimento aprovado; nada do laboratório vai para produção.
57. Perspectiva do cliente no laboratório (2026-12-03, F5): a identidade das janelas de cliente simulado não dá acesso a funções internas da empresa. A separação entre a perspectiva do cliente e a operacional vale nas APIs e nos eventos em tempo real. O laboratório registra e demonstra quais violações do motor são bloqueadas de forma determinística, quais são encaminhadas a um humano e quais dependem de avaliação humana ou de evolução futura, sem presumir que todo erro semântico é detectável.
58. Apelido do cliente (2026-12-08, QA-01 da F5): o contato pode ter um apelido editável ("Cliente" no painel), que não altera a identidade técnica, o telefone, a empresa nem o vínculo com as conversas. O apelido é **por contato da empresa** e vale em todos os números dela. Regras:
    - só quem pode ver a conversa o vê, e ele some onde o telefone aparece parcialmente oculto;
    - o atendente define o apelido só em conversa atribuída a ele e não sobrescreve o de outra pessoa; supervisor e administrador podem;
    - o histórico é preservado;
    - nunca vai ao motor de IA nem às mensagens ao cliente;
    - não pode conter dado protegido nem telefone;
    - a retenção segue a pendência de LGPD.
59. Escopo por número de atendimento (2026-12-08, D-QA-1): conhecimento válido só para um número da empresa (todos os clientes de um "ID controle") é escopo novo. Será planejado com o QA-03, com precedência explícita e teste de não ampliação. Até lá existem só empresa, cliente no número e atendimento.

60. Minha empresa (2026-12-09, D-QA-2 do QA-01A): o operador da plataforma cria a empresa; o administrador da empresa completa e edita o perfil. Obrigatórios: nome fantasia e fuso horário; razão social, CNPJ, segmento, descrição, contato e logotipo (PNG ou JPEG) são complementares. A configuração inicial é por empresa. A identidade técnica não muda com o nome. Nenhum dado do perfil vai à IA sem passar pela aprovação como conhecimento.
61. Números de atendimento (2026-12-09, D-QA-3 do QA-01B): conexão, verificação, autorização e ativação continuam só do operador da plataforma; no laboratório, só a ferramenta da D-LAB-1, sem ampliar a delegação. O painel mostra cada etapa separadamente; o administrador da empresa edita só o apelido e a finalidade dos próprios números. A verificação real depende da evidência da Meta (M3), nunca de confirmação na tela.
62. Escopos unificados na tela (2026-12-09, D-QA-4 do QA-02A): como a conversa é única por empresa, cliente e ID controle, "esta conversa" e "cliente no ID controle" saem da tela como uma opção só. Níveis permanentes: global, por ID controle (decisão 59, com o QA-03) e por cliente no ID controle. A orientação interna nasce como cliente no ID controle. O valor `Atendimento` continua no banco, sem migração nem exclusão, e os itens existentes continuam válidos.
63. Precedência do conhecimento (2026-12-09, D-QA-5 do QA-02A): por assunto, o nível mais específico elegível prevalece (cliente no ID controle, depois ID controle, depois global). O geral superado não vai à IA, e o backend bloqueia a resposta que citar fonte superada (vai à supervisão, sem regenerar). O conhecimento específico nunca libera assunto, classificação ou compromisso que a política não libere.
64. Conhecimento superado (2026-12-10, complemento da decisão 63): um item geral só deixa de ir à IA quando quem aprova o item específico declara que ele o substitui. A declaração fica gravada com autor e data. O que não foi declarado continua como complementar, e nada é inferido do título. A substituição vale só onde o específico é elegível. O validador recusa a fonte superada. Na tela, a abrangência é escolhida por "A quem se aplica este conhecimento?", com os campos junto à opção, seletores com busca alimentados pelos cadastros e uma frase-resumo antes de gravar. A opção "Um número da empresa" só aparece quando o escopo existir (QA-03).
65. Tipos de resposta (2026-12-10, MVP conversacional): a IA declara se a resposta é social, informativa, de esclarecimento ou de encaminhamento, e o backend valida conforme o tipo. Regras:
    - **Social** (saudação, agradecimento) não exige fonte, mas não pode afirmar nada sobre a empresa, nem trazer número, prazo, compromisso ou link.
    - **Informativa** exige fonte aprovada do assunto autônomo e pode reformular o conteúdo.
    - **Esclarecimento** só pergunta. São no máximo 2 seguidas por pedido; depois, a conversa é transferida. Nunca pede dado protegido.
    - **Encaminhamento:** ver decisão 66.
    - Social e esclarecimento vêm ligados por padrão, e a política da empresa pode desligá-los.
    - Detalhe em `operacao-chatbot.md`, seção 3.
66. Aviso de encaminhamento (2026-12-10): ao transferir, o cliente recebe só o aviso aprovado na política. A IA não escreve texto livre de encaminhamento.
67. Primeiro motor real (2026-12-10): Ollama local e portátil, com programa e modelos em `.local/ia` (fora do Git, sem instalação no Windows), escutando só em 127.0.0.1 e iniciado pela ferramenta do laboratório.
    - Modelos baixados para comparação: `deepseek-r1:8b` e `qwen3:8b`. A escolha é feita pelos resultados no mesmo roteiro.
    - Nenhuma API comercial nem serviço pago, nem como alternativa automática.
    - O motor determinístico continua para testes e simulação de falhas, nunca como substituto silencioso: motor real indisponível é falha técnica registrada e vai para a supervisão.
    - O raciocínio interno do modelo não é pedido nem guardado.
68. Dados no esclarecimento (2026-12-10): além de perguntar sobre o pedido, a IA pode pedir nome ou número de processo ou protocolo. Nunca pede documento de identificação, dado financeiro, e-mail, endereço, CEP, telefone, senha ou informação de saúde. Assunto que exige humano é encaminhado, não esclarecido.
69. Conclusão pela data (2026-12-10): a IA pode relacionar o conhecimento aprovado com a data e o dia da semana informados pelo backend ("amanhã, sábado, das 8h às 12h"). Feriados e exceções são cadastrados pela empresa como conhecimento temporário aprovado. O validador aceita só os números de data que o backend informou e os que constam na fonte.
70. Comunicação da secretária (2026-12-14, CF-3 do backlog de melhorias): a empresa poderá configurar a identidade de comunicação da secretária virtual numa área do painel chamada inicialmente "Comunicação", a ser desenhada no planejamento global de UX (MEL-007, MEL-024). Itens a avaliar no desenho:
    - tom formal, natural ou informal;
    - objetividade ou nível de detalhe;
    - uso de emojis;
    - forma de tratamento dos clientes;
    - estilo de saudação;
    - orientações linguísticas complementares;
    - prévia ou simulação.

    Os parâmetros não dependem do provedor nem do modelo de IA. A configuração de comunicação não altera:
    - políticas;
    - limites de autonomia;
    - conhecimento aprovado;
    - restrições comerciais;
    - proteção de dados;
    - regras de encaminhamento;
    - permissões.

    O aviso de encaminhamento continua sendo só o texto aprovado (decisão 66). Esta decisão não autoriza ainda a implementação nem altera as regras em `docs/business-rules/`.
71. "Dupla aprovação" (2026-12-14, CF-4): não significa aprovação por duas pessoas distintas, e nenhuma exigência geral de dois aprovadores é criada. O produto continua viável para empresa com um único administrador. Os mecanismos existentes continuam todos, sem remoção:
    - permissões por papel, com o administrador exclusivo para NEG, EXC, RES, CLI e política;
    - confirmação explícita de ações sensíveis;
    - validação do backend;
    - aprovação humana de conhecimento e política;
    - auditoria.

    Nenhuma decisão anterior exige duas pessoas distintas, conforme a investigação registrada no backlog, CF-4.
72. Preservação das solicitações (2026-12-14, MEL-068): o repositório é público. Ficam fora dele, e também da memória do Ruflo:
    - transcrições de conversas;
    - mensagens originais privadas;
    - históricos pessoais;
    - arquivo paralelo de conversas.

    O backlog guarda, de forma sanitizada:
    - o resumo fiel de cada solicitação;
    - os requisitos;
    - as decisões relacionadas;
    - os critérios de aceitação;
    - a data e a referência da origem;
    - o histórico;
    - as dependências;
    - as evidências.

    A deduplicação não elimina requisitos relevantes.
73. Leitura das políticas (2026-12-14, MEL-010): todos os papéis autorizados da própria empresa podem consultar a política vigente, para conhecer os limites da secretária e do atendimento humano. Editar e publicar continuam só do administrador. A leitura não amplia o acesso a dados protegidos, conhecimento de clientes, credenciais, configurações internas da plataforma, outras empresas ou dados restritos. A política vigente continua separada das versões em elaboração e da auditoria.
74. Nome da secretária (2026-12-14, U1, resolve o CF-7): a empresa poderá configurar um nome próprio para a secretária virtual. Nome próprio com identificação transparente não é falsa identidade humana (invariante 13), por exemplo "Olá! Sou a Clara, assistente virtual da Clínica Aurora. Como posso ajudar?". Regras:
    - a identificação como assistente virtual acontece nos momentos apropriados (apresentação e quando perguntado), sem repetir em toda mensagem;
    - nunca simula pessoa real nem induz o cliente a pensar que fala com um atendente humano;
    - o backend valida: só o nome configurado é aceito, e só com a declaração de assistente virtual onde ela for exigida. Hoje o validador bloqueia a apresentação com nome próprio em todos os tipos gerados pela IA, inclusive a informativa (`ApresentacaoComNome`, corrigido em 2026-12-15: MEL-007, REG-034), e as autodeclarações como "meu nome é" ou "me chamo" (`AutodeclaracaoHumana`). Isso só muda quando a funcionalidade for implementada;
    - continuam as restrições de identidade, comunicação, autonomia e validação.

    Não implementado nesta etapa (MEL-007).
75. Usuários e papéis (2026-12-14, U2): gestão futura de usuários, com:
    - cadastro e vínculo à empresa;
    - papéis e permissões conforme as regras existentes;
    - ativação, desativação e revogação de acesso;
    - auditoria das alterações.

    Fica ligada à autenticação de produção (MEL-046). Nada de autenticação paralela nem antecipação antes dessa dependência (MEL-069).
76. Prioridade por assunto (2026-12-14, U4, MEL-016): o administrador configura a prioridade por assunto. Regras:
    - a prioridade organiza só a supervisão humana, sem mudar a distribuição justa do processamento entre empresas nem a ordem das mensagens dentro da conversa;
    - classificação sugerida pela IA não dá prioridade sem validação pelas regras autorizadas;
    - o envelhecimento da espera impede que atendimentos comuns sejam ultrapassados indefinidamente;
    - o instante original da primeira mensagem pendente é preservado.

    O planejamento apresenta a estratégia (prioridade, espera, limites e desempate). Não implementado nesta etapa.
77. Avaliação humana das respostas (2026-12-14, U5, MEL-045). A avaliação registra:
    - positivo ou negativo, com motivo categorizado e observação quando necessária;
    - a resposta avaliada;
    - o modelo e o provedor;
    - o avaliador e a data.

    Categorias a avaliar: resposta incorreta, informação inventada, conhecimento inadequado, falha de interpretação, falha de contexto, comunicação inadequada, encaminhamento indevido, violação de política, resposta adequada.

    Limites:
    - não altera automaticamente conhecimento, política, configuração nem modelo;
    - não vira treinamento automático;
    - não duplica o conteúdo das conversas;
    - a implementação depende da retenção, das permissões, da proteção de dados e da LGPD (MEL-047).
78. Ferramentas do laboratório (2026-12-14, U6): Simulador, Disparador e as configurações específicas ficam numa área exclusiva do ambiente de laboratório. A disponibilidade é controlada pelo backend, não só escondida na interface, e as ferramentas não existem no ambiente comercial (MEL-070).
79. Desenho global de UX/UI (2026-12-14, MEL-024): aprovado conceitualmente, como base do planejamento, sem autorizar implementação definitiva. Grupos do menu: Operação, Secretária virtual, Acompanhamento, Empresa e Laboratório (quando aplicável), com Políticas, Assuntos, Conhecimento e Comunicação separados. Antes das ondas seguintes, o desenho evolui para protótipos visuais e, quando convier, navegáveis. Os protótipos ficam isolados: não alteram o laboratório nem criam estados ou regras paralelos. Condições:
    - a tela de Supervisão só sai depois de mapeadas todas as funções e demonstrada a equivalência no novo fluxo;
    - uma única fonte de verdade por regra, também na migração dos assuntos para o catálogo;
    - cada configuração explica, em linguagem comum, o que controla e quais limites superiores prevalecem;
    - a prévia ilustrativa da Comunicação se distingue de um teste executado pelo modelo real;
    - nenhuma configuração de Comunicação amplia a autonomia;
    - métricas comparáveis entre provedores e modelos, e métrica inexistente nunca aparece como zero.
80. Validade ampliada não reabre conhecimento (2026-12-16, retorno do QA Lote 01): conhecimento que deixou de ser utilizável por expiração, ou por passar do prazo máximo da política, não volta automaticamente a uso quando o prazo máximo é ampliado ou removido. Volta só com reavaliação e aprovação humana, com auditoria. A correção está no backlog (MEL-075); até ela entrar, o comportamento atual (volta automática) continua e a tela o descreve.
81. Lote 05 (2026-12-17, consulta do QA Lote 05):
    - a) Orientações de resposta vinculadas a um conhecimento são aprovadas e revogadas por quem pode aprovar aquele conhecimento: supervisor para PUB, INT e TMP; administrador para NEG, EXC, RES e CLI. O atendente só sugere. A orientação herda o escopo e as classificações do conhecimento, tem validade menor ou igual à dele e nunca vale além dele. Vai à IA como instrução, nunca como fato, e não altera autonomia, política, dados protegidos, permissões comerciais nem a aprovação de conhecimento.
    - b) O agrupamento de solicitações e assuntos passa a ser só algorítmico (dicionário versionado e regras), igual com ou sem o Ollama; o Ollama fica desligado nessa função. Os grupos gravados pelo modelo no lote 04 ficam no banco, sem exclusão e sem uso na tela.
    - c) Supervisor e administrador confirmam equivalências, associam e separam itens no agrupamento. Isso vale só na própria empresa e só muda a apresentação: nada é mesclado, renomeado ou alterado.
82. Dados de homologação do laboratório (instrução permanente do Victor nos pedidos de QA desde 2026-12-08, reiterada nos lotes 01 a 05 e no pedido de continuidade de 2026-12-17): durante o QA, os dados do laboratório são preservados. `preparar` (aplica migrações sem apagar) continua delegado pela D-LAB-1; `recriar` só com autorização explícita do Victor para cada caso. Na lista de operações que pedem autorização, também valem, por instruções igualmente repetidas: serviço pago (decisão 67), force push, reescrita de histórico e exclusão de branches. Ampliada em 2026-12-21 (P-DIV): a recriação exige autorização explícita a cada vez, em qualquer momento e independentemente de delegações anteriores; o portão (`autorizacao.cjs`) pede confirmação para ela. Na mesma data, o desenvolvimento empilhado sobre branches sem merge foi permitido, com dependências declaradas, governança, testes e revisão; o merge continua só com autorização (`governanca-orquestracao.md`, seção 3).

## Etapa atual

Preparação. Antes de implementar funcionalidades, apresentar ao Victor um **plano técnico consolidado**. O que precisa de confirmação está em `docs/desenvolvimento/qualidade.md`, seção 2.

## Decisões pendentes (funcionais)

Não presumir. Decisões puramente técnicas (estrutura da solução, estratégia de isolamento, integrações, testes) cabem à equipe de desenvolvimento e entram no plano técnico.

- Critérios concretos de "informação suficiente", pertinência e proporcionalidade.
- Quais fontes, além do conhecimento aprovado, são autorizadas (ex.: sistemas da empresa).
- Escopo de atendimento autorizado inicial (assuntos da primeira empresa).
- Política de retenção, auditoria e LGPD. (Inclui o histórico append-only do apelido do cliente, decisão 58.)
- Autenticação e usuários da API e do painel de supervisão. (Em desenvolvimento: chave de API por usuário, com papel, criada por linha de comando. Produção: a definir.) O login do operador da plataforma já está decidido como obrigatório antes de número real (decisão 38); falta definir o mecanismo.
- Retomada após liberação: a IA responde mensagens recebidas durante o controle humano? (Padrão no plano: não.)
- Endereço particular sem CEP (ex.: "Rua X, 100") não é detectado como dado protegido: entra como texto. Ampliar o detector para endereços? (limite registrado na F4.5)
- Mensagem que chega depois da liberação com horário anterior a ela: hoje é registrada e a IA não a trata (não pertence ao período da IA), sem acionar ninguém. Acionar a supervisão nesse caso? (F4.5)
- Mensagens que não são texto (mídia, áudio, edição): a IA trata? (Padrão no plano: vão para supervisão. Reações: decididas, só registro.)
- Cliente identificado pelo telefone: como tratar número compartilhado ou reciclado?
- Categorias de dados protegidos (criptografados e ocultos da IA). Padrão técnico inicial: CPF, CNPJ, RG, cartão de pagamento, e-mail, CEP/endereço. O Victor pode ampliar.
- Quem pode ver dados protegidos no painel.
- Finalidade para dados de identificação (CPF etc.): qual fluxo definirá finalidade, autorização, acesso e retenção? Até lá, bloqueados (decisão 26).
