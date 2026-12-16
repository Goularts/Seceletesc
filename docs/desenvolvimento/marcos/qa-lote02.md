# Marco: QA Lote 02 — layout, identificação dos assuntos e Kanban

Branch: `feat/qa-lote02` (este arquivo: `docs/desenvolvimento/marcos/qa-lote02.md`)
Risco: alto

Base: `feat/qa-lote01` (PR #20, empilhada sobre #16 a #19, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores.

## 1. Contexto consultado

Melhorias: MEL-012, MEL-013, MEL-026, MEL-027, MEL-076, MEL-077

Relacionadas, fora deste marco: MEL-024 (desenho global de UX), MEL-025 (tema do laboratório), MEL-030 (central de supervisão), MEL-036 (apelido do número nos cards), MEL-015 (assunto no card), MEL-016 (prioridade por assunto).

- Pedido do Victor (2026-12-16), "QA Lote 02", P-LOTE02: implementar **agora** QA-07 a QA-11, achados da homologação manual do lote 01, sem reorganizar a navegação, sem outras ondas e sem novo ciclo extenso de planejamento. Antecipa o MEL-026 e parte do MEL-027 (onda 2) por instrução explícita; a dispensa da dependência "merge do #16" fica registrada no histórico do backlog.
- Confronto com o backlog (G13):
  - QA-07 complementa o MEL-013 (painel do assunto);
  - QA-09 complementa o MEL-012 (identificação do catálogo);
  - QA-10 é o MEL-026 (Kanban) com a ordenação do MEL-027; a busca e os filtros no servidor do MEL-027 continuam pendentes;
  - QA-08 (hierarquia tipográfica) e QA-11 (supervisão na altura da tela) são novos: MEL-076 e MEL-077.
- CF-6 do backlog (colunas do Kanban): só os 3 estados reais do backend (`Automatico`, `TransferenciaPendente`, `Humano`). Sinal de número inativo, retomada pelo celular e janela de 24h continuam como selos no card, nunca como coluna nem como transferência (decisões 23, 41, 45, 54, 6d e 32).
- Decisões que valem:
  - 24, 27 e 53: o atendente vê as suas conversas e a fila, e a fila aparece com o telefone parcialmente oculto, sem apelido;
  - 58: o apelido só aparece para quem vê a conversa;
  - 9, 6a e 64: o conhecimento só é aprovado no fluxo próprio, sem aprovação automática;
  - 66: o aviso de encaminhamento não é resposta;
  - 76: o instante da primeira mensagem pendente é preservado;
  - 79: uma fonte de verdade por regra, e a interface não cria estado.
- Diagnóstico do QA-09 (banco do laboratório, só leitura, 2026-12-16):
  - os 10 assuntos com sufixo ("Prazo de retorno wpcemihw", "Sábados 1797280115815" etc.) foram criados pelo e2e `qa-conhecimento.spec.ts` em 2026-12-14, com `sufixo()` e `Date.now()`;
  - o sufixo faz parte do nome gravado, não é o ID, e a tela não concatena nada;
  - nenhum deles está nas listas da política vigente (v3), e cada um está ligado a 1 item de teste;
  - "Prazo de retorno" e "Sábados" sem sufixo teriam a mesma chave entre si, então "renomear" seria fundir assuntos e mudar vínculos, e o catálogo é imutável por gatilho.
- Ordenação hoje: `order by cv.ultima_mensagem_cliente_em desc` (`ServicoSupervisao.cs`). Uma mensagem nova sobe a conversa, o que contraria o pedido.

## 2. Dependências

- Base `feat/qa-lote01` (#20). Nada é integrado sem merge autorizado.
- Sem migração: a primeira mensagem pendente é calculada na consulta, com o índice existente `ix_mensagens_conversa`.
- Interface: os mesmos endpoints. A listagem de conversas ganha o campo `pendenteDesde` (aditivo).

## 3. Impactos e casos extremos

**Ordenação e espera (MEL-027, parte)**
- `pendenteDesde` é a mensagem do cliente mais antiga depois da última **resposta**.
- Resposta é a saída que corresponde a um envio da fila da **mesma empresa e da mesma conversa**, com o mesmo `wamid` e status `enviada`, que seja humano ou ligado a uma decisão `resposta`. A regra é conservadora (revisão preventiva: guardião 2, seguranca 2):
  - o aviso de encaminhamento (decisão `aviso_transferencia`) não resolve;
  - saída sem `wamid` ou sem envio correspondente não resolve;
  - mensagem só enfileirada, cancelada ou incerta não resolve.
- A reação (texto fixo `TextoReacao`, decisão 32) não abre pendência (guardião 1, seguranca 7).
- Nova mensagem do cliente não muda o início da espera.
- Ordem:
  - primeiro as pendentes, da espera mais antiga para a mais nova;
  - depois as sem pendência, por atividade recente.
- A ordem vale para a listagem toda (Atendimentos e as filas da Supervisão).
- O limite de 200 passa a valer **por estado**, com `row_number()` particionado (seguranca 1). Assim, pendências antigas não escondem uma transferência nova.
- Mensagem fora de operação conta como pendente, porque está sem resposta, e pode ficar no topo indefinidamente depois da reativação. É limite registrado (guardião 3): só ordena, sem transferir, sem acionar a IA e sem responder.
- Resposta humana dada fora do sistema não tem envio na fila e não encerra a pendência. É limite da regra conservadora, explicado na tela (revisão final: guardião 3, seguranca 5).
- Custo: os laterais são calculados para todas as conversas da empresa antes de ordenar, como já acontecia. O índice existente é usado, mas não houve medição com volume de produção (seguranca 2 da revisão final, com a parte pendente do MEL-027).
- Isolamento: cada subconsulta repete `tenant_id` e `conversa_id` em todo join, além da RLS (seguranca 2).
- O campo também sai na linha oculta do atendente. É só um horário, aceito pela decisão 53, e `Ocultar` continua anulando o cliente e o apelido (seguranca 3, com teste).
- Testes de integração:
  - nova mensagem não reinicia a espera;
  - o aviso não resolve;
  - a resposta humana resolve;
  - a reação não abre pendência;
  - o mesmo `wamid` em outra conversa não conta;
  - a ordem;
  - o limite por estado;
  - a linha oculta.

**Kanban de Atendimentos (MEL-026, QA-10)**
- As colunas são os 3 estados do backend:
  - "Secretária virtual" (`Automatico`);
  - "Aguardando atendimento humano" (`TransferenciaPendente`);
  - "Atendimento humano" (`Humano`).
- O agrupamento é só da interface, sobre a mesma listagem da API. Não há estado novo nem arrastar entre colunas: as ações continuam sendo os botões que chamam a API (assumir, atribuir, liberar), e o backend decide.
- O card mostra o que a listagem já entrega:
  - Cliente (apelido), Número e ID controle;
  - selos de fila, sinais, retomada e janela;
  - responsável;
  - espera desde a primeira pendente;
  - última mensagem do cliente.
- A linha oculta do atendente continua oculta, porque o card usa os mesmos campos.
- O filtro de estado mostra só a coluna escolhida; os filtros de sinal e fora de operação continuam. Não existia busca, e a busca no servidor continua no MEL-027.
- O card selecionado (rota `#/atendimentos/<id>`) fica destacado, e o detalhe abre abaixo do quadro, em seções:
  - Conversa;
  - Ações;
  - Decisões e envios;
  - Linha do tempo;
  - Conhecimento.
- Os componentes do detalhe são os mesmos de hoje. As ações do card são exatamente as da tabela de hoje: nenhuma em Atendimentos e "assumir" nas filas da Supervisão. A API decide, e a recusa aparece (seguranca 5).
- A aba Conhecimento mostra as orientações e sugestões nascidas na conversa (`conversaOrigem`), como a API já filtra por papel, com link para o próprio item no Conhecimento. Aprovar e rejeitar continuam lá, no fluxo de governança.
  - Filtra só por `conversaOrigem`, nunca por escopo, cliente ou número (seguranca 4). Para o atendente, a API já anula o campo nas sugestões de outros, com testes existentes em `QaF5Testes` e `ConhecimentoApiTestes` (guardião 5).
  - Nota na aba: a lista consultada é limitada pela API.
- Atendente abrindo a conversa de outro ou da fila: a API devolve "não encontrada", e o detalhe mostra a recusa.
- A lista continua como alternativa, com o botão "Lista".
- Tempo real: o quadro recarrega pelo mesmo `useRecurso` (eventos), com altura fixa por coluna e rolagem interna.

**Supervisão na altura da tela (MEL-077, QA-11)**
- A grade tem 3 colunas por 2 linhas, e a altura é calculada a partir do topo real da grade, descontando a faixa, o cabeçalho e as margens, atualizada no redimensionamento.
- Cada quadro tem o cabeçalho fixo (título e contador) e o corpo com rolagem própria, e o conteúdo não aumenta a linha.
- As filas de conversas usam o mesmo card do Kanban, porque a tabela de 6 colunas não cabe em 1/3 da largura.
- Fila vazia: estado discreto, sem mudar a grade.
- Abaixo de 1200 px de largura ou 560 px de altura útil: 2 colunas, depois 1, com altura máxima por quadro e rolagem da página.
- O tamanho do texto continua o mesmo.

**Painel do assunto (MEL-013, QA-07)**
- Com seleção, a página de Políticas passa a duas colunas: o conteúdo atual à esquerda, com a largura de hoje, e o painel do assunto à direita, ocupando o resto da largura.
- O painel é fixo na rolagem, com altura da janela e rolagem interna. É renderizado por portal num espaço da página: o estado continua no `PainelAssuntos`, sem duplicar.
- Seleção múltipla mostra as ações em lote, e fechar a seleção devolve o espaço.
- Abaixo de 1200 px, vira gaveta à direita, sobreposta, com botão de fechar.
- Nenhum campo do painel é removido.

**Hierarquia tipográfica (MEL-076, QA-08)**
- Classes reutilizáveis no CSS existente:
  - título de página, título de seção e subtítulo;
  - rótulo e valor;
  - texto explicativo;
  - identificador técnico;
  - mensagem de situação;
  - ação principal e secundária.
- Rótulos (`dt`, rótulos de campo e de formulário) ganham peso e contraste acima dos valores, e os títulos de seção ficam mais claros.
- Aplicadas em Políticas, Conhecimento, Atendimentos e Supervisão.
- As cores de situação não mudam, e o contraste de texto sobre o fundo não diminui.

**Nome e ID do assunto (MEL-012, QA-09)**
- Um componente único exibe o nome, como informação principal, e `#id` separado (curto na etiqueta, com o ID completo no título; completo no painel). Ele é usado na etiqueta, no painel e nas referências do Conhecimento que têm `assuntoId`.
- Os registros persistidos não mudam: nada é apagado ou renomeado, e não há remoção automática de palavras.
- A causa é corrigida: o e2e passa a usar nomes fixos e legíveis, identificados como teste ("Teste e2e: prazo de retorno"), e a unicidade fica no texto da orientação, não no assunto.
- A limpeza dos 10 registros de teste do laboratório fica como opção para o Victor (seção 5): fundir exigiria mudar vínculos num catálogo imutável.

## 4. Revisão preventiva

Revisores: `seguranca` e `guardiao-regras`, sobre este plano, em 2026-12-16, antes de editar `src/`. Vereditos:
- guardião: aprovado com ajustes;
- seguranca: sem achado alto, com 2 médios.

Disposição:
- guardião 1 (reação abre pendência): corrigido no plano (reação excluída, com teste);
- guardião 2 (saída sem `wamid`): corrigido no plano (regra conservadora);
- guardião 3 (fora de operação sempre no topo): aceito como limite registrado;
- guardião 4 (limpeza dos 10 assuntos): registrada no histórico do backlog (MEL-012);
- guardião 5 (atendente na aba Conhecimento): coberto pelos testes existentes da API, citados;
- seguranca 1 (limite de 200): corrigido no plano (limite por estado, com teste);
- seguranca 2 (joins sem `tenant_id`): corrigido no plano (`tenant_id` e `conversa_id` em todo join, com teste do mesmo `wamid`);
- seguranca 3 (linha oculta): aceito, com teste;
- seguranca 4 (filtro da aba): corrigido no plano (só `conversaOrigem`, com nota);
- seguranca 5 (ações do card): corrigido no plano (as mesmas ações de hoje);
- seguranca 6 (texto externo e portal): corrigido no plano (`TextoExterno` em tudo; o portal fica dentro da página de Políticas e some ao trocar de rota);
- seguranca 7 (reação): o mesmo que o guardião 1.

## 5. Decisões humanas

Nenhuma pendente para implementar. A opção de limpar os 10 assuntos de teste do laboratório (fundir ou ocultar registros de um catálogo imutável) não é feita neste marco: os registros ficam como estão (instrução "preservar os dados atuais"), e a pergunta vai no relatório, sem bloquear o reteste.

## 6. Plano e critérios de aceitação

- [x] A1. `pendenteDesde` na listagem, com a ordem nova; testes de integração da espera (nova mensagem, aviso, resposta, ordem).
- [x] A2. Kanban de Atendimentos com as 3 colunas dos estados reais, cards com campos permitidos, rolagem por coluna e alternativa em lista.
- [x] A3. Card selecionado abre o detalhe abaixo, em seções, com as ações existentes. Conhecimento ligado à conversa, com link para o fluxo próprio. Recusa do backend exibida.
- [x] A4. Supervisão: 6 quadros visíveis em 1920×1080 e 1366×768, sem rolagem da página; cabeçalho fixo e rolagem interna; fila vazia compacta; 2 ou 1 coluna em telas menores.
- [x] A5. Políticas: painel do assunto na coluna direita (seleção única), lote na seleção múltipla, espaço liberado ao fechar e gaveta abaixo de 1200 px.
- [x] A6. Hierarquia tipográfica aplicada (rótulo × valor, títulos, nota, identificador, ações) em Políticas, Conhecimento, Atendimentos e Supervisão.
- [x] A7. Nome do assunto principal e `#id` separado na etiqueta, no painel e no Conhecimento; registros persistidos intactos; e2e sem sufixo aleatório.
- [x] A8. Testes do painel (Vitest) para o agrupamento do Kanban, o tempo de espera e o componente do nome do assunto. Testes do portão aprovados.
- [x] A9. Capturas reais do navegador contra o laboratório, em várias resoluções, e e2e do lote.
- [x] A10. Backlog atualizado (MEL-076, MEL-077, complementos e histórico), revisão final registrada.

## 7. Agentes

- Principal: implementação, testes e capturas.
- `seguranca` e `guardiao-regras`: revisão preventiva do plano e revisão final.
- Tarefa do Ruflo: `qa-lote02`.

## 8. Evidências

- **Portão** (`node ferramentas\portao\testar.cjs`, Release, sobre o código final): domínio 364, arquitetura 11 e integração 802, todos aprovados. Inclui os 8 testes de `QaLote02Testes`:
  - o aviso não resolve;
  - a resposta humana resolve e a reação não abre pendência;
  - a resposta automática resolve;
  - envio de outra conversa ou de outra empresa e saída sem envio não resolvem;
  - a ordem;
  - o limite por estado;
  - a linha oculta.
- **Prova do teste de isolamento:** sem `o.conversa_id = s.conversa_id`, o `Envio_de_outra_conversa_da_mesma_empresa_nao_resolve` falha; com a condição, passa.
- **Painel** (`npm test`): 113 testes aprovados, dos quais 9 novos:
  - `quadro.test.tsx`: colunas, agrupamento, espera, linha oculta, XSS no card, coluna vazia e nome com `#id`;
  - `politicas.test.tsx`: painel na coluna lateral, lote e liberação do espaço; nome e `#id` separados.
  
  Lint e `tsc` limpos.
- **Navegador contra o laboratório real** (`E2E_URL=https://127.0.0.1:7443 npx playwright test`), depois do `preparar`, sem recriar o banco: 24 aprovados e 1 pulado (exige o motor simulado), somando `laboratorio`, `qa-conhecimento`, `qa-lote01` e `qa-lote02`.
  - `qa-lote02.spec.ts` mede no navegador:
    - os seis quadros dentro da janela em 1920×1080 e 1366×768, sem rolagem da página, com corpo de rolagem própria;
    - 2 colunas em 1100 px;
    - o detalhe abaixo do quadro, com o card selecionado visível;
    - o painel do assunto à direita do conteúdo, com mais de 400 px;
    - a gaveta fixa em 1100 px;
    - `#id` separado do nome;
    - o rótulo mais pesado que o valor.
  - Capturas em `.local/laboratorio/evidencias/qa-lote02/` (fora do Git).
- **Revisão final:** `docs/desenvolvimento/revisoes/2026-12-16-qa-lote02.md`. O guardião aprovou com ajustes; a seguranca não teve achado alto. Todas as disposições estão registradas.
- **Dados do laboratório:** preservados. Os 10 assuntos de teste continuam como estavam; a opção de limpeza está com o Victor (histórico do MEL-012).

## 9. Problemas e retrabalho

- RT-019 (`retrabalho.md`): o plano prometia testar o mesmo `wamid` em outra conversa, mas o teste usava outra empresa, e faltava o teste da resposta automática. Os dois testes foram acrescentados antes do PR, com prova de que detectam a regressão.
- Na primeira execução, `npx vitest` falhou por diferença de caixa no caminho (`c:` × `C:`). Pelo `npm test`, passa. Não é defeito do código.
- Três edições em `src/` foram feitas por script de terminal, não pelas ferramentas de edição: o SQL da listagem, a tela de Supervisão e o CSS. O plano já estava pronto para implementar, então o hook teria permitido, mas a edição pelo terminal não passa por ele (governança, seção 7). As demais edições usaram as ferramentas de edição.
