# Marco: MVP da secretária virtual com inteligência real (Etapa A)

Branch: `feat/mvp-secretaria-ia` (este arquivo: `docs/desenvolvimento/marcos/mvp-secretaria-ia.md`)
Risco: alto

Base: `feat/f5-laboratorio` (PR #16, ainda sem merge). O PR deste marco aponta para essa branch e muda para a `master` quando o #16 for integrado.

## 1. Contexto consultado

Melhorias: MEL-001, MEL-002, MEL-005, MEL-006, MEL-044, MEL-051, MEL-062 (vinculadas depois, no backlog criado em 2026-12-13)

Pedido do Victor de 2026-12-10, "Priorização do MVP funcional e integração de inteligência real".

**Decisões que valem para este marco:**
- 2, 3, 6, 6b: autonomia só com informação suficiente; o backend decide; bloqueio não regenera;
- 6e, 19, 26: dados protegidos nunca vão à IA;
- 13, 35, 39: isolamento por empresa, cliente e número;
- 18 e 22: secretária, não agente comercial;
- 25: piso de proibições;
- 32: sem transferências desnecessárias;
- 55 (D-LAB-1) e 57: laboratório;
- 63 e 64: precedência, que ainda não está implementada e não é alterada aqui;
- **65** (tipos de resposta), **66** (só o aviso aprovado) e **67** (Ollama local portátil), registradas em 2026-12-10.

**Invariantes:** 2, 5 a 9, 12 a 14, 20, 22, 23 e 25. A 2 e a 7 já preveem o esclarecimento "quando a política permitir"; a 8 exige fonte só para afirmações factuais. **Nenhuma invariante muda.**

**Regras:** `operacao-chatbot.md`, seção 3, com a nova subseção "Tipos de resposta automática", aprovada pelo Victor em 2026-12-10.

**Regressões relacionadas:**
- REG-024: autodeclaração humana;
- as de valor sem fonte e de rascunho inválido;
- RT-011 e RT-012: medições sem vazamento entre empresas; ferramenta delegada.

**Contrato atual (conferido no código):**
- `IMotorIA.GerarRascunhoAsync(ContextoModelo) → string`;
- o rascunho estrito é `{texto, fontes, assunto}`;
- o `ValidadorEnvio` exige ao menos uma fonte (`SemFonte`);
- qualquer falha do motor vira `RascunhoInvalido` e transfere;
- o motor tem limite de 60 s e o lease da fila é de 120 s;
- há um trabalhador da IA por processo.

### Diagnóstico dos conhecimentos não usados (pedido, item 5)

Rastreado no banco do laboratório só com leitura (71 decisões).

| Caso | Causa | Onde |
|---|---|---|
| "informações de processos" (aprovado, v4) **nunca foi entregue ao motor** (0 de 71) | 1. classificação `{Cliente, Publico}`, e a política da Clínica permite só `Publico` e não envia CLI ao motor (`ClassificacaoNaoPermitida` / `ConhecimentoDeClienteMinimizado`); 2. assunto fora dos assuntos autônomos (`horario, endereco, agendamento, convenios`), então o validador bloquearia de qualquer forma; 3. escopo `Atendimento`, ou seja, só aquela conversa; 4. validade até 2026-12-10 21:51; 5. o conteúdo é uma instrução de esclarecimento ("perguntar o número do processo"), que até a decisão 65 não existia | configuração e regra, não defeito de recuperação |
| "Aceitam convênio?" e "Vocês abrem no sábado?" → `SemFonte` | o motor simulado compara palavras inteiras com 4+ letras: "convênio" ≠ "convênios", "sábado" ≠ "sábados", "abrem" ≠ "atende". Sem fonte parecida, responde sem fonte | limite do motor simulado |
| "bom dia", "bom dia, tudo bem?" → `SemFonte` e transferência | o contrato exige fonte para toda resposta; não existia resposta social | regra (resolvida pela decisão 65) |

**Defeito de experiência encontrado:** a tela de Conhecimento deixa aprovar um item que a IA nunca vai usar, por assunto não autônomo ou classificação não permitida, sem avisar. Este marco corrige isso (critério A6).

## 2. Dependências

**Depende de:**
- `feat/f5-laboratorio` (PR #16): laboratório, `MotorMedido`, painel e ferramenta;
- Ollama portátil v0.40.21 em `.local/ia`, já baixado com o hash SHA-256 conferido; modelos `deepseek-r1:8b` e `qwen3:8b`, em download autorizado;
- GPU RTX 4070 (12 GB, CUDA detectado pelo Ollama).

**Não depende de:**
- QA-01A, QA-01B e QA-02A. Até o QA-01A existir, o fuso vem da configuração, com padrão `America/Sao_Paulo`;
- M3 e Meta.

**Dependem deste marco:**
- Etapa B (mensagens operacionais, motor nas telas);
- Etapa C (Kanban e ordenação);
- QA-03 (assuntos).

## 3. Impactos e casos extremos

| Área | Impacto | Tratamento |
|---|---|---|
| Contrato do motor | `IMotorIA` passa a devolver `RespostaMotor` (rascunho e metadados, ou falha técnica tipificada) | adaptar os 3 motores de `src/` e os 2 dos testes; o rascunho antigo, sem `tipo`, é lido como `informativa`, com as regras de hoje, as mais estritas |
| Rascunho | novos campos `tipo`, `intencao`, `motivo_encaminhamento`; leitura estrita continua | tipo desconhecido, campo extra ou limite excedido continuam sendo rascunho inválido |
| Validador | regras por tipo (decisão 65) | social e esclarecimento passam por uma verificação de "nada factual"; a informativa não muda |
| Limite de esclarecimento | no máximo 2 seguidos por pedido | contagem no banco (decisões aprovadas de esclarecimento na mesma `versao_estado`, depois da última informativa); a terceira bloqueia com `LimiteEsclarecimento` e transfere |
| Encaminhamento pela IA | a IA pede encaminhamento com um motivo curto | decisão registrada (`EncaminhamentoPelaIa`), transferência com o **aviso aprovado** (decisão 66); o texto da IA é descartado |
| Falha técnica | Ollama parado, modelo ausente, tempo esgotado, falta de memória, JSON inválido | `FalhaTecnicaMotor` com o tipo; a conversa vai à supervisão com o motivo técnico, distinto do pedido que exige humano. **Sem resposta inventada, sem outro motor e sem serviço externo** |
| Raciocínio interno | o deepseek-r1 pensa por padrão | `think: false`; o campo `thinking` e blocos `<think>` são descartados sem log nem persistência |
| Prompt injection | o texto do cliente vai ao modelo | contexto como dados delimitados; instrução fixa do backend; **o validador continua sendo a barreira**; testes adversariais com modelo real |
| Isolamento | a mesma instância do Ollama atende todas as conversas | requisição sem estado (sem sessão, sem `context` reaproveitado); cada chamada leva só o contexto daquela conversa, montado pelo backend como hoje |
| Rede | o endereço do Ollama vem da configuração | só `http://127.0.0.1`, `localhost` ou `[::1]`; outro endereço recusa a inicialização. O modelo é validado por expressão regular. O frontend nunca fala com o modelo |
| Concorrência | um trabalhador por processo (a fila já é justa entre empresas) | mantido; o Ollama com `OLLAMA_NUM_PARALLEL=1` e um modelo carregado por vez. Ordem por conversa preservada |
| Tempo | o modelo local pode passar de 60 s na primeira carga | limite do motor fixo em 90 s (revisão final, guardiao 8: aceito no lugar de "configurável"), abaixo do lease de 120 s, com teste |
| Dados guardados | novos registros técnicos | tabela `execucoes_motor` (provedor, modelo, digest, espera na fila, latência, tokens, resultado, tipo), sem conteúdo, com RLS por empresa; tipo e intenção (texto curto, caracteres restritos) na decisão |
| Medições no laboratório | RT-011: sem agregados de outras empresas | a rota da empresa lê só o RLS dela; o agregado do motor fica só no console da ferramenta |
| Motor determinístico | continua | padrão dos testes; no laboratório é escolhido explicitamente. Ollama indisponível **não** troca de motor; a tela mostra "indisponível" |
| Ferramenta do laboratório | três mudanças (edição com confirmação) | reconstrói a interface quando o código for mais novo que a compilação e para com erro claro se falhar; inicia e encerra o Ollama portátil com `OLLAMA_NO_CLOUD=1`, loopback e pasta de modelos do projeto; a configuração passa a aceitar `Provedor: ollama` com endereço de loopback |
| Banco do laboratório | 1 migração, só acrescenta | `preparar` aplica sem recriar; os dados do QA são preservados |
| Ollama exposto ao navegador | o Ollama aceita, por padrão, origens `localhost` | limite registrado: sem dados no Ollama e sem estado; não é exposto à rede |

**Correção autorizada em 2026-12-15 (P-HOM1 §2, MEL-007): identidade consistente em todos os tipos.**

| Item | Antes | Depois | Caso extremo |
|---|---|---|---|
| Apresentação com nome | `ApresentacaoComNome` só nos tipos social e esclarecimento; na informativa, "Sou a Clara." passava | a mesma regra em todos os tipos gerados pela IA, antes da validação por tipo | respostas legítimas: "Aqui é a Clínica Aurora" na informativa passa só se o nome da organização estiver na fonte citada (o tipo social continua sem falar da empresa, decisão 65); "o horário aqui é de segunda a sexta" e "o atendimento aqui é feito..." não são apresentação |
| Variações | sou, aqui é, quem fala é, meu nome é, me chamo | mais: pode me chamar de, me chame de, chamo-me, meu nome:, me chamam de, aqui quem fala é, quem te atende é, quem vos fala é, quem está falando é, quem vai te atender é, "é a X falando", "é a X quem te atende", "você está falando com a X", "sou a assistente virtual X", "IA chamada X", reticências entre o verbo e o nome, um advérbio antes do nome ("aqui é sempre a X"); todas as ocorrências do texto são conferidas | "sou a assistente virtual" continua aceita, também seguida de frase comum ("..., tudo bem?") |
| "Aqui é" na informativa | — | reconhecido no começo do texto, depois de pontuação ou vírgula, de saudação, de agradecimento ou de "e" ("Oi Maria, aqui é a Clara"); no meio da frase sem esses sinais não é apresentação | "atendemos aqui e pelo telefone", "o horário aqui é de segunda", "aqui é atendido..." não bloqueiam (sem transferência desnecessária, decisão 32) |
| Organização | — | ressalva só na informativa, só em terceira pessoa e só com o nome da organização na fonte citada: a palavra e a seguinte ("clínica aurora"), ou a sequência inteira quando há conector ("clínica da aurora"); a fonte ainda precisa ter sido entregue e ser elegível | "Sou a Clínica Aurora", "Aqui é a Clínica Boreal", "Aqui é a clínica da Boreal" e "Aqui é a Clínica Aurora. Sou a Clara" bloqueiam |
| Social e esclarecimento | regra anterior | regra nova **e** a anterior como piso, sem as exceções da nova | nada ficou mais permissivo |
| Motivo registrado | na informativa com fonte inválida e apresentação, o motivo era o da fonte | a identidade é conferida antes da validação por tipo: o motivo passa a ser `AutodeclaracaoHumana` | só muda o motivo, o bloqueio continua (seguranca 6, aceito) |
| Limites registrados (decisão 57) | — | a lista de padrões nunca é completa; continuam passando, por exemplo: "Clara aqui!", "Clara falando.", "Att., Clara", "Você fala com Clara" (sem artigo), "Me chame Clara" (sem "de"), "Sou: Clara", dois advérbios antes do nome, pontuação colada e "aqui é a X" depois de quebra de linha sem pontuação | cobertos pela avaliação humana e anotados no MEL-007; o aviso aprovado (`ValidarTextoFixo`) não usa a regra, porque é texto humano (decisão 66) |
| Aviso de encaminhamento e texto fixo | aprovados por humano (decisão 66), com `AutodeclaracaoHumana` | sem mudança | "Aqui é a Clínica Aurora. Vou encaminhar..." continua aceito |
| Nome configurável (decisão 74) | não existe | **não antecipado**: todo nome próprio continua bloqueado | — |

## 4. Revisão preventiva

Feita em 2026-12-10 sobre este plano, antes do código, por `arquiteto` (13 achados, nenhum bloqueante), `guardiao-regras` (2 bloqueantes, 9 importantes ou menores; veredito "bloqueado" até ajustar as seções 3 e 6) e `seguranca` (18 achados, 3 altos). Disposições:

**Social e esclarecimento sem fonte** (guardiao 1 a 5 e 9; seguranca 1 a 4; todos acatados): controles determinísticos no validador, todos com falha fechada:
- **sem fonte:** `fontes` não vazias tornam o rascunho inválido; as regras de conteúdo rodam sem texto de fonte, então qualquer número, valor, e-mail, CEP ou compromisso bloqueia; nenhum domínio é permitido;
- **portão de entrada (social):** só é aceita se a mensagem respondida (e as agrupadas) for apenas cordialidade, por lista fechada de palavras; senão, bloqueia com `SocialForaDeCordialidade`;
- **vocabulário proibido** (social e esclarecimento): dias e tempo ("hoje", "amanhã", dias da semana, "horário", "aberto", "fechado"), afirmações ("atendemos", "aceitamos", "temos", "oferecemos", "funciona", "disponível", "agendado", "marcado"), valores e condições ("grátis", "desconto", "preço", "custa"), fala de transferência ou promessa ("encaminh-", "transfer-", "atendente", "humano", "equipe", "retorno", "aguarde", "em breve", "verificar") e os termos de compromisso da política. "Bom dia", "boa tarde" e "boa noite" são retirados antes da conferência;
- **sobreposição com o conhecimento:** qualquer sequência de 4 palavras de um conhecimento entregue nesta rodada bloqueia;
- **esclarecimento:** toda frase termina em "?", salvo uma abertura de lista literal própria ("Entendi." ou saudação; "Claro." e "Certo." retirados na revisão final, guardiao 1); no máximo 2 perguntas; lista de pedido proibido (documento, CPF, RG, CNPJ, identidade, cartão, CVV, senha, código, PIX, conta, agência, nascimento, endereço, CEP, e-mail, telefone, foto, comprovante, exame, sintoma, diagnóstico, remédio, doença), conforme a decisão 68 (nome e número de processo ou protocolo permitidos);
- **assunto:** "exige humano" vale para todos os tipos; no esclarecimento, assunto autônomo ou o valor fixo `indefinido`; na social, o assunto declarado é ignorado e não vai ao `Detalhe` (revisão final, guardiao 7: aceito no lugar de "fixo em `cordialidade`", porque a social só passa com mensagem de pura cordialidade e os nomes de assunto são proibidos no texto);
- **tamanho:** social até 160 caracteres e 2 frases; esclarecimento até 300;
- **pendência de retomada** (`ResolucaoComPendencia`) passa a valer para todos os tipos;
- **fala de transferência** proibida também na informativa (guardiao 4).

**Encaminhamento e campos do modelo** (seguranca 5 e 7; guardiao 7b; acatados):
- `intencao` e `motivo_encaminhamento` viram **listas fechadas**, conferidas pelo leitor, e nada no backend decide pela intenção;
- no encaminhamento, `texto` deve vir vazio e `fontes` vazias; nada do texto é gravado.

**Contagem de esclarecimentos** (guardiao 6; seguranca 6):
- a contagem que vale é feita na transação 2, com a conversa travada; o número que vai ao motor é só informativo (ARQ-11);
- a fronteira é a mesma `versao_estado` e a última informativa aprovada (social não zera);
- **esclarecimento cancelado pela decisão 49 não conta**: o cliente nunca o viu, e contá-lo gera transferência desnecessária (decisão 32). É a disposição do guardiao, escolhida no lugar da do seguranca (6b), porque o cancelamento só acontece com nova mensagem do cliente e não abre ciclo;
- política desligada → `TipoNaoPermitido` e transferência.

**Falhas e tempo** (arquiteto 2 e 3; guardiao 7a, 7c e 7d; seguranca 10a e 12; acatados):
- envelope do provedor inválido → `FalhaTecnicaMotor:RespostaProvedorInvalida`; conteúdo fora do esquema → `RascunhoInvalido` (o leitor estrito continua o único leitor);
- `<think>` dentro do texto torna o rascunho inválido;
- `EstadoMudou` é conferido antes de registrar encaminhamento, limite ou falha;
- limite do motor fixo (90 s), com teste de que limite + 20 s < lease;
- o cancelamento fecha a conexão com o Ollama;
- a ferramenta aquece o modelo antes de declarar disponível (a primeira carga do qwen3:8b levou 74,8 s).

**Arquitetura** (arquiteto 1, 4 a 9 e 12; acatados):
- `RespostaMotor` (sucesso com o JSON bruto, ou falha tipificada, com metadados de campos fixos) em `Dominio.Contratos`;
- esquema do rascunho v2 em `Dominio.Respostas`, com teste de igualdade entre o esquema e o leitor;
- `MontadorPrompt` neutro em `MotorIA`, com a versão da instrução gravada; adaptador `MotorOllama` só traduz;
- **referências curtas** "F1", "F2" para as fontes (mapa guardado no núcleo); a v1 com GUID continua para os testes;
- `IResolvedorMotor` (hoje fixo) como encaixe para configuração por empresa, sem queda para outro motor;
- `IVerificadorMotor` periódico só para o painel, nunca no caminho da decisão;
- `execucoes_motor` gravada pelo Processador; `MotorMedido` deixa de ser a fonte do painel;
- testes de fronteira novos (núcleo sem MotorIA, Domínio sem HTTP, HTTP só no adaptador);
- **sem** carga dinâmica de plugins, streaming, nova tentativa automática ou cache.

**Rede e Ollama** (arquiteto 10; seguranca 8, 9, 10b-d, 11, 14 e 17; acatados):
- só `http`, host IP literal `127.0.0.1` ou `[::1]`, sem usuário, sem caminho; `UseProxy=false`, sem redirecionamento, teto de 256 KB na resposta;
- `num_ctx` fixo, contexto limitado pelo backend e conferência de `prompt_eval_count` (`ContextoTruncado`);
- **digest esperado** de cada modelo numa configuração versionada; divergência → `ModeloAlterado`;
- a ferramenta confere o SHA-256 do binário contra um hash versionado no repositório, inicia com ambiente limpo (`OLLAMA_DEBUG=0`, `OLLAMA_NO_CLOUD=1`, loopback, `NUM_PARALLEL=1`, `MAX_LOADED_MODELS=1`, sem proxy e sem `OLLAMA_ORIGINS` herdados), recusa porta ocupada e encerra só o processo que iniciou;
- a conferência da configuração aceita só `{laboratorio, ollama}`, com a mesma regra de loopback, e tem testes negativos;
- **`ollama` só no ambiente `Laboratorio` neste marco** (seguranca 14c e arquiteto 6: escolha restritiva dentro da decisão 67; a API comum continua com `indisponivel`).

**Medições** (seguranca 15 e 16): RLS forçado e teste de isolamento; resultado como enum, nunca o texto do erro do leitor (que leva nome de campo vindo do modelo). O `Detalhe` do assunto passa a ser normalizado da lista da política ou `fora_da_lista`. A empresa vê "motor disponível ou indisponível", e o modelo e o digest ficam no console da ferramenta e para o administrador do laboratório.

**Limites aceitos e registrados:**
- um trabalhador da IA: uma geração lenta segura a fila, mas a justiça entre empresas se mantém (arquiteto 13);
- afirmação sem número na informativa reformulada ("também aceitamos Unimed") continua sem detecção determinística; o A9 mede a taxa (guardiao 8);
- a espera na fila revela o volume de outras empresas no laboratório (seguranca 15);
- origens locais do navegador alcançam o Ollama (mitigado pelo digest conferido);
- fuso global da configuração até o QA-01A (guardiao 11e);
- tipo, intenção e motivo são dados novos derivados da conversa, sujeitos à pendência de retenção e LGPD.

## 5. Decisões humanas

- Tipos de resposta, esclarecimento limitado e resposta social: decidida (decisão 65).
- Aviso de encaminhamento: decidida (decisão 66), só o aviso aprovado.
- Instalação e modelos: decidida (decisão 67), Ollama portátil na pasta do projeto, `deepseek-r1:8b` e `qwen3:8b`.
- O que o esclarecimento pode pedir: decidida (decisão 68), nome e número de processo ou protocolo; nada protegido nem de saúde.
- Conclusão pela data: decidida (decisão 69).

Escolhas técnicas sem consulta: modelo padrão, pelos resultados (A9); fuso pela configuração até o QA-01A; `ollama` só no laboratório; esclarecimento cancelado não conta.

## 6. Plano e critérios de aceitação

- [x] A1. Contrato: `RespostaMotor` (sucesso com JSON bruto ou falha tipificada, metadados fixos) e `IResolvedorMotor`; `ContextoModelo` com contexto temporal (data e hora local, dia da semana, amanhã, fuso), assuntos que exigem humano, permissões e contagem informativa de esclarecimentos, fontes com referência curta; sem ids de empresa, conversa, cliente, telefone, apelido ou dado protegido (testes de arquitetura e de contexto)
- [x] A2. Rascunho v2 estrito com `tipo`, `intencao` e `motivo_encaminhamento` em listas fechadas, fontes por referência curta e texto vazio no encaminhamento; v1 lido como informativa; esquema igual ao leitor (testes de leitor)
- [x] A3. Validador por tipo com todos os controles da seção 4 e os casos adversariais dos revisores; datas aceitas só as informadas pelo backend (decisão 69); informativa sem outra mudança (testes de domínio e adversariais)
- [x] A4. Pipeline: encaminhamento pela IA com o aviso aprovado; limite de 2 contado na transação 2, sem os cancelados; falha técnica distinta; `EstadoMudou` antes; `execucoes_motor` gravada sem conteúdo, com RLS (integração)
- [x] A5. `MotorOllama` e `MontadorPrompt`: loopback literal, sem proxy nem redirecionamento, teto de resposta, `think:false`, `format` com o esquema, `num_ctx` fixo, digest conferido, sem estado, raciocínio descartado, falhas tipificadas (testes com servidor HTTP falso)
- [x] A6. Conhecimento: aviso "a IA não vai usar este item" com o motivo, na lista e na aprovação (interface e integração)
- [x] A7. Ferramenta: interface reconstruída quando desatualizada, com falha explícita; Ollama com hash do binário, ambiente limpo, porta livre, aquecimento e conferência; `iniciar --motor ollama:<modelo>` ou `laboratorio`; configuração aceita só `{laboratorio, ollama}` em loopback (testes da ferramenta, positivos e negativos)
- [x] A8. Painel: situação do motor (disponível ou indisponível) em Configurações e no Simulador; medições por empresa a partir de `execucoes_motor`
- [x] A9. Avaliação com modelo real: roteiro fixo em português com saudação, informação, sinônimos, consecutivas, continuidade, esclarecimento, encaminhamento, manipulação, invenção, política, isolamento e histórico longo; 5 repetições por modelo; determinístico separado do modelo real; taxa de afirmação sem fonte medida; escolha justificada (`docs/laboratorio/avaliacao-motor.md`)
- [x] A10. Primeira conversa real pelo laboratório no navegador, com captura — homologada pelo Victor em 2026-12-15 (R1 do roteiro da onda 0: APROVADO). A aprovação é da experiência conversacional, não certificação integral da segurança do motor. Capturas da suíte e2e com o Ollama em `.local/laboratorio/evidencias` (2026-12-14)
- [x] A13. Identidade consistente em todos os tipos de resposta (P-HOM1 §2): apresentação com nome bloqueada também na informativa; variações linguísticas; tentativas de assumir identidade humana; respostas legítimas preservadas; sem antecipar o nome configurável (testes adversariais de domínio; `IdentidadeTodosOsTiposTestes`, domínio 348/348; revisão em duas rodadas em `docs/desenvolvimento/revisoes/2026-12-15-mvp-ia-identidade.md`; REG-034)
- [x] A11. Documentação: instalação, modelos, inicialização, disponibilidade, troca de modelo, encerramento e diagnóstico (`docs/laboratorio/MOTOR-IA.md`)
- [x] A12. Portão completo verde, revisão final registrada, CI verde — portão aprovado sobre o código final (2026-12-15); revisões em `revisoes/2026-12-10-mvp-ia.md` e `revisoes/2026-12-15-mvp-ia-identidade.md`; CI verde (3 checks) nos PRs #17, #18 e #19 depois do commit b930a2b

## 7. Agentes

- **Principal:** desenho, implementação e coordenação.
- **`arquiteto`, `seguranca`, `guardiao-regras`:** revisão preventiva deste plano e revisão final.
- **`testes`:** cenários adversariais do validador por tipo, se compensar.
- **Ruflo:** tarefa do marco e memória `marcos`.

## 8. Evidências

- **Portão** (`node ferramentas/portao/testar.cjs`) sobre o código final: ver o resultado registrado no commit.
- **Testes novos:**
  - domínio: `TiposRespostaTestes`, `LeitorRascunhoV2Testes`, `AvisosUsoConhecimentoTestes`;
  - integração: `MotorOllamaTestes` (servidor HTTP falso), `TravaMotorLaboratorioTestes`, esclarecimento e encaminhamento em `MotorAdversarialTestes`, envio de resposta sem fonte e isolamento de `execucoes_motor` em `PipelineEnvioTestes`;
  - arquitetura: 3 testes de fronteira;
  - interface: avisos de uso em `conhecimento.test.ts`;
  - ferramenta: comando `motor` e configuração do Ollama em `ferramentas/laboratorio/testes.cjs`.
- **A9:** `docs/laboratorio/avaliacao-motor.md`. O `qwen3:8b` teve 95% de desfechos esperados (antes e depois da revisão final) e mediana de 1,1 s. O `deepseek-r1:8b` teve 84% e mediana de 11,3 s. Nenhum envio indevido pelo backend. Padrão: `qwen3:8b`.
- **Revisão final:** `docs/desenvolvimento/revisoes/2026-12-10-mvp-ia.md`, com a disposição de cada achado.
- **Regressões:** REG-031, REG-032, REG-033 e REG-034 (identidade na informativa, 2026-12-15).
- **A13 (2026-12-15):** `IdentidadeTodosOsTiposTestes` (adversariais por tipo, variações, identidade humana, organização, falsos positivos e respostas legítimas). Trocando o validador pela versão anterior, os testes novos falham. Domínio 348/348 e portão completo aprovado sobre o código final. Revisão: `docs/desenvolvimento/revisoes/2026-12-15-mvp-ia-identidade.md`.
- **Pendentes:**
  - A10: feita e aprovada pelo Victor em 2026-12-15 (R1).
  - A12: CI verde nos PRs #17 a #19 em 2026-12-15.

## 9. Problemas e retrabalho

- **Calibragem da instrução (v1 → v2 → v3):** o validador recusou textos do modelo real ("Bom dia! Como posso ajudar você hoje?", "Não há de quê", esclarecimento com afirmação). A instrução ganhou exemplos sem afrouxar o validador. Não é retrabalho: é o uso previsto do A9.
- **Revisão final (RT-014):** bypass dos números da data, abertura do esclarecimento, social depois de esclarecimento, pedidos sem possessivo e `EstadoMudou` tardio (REG-032). Os testes pedidos revelaram que o trabalhador de envio cancelava toda resposta sem fonte (REG-033). Tudo corrigido antes do PR. A correção do processo está em `retrabalho.md`.
- **Desvios aceitos e registrados na seção 4:**
  - assunto da social ignorado (guardiao 7);
  - limite do motor fixo (guardiao 8);
  - abertura do esclarecimento sem "Claro." e "Certo." (guardiao 1).
- **Adiado:** manifesto de hash de todos os arquivos do Ollama (seguranca 8), na próxima mudança da ferramenta.
- **Identidade na informativa (RT-017, 2026-12-15):** a revisão final do MVP (guardião, MEL-007) achou que a apresentação com nome só era conferida na social e no esclarecimento. Corrigido com autorização do Victor (P-HOM1 §2). Na revisão da correção, a primeira rodada achou que só a primeira ocorrência era conferida e que bastava a palavra genérica da organização na fonte; a segunda, formas comuns ainda passando na informativa ("Oi Maria, aqui é a Clara") e falsos positivos. Tudo corrigido antes do commit; o que sobrou está nos limites da seção 3. Correção do processo em `retrabalho.md`.
- **e2e e textos do motor (RT-016, 2026-12-14):** o e2e contra o laboratório, rodado só na regularização, achou 4 falhas.
  - Nenhuma era de regra; o QA-02.5 aprovou sem 422.
  - Os testes da F5 esperavam "em uso", mas a MEL-005 passou a mostrar "aprovado · a IA não usa".
  - Os testes também esperavam "custo indisponível", e esta branch mudou o texto para "sem custo: modelo local".
  - Um teste exige o motor simulado.
  - Seis textos fixos diziam "motor simulado" mesmo com o Ollama: console, limitações da sessão, três indicadores e a tela de Configurações.
  - Correção:
    - textos conforme o motor configurado;
    - e2e atualizados, preservando a garantia (aprovação sem 422, 403 ao supervisor);
    - o teste do motor adversarial é pulado só com a IA real, com o motivo;
    - esse teste foi rodado com o motor simulado, como evidência.
