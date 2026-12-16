# Marco: QA Lote 03 — Atendimentos, Conhecimento e Políticas

Branch: `feat/qa-lote03` (este arquivo: `docs/desenvolvimento/marcos/qa-lote03.md`)
Risco: alto

Base: `feat/qa-lote02` (PR #21, empilhada sobre #16 a #20, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores.

## 1. Contexto consultado

Melhorias: MEL-013, MEL-026, MEL-041, MEL-078, MEL-079

Relacionadas, fora deste marco: MEL-032 (responder mensagens do período humano, aguardando decisão), MEL-034 (mensagem após a liberação com horário anterior), MEL-018 e MEL-021 (fluxo do conhecimento), MEL-020 (unificação dos escopos na tela), MEL-024 (desenho global), MEL-027 (busca no servidor).

- Pedido do Victor (2026-12-16), "QA Lote 03", P-LOTE03: implementar **agora** QA-12 a QA-16, achados do teste manual do lote 02, sem novo ciclo de planejamento, sem outras melhorias e sem novas regras de negócio para problemas visuais.
- Confronto com o backlog (G13):
  - QA-12 complementa o MEL-026 (colunas por responsabilidade) e entrega parte do MEL-041 (envio na fila e envio incerto distintos no card; falha de entrega continua pendente);
  - QA-13 complementa o MEL-026 (detalhe do atendimento);
  - QA-14 é novo: MEL-078 (conhecimento a partir do atendimento conforme o papel);
  - QA-15 complementa o MEL-013 (seleção dos assuntos);
  - QA-16 é novo: MEL-079 (ajuda contextual acessível).
- Diagnóstico do QA-12 (banco do laboratório, só leitura, 2026-12-16):
  - 3 conversas em `Automatico` têm mensagem pendente (há horas ou dias). As três foram transferidas (resposta bloqueada e aviso aprovado) e depois **liberadas** por um humano sem resposta enviada;
  - a IA não trata mensagens anteriores à liberação: é o padrão da pendência MEL-032 (decisões pendentes do `project-context.md`), que não é decidida aqui;
  - nenhuma estava na fila da IA (`fila_ia`), nem com envio aberto. Ninguém cuida delas, mas o quadro as mostrava como "Secretária virtual".
- CF-6 do backlog: nenhuma coluna sem estado real. Continua valendo: não há coluna nova. A coluna passa a representar **quem responde pela conversa**, derivada pelo backend do estado e da situação da pendência, e o estado real continua visível no card.
- Decisões que valem:
  - 5 e 23: a IA não envia sob controle humano; retomada pelo celular é humana;
  - 6a e 9: orientação interna vira sugestão em revisão; só humano autorizado aprova;
  - 21, 22 e 24: papéis; NEG, EXC, RES e CLI só o administrador aprova;
  - 27 e 53: o atendente vê as suas conversas e a fila; não assume sinalizada de número inativo;
  - 29: dado pessoal não vira conhecimento;
  - 41 e 54: número inativo só sinaliza, sem transferência;
  - 62 a 64: abrangência e aprovação no fluxo do Conhecimento;
  - 71: aprovação por uma pessoa, com confirmação explícita, validação do backend e auditoria;
  - 79: uma fonte de verdade por regra.

## 2. Dependências

- Base `feat/qa-lote02` (#21). Nada é integrado sem merge autorizado.
- Migração `0018_qa_lote03.sql`: `seceletesc_supervisao` passa a ler só as colunas `tenant_id`, `conversa_id` e `mensagem_id` da `fila_ia`, sob a RLS existente (habilitada, com política por empresa; o papel não é dono nem tem `BYPASSRLS`), e um índice `(tenant_id, conversa_id)` na `fila_ia` para a consulta por conversa (seguranca B6). Não altera nem apaga dados. O `preparar` aplica sem recriar o banco.
- Interface: os mesmos endpoints. A listagem ganha `situacaoPendencia` e `responsavel` (aditivos). O QA-14 usa os endpoints existentes `orientar` e `aprovar`, sem cadastro paralelo.

## 3. Impactos e casos extremos

**QA-12: coluna por responsabilidade e situação da pendência**
- O backend calcula, para cada conversa da listagem, a **situação da pendência**:
  - `sem_pendencia`;
  - `aguardando_ia`: a mensagem está na fila da IA;
  - `envio_na_fila`: resposta aprovada (ou humana) aguardando envio;
  - `envio_incerto`: envio com resultado incerto depois da pendência;
  - `bloqueada`: resposta bloqueada depois da pendência;
  - `numero_inativo`: mensagem pendente recebida com o número inativo;
  - `anterior_liberacao`: a pendência é anterior à liberação, e a IA não a trata (padrão da MEL-032);
  - `sem_tratamento`: pendente, sem nenhuma das anteriores.
- E o **responsável**, que define a coluna:
  - `Humano` → "Atendimento humano";
  - `TransferenciaPendente` → "Aguardando atendimento humano";
  - `Automatico` com retomada pelo celular ativa → "Aguardando atendimento humano";
  - `Automatico` sem pendência, aguardando a IA ou com envio na fila → "Secretária virtual";
  - `Automatico` com qualquer outra situação → "Aguardando atendimento humano", com o selo "sem transferência" e o motivo.
- Nada muda de estado: não há transferência nova, nem pelo tempo (pedido e decisões 41 e 54). Assumir, atribuir e liberar continuam com as mesmas regras do backend (o atendente continua sem assumir sinalizada de número inativo, decisão 53).
- A regra fica num lugar só: classe do backend com teste de unidade. A interface só agrupa pelo campo `responsavel`.
- O card mostra a situação real ("aguardando processamento da IA", "resposta na fila de envio", "envio incerto", "resposta bloqueada", "número inativo", "anterior à liberação: a IA não responde") e o estado real.
- A ordem pela primeira mensagem pendente e o limite por estado continuam.
- Isolamento: cada subconsulta repete `tenant_id` e `conversa_id`, além da RLS. A linha oculta do atendente continua sem cliente e apelido; a situação é só um código.
- A Supervisão usa o mesmo card, então mostra o mesmo selo; as filas dela não mudam.
- O QA-12 só reagrupa o que cada papel já vê (guardião 1): o filtro do atendente (`ListarConversasAsync`) e as regras de assumir não mudam. Teste: o atendente vê a mesma linha oculta e continua sem assumir conversa `Automatico` fora da fila.
- A situação derivada é só exibição (guardião 2, MEL-034): não gera evento em tempo real, notificação, alerta nem entrada nas filas da Supervisão. Acionar a supervisão nesses casos seria decidir a MEL-034, que fica com o Victor.
- Precedência (guardião 3), com teste de unidade: envio incerto; número inativo; envio na fila; fila da IA; anterior à liberação; bloqueada; sem tratamento. Número inativo prevalece sobre a fila da IA e o envio, para nada que a IA não vai tratar aparecer como "Secretária virtual". O card de Atendimentos não tem ação de assumir (as ações continuam no detalhe, decididas pela API).

**QA-13: resposta na base da conversa**
- O histórico fica à esquerda, com rolagem própria e altura limitada, e o formulário "Responder ao cliente" fica fixo abaixo dele, na mesma área (campo e botão juntos). Ao abrir, o histórico rola até a última mensagem.
- As ações administrativas (assumir, liberar, atribuir, sinais, retomada) ficam na coluna direita. O formulário de resposta sai de lá: um formulário só.
- A lista de motivos mostrada antes é parcial (guardião 7): número inativo, envio desligado e reativação continuam aparecendo como a recusa do backend, que prevalece.
- Antes de enviar, a tela explica quando a resposta será recusada, pelos mesmos dados da conversa: estado diferente de `Humano` ("assuma o atendimento para responder"), fora da janela de 24h ("retome pelo celular") e atendente sem a conversa atribuída. O campo fica desabilitado com o motivo. O backend continua decidindo e a recusa dele continua exibida.
- A resposta sai pelo número da conversa, como hoje (nada muda no envio).

**QA-14: conhecimento a partir do atendimento conforme o papel**
- A seção "Registrar para o conhecimento" explica os destinos (guardião 4): a orientação interna **é** uma sugestão em revisão e só chega à IA depois de aprovada; conhecimento aprovado não torna o assunto autônomo nem libera classificação ou compromisso (isso é da política e dos assuntos, decisão 63, invariante 25); política (regra de comportamento) só na página Políticas, pelo administrador, e não é publicada como conhecimento.
- Registrar e aprovar são duas operações separadas no backend, sem botão "registrar e aprovar" (guardião 5). A abrangência inicial é a da origem: hoje a orientação nasce com escopo `Atendimento`, o mais estreito (a unificação na tela, decisão 62, é o MEL-020) e ampliar exige a confirmação existente (decisão 64); classificação e validade começam vazias, para o aprovador escolher; "Um número da empresa" continua ausente. Para o supervisor, NEG, EXC, RES e CLI não aparecem como opção, e o backend recusa de qualquer forma. O texto não é editado no passo de aprovação (edição gera versão, pelo fluxo do Conhecimento). Testes existentes da API cobrem a recusa do supervisor com classificação de alto risco e do atendente no endpoint de aprovação; o teste do painel confere que o atendente não vê o botão.
- O endpoint `orientar` mantém a verificação de atribuição (guardião 6): o atendente só orienta conversas atribuídas a ele.
- Atendente: registra a orientação (sugestão em revisão). Sem botão de aprovar.
- Supervisor e administrador: passo 1, registram a sugestão (mesmo endpoint `orientar`, ligada à conversa). Passo 2, o mesmo formulário de aprovação do Conhecimento aparece ali, com classificação, abrangência, validade, resumo do que será gravado e o botão explícito "Aprovar". Nada é aprovado sem esse clique.
- O backend continua decidindo: NEG, EXC, RES e CLI só o administrador; ampliação de abrangência só o administrador (a confirmação da ampliação, para ele, é a caixa da tela, como no Conhecimento); validade pela política; dado pessoal recusado; registro do aprovador, versão e auditoria.
- O item é o mesmo registro do Conhecimento (link "abrir no Conhecimento"); nada é copiado.

**QA-15: seleção das etiquetas**
- Clique simples: seleciona só a etiqueta (desmarca as outras); clicar de novo na única selecionada desmarca.
- Ctrl + clique (ou Command + clique no macOS): adiciona ou remove da seleção.
- Com 2 ou mais selecionadas, só as ações em lote; voltando a 1, o detalhe individual volta.
- Sem teclado ou no toque: botão "Seleção múltipla" (com `aria-pressed`), que faz o clique simples se comportar como Ctrl + clique.
- Nada muda nos IDs, nos dados ou no tratamento.

**QA-16: ajuda contextual**
- Componente único de ajuda (`?`), usado nos ícones existentes (tipos de resposta, aviso, classificações):
  - abre ao passar o mouse e fica aberta enquanto o mouse estiver no ícone ou na explicação; fecha ao sair dos dois, com uma pequena tolerância;
  - abre ao receber foco do teclado e fecha ao perder o foco ou com Esc;
  - no toque, abre e fecha pelo toque;
  - posição calculada para não sair da tela (abaixo ou acima, ajustada às bordas), por portal no `body`, para não ser cortada por painéis com rolagem;
  - `role="tooltip"` com `aria-describedby`.
- O texto das ajudas não muda.

## 4. Revisão preventiva

Revisores: `guardiao-regras` e `seguranca`, sobre este plano, em 2026-12-16, antes de editar `src/`.

- guardião: aprovado com condições, sem bloqueio nem lacuna para o Victor (a única lacuna seria acionar a supervisão, o que o plano não faz). Disposição:
  - 1 (visão do atendente): corrigido no plano, com teste;
  - 2 (MEL-034): corrigido no plano (só exibição);
  - 3 (número inativo e precedência): corrigido no plano, com teste de unidade;
  - 4 (texto dos destinos): corrigido no plano;
  - 5 (aprovação separada e explícita): corrigido no plano;
  - 6 (orientação só em conversa atribuída): mantido, citado;
  - 7 (motivos parciais): aceito, registrado.
- seguranca: sem achado alto; 5 médios e 6 baixos. Disposição:
  - M1 (responsável não vira permissão): corrigido no plano. `responsavel` e a situação são só exibição e não entram em `PodeAtuar`, `AssumirAsync` nem no filtro `restrito`; teste de integração do atendente (lista e assumir). Se o Victor quiser que atendentes peguem essas conversas, é pendência ligada à MEL-032;
  - M2 (isolamento da `fila_ia`): corrigido no plano. Testes: privilégios por coluna (sem `tentativas`, `disponivel_em`, `deteccao_falhou`, sem escrita), papel sem `BYPASSRLS`, duas empresas e duas conversas da mesma empresa; comentário da exceção no teste de RLS atualizado;
  - M3 (confirmação de ampliação só na tela): corrigido no plano. O texto da seção 3 foi ajustado: para o administrador, a confirmação de ampliação é da tela, e o backend recusa a ampliação para os demais papéis. O atendimento usa o **mesmo** componente `Aprovacao`, com a abrangência da origem pré-selecionada, e um teste do painel confere o botão desabilitado com ampliação sem a confirmação. Tornar a confirmação obrigatória no backend seria mudança de segurança fora do pedido: fica como observação no relatório;
  - M4 (passo 2 lido do servidor): corrigido no plano. O detalhe vem da API pelo `id` devolvido, com a `ultimaVersao` do servidor; classificação vazia; sem botão único nem disparo automático; "Orientar" desabilitado durante a ação;
  - M5 (disposição anterior): a seguranca 4 do lote 02 ("aprovar só no Conhecimento") é alterada por pedido explícito do Victor (P-LOTE03 QA-14), com as mesmas validações do backend e o mesmo componente; comentário do código atualizado; o filtro por `conversaOrigem` continua;
  - B1 (linha oculta): só códigos enumerados, mapeados para textos fixos na tela; nenhum motivo ou texto livre na listagem; teste de `Ocultar`;
  - B2 (precedência): fixada na classe da regra, com teste de unidade;
  - B3 (mesma empresa): teste de duas conversas da mesma empresa;
  - B4 (a tela só prevê): aceito, já no plano (a recusa do backend continua exibida);
  - B5 (ajuda por portal): só texto fixo, `useId`, desmontada com o componente;
  - B6 (índice): corrigido (índice na 0018).

## 5. Decisões humanas

Nenhuma pendente para implementar. A MEL-032 (a IA responder mensagens recebidas antes da liberação) continua aguardando decisão e não é alterada: o QA-12 só mostra a situação real e coloca a conversa na coluna de quem precisa agir.

## 6. Plano e critérios de aceitação

- [x] A1. Situação da pendência e responsável calculados pelo backend, com migração só de leitura; testes de unidade da regra e de integração (fila da IA, envio na fila, bloqueada, anterior à liberação, número inativo, isolamento).
- [x] A2. Quadro agrupado pelo responsável, com o selo da situação real e o estado real no card; nenhuma transferência nova.
- [x] A3. Resposta fixa na base do histórico, com rolagem própria; um único formulário; motivo exibido quando a resposta seria recusada.
- [x] A4. Conhecimento a partir do atendimento: atendente só sugere; supervisor e administrador registram e aprovam explicitamente pelo mesmo formulário do Conhecimento; explicação dos destinos.
- [x] A5. Seleção das etiquetas: clique simples exclusivo, Ctrl ou Command + clique, modo de seleção múltipla acessível.
- [x] A6. Ajuda contextual por mouse, teclado (foco e Esc) e toque, sem corte nas bordas.
- [x] A7. Testes do painel (Vitest) e testes do portão aprovados.
- [x] A8. E2E e capturas reais do navegador contra o laboratório, sem recriar o banco.
- [x] A9. Backlog atualizado (MEL-078, MEL-079 e complementos), revisão final registrada.

## 7. Agentes

- Principal: implementação, testes e capturas.
- `seguranca` e `guardiao-regras`: revisão preventiva do plano e revisão final.
- Tarefa do Ruflo: `qa-lote03`.

## 8. Evidências

- **Portão** (`node ferramentas\portao\testar.cjs`, Release): domínio 379, arquitetura 11 e integração 814, todos aprovados. Inclui:
  - `ResponsabilidadeAtendimentoTestes` (15): precedência, estados humanos, retomada, códigos estáveis;
  - `QaLote03Testes` (12): fila da IA, bloqueada, envio incerto, envio na fila e depois sem pendência, liberada sem resposta sem transferir, transferida e assumida, número inativo com a linha oculta do atendente, atendente sem ver nem assumir a liberada, privilégios por coluna da `fila_ia` (sem escrita, sem `BYPASSRLS`, RLS habilitada), duas conversas da mesma empresa, `Ocultar` com os campos novos e outra empresa.
- **Regressão registrada:** REG-037 (`Liberada_sem_resposta_vai_para_aguardando_humano_sem_transferir`).
- **Painel** (`npm test`): 125 aprovados. Novos: `atendimento.test.tsx` (resposta única na base, motivo e campo desabilitado, atendente só sugere, administrador registra e aprova com duas chamadas, classificação vazia e o texto visível, edição proposta por outra pessoa manda para o Conhecimento, supervisor sem NEG/EXC/RES/CLI e ampliação só com a confirmação); `quadro.test.tsx` (agrupamento pelo responsável, card da liberada, textos fixos da situação, motivos); `politicas.test.tsx` (clique simples, Ctrl e Command, seleção múltipla, ajuda por mouse, foco, Esc e toque). Lint e `tsc` limpos.
- **Navegador contra o laboratório real** (`E2E_URL=https://127.0.0.1:7443`), depois do `preparar` (migração 0018 aplicada, banco preservado):
  - `qa-lote03.spec.ts`: 7 aprovados (repetidos com `qa-lote02` e `qa-conhecimento` depois das correções da revisão final: 15 de 15), cobrindo os testes 1 a 12 do pedido (colunas e situação; resposta na base, rolagem e envio humano; atendente só sugere; administrador aprova e o item aparece no Conhecimento; supervisor sem alto risco; isolamento entre empresas por 404; Ctrl + clique e seleção múltipla; ajuda por mouse, teclado e toque);
  - regressão (teste 13): `laboratorio`, `qa-conhecimento`, `qa-lote01`, `qa-lote02` com 24 aprovados e 1 pulado (exige o motor simulado); `evidencias` (`EVIDENCIAS=1`) com 4 aprovados.
  - Capturas em `.local/laboratorio/evidencias/qa-lote03/` (fora do Git).
- **Revisão final:** `docs/desenvolvimento/revisoes/2026-12-16-qa-lote03.md`.

## 9. Problemas e retrabalho

- O formulário de resposta e o campo tinham o mesmo nome acessível ("responder ao cliente"); o e2e de evidências achou a ambiguidade, e o formulário passou a se chamar "formulário de resposta". Achado e corrigido antes do PR, sem retrabalho registrado.
- Dois testes de integração liberavam a conversa no mesmo instante da mensagem (relógio falso parado), o que nunca acontece de fato; o relógio passou a avançar antes da liberação, sem mudar a regra.
- O e2e `evidencias` 1 (atendimento automático em duas janelas) não passa no laboratório atual: a política em vigor está com o aviso de encaminhamento desligado, então o cliente simulado não recebe mensagem depois do bloqueio. Não é efeito deste lote (nenhuma mudança no envio); fica como limitação no relatório.
- Na primeira execução depois das correções da revisão final, um e2e do QA-14 (atendente, supervisor e outra empresa) falhou uma vez; passou sozinho e em duas execuções completas seguidas. Fica registrado como intermitente, sem causa identificada no código do lote.
- Limites aceitos na revisão final (registro em `revisoes/2026-12-16-qa-lote03.md`):
  - com o trabalhador da IA parado, a mensagem na fila continua na coluna da secretária, com o tempo de espera real à vista (seguranca 2; MEL-041);
  - "anterior à liberação" compara horários do servidor e do WhatsApp, só para exibição (seguranca 4);
  - resposta humana ainda na fila depois da liberação aparece como "resposta na fila de envio" na coluna da secretária por até 10 min (guardião 2).
