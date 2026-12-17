# Marco: QA Lote 04 — Políticas, Conhecimento e agrupamento de solicitações

Branch: `feat/qa-lote04` (este arquivo: `docs/desenvolvimento/marcos/qa-lote04.md`)
Risco: alto

Base: `feat/qa-lote03` (PR #22, empilhada sobre #16 a #21, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores. Uma branch nova em vez de reabrir o #22: o plano de cada marco é conferido pelo nome da branch, e o #22 já está concluído e revisado.

## 1. Contexto consultado

Melhorias: MEL-009, MEL-018, MEL-080, MEL-081, MEL-082

Relacionadas, fora deste marco: MEL-022 (substituição declarada, `FonteSuperada`), MEL-027 (busca e filtros no servidor), MEL-047 (retenção e LGPD: os rótulos de intenção são dado derivado da conversa), MEL-011 (calibragem dos termos), MEL-015 (assunto sugerido × confirmado), MEL-045 (avaliação humana).

- Pedido do Victor (2026-12-16), "QA Lote 04", P-LOTE04: implementar **agora** QA-17 a QA-21, achados da homologação manual de Políticas e Conhecimento, e testar no laboratório. Sem redesenho geral.
- Confronto com o backlog (G13):
  - QA-17 é novo: MEL-080 (termos, e-mails, CEPs e domínios como etiquetas, com validação por natureza). Complementa o MEL-009;
  - QA-18 complementa o MEL-009 (Fila e prazos) e usa a ajuda do MEL-079;
  - QA-19 e QA-21 são novos: MEL-081 (tabela consolidada do Conhecimento, com uso pela IA separado da situação, filtros, ordenação, paginação e painel lateral fixo). Complementam o MEL-018;
  - QA-20 é novo: MEL-082 (agrupamento de solicitações semelhantes pelo significado, com revisão humana).
- Comportamento real do backend conferido antes dos textos do QA-18 (`ProcessadorMensagemRecebida`, `ProcessadorEnvio`):
  - **aviso de atraso:** só grava o evento `mensagem_atrasada` na linha do tempo, quando a IA processa a mensagem e o atraso passou do limite. Não envia nada ao cliente, não transfere e não notifica;
  - **encaminhar a humano:** quando o trabalhador da IA pega a mensagem e o atraso (desde o recebimento) passou do limite, não gera resposta e transfere (`mensagem_atrasada_escalonada`). Não é um temporizador: com o trabalhador parado, nada acontece até ele rodar;
  - os dois atrasos são lidos da política **vigente no momento do processamento**: a mudança vale para as mensagens que ainda estão na fila;
  - **validade da mensagem automática:** gravada na resposta ao enfileirar (`expira_em`). Se não for enviada até lá, é cancelada como "mensagem automática vencida" e a conversa vai para um humano. A mudança **não** afeta respostas já enfileiradas;
  - limites do backend: aviso de 1 a 1440 minutos e menor ou igual ao encaminhamento; encaminhamento até 24 horas; validade de 30 a 3600 segundos.
- Validação atual das listas (`ServicoSupervisao.ValidarPolitica` e `ValidadorEnvio.DominioPermitido`):
  - um domínio listado libera também os subdomínios dele, e o backend só recusa domínio sem ponto. **"com.br" passa e liberaria qualquer site .com.br.** Corrigido neste marco;
  - CEP: só confere 8 caracteres; passa a exigir 8 dígitos;
  - e-mail: endereço completo e sem dado protegido além do próprio e-mail (decisão 29);
  - termos: sem vazio e sem dado protegido; os termos padrão são reaplicados pelo backend e não podem ser retirados (decisão 25).
- Conhecimento (QA-19): a API já devolve um item por configuração lógica, com a versão vigente; as versões ficam no detalhe. A tela agrupava por título de assunto com uma tabela por assunto. A mudança é de apresentação, sem consolidar itens diferentes.
- QA-20 — definições técnicas (G3), dentro do pedido e revistas pela revisão preventiva (seção 4). Amparo nas regras: `governanca-conhecimento.md` §2.1 (a IA sugere, humano decide) e `operacao-chatbot.md` §3a (uso interno); não é comportamento novo diante do cliente:
  - **solicitação** = mensagem de texto recebida do cliente (`direcao = 'entrada'`), pelo `texto_mascarado`. Ficam fora, para a mensagem classificada **e** para as de contexto, pelo mesmo critério já gravado pelo núcleo: mensagens marcadas como fora de operação (número inativo, anteriores ao marco de reativação ou ambíguas: decisões 36, 40 e 44), mensagens com a detecção de dados protegidos falha (texto retido) e reações. O modelo ainda pode dizer que a mensagem não é pedido (cordialidade);
  - **mesma infraestrutura:** o classificador é o mesmo `MotorOllama` (mesma instância, endereço local, modelo e conferência do digest a cada chamada, manipulador seguro), com um segundo contrato `IClassificadorSolicitacao` que reaproveita `RespostaMotor`, `TipoFalhaMotor` e `MetadadosMotor`. Prompt, esquema e versão próprios (`MontadorClassificacao`), sem tocar no `MontadorPrompt` das respostas. No laboratório simulado, um classificador determinístico só do projeto do laboratório; na API sem motor, `ClassificadorIndisponivel` (a função responde "indisponível" sem reservar nem marcar nada). Seletor único `Motor:Provedor`; nunca outro motor como alternativa (decisão 67). O classificador não entra no `MotorMedido` (métricas das respostas, decisão 79);
  - **o que vai ao modelo, por chamada:** a mensagem e até duas anteriores **da mesma conversa** (só entrada, mesmas exclusões), os nomes dos assuntos do catálogo da empresa e os rótulos dos grupos **confirmados por um humano** do mesmo ID controle, com referência curta da chamada (G1, G2), delimitados como dados. Rótulo provisório escrito pelo modelo, descrição, identificadores, telefone e apelido nunca vão ao modelo. Teto fixo de itens e de tamanho;
  - **o que o modelo devolve:** se é pedido; um grupo confirmado (por referência) ou a intenção em forma canônica curta (rótulo provisório) com descrição; assunto sugerido (só do catálogo); se depende de dados do próprio cliente. Nunca conteúdo factual;
  - **leitura estrita (Domínio):** referência só entre as oferecidas; rótulo até 80 caracteres e 10 palavras e descrição até 200, só com caracteres permitidos, sem quebra de linha, dado protegido, telefone, link, "@", porcentagem, moeda ou sequência de 2 ou mais dígitos; senão a classificação falha (sem grupo). Descrição insegura é descartada (o rótulo continua obrigatório e estrito). Grupo citado mais genérico que o rótulo do próprio modelo é ignorado (trava contra juntar pedidos materialmente diferentes). Ajustes feitos depois da validação com o Ollama (seção 9);
  - **agrupamento:** sempre por empresa e por ID controle. Grupo confirmado citado pelo modelo recebe a solicitação. Senão, o backend junta pela forma canônica do rótulo provisório (comparação no backend, sem enviar rótulos ao modelo) dentro do mesmo ID controle. Solicitação que depende de dados do próprio cliente forma grupo da própria conversa, nunca juntado a outros nem oferecido;
  - **sob demanda e sem disputar o atendimento:** o supervisor ou administrador pede "Agrupar agora"; uma classificação por vez no processo (se ocupado, "em andamento"); não começa nova chamada se a fila da IA tiver mensagens pendentes (consulta global só booleana); orçamento de 25 s por requisição, limite de 45 s por chamada (menor que os 90 s das respostas) e teto diário por empresa; a tela repete até terminar e tem "Parar". O atraso das respostas durante um agrupamento é medido no laboratório (A8);
  - **banco:** reserva por mensagem na tabela nova (`on conflict do nothing`, token e prazo de 5 min), modelo fora de transação, gravação em nova transação conferindo de novo token, remoção humana, grupo ainda válido e do mesmo ID controle; trava consultiva por empresa e ID controle e índice único do rótulo canônico dos grupos gerais;
  - **revisão humana:** remover uma solicitação (nunca volta a ser agrupada automaticamente), separar solicitações num grupo novo com rótulo humano (só do mesmo ID controle; grupo específico só com a própria conversa), confirmar (o humano pode reescrever o rótulo; só então ele vira referência para outras chamadas), vincular conhecimento;
  - **criar conhecimento:** o painel só preenche o formulário de sugestão do Conhecimento: assunto sugerido do catálogo ou rótulo **confirmado**, conteúdo em branco, abrangência sem padrão global (grupo específico: sugere cliente no ID controle, com aviso na tela; a aprovação continua humana), classificação e validade em branco. O `POST /supervisao/conhecimento` existente só acontece quando o humano escreve o conteúdo; depois uma rota idempotente grava o vínculo item-grupo (mesma empresa, sem mudar o status do item). Nenhum texto do cliente vai ao conteúdo nem à origem. O `ServicoConhecimento` não muda;
  - **conhecimento relacionado:** a tela usa a listagem do Conhecimento que a API já filtra pelo papel (decisão 24), sem consulta paralela;
  - **visibilidade:** supervisor e administrador, conferidos também pela RLS (`papel_supervisor`); atendente recusado na rota e no banco. Solicitações exibidas só pelo texto mascarado;
  - **auditoria:** eventos sem `conversa_id`, só com ids e os metadados saneados do motor (provedor, modelo, digest, versão da instrução), sem rótulo nem texto;
  - **retenção:** rótulos e grupos são dado derivado da conversa (MEL-047, pendente): só supervisor e administrador os veem, sem cópia em log ou auditoria; a exclusão futura de mensagens precisa levar os grupos junto (registrado no MEL-047).
- Decisões que valem:
  - 6e, 23 e 19: a IA lê o texto mascarado; dado protegido nunca vai ao modelo;
  - 9, 16, 17 e 18: nada é promovido automaticamente; o grupo nunca vira conhecimento aprovado;
  - 25: os termos padrão não saem; a política só acrescenta restrições;
  - 29: só e-mails institucionais da empresa;
  - 36 e 40: mensagem de número inativo não vai à IA;
  - 39, 13 e invariante 10: isolamento por empresa, número e cliente;
  - 63 e 64: precedência e substituição (não mudam aqui);
  - 67: só o motor local; motor indisponível é falha registrada, sem alternativa;
  - 73: todos os papéis leem a política; só o administrador edita.

## 2. Dependências

- Empilhado sobre `feat/qa-lote03` (#22); usa o componente `Ajuda` (MEL-079), `proximaSelecao` (QA-15) e o padrão de etiquetas da seção Assuntos.
- Migração nova `0019_qa_lote04.sql` (tabelas do agrupamento, RLS forçada, privilégios só da supervisão).
- Laboratório com Ollama `qwen3:8b` para a validação do QA-20; o modo simulado cobre os testes automatizados.
- Nenhuma dependência externa nova, nenhum serviço pago.

## 3. Impactos e casos extremos

**QA-17 (etiquetas):**
- As quatro listas continuam sendo os mesmos campos da política (`termosCompromisso`, `emailsInstitucionais`, `cepsInstitucionais`, `dominiosPermitidos`). A etiqueta é só outra forma de editar; o rascunho é o formulário até "Publicar"; histórico e auditoria são as versões da política.
- Validação por natureza, numa regra única no Domínio (`RegrasListasPolitica`), usada pela publicação e pela tela (mesmos textos):
  - domínio: o valor gravado só pode ter ASCII `[a-z0-9.-]`, rótulos de 1 a 63 caracteres sem hífen nas pontas, ao menos um ponto, sem ponto no início ou no fim, sem `xn--` (domínio internacionalizado fica fora até decisão), sem esquema, caminho, porta, usuário ou curinga. Recusa sufixo público: lista fechada e versionada com as categorias do registro.br e sufixos privados de hospedagem conhecidos (github.io, blogspot.com, vercel.app, netlify.app e outros), conferida sobre `ParaComparacao(valor).Trim('.')`. A tela diz que o domínio inclui os subdomínios e que um domínio com conteúdo de terceiros por caminho libera esse conteúdo;
  - **no envio**, `DominioPermitido` passa a ignorar as entradas recusadas pela mesma regra (falha fechada para políticas já publicadas). Correção de bug: regressão registrada com teste adversarial;
  - CEP: `^[0-9]{8}$` no backend (a tela tira o hífen e mostra `00000-000`);
  - e-mail: endereço completo (regra atual); aviso na tela quando o domínio é de provedor gratuito (decisão 29: só da empresa);
  - termo: sem vazio também depois da normalização, sem dado protegido; aviso quando já é termo padrão; termos padrão à parte, só leitura, reaplicados pelo backend (decisão 25, teste existente mantido);
  - duplicidade pela mesma normalização do backend (`ParaComparacao`; e-mail em minúsculas; CEP só dígitos).
- Nenhuma política vigente do laboratório tem domínio publicado (conferido em 2026-12-16). Política com valor recusado passa a ser recusada na próxima publicação, com o motivo.
- Edição de uma etiqueta: troca o valor no mesmo lugar; se o novo já existir, recusa.
- Remoção individual ou múltipla com confirmação; clique, Ctrl/Cmd + clique e "Seleção múltipla" como no QA-15.

**QA-18 (Fila e prazos):** só apresentação: grade alinhada, unidade ao lado do campo, limites, valor publicado e ajuda com os cinco pontos conferidos no backend (inclusive: a validade também vale para o aviso de encaminhamento; a resposta humana tem validade fixa de 10 min, fora da política). Erros compreensíveis (ex.: aviso maior que o encaminhamento). Nenhum padrão muda.

**QA-19 (tabela do Conhecimento):**
- Uma linha por item (configuração lógica), com a versão vigente; colunas Assunto (nome e `#id` discreto), Abrangência, Situação atual, Uso pela IA, Ações.
- "Situação atual" e "Uso pela IA" separados: aprovado não quer dizer em uso. "Uso pela IA" deriva só do status, do vencimento e dos `avisosUsoIa` que o backend calcula sobre a vigente (fonte única, decisão 79), e diz "pode ser usado nas conversas do escopo", nunca mais do que o backend garante. Com aviso, "não utilizado" e o motivo. Versão antiga nunca aparece como em uso. A ajuda descreve o comportamento atual da decisão 80 (até o MEL-075, ampliar o prazo máximo devolve o item ao uso).
- Itens diferentes com o mesmo assunto continuam linhas diferentes; edição pendente aparece como selo da mesma linha (é versão do mesmo item).
- Busca por assunto e conteúdo não (o resumo não traz conteúdo): busca por assunto e `#id`; filtros por assunto, situação, abrangência e uso pela IA; ordenação por coluna; paginação na tela (busca no servidor continua no MEL-027).

**QA-21 (painel lateral):** a coluna de detalhe fica fixa na altura da tela (`position: sticky`), com rolagem própria; em tela estreita, vira bloco abaixo. A seleção continua pela rota.

**QA-20 (agrupamento):**
- Isolamento: tabelas com `tenant_id`, RLS forçada com papel (`papel_supervisor` em Supervisor ou Administrador), chaves estrangeiras compostas com `tenant_id`; o membro só entra em grupo do mesmo ID controle (chave estrangeira composta) e, se o grupo é de uma conversa, só da mesma conversa (gatilho). Nenhum privilégio para `seceletesc_app` nem `seceletesc_worker`.
- Entre clientes: rótulo provisório nunca vai ao modelo; só rótulo confirmado por humano. Grupo específico de cliente nunca é juntado nem oferecido.
- Injeção: o rótulo vai ao prompt como dado delimitado, só depois de confirmado; leitura estrita recusa rótulo com instrução longa, quebra de linha ou caracteres fora da lista. Teste adversarial.
- Dados protegidos: só `texto_mascarado`; leitura estrita com o detector; prompt proíbe nomes de pessoas (o detector não pega nomes: limite registrado; a confirmação humana é a barreira antes de reaproveitar).
- Fora do atendimento: o núcleo não depende do agrupamento (teste de arquitetura); o serviço não depende de `IMotorIA`, gateway, envio nem `ServicoConhecimento`; nenhuma rota do agrupamento muda conversa, fila, decisão ou conhecimento (teste).
- Falha do motor: a classificação fica com a falha tipificada, sem grupo; novo pedido humano pode tentar de novo até 3 vezes; removida por humano nunca volta.
- Concorrência e custo: ver seção 1 (uma por vez, cede à fila da IA, orçamento por requisição, limite por chamada, teto diário).
- Limites conhecidos (relatório): a qualidade depende do modelo; diferenças materiais e "depende do próprio cliente" dependem de o modelo percebê-las; antes da confirmação humana, a junção depende de o modelo produzir a mesma forma canônica; o humano revisa.

## 4. Revisão preventiva

Revisores: `seguranca`, `guardiao-regras` e `arquiteto`, sobre a primeira versão deste plano (2026-12-16). `seguranca` encontrou 4 altos, `guardiao-regras` bloqueou com 2 altos, e `arquiteto` pediu 5 correções. O plano acima já está corrigido. Disposições:

| Origem | Achado | Disposição |
|---|---|---|
| seguranca 1 | domínio com Unicode, caixa alta ou invisível burlaria a recusa do sufixo | corrigido no plano: ASCII `[a-z0-9.-]`, sem `xn--`, sufixo conferido sobre `ParaComparacao`; testes adversariais |
| seguranca 2, guardião 7 | política já publicada com sufixo continuaria liberando no envio | corrigido: `DominioPermitido` ignora entradas recusadas pela mesma regra; regressão registrada |
| seguranca 3, guardião 1, arquiteto 2 e 21 | rótulos gerados de um cliente iriam ao modelo na chamada de outro; injeção persistente | corrigido: só rótulos confirmados por humano vão ao modelo, por referência curta, como dado; provisórios juntados no backend; leitura estrita; teste adversarial |
| seguranca 4, guardião 3, arquiteto 8 e 9 | agrupamento disputaria o Ollama com o atendimento | corrigido: uma por vez, cede à fila da IA, orçamento por requisição, limite por chamada, teto diário, "Parar"; medição no laboratório |
| seguranca 5, arquiteto 10 a 12 | modelo dentro da transação; dois pedidos no mesmo lote | corrigido: reserva com token e prazo, modelo fora da transação, regravação conferida, trava consultiva e índice único |
| seguranca 6, arquiteto 15 | papel só no serviço | corrigido: RLS com papel, chaves compostas, gatilho do membro, teste com atendente no banco |
| seguranca 7, guardião 2, arquiteto 14 | contexto sem os filtros da mensagem principal | corrigido: mesmo critério gravado pelo núcleo (fora de operação, detecção falha, só entrada) nas duas |
| seguranca 8, arquiteto 16 | auditoria e linha do tempo exporiam rótulos | corrigido: eventos sem conversa, sem rótulo nem texto, com metadados saneados |
| seguranca 9 | classificador determinístico como substituto | corrigido: só no projeto do laboratório; a API usa o indisponível (teste de composição) |
| seguranca 10, guardião 5, arquiteto 13 | "criar conhecimento" com conteúdo vazio (recusado pelo backend) e sem regra de abrangência | corrigido: o painel só preenche; o POST existente acontece com o conteúdo humano; abrangência sem padrão global; vínculo idempotente |
| seguranca 11 | lista de sufixos incompleta; subdomínios automáticos | corrigido em parte: lista das categorias do registro.br e sufixos privados conhecidos; a inclusão de subdomínios continua (é o comportamento atual do envio) e o limite do caminho fica na ajuda e no relatório |
| seguranca 12, guardião 9 | CEP com dígito Unicode; normalização das etiquetas; termo invisível | corrigido: `^[0-9]{8}$`; mesma normalização do backend; termo vazio depois da normalização recusado; IDN fora |
| seguranca 13 | e-mail de provedor gratuito | aceito com aviso na tela; comprovar que o e-mail é da empresa fica como limite |
| seguranca 14 | teto do prompt; esquema e versão próprios | corrigido: `MontadorClassificacao` com teto fixo; digest e manipulador mantidos |
| seguranca 15, guardião 11 | retenção dos rótulos | registrado no MEL-047; padrão declarado na seção 1 |
| seguranca 16, guardião 4, arquiteto 18 | grupos fora do atendimento sem critério | corrigido: testes de arquitetura e de integração (A6) |
| guardião 6 | conhecimento relacionado e visibilidade | corrigido: só pela listagem do Conhecimento já filtrada pelo papel |
| guardião 8 | "Uso pela IA" além do que o backend garante | corrigido: só `avisosUsoIa`, texto "pode ser usado nas conversas do escopo", decisão 80 na ajuda |
| guardião 10 | detalhes da validade | incluídos na ajuda do QA-18 |
| arquiteto 1 a 7 | onde ficam contrato, leitor, adaptador, serviço, rotas e registro | aceitos como descritos na seção 1 (rotas em `EndpointsAgrupamento.cs`) |
| arquiteto 19 e 20 | proporcionalidade; separar o QA-20 | aceito: duas tabelas e eventos existentes; QA-20 em commit próprio e revisão final própria, na mesma branch (o pedido evita fragmentação) |

## 5. Decisões humanas

Nenhuma pendente. O pedido autoriza a implementação; as definições do QA-20 acima são técnicas e ficam dentro do que foi pedido (modelo local, sem serviço externo, sem aprovação automática, só supervisor e administrador). Retenção dos rótulos segue a pendência MEL-047, sem decisão aqui.

## 6. Plano e critérios de aceitação

- [x] A1. QA-17: quatro grupos de etiquetas separados, com entrada, edição, seleção (clique, Ctrl/Cmd + clique, seleção múltipla), remoção com confirmação, duplicidade recusada e motivo das inválidas. Testes do painel.
- [x] A2. Regra única de domínio no Domínio: publicação recusa formato inválido, Unicode, `xn--` e sufixo público (inclusive variantes adversariais); o envio ignora essas entradas numa política já gravada; CEP só `[0-9]{8}`; termo vazio depois da normalização recusado. Testes de unidade, de integração da publicação e do validador do envio; regressão registrada.
- [x] A3. QA-18: grade com unidade, limites, valor publicado e ajuda com os cinco pontos conferidos no backend. Teste do painel.
- [x] A4. QA-19: tabela única com Situação atual e Uso pela IA separados, busca, filtros, ordenação e paginação; versões só no detalhe. Testes do painel.
- [x] A5. QA-21: painel de detalhe fixo com rolagem própria, verificado no navegador.
- [x] A6. QA-20 backend: migração 0019, serviço, leitor estrito, classificador do Ollama, determinístico (laboratório) e indisponível (API), rotas. Testes:
  - unidade do leitor (referência não oferecida, rótulo com dado protegido, link, dígitos, quebra de linha, instrução);
  - integração: isolamento entre empresas e entre IDs controle; grupo específico não juntado nem oferecido; só rótulo confirmado vai ao classificador; contexto sem mensagens fora de operação; atendente recusado na rota e no banco; remoção não reagrupa; separar; confirmar; vínculo com conhecimento sem mudar o status; nada aprovado; falha do motor; não classifica com a fila da IA pendente; indisponível não reserva; rotas não mudam conversa, fila nem conhecimento;
  - arquitetura: o núcleo não depende do agrupamento; o serviço não depende de `IMotorIA`, gateway, envio nem `ServicoConhecimento`.
- [x] A7. QA-20 painel: lista de grupos, detalhe, ações de revisão e "criar conhecimento" pelo fluxo existente. Testes do painel.
- [x] A8. Validação com o Ollama no laboratório com os seis tipos de exemplo e a medição do atraso das respostas durante um agrupamento, com os resultados (inclusive os errados) registrados em `docs/laboratorio/qa-lote04-agrupamento.md`.
- [x] A9. e2e no navegador contra o laboratório e regressão dos lotes anteriores; portão aprovado.

## 7. Agentes

- `seguranca`, `guardiao-regras` e `arquiteto`: revisão preventiva deste plano e revisão final.
- Implementação pelo agente principal.

## 8. Evidências

- **Portão** (`node ferramentas\portao\testar.cjs`, Release, sobre o código final): domínio 451, arquitetura 13 e integração 834, todos aprovados. Inclui:
  - `RegrasListasPoliticaTestes`: formato, Unicode, `xn--`, sufixos públicos e infraestrutura compartilhada com qualquer subnível (REG-038, REG-039);
  - `LeitorClassificacaoTestes` (29): referência não oferecida, grupo citado com palavra a mais vira grupo próprio, rótulo obrigatório e estrito (telefone, link, `%`, `R$`, dois dígitos seguidos, quebra de linha, instrução), descrição insegura descartada;
  - `QaLote04AgrupamentoTestes` (12): isolamento entre empresas e IDs controle, grupo de um cliente, só rótulo confirmado vai ao classificador, fila da IA tem prioridade, atendente recusado na rota e no banco, remoção sem reagrupar, separar, confirmar, vínculo com conhecimento sem mudar o status, leitura estrita com parada em 3 tentativas;
  - `MotorOllamaTestes` (classificação) e `FronteirasTestes` (o núcleo não conhece o agrupamento; o agrupamento não usa motor de respostas, envio nem `ServicoConhecimento`).
- **Painel** (`npm test`): 145 aprovados (etiquetas, Fila e prazos, tabela do Conhecimento, agrupamento, inclusive "sair da tela encerra o laço" e a regra de infraestrutura compartilhada). Lint e `tsc` limpos.
- **Validação com o Ollama** (`qwen3:8b`, `tests/Seceletesc.Avaliacao.Motor`, modo `agrupamento`): seis tipos de exemplo, quatro rodadas de ajuste, resultados e erros em `docs/laboratorio/qa-lote04-agrupamento.md`.
- **Navegador contra o laboratório real** (`E2E_URL=https://127.0.0.1:7443`, banco preservado, só `preparar` para a migração 0019):
  - `qa-lote04.spec.ts`: QA-17 a QA-21 aprovados, inclusive o QA-20 com o Ollama (agrupar, detalhe, formulário de conhecimento vazio, atendente sem o menu) e a medição do atraso;
  - suíte completa: 34 aprovados, 6 pulados (exigem o motor simulado ou `EVIDENCIAS=1`) e 1 intermitente do lote 03 (espera fixa depois de "Atribuir"), corrigido e repetido: 7 de 7 no `qa-lote03.spec.ts`;
  - capturas em `.local/laboratorio/evidencias/qa-lote04/` (fora do Git).
- **Regressões registradas:** REG-038 e REG-039.
- **Revisão final:** `docs/desenvolvimento/revisoes/2026-12-17-qa-lote04.md`.

## 9. Problemas e retrabalho

- RT-020 em `retrabalho.md`: a lista de sufixos da preventiva não cobria provedores com subnível (achado da revisão final), e a validação com o Ollama mudou o leitor e o prompt depois de revisados.
- Rodadas de validação com o modelo: v1 lia perguntas como "não é pedido"; v2 citava grupo demais e aceitou "desconto de 50%" no rótulo; v3 escreveu a descrição em chinês. Corrigidos no prompt (v4) e no leitor (rótulo estrito, descrição descartada, palavra a mais desfaz a citação). Erro residual registrado: cardiologia juntada ao grupo genérico de consulta quando o modelo omitiu a especialidade.
- Limites aceitos: trava "uma classificação por vez" e consulta da fila da IA valem para o processo inteiro (seguranca 3); sem mesclar grupos provisórios; nomes de pessoa não são detectados no rótulo (a confirmação humana é a barreira); listas de sufixos fechadas (Public Suffix List completa no MEL-080).
- Teste do QA-20 corrigido duas vezes: a janela nova do simulador cobria a anterior, e a troca de usuário recarregava a página com uma classificação em andamento. O segundo caso mostrou que o laço de "Agrupar agora" continuava depois de sair da tela; corrigido no painel com teste.
