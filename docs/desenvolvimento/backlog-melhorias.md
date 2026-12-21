# Backlog de melhorias do Seceletesc

Fonte oficial e versionada de **toda** melhoria do produto: o que foi pedido, decidido, implementado, homologado, adiado ou superado. Criado em 2026-12-13 a partir da auditoria pedida pelo Victor ("Reorganização do QA e gestão permanente de melhorias").

O backlog **não substitui** os registros que já existem; aponta para eles:

| O quê | Fonte de verdade |
|---|---|
| decisões e pendências funcionais | `docs/project-context.md` |
| regras do produto | `docs/business-rules/` |
| plano, critérios e evidências de cada marco | `docs/desenvolvimento/marcos/` |
| observações do QA funcional (atual × esperado × causa) | `docs/laboratorio/qa-homologacao.md` |
| desenho do QA-01A, QA-01B e QA-02A | `docs/laboratorio/qa-01a-01b-02a-desenho.md` |
| revisões, regressões e retrabalho | `docs/desenvolvimento/revisoes/`, `regressoes.md`, `retrabalho.md` |

A memória do Ruflo guarda uma cópia para busca (namespace `melhorias`). Em divergência, vale este arquivo.

## 1. Como usar (procedimento permanente)

| Momento | O que fazer |
|---|---|
| Chega uma solicitação | procurar no índice (seção 5) e nas decisões; se já existe, **vincular** ao registro (linha no histórico); se é nova, criar `MEL-nnn` com a solicitação original resumida, a data e a origem |
| Sobreposição parcial | manter o registro principal; acrescentar os requisitos novos com a origem; separar só se a entrega ou a decisão forem diferentes |
| Conflito com decisão ou pedido anterior | registrar na seção 6 com as alternativas; **não resolver sozinho** o que mudar regra de negócio (vai para a consulta consolidada, G4) |
| Planejar um marco | citar os `MEL` cobertos na seção 1 do plano do marco; passar os itens para **Planejada** |
| Implementar | **Em implementação**, com branch; mudança de escopo vira linha no histórico |
| Testes e revisão aprovados | **Aguardando homologação**, com commits, testes e o roteiro de homologação |
| Homologação do Victor | **Homologada** (com data e observações) ou volta para **Em implementação** com o achado |
| Merge autorizado e homologada | **Concluída** |
| Regressão depois de concluída | o registro volta para **Em implementação** com a linha `REG-nnn` no histórico; nada é apagado |
| Fim de cada marco | conferir os `MEL` do marco e os pendentes relacionados (seção 7) |

Nenhum registro é apagado. Duplicado, superado ou incorporado continua no arquivo, com a situação e o destino.

## 2. Situações

Os 14 estados sugeridos foram reduzidos a 11. "Em análise" virou nota em **Registrada**. "Pronta para implementação" é **Planejada** com o plano do marco pronto, e isso o portão já confere. "Em revisão e testes" é parte de **Em implementação**, porque a seção 8 do plano registra os testes e a revisão.

| Situação | Quando |
|---|---|
| Registrada | pedido conhecido, ainda sem desenho ou sem prioridade |
| Aguardando decisão | depende de decisão do Victor (item em "Decisões pendentes" ou consulta consolidada) |
| Planejada | desenho aprovado ou decisões tomadas; pode entrar num marco |
| Em implementação | marco aberto, código em andamento, revisão ou testes |
| Aguardando homologação | implementado e testado; falta o uso real pelo Victor no laboratório |
| Homologada | o Victor confirmou no uso real |
| Concluída | homologada (quando houver interface ou comportamento) **e** integrada na `master` com autorização |
| Bloqueada | depende de algo externo (Meta, infraestrutura, cliente) |
| Adiada | decidido deixar para depois, com motivo |
| Incorporada | absorvida por outro `MEL` (indicado) |
| Superada | substituída por decisão posterior (indicada) |

**CI verde não é homologação.** Testes automatizados não são homologação.

## 3. Prioridades

| Prioridade | Critério |
|---|---|
| P1 | bloqueia a homologação do MVP conversacional ou o fechamento do que já está pronto |
| P2 | próxima onda: experiência operacional diária ou decisão já tomada esperando execução |
| P3 | planejado, depende de P1 ou P2, ou de desenho de UX |
| P4 | futuro, depende de fator externo ou de decisão ainda não pedida |

## 4. Temas

IA (inteligência artificial) · COM (comunicação conversacional) · POL (políticas e autonomia) · ASS (assuntos e tratamentos) · CON (gestão do conhecimento) · UX (UX/UI e navegação) · ATD (atendimentos) · SUP (supervisão humana) · EMP (cadastros empresariais) · NUM (números de atendimento) · CLI (gestão de clientes) · NOT (notificações) · IND (indicadores e análises) · SEG (segurança e permissões) · INF (infraestrutura e desempenho) · INT (integrações) · TST (testes e homologação) · GOV (governança e desenvolvimento).

## 5. Índice

Linha de base, anterior ao laboratório: F0 a M2 (núcleo de envio, supervisão pela API, conhecimento, papéis, WhatsApp sem número real, contas por empresa, conversa por número, webhook e filas) estão **integrados na `master`** (PRs #2 a #15, com merge autorizado). Na época eram só API, sem interface, então não há homologação de interface a registrar. Resumo em `plano-tecnico.md`, seção 5a. O backlog começa no laboratório (F5).

**Origens abreviadas** (pedidos do Victor):
- P-F5: 2026-12-03, "Encerramento da M2 e desenvolvimento da F5 MVP";
- P-F5b: 2026-12-03, "Aprovação do planejamento e início da F5 MVP";
- P-QA: 2026-12-08, "QA funcional e homologação progressiva";
- P-QAc: 2026-12-09, "Complementação do QA: estrutura empresarial";
- P-ABR: 2026-12-10, "Complementação do QA: seleção de abrangência";
- P-MVP: 2026-12-10, "Priorização do MVP funcional e integração de inteligência real";
- P-POL: 2026-12-12, "página de políticas";
- P-MEL: 2026-12-13, "Reorganização do QA e gestão permanente de melhorias";
- P-MEL2: 2026-12-14, "Aprovação da gestão de melhorias e reorganização das próximas etapas";
- P-MEL2b: 2026-12-14, "Regularização das branches e avanço para homologação";
- P-AVAL: 2026-12-14, "Avaliação da entrega e decisões consolidadas" (U1 a U6, decisões 74 a 79).

**Branches ainda sem merge** (pilha; diagnóstico completo em MEL-061). Todas enviadas por push comum em 2026-12-14, sem reescrita:
- `feat/f5-laboratorio`: PR #16 → `master`, fora do rascunho; critérios do plano todos marcados; sem autorização de merge;
- ← `feat/mvp-secretaria-ia`: PR #17 (rascunho) → `feat/f5-laboratorio`;
- ← `feat/politicas-painel`: PR #18 (rascunho) → `feat/mvp-secretaria-ia`;
- ← `docs/backlog-melhorias`: PR #19 (rascunho) → `feat/politicas-painel`; este backlog e o portão integrado.

| Id | Título | Tema | Situação | Prior. | Origem |
|---|---|---|---|---|---|
| MEL-001 | Motor de IA como plug-in substituível | IA | Aguardando homologação | P1 | P-F5 §13, P-MVP §1 e §3 |
| MEL-002 | Ollama local e escolha do modelo | IA | Aguardando homologação | P1 | P-MVP §2, decisão 67 |
| MEL-003 | Provedor e modelo por empresa; provedores externos | IA | Adiada | P4 | P-MVP §3 |
| MEL-004 | Manifesto de hash de todos os arquivos do Ollama | IA | Adiada (junto com MEL-052, onda 2) | P3 | revisão mvp-ia (seguranca 8) |
| MEL-005 | Conhecimento não usado: diagnóstico e aviso "a IA não vai usar" | IA | Aguardando homologação | P1 | P-MVP §5 |
| MEL-006 | Tipos de resposta: social, informativa, esclarecimento, encaminhamento | COM | Aguardando homologação | P1 | P-MVP §4, decisões 65, 66, 68, 69 |
| MEL-007 | Comunicação: identidade de comunicação configurável pela empresa | COM | Planejada (conceito: decisões 70 e 74; protótipo P2 em avaliação). Lacuna do validador corrigida no PR #17 (2026-12-15) | P3 | P-MVP §1, P-MEL §9, P-MEL2 §4, P-AVAL §1, P-HOM1 §2 |
| MEL-008 | Afirmação sem número na resposta informativa (limite de detecção) | COM | Registrada | P3 | revisão mvp-ia (guardiao 8) |
| MEL-009 | Página de Políticas para o administrador | POL | Aguardando homologação | P1 | P-POL |
| MEL-010 | Leitura da política por todos os papéis da empresa | POL | Planejada (API já conforme, decisão 73; falta a tela de leitura, desenho na onda 1) | P3 | revisão politicas-painel (S11), P-MEL2b §4 |
| MEL-011 | Calibragem dos termos de compromisso no piloto | POL | Registrada | P4 | decisões 20 e 25 |
| MEL-012 | Catálogo de assuntos com identificador único | ASS | Aguardando homologação (lote 01; nome e #id separados no lote 02) | P2 | P-ABR §5, decisão 64, P-LOTE01 QA-02 |
| MEL-013 | Configuração por assunto sem prompt técnico | ASS | Aguardando homologação (parcial: painel do assunto no lote 01, coluna lateral no lote 02) | P2 | P-QA §4, P-MEL §9, pergunta de 2026-12-08, P-LOTE01 QA-02 |
| MEL-014 | Avisos de encaminhamento por assunto | ASS | Planejada (conceito) | P3 | P-QA §4 |
| MEL-015 | Assunto visível: sugerido pela IA × confirmado por humano | ASS | Aguardando homologação (parcial: classificação contextual e auditoria no lote 01) | P3 | P-QA §4, P-LOTE01 QA-02 |
| MEL-016 | Prioridade por assunto | ASS | Planejada (decisão 76; estratégia no planejamento) | P3 | P-QA §4, P-AVAL §4 |
| MEL-017 | Esclarecimento configurável por assunto | ASS | Registrada | P3 | P-QA §4 |
| MEL-018 | Conhecimento por assunto com histórico, edição, aprovação e revogação (QA-02) | CON | Aguardando homologação | P1 | P-QA §3.1, §3.2 |
| MEL-019 | Erro 422 e seletores sem GUID (QA-02.4 e QA-02.5) | CON | Aguardando homologação | P1 | P-QA §3.4, §3.5 |
| MEL-020 | Escopos unificados na tela (QA-02A) | CON | Planejada | P2 | P-QAc §3, decisão 62 |
| MEL-021 | "A quem se aplica este conhecimento?", seletores com busca e resumo | CON | Planejada | P2 | P-ABR §1 a §4 |
| MEL-022 | Precedência e substituição declarada (`FonteSuperada`) | CON | Planejada | P2 | P-QAc §4, P-ABR §5, decisões 63 e 64 |
| MEL-023 | Escopo por ID controle | CON | Planejada | P3 | decisão 59 |
| MEL-024 | Planejamento global de UX/UI | UX | Em implementação (desenho aprovado conceitualmente, decisão 79; protótipos P1 e P2 entregues para avaliação em 2026-12-15) | P2 | P-MEL §9, P-MEL2 §8, P-HOM1 §3 a §5 |
| MEL-025 | Interface do laboratório: navegação, tema, faixa sandbox, componentes | UX | Aguardando homologação | P1 | P-F5 §7 |
| MEL-026 | Atendimentos em Kanban | ATD | Aguardando homologação (lote 02, `feat/qa-lote02`) | P2 | P-MVP §8 (Etapa C) |
| MEL-027 | Ordenação pela primeira mensagem pendente; busca e filtros no servidor | ATD | Aguardando homologação (parcial: espera e ordem no lote 02; busca e filtros no servidor pendentes) | P2 | P-MVP §9 (Etapa C) |
| MEL-028 | Simulador de clientes com janelas | ATD | Aguardando homologação | P1 | P-F5 §8 |
| MEL-029 | Disparador de mensagens e cenários | ATD | Aguardando homologação | P2 | P-F5 §9 |
| MEL-030 | Central de supervisão na interface | SUP | Aguardando homologação | P1 | P-F5 §10 |
| MEL-031 | Linha do tempo técnica por mensagem | SUP | Aguardando homologação | P2 | P-F5 §12 |
| MEL-032 | Retomada: responder mensagens do período humano? | SUP | Aguardando decisão | P3 | pendência de project-context |
| MEL-033 | Mensagens que não são texto (mídia, áudio, edição) | SUP | Aguardando decisão | P3 | pendência de project-context |
| MEL-034 | Mensagem após a liberação com horário anterior | SUP | Aguardando decisão | P4 | pendência de project-context (F4.5) |
| MEL-035 | Minha empresa (QA-01A) | EMP | Aguardando homologação (parcial: cadastro obrigatório no lote 01) | P2 | P-QAc §1, decisão 60, P-LOTE01 QA-01 |
| MEL-036 | Números de atendimento (QA-01B), com apelido do número nas telas | NUM | Planejada | P2 | P-QAc §2, decisão 61 |
| MEL-037 | Nomenclatura ID controle, Número e Cliente (QA-01) | CLI | Aguardando homologação | P1 | P-QA §2 |
| MEL-038 | Apelido do cliente | CLI | Aguardando homologação | P1 | P-QA §2, decisão 58 |
| MEL-039 | Número de cliente compartilhado ou reciclado | CLI | Aguardando decisão | P4 | pendência de project-context |
| MEL-040 | Mensagens operacionais específicas na interface | NOT | Registrada | P2 | P-MVP §7 (Etapa B) |
| MEL-041 | Enfileirada, enviada, entregue e falha distintas na interface | NOT | Aguardando homologação (parcial: envio na fila e envio incerto no card, lote 03; falha de entrega pendente) | P2 | P-MVP §7 (Etapa B), P-LOTE03 QA-12 |
| MEL-042 | Central de notificações operacionais | NOT | Aguardando homologação (parte entregue na F5); restante na onda 2 | P3 | P-F5 §11 |
| MEL-043 | Painel analítico com indicadores definidos | IND | Aguardando homologação | P2 | P-F5 §11 |
| MEL-044 | Desempenho do motor na interface | IND | Aguardando homologação (parte entregue na mvp-ia); restante na onda 2 | P2 | P-MVP §6 e §11 (Etapa B) |
| MEL-045 | Avaliação humana da qualidade das respostas | IND | Planejada (decisão 77; depende de MEL-047) | P3 | P-F5 §11, P-MVP §12, P-AVAL §5 |
| MEL-046 | Autenticação de produção e login do operador | SEG | Aguardando decisão | P4 | decisões 30 e 38 |
| MEL-047 | Retenção, auditoria e LGPD | SEG | Aguardando decisão | P3 | pendência de project-context; P-F5 §2 |
| MEL-048 | Endereço sem CEP como dado protegido | SEG | Aguardando decisão | P3 | pendência de project-context (F4.5) |
| MEL-049 | Fluxo seguro para documentos de identificação | SEG | Aguardando decisão | P4 | decisão 26 |
| MEL-050 | Categorias de dados protegidos e quem as vê no painel | SEG | Aguardando decisão | P4 | pendência de project-context |
| MEL-051 | Interface recompilada quando desatualizada; Ollama conferido no `iniciar` | INF | Aguardando homologação | P1 | P-MVP §10 |
| MEL-052 | `iniciar` avisa sobre migração pendente | INF | Registrada | P2 | falha de 2026-12-12 (migração 0015) |
| MEL-053 | Riscos remanescentes da M2 | INF | Registrada (acompanhamento) | P3 | P-F5 §2 |
| MEL-054 | Concorrência do trabalhador da IA | INF | Registrada | P3 | plano mvp-ia, seção 4 |
| MEL-055 | M3: Embedded Signup e verificação real | INT | Bloqueada | P4 | decisão 34, plano técnico 4.13 |
| MEL-056 | M4: ciclo de vida da conta e da credencial | INT | Bloqueada | P4 | plano técnico 4.13 |
| MEL-057 | M5: correlação ponta a ponta e auditoria do cadastro | INT | Bloqueada | P4 | plano técnico 4.13 |
| MEL-058 | Templates fora da janela de 24h | INT | Bloqueada | P4 | decisão 32 |
| MEL-059 | Coexistência do app com a Cloud API | INT | Adiada | P4 | decisões 31 e 34b |
| MEL-060 | Hospedagem de produção com HTTPS | INF | Bloqueada | P4 | decisão 30, estado-do-projeto |
| MEL-061 | Fechamento do PR #16 (e2e, capturas, critérios, push) | TST | Aguardando homologação (feito; falta o merge autorizado) | P1 | P-QA §6, plano f5 |
| MEL-062 | Primeira conversa real (A10) e CI da pilha (A12) | TST | Aguardando homologação (em homologação: R1 aprovado em 2026-12-15; R2 a R4 aguardam a avaliação) | P1 | P-MVP §11 e §12, P-HOM1 §1 |
| MEL-063 | Homologação dos módulos QA-03 a QA-07 | TST | Registrada | P3 | P-QA §1 |
| MEL-064 | Piloto com a primeira empresa (F7) | TST | Bloqueada | P4 | plano técnico §5 |
| MEL-065 | Backlog e Supervisor de Melhorias | GOV | Aguardando homologação | P1 | P-MEL, P-MEL2 §1 e §3 |
| MEL-066 | Backlog verificado pelo portão e pelo Ruflo | GOV | Aguardando homologação | P2 | P-MEL §10, P-MEL2 §2 |
| MEL-067 | Registros desatualizados; portão com branches empilhadas | GOV | Aguardando homologação (portão e registros atualizados em 2026-12-14) | P1 | auditoria P-MEL, P-MEL2 §7 |
| MEL-068 | Preservação sanitizada das solicitações | GOV | Homologada (aceite pela decisão 72; sem interface; concluída ao integrar na master) | P2 | auditoria P-MEL, P-MEL2b §3 |
| MEL-069 | Gestão de usuários e papéis | SEG | Planejada (decisão 75; depende de MEL-046) | P4 | P-AVAL §2 |
| MEL-070 | Área exclusiva do laboratório, controlada pelo backend | UX | Planejada (decisão 78; onda 2, com o menu novo) | P2 | P-AVAL §6 |
| MEL-071 | Assuntos cadastrados em atendimento: origem, ID real e situação | ASS | Aguardando homologação (lote 01) | P2 | P-LOTE01 QA-03 (2026-12-16) |
| MEL-072 | Caixa global "Enviar aviso padrão ao encaminhar" | POL | Aguardando homologação (lote 01) | P2 | P-LOTE01 QA-04 (2026-12-16) |
| MEL-073 | Classificações explicadas em três grupos; conhecimento de cliente | POL | Aguardando homologação (lote 01) | P2 | P-LOTE01 QA-05 (2026-12-16) |
| MEL-074 | Validade máxima e individual com controles claros | POL | Aguardando homologação (lote 01) | P2 | P-LOTE01 QA-06 (2026-12-16) |
| MEL-075 | Prazo máximo ampliado não devolve conhecimento ao uso sem reavaliação | CON | Planejada | P2 | decisão 80 (2026-12-16) |
| MEL-076 | Hierarquia tipográfica e visual reutilizável (rótulo × valor, títulos, notas, identificadores) | UX | Aguardando homologação (lote 02) | P2 | P-LOTE02 QA-08 |
| MEL-077 | Supervisão: seis quadros na altura da tela, com rolagem interna | SUP | Aguardando homologação (lote 02) | P2 | P-LOTE02 QA-11 |
| MEL-078 | Conhecimento a partir do atendimento conforme o papel (sugestão; aprovação explícita direta) | CON | Aguardando homologação (lote 03, `feat/qa-lote03`) | P2 | P-LOTE03 QA-14 (2026-12-16) |
| MEL-079 | Ajuda contextual acessível (mouse, teclado e toque) | UX | Aguardando homologação (lote 03, `feat/qa-lote03`) | P3 | P-LOTE03 QA-16 (2026-12-16) |
| MEL-080 | Termos, e-mails, CEPs e domínios como etiquetas, com validação por natureza | POL | Aguardando homologação (lote 04, `feat/qa-lote04`) | P2 | P-LOTE04 QA-17 (2026-12-16) |
| MEL-081 | Conhecimento em tabela consolidada (situação × uso pela IA, filtros, ordenação, paginação) e painel lateral fixo | CON | Aguardando homologação (lote 04, `feat/qa-lote04`) | P2 | P-LOTE04 QA-19 e QA-21 (2026-12-16) |
| MEL-082 | Agrupamento de solicitações semelhantes pelo significado, com revisão humana | CON | Aguardando homologação (parcial: classificação pelo Ollama superada pela decisão 81 b; requisitos seguem no MEL-084) | P2 | P-LOTE04 QA-20 (2026-12-16) |
| MEL-083 | Estado operacional único entre Políticas e Conhecimento (conhecimento, autonomia, uso efetivo) | CON | Aguardando homologação (lote 05) | P1 | P-LOTE05 QA-22 (2026-12-17) |
| MEL-084 | Agrupamento determinístico de solicitações e assuntos, com título legível e ajustes humanos | ASS | Aguardando homologação (lote 05) | P2 | P-LOTE05 QA-23 (2026-12-17), decisão 81 b e c |
| MEL-085 | Detalhe do Conhecimento: conteúdo e orientações × detalhes administrativos | CON | Aguardando homologação (lote 05) | P2 | P-LOTE05 QA-24 (2026-12-17) |
| MEL-086 | Orientações de resposta incrementais por conhecimento | CON | Aguardando homologação (lote 05) | P2 | P-LOTE05 QA-25 (2026-12-17), decisão 81 a |
| MEL-087 | Pacote de transferência técnica por lote (handoff para outro agente) | GOV | Aguardando homologação (lote 05) | P2 | P-LOTE05 QA-26 (2026-12-17) |
| MEL-088 | Continuidade entre agentes: entrada universal, estado operacional, mapa técnico, protocolo e prompt de retomada | GOV | Homologada (aprovada pelo Victor em 2026-12-21; concluída ao integrar na master) | P1 | P-CONT (2026-12-17) |

## 6. Duplicidades, sobreposições e conflitos

### Duplicidades e sobreposições (consolidadas, nada apagado)

| Pedidos | Destino |
|---|---|
| Pergunta de 2026-12-08: "classificação do que deve ser dito de acordo com cada informação recebida" | incorporada em MEL-013 e MEL-015 |
| Etapa B, "correção da atualização da interface", e Etapa B, "indicação da disponibilidade do motor" | já entregues na Etapa A (A7, A8): MEL-051 e MEL-044 |
| Etapa C, "atualização em tempo real" | o tempo real existe desde a F5 (MEL-030); no Kanban falta só aplicá-lo (MEL-026) |
| QA-01B, "apelido do número nas telas", e QA-02A.3, seletor de número com apelido | um registro só (MEL-036); MEL-021 e MEL-026 dependem dele |
| QA-02A.3, opção "Um número da empresa", e decisão 59 | MEL-023 |
| F5 §11 e Etapa B, "informações de desempenho" | MEL-044: um registro, com as duas origens |
| P-MVP §1, "assuntos disponíveis para classificação", e QA-03, "classificação visível" | MEL-012 (catálogo) e MEL-015 (exibição) são separados: catálogo e exibição são entregas diferentes |

### Conflitos entre pedidos e decisões

| Id | Conflito | Situação |
|---|---|---|
| CF-1 | P-QA (12-08) pediu para **não** definir número arbitrário de tentativas de esclarecimento; a decisão 65 (12-10) fixou **no máximo 2** | resolvido pela decisão posterior do Victor. O ajuste por assunto continua em MEL-017 |
| CF-2 | P-MVP §4 pediu para avaliar "comunicação contextualizada no encaminhamento"; a decisão 66 permite só o aviso aprovado | resolvido pela decisão 66. O caminho previsto são os avisos aprovados por assunto (MEL-014) |
| CF-3 | P-MVP §1 lista "orientações de comunicação" entre as entradas da IA; hoje a instrução é fixa no backend e não há decisão sobre a empresa configurar o tom | **resolvido pela decisão 70** (2026-12-14): a empresa configura a comunicação numa área própria, independente do provedor e do modelo, sem alterar políticas, autonomia, conhecimento, restrições, dados, encaminhamento nem permissões; o aviso de encaminhamento continua só o aprovado. Não autoriza ainda a implementação: entra no desenho da onda 1 (MEL-007, MEL-024) |
| CF-4 | P-QA §4: "não substituir exigências de dupla aprovação por simples autorização administrativa". Não há regra de dupla aprovação nos documentos. A página de Políticas (MEL-009) publica com uma aprovação do administrador, como a API já fazia desde a F2 | **resolvido pela decisão 71** (2026-12-14): não é exigência de duas pessoas; nenhum controle existente é removido. Investigação abaixo |

**Investigação do CF-4 (2026-12-14).** Procurado em `docs/`, `src/` e nas decisões 1 a 69: "dupla", "duas pessoas", "dois aprovadores", "segundo aprovador", "outra pessoa", autoria × aprovação no código.
- **Nenhuma decisão, regra ou trecho de código exige aprovação por duas pessoas distintas.** O `ServicoConhecimento.AprovarAsync` confere o papel (supervisor ou administrador; NEG, EXC, RES e CLI só administrador), não quem sugeriu.
- O que existe e pode ter originado a expressão:
  - **etapas separadas, não pessoas:** conexão, autorização operacional e ativação do envio (decisão 34d);
  - **duas camadas:** a aprovação humana do conhecimento e da política, e a validação determinística do backend no envio (invariante 6);
  - **confirmação explícita** das operações sensíveis (governança, seção 4);
  - **"outra pessoa"** aparece só no apelido do cliente: o atendente não sobrescreve o que outra pessoa definiu (decisão 58). É proteção de autoria, não dupla aprovação.
- Impacto: nenhum. Os controles continuam como estão, e uma empresa com um único administrador opera normalmente.
| CF-5 | P-QA: QA-03 só depois da homologação do QA-01 e do QA-02. P-MVP: os módulos administrativos não bloqueiam o MVP | sem contradição: a Etapa A avançou e o QA-03 continua aguardando. A homologação do QA-01 e do QA-02 foi preparada na onda 0 (testes de navegador aprovados em 2026-12-14; roteiro em `docs/laboratorio/roteiro-onda0.md`) e segura MEL-020 a 023, 035 e 036 (seção 8) |
| CF-6 | Etapa C: o Kanban deve "confirmar a correspondência exata" das 3 colunas com os estados do backend | a conferir no planejamento do MEL-026. Coluna sem estado real não é criada. Estados que o desenho precisa acomodar sem virar transferência: sinal de número inativo (decisões 41, 45 e 54), pendência de retomada pelo celular (23) e conversa fora da janela de 24h (6d e 32) |
| CF-7 | Decisão 70 ("identidade de comunicação") × invariante 13 (não se apresentar como humano) e `ApresentacaoComNome` do validador; tom informal e emojis × vocabulário proibido e mensagens agrupadas (decisão 32) | **resolvido pela decisão 74 (U1, P-AVAL §1):** nome próprio permitido no futuro, com identificação transparente como assistente virtual nos momentos apropriados, validada pelo backend (só o nome configurado). Até a implementação, o validador continua bloqueando apresentação com nome. Tom e emojis nunca afrouxam o validador |

## 7. Registros

Campos comuns: a **evidência** é o código ou o commit; os **testes** são os automatizados; a **homologação** é o uso pelo Victor. Os campos que não se aplicam foram omitidos. Histórico, salvo indicação: "2026-12-13: registrado na auditoria inicial (P-MEL)".

### Inteligência artificial

**MEL-001: motor de IA como plug-in substituível**
- Solicitação: a IA é um plug-in intercambiável, sem autoridade para enviar, alterar estados, aprovar ou acessar o banco, com contrato estruturado (intenção, assunto, ação, resposta, fontes, motivo de encaminhamento) e sem guardar o raciocínio interno (P-MVP §1 e §3; P-F5 §13).
- Evidência:
  - `IMotorIA` passa a devolver `RespostaMotor`; `IResolvedorMotor`;
  - rascunho v2 com listas fechadas; `MontadorPrompt` neutro;
  - commit `ff0991e` (branch `feat/mvp-secretaria-ia`, sem PR); critérios A1 a A5 do plano `mvp-secretaria-ia.md`.
- Testes:
  - `LeitorRascunhoV2Testes` e `TiposRespostaTestes`;
  - 3 testes de fronteira de arquitetura;
  - `MotorOllamaTestes`, com servidor HTTP falso.
- Homologação: pendente (MEL-062).
- Limitações: o `IResolvedorMotor` é fixo (encaixe para MEL-003); sem streaming, sem nova tentativa automática, sem cache.

**MEL-002: Ollama local e escolha do modelo**
- Solicitação: primeiro provedor real local e gratuito, com o hardware diagnosticado e a escolha pelos resultados (P-MVP §2; decisão 67).
- Evidência:
  - `MotorOllama` só em loopback literal, com digest conferido e `think:false`;
  - Ollama portátil em `.local/ia`;
  - avaliação A9 em `docs/laboratorio/avaliacao-motor.md`: `qwen3:8b` com 95% de desfechos esperados e mediana de 1,1 s; `deepseek-r1:8b` com 84% e 11,3 s. Padrão: `qwen3:8b`;
  - manual em `docs/laboratorio/MOTOR-IA.md`.
- Testes: `MotorOllamaTestes`, `TravaMotorLaboratorioTestes`; ferramenta (`ferramentas/laboratorio/testes.cjs`).
- Homologação: pendente; a primeira conversa real é a A10 (MEL-062).
- Limitações:
  - `ollama` só no ambiente `Laboratorio`;
  - um modelo carregado por vez;
  - origens locais do navegador alcançam o Ollama (mitigado pelo digest).

**MEL-003: provedor e modelo por empresa; provedores externos**
- Solicitação: preparar seleção de provedor e modelo, configuração por empresa, APIs externas, credenciais, limites, habilitação e verificação (P-MVP §3: "preparar a arquitetura... inicialmente, implementar somente o adaptador Ollama").
- Situação: adiada por decisão do próprio pedido; só existe o encaixe (`IResolvedorMotor`).
- Dependências:
  - API comercial exige autorização (custo, privacidade e envio de dados a terceiros, seção 4 da governança);
  - configuração por empresa exige permissão nova.

**MEL-004: manifesto de hash de todos os arquivos do Ollama**
- Origem: revisão final da mvp-ia (seguranca 8): hoje só o binário principal é conferido.
- Situação: adiada para a próxima mudança da ferramenta do laboratório, junto com MEL-052 (onda 2). A edição de `ferramentas/laboratorio/**` pede confirmação.

**MEL-005: diagnóstico do conhecimento não usado e aviso "a IA não vai usar"**
- Solicitação: rastrear por que um conhecimento aprovado não era usado, sem mascarar defeitos com a IA real (P-MVP §5).
- Evidência:
  - diagnóstico na seção 1 do plano `mvp-secretaria-ia.md` (assunto fora dos autônomos, classificação, escopo, validade);
  - aviso na lista e na aprovação, critério A6.
- Testes: `AvisosUsoConhecimentoTestes`, `conhecimento.test.ts`.
- Homologação: o Victor viu o aviso em 2026-12-12 e por isso pediu a página de Políticas (MEL-009). Falta confirmar, depois de ajustar a política, que o item passa a ser usado (roteiro da onda 0).
- Achado aceito da revisão final da mvp-ia (seguranca 11): o aviso mostra só o motivo, sem conteúdo de outra empresa; refinamento do diagnóstico fica com MEL-022.

### Comunicação conversacional

**MEL-006: tipos de resposta**
- Solicitação: distinguir social, informativa, esclarecimento e encaminhamento; saudação sem exigir fonte; sem transferência só por falta de correspondência imediata (P-MVP §4).
- Decisões: 65, 66, 68 e 69. Regras em `operacao-chatbot.md`, seção 3.
- Evidência: validador por tipo, limite de 2 esclarecimentos contado na transação, encaminhamento com o aviso aprovado (critérios A3 e A4, commit `ff0991e`).
- Testes:
  - `TiposRespostaTestes`, `MotorAdversarialTestes`, `PipelineEnvioTestes`;
  - REG-031, REG-032 e REG-033 (resposta sem fonte chega a `Enviada`).
- Homologação: pendente (A10). A qualidade conversacional exige uso repetido com o modelo real (P-MVP §12).
- Limitações: ver MEL-008. Tipo e intenção são dados novos derivados da conversa, sujeitos à MEL-047.

**MEL-007: Comunicação (identidade de comunicação da secretária)**
- Solicitação: "orientações de comunicação" entre as entradas da IA (P-MVP §1); "comunicação: como a secretária deve conversar" como área própria da configuração (P-MEL §9).
- Decisão 70 (P-MEL2 §4), que resolve o CF-3. A empresa poderá configurar:
  - tom formal, natural ou informal;
  - objetividade ou nível de detalhe;
  - emojis;
  - forma de tratamento;
  - estilo de saudação;
  - orientações linguísticas complementares;
  - prévia ou simulação.

  Os parâmetros não dependem do provedor nem do modelo. A configuração não altera políticas, autonomia, conhecimento, restrições comerciais, proteção de dados, encaminhamento nem permissões. O aviso de encaminhamento continua só o aprovado (decisão 66).
- Hoje: a instrução é fixa e versionada no backend (`MontadorPrompt`); a empresa não ajusta tom nem estilo.
- A tratar no desenho (onda 1), antes de qualquer regra:
  - preferir parâmetros estruturados (listas fechadas) ao texto livre;
  - as "orientações complementares" em texto livre vão ao modelo e trazem risco de injeção pela própria configuração;
  - o validador do backend continua decidindo o envio, qualquer que seja o tom.
- Decisão 74 (U1): nome próprio configurável, com identificação transparente ("Sou a Clara, assistente virtual da Clínica Aurora"), nos momentos apropriados, sem repetir em toda mensagem; o validador aceita só o nome configurado e exige a declaração onde couber.
- Decisão 79: a prévia ilustrativa se distingue de um teste executado pelo modelo real; nenhuma configuração amplia a autonomia.
- Lacuna anterior, achada pelo `guardiao-regras` em 2026-12-14 ao revisar a decisão 74: `ApresentacaoComNome` só vale nos tipos social e esclarecimento. Uma resposta **informativa** que comece com "Sou a Clara." parece passar hoje. A regex geral `AutodeclaracaoHumana` cobre "meu nome é", "me chamo" e "sou a X da equipe". Não contradiz a invariante 13 (não diz ser humana), mas a proteção é menor do que o texto sugeria. Proposta: um teste adversarial de nome próprio no tipo informativo e a mesma regra nos tipos com fonte. É mudança no validador: entra como correção pontual depois do merge do #17, ou antes, se o Victor preferir.
- **Lacuna corrigida em 2026-12-15** (P-HOM1 §2, autorizada antes do merge do PR #17):
  - a apresentação com nome próprio é conferida num ponto único, para todos os tipos gerados pela IA, inclusive a informativa;
  - variações ampliadas;
  - social e esclarecimento mantêm a regra anterior como piso;
  - nome configurável **não** antecipado: a decisão 74 continua orientação futura.

  Evidência:
  - testes `IdentidadeTodosOsTiposTestes`;
  - REG-034 e RT-017;
  - revisão em duas rodadas: `docs/desenvolvimento/revisoes/2026-12-15-mvp-ia-identidade.md`;
  - CI verde nos PRs #17 a #19.
- **Limites registrados da correção** (decisão 57; avaliação humana):
  - formas sem verbo ("Clara aqui!", "Clara falando.", "Att., Clara");
  - "Você fala com Clara" (sem artigo);
  - "Me chame Clara" (sem "de");
  - "Sou: Clara";
  - dois advérbios antes do nome;
  - pontuação colada;
  - "aqui é a X" depois de quebra de linha sem pontuação.
- **Adiado:** o aviso aprovado (`ValidarTextoFixo`) não usa a regra de apresentação, porque é texto humano (decisão 66; seguranca 8 da revisão). Rever quando o nome configurável for implementado.
- Não autorizado ainda: implementação da interface e mudança em `docs/business-rules/`.
- Dependências: MEL-024 (UX) e MEL-013.

**MEL-008: afirmação sem número na resposta informativa**
- Origem: limite aceito na mvp-ia (guardiao 8). Exemplo: "também aceitamos Unimed", reformulado sem número, não tem detecção determinística.
- Situação: registrada. O A9 mede a taxa; a evolução depende de avaliação humana (MEL-045) ou de regra nova.

### Políticas e autonomia

**MEL-009: página de Políticas para o administrador**
- Solicitação: "inclusão de uma página de políticas para serem feitas as alterações pelo administrador" (P-POL).
- Evidência:
  - tela `Politicas.tsx` e endpoint `GET /supervisao/politica/piso`;
  - publicação só dos campos alterados, mescla por campo depois de um 409, resumo do que amplia a autonomia;
  - commit `77766c1` (branch `feat/politicas-painel`, sem PR).
- Testes: `politica.test.ts`, `politicas.test.tsx`, `ConhecimentoApiTestes.Piso_da_politica_vem_do_codigo_e_exige_autenticacao`.
- Complemento (P-LOTE04 QA-18, 2026-12-16): em "Fila e prazos", grade alinhada com unidade, limites, valor publicado e erro compreensível; ajuda em cada campo (o que controla, quando vale, exemplo, o que acontece no limite e se a mudança afeta mensagens pendentes), escrita a partir do comportamento verificado no backend. Sem mudar a lógica nem os valores padrão.
- Revisão: `revisoes/2026-12-12-politicas-painel.md`. Retrabalho RT-015.
- Homologação: P8 pendente (liberar um assunto e ver o efeito).
- Limitações: a página edita a política inteira por campos, não por assunto; a configuração por assunto é a MEL-013.

**MEL-010: leitura da política restrita por papel**
- Origem: revisão politicas-painel, S11. Hoje qualquer papel da empresa lê a política pela API; a tela mostra só ao administrador.
- Decisão 73 (P-MEL2b §4): todos os papéis autorizados da empresa consultam a política vigente. Editar e publicar continuam só do administrador.
- Compatibilidade conferida em 2026-12-14; nenhum trabalho adicional:
  - `GET /supervisao/politica` devolve só a versão publicada mais recente (`versao` e `conteudo`) da própria empresa, isolada pelo RLS;
  - não devolve rascunho, histórico, autor nem auditoria;
  - o conteúdo não tem dado protegido nem credencial;
  - o `PUT` é só do administrador, coberto por `Atendente_assume_e_responde_mas_nao_libera_nem_publica_politica`.
- A tela mostra a página só ao administrador. A versão somente leitura para supervisor e atendente entra no desenho da onda 1 (MEL-024), não como trabalho agora; por isso a situação é "Planejada", não "Concluída".
- Regra: `governanca-conhecimento.md`, seção 3a, passou a listar "consultar a política vigente da própria empresa" para atendente (e, por herança, supervisor), com o limite na visibilidade: sem rascunhos, versões anteriores, auditoria, autores, dados protegidos nem configurações internas. Autorizado pelo Victor (U3, P-AVAL §3), editado em 2026-12-14.

**MEL-011: calibragem dos termos de compromisso**
- Origem: decisões 20 e 25: calibrar no piloto pelos bloqueios por motivo; os termos padrão não podem ser removidos.
- Dependência: MEL-064 (piloto) e os indicadores de bloqueio (MEL-043).

**MEL-072: caixa global do aviso de encaminhamento (QA-04)**
- Solicitação (P-LOTE01 QA-04): "Enviar aviso padrão ao cliente quando o atendimento for encaminhado". Ligada: só o texto aprovado. Desligada: não envia, mas encaminha e sinaliza normalmente, sem ruído de bloqueio.
- Compatível com as decisões 7, 25 e 66 (só restringe). Ausente na política = ligada (comportamento anterior preservado). Relacionado: MEL-014.

**MEL-073: classificações explicadas (QA-05)**
- Solicitação (P-LOTE01 QA-05): nomes completos e ajuda; separar autorizáveis, com condições adicionais (CLI, NEG, EXC; decisão 22) e permanentemente proibidas (INT, RES, sem caixa); caixa marcada = autorizada se as demais condições forem atendidas; explicar o conhecimento de cliente (existência × autorização), sem duplicar a autorização nem mudar o significado das classificações.

**MEL-074: validade clara (QA-06)**
- Solicitação (P-LOTE01 QA-06): distinguir validade individual (seletor de data), limite máximo por classificação (unidade, explicação, valor vigente, efeito) e restrições obrigatórias; sem controles incrementais inadequados. Base: decisões 28 e 32 (não retroage na aprovação; o que passar do novo prazo sai de uso até reavaliação).

**MEL-075: prazo máximo ampliado não reabre conhecimento (decisão 80)**
- Solicitação (2026-12-16, retorno do QA Lote 01): conhecimento que deixou de ser utilizável por expiração, ou por passar do prazo máximo, não volta a uso só porque o prazo máximo foi ampliado ou removido; exige reavaliação e aprovação humana, com auditoria.
- Hoje: a elegibilidade é recalculada a cada mensagem contra a política vigente; ampliar ou retirar o prazo devolve o item ao uso automaticamente. A tela de Políticas descreve esse comportamento (texto corrigido na revisão final do lote, guardião 2).
- Correção pendente: marcar o item como fora de uso quando sair pelo prazo (registro persistente, com data e motivo), de modo que só uma nova aprovação o devolva; a lista de reavaliação mostra esses itens; teste de integração com ampliação e com remoção do prazo; texto da tela ajustado.
- Não bloqueia o reteste visual do QA Lote 01. Não implementado: aguarda pedido do Victor para entrar num marco (sem ampliar o escopo do lote). Relacionado: MEL-074, decisões 28 e 32.

### Assuntos e tratamentos (QA-03)

O P-QA §4 registrou diretrizes **sem autorizar a implementação** antes da homologação do QA-01 e do QA-02. Separação de responsabilidades aprovada no mesmo pedido:
- o conhecimento é o que a secretária sabe;
- os assuntos e tratamentos são como ela está autorizada a agir;
- conhecimento aprovado não autoriza o assunto.

**MEL-012: catálogo de assuntos com identificador único**
- Solicitação:
  - usar futuramente identificadores únicos de assuntos, sem depender da comparação textual (P-ABR §5);
  - "assuntos disponíveis para classificação" entre as entradas da IA (P-MVP §1).
- Hoje: os assuntos são texto livre na política (`assuntosAutonomos`, `assuntosExigemHumano`) e no conhecimento. A página de Políticas sugere assuntos a partir do conhecimento aprovado.
- Base para: MEL-013 a 017, MEL-022 (sugestão de substituição), MEL-023, MEL-026 (assunto no card).
- Requer migração e mudança no contrato do motor (assunto da lista fechada).

**MEL-013: configuração por assunto sem prompt técnico**
- Solicitação:
  - o administrador define, por assunto, a autonomia, as restrições, o encaminhamento e as orientações complementares, sem escrever prompt (P-MEL §9);
  - "classificação do que deve ser dito de acordo com cada informação recebida" (pergunta de 2026-12-08).
- Agrupa a experiência de MEL-014 a 017.
- CF-4 (dupla aprovação) resolvido pela decisão 71: nenhum segundo aprovador. Prioridade revista para P3 (depende do desenho da onda 1 e do catálogo).
- Dependências: MEL-012 e MEL-024. A homologação do desenho vem antes de qualquer regra nova (P-MEL §9).
- Complemento (P-LOTE03 QA-15, 2026-12-16): seleção das etiquetas na página Políticas. Clique simples seleciona só a etiqueta e abre o detalhe (de novo na única selecionada, desmarca); Ctrl + clique, ou Command + clique no macOS, adiciona ou remove; com 2 ou mais, só as ações em lote; voltando a 1, o detalhe volta; mecanismo acessível de seleção múltipla sem teclado e no toque. Sem mudar IDs, dados ou tratamento.

**MEL-014: avisos de encaminhamento por assunto**
- Solicitação: textos de encaminhamento por assunto, aprovados, sem promessa, com o aviso padrão para assunto desconhecido (P-QA §4, aprovado conceitualmente).
- Decisão 66: só o aviso aprovado. Os avisos por assunto continuam dentro dela, porque são avisos aprovados.
- Dependências: MEL-012; validação pelo `ValidadorEnvio.ValidarTextoFixo`, como o aviso atual.

**MEL-015: assunto visível, sugerido × confirmado**
- Solicitação: mostrar os assuntos nas conversas, filas e indicadores, distinguindo a sugestão da IA da confirmação humana, com correção humana auditada (P-QA §4).
- Hoje: o assunto declarado pela IA fica na decisão (`Detalhe` normalizado da lista da política ou `fora_da_lista`); a interface não o exibe como classificação e não há confirmação humana.
- Dependências: MEL-012. Alimenta MEL-016 e MEL-026.

**MEL-016: prioridade por assunto**
- Solicitação: prioridade configurável, sem prejudicar o isolamento, a justiça entre empresas nem a ordem por conversa; classificação não validada não dá prioridade; nenhuma espera indefinida (P-QA §4, aprovado conceitualmente).
- Decisão 76 (U4): o administrador configura; age só na organização da supervisão humana; a classificação sugerida pela IA não dá prioridade sem validação; envelhecimento da espera; o instante da primeira mensagem pendente é preservado.
- O planejamento apresenta: a fórmula de prioridade com envelhecimento, os limites, os critérios de desempate e o comportamento com classificação não confirmada.
- Dependências: MEL-015 e MEL-027.

**MEL-017: esclarecimento configurável por assunto**
- Solicitação: proposta de configuração por assunto, com validação pelo provedor real (P-QA §4).
- Hoje: liga e desliga para a empresa inteira, com no máximo 2 seguidos (decisão 65; CF-1).
- Dependências: MEL-012 e MEL-006 homologada.

**Complementos do P-LOTE01 (2026-12-16), QA-02 e QA-03:**
- MEL-012: Políticas e Conhecimento leem o mesmo registro de assunto (identidade no catálogo, tratamento na política, conteúdo no conhecimento), sem cópia nem sincronização visual. Antecipado por instrução do Victor, sem a avaliação da onda 1.
- MEL-013: assuntos como tags; seleção individual abre painel lateral com Salvar e Remover; seleção múltipla mostra só ações em lote; remoção com confirmação e auditoria, sem apagar conhecimento; histórico do tratamento. Aviso e esclarecimento por assunto continuam em MEL-014 e MEL-017.
- MEL-015: o modelo identifica o assunto pelo significado da mensagem e do contexto elegível ("Vocês atendem sábado?" → horário), só entre os assuntos cadastrados; nunca cria assunto; a decisão grava o assunto do catálogo e os conhecimentos usados. Dado derivado da conversa, sujeito à MEL-047.

**MEL-071: assuntos cadastrados em atendimento (QA-03)**
- Solicitação (P-LOTE01 QA-03): investigar os "assuntos do conhecimento fora das listas"; seção própria "Assuntos que a IA responde sozinha cadastrados em atendimento", com tags identificadas pelo ID real e o nome; mostrar quais estão autorizados, dependem de autorização, exigem humano ou não podem ser usados; clicar não autoriza; respeitar o escopo original.
- Diagnóstico (2026-12-16): os nomes com sufixo numérico ou aleatório vieram do e2e `qa-conhecimento.spec.ts`, executado contra o laboratório em 2026-12-14 por orientação interna; escopos diferentes (cliente no número, atendimento, empresa). Sem catálogo, só o item de conhecimento tinha ID.
- Dependência: MEL-012. Relacionados: MEL-005, MEL-015, MEL-062 (R4).

### Gestão do conhecimento

**MEL-018: conhecimento por assunto (QA-02.1 a QA-02.3)**
- Solicitação: organizar por assunto e configuração, com o histórico dentro da configuração; editar, aprovar, rejeitar, revogar e arquivar; nomes de autor e aprovador; sem exclusão física (P-QA §3.1 a §3.3).
- Evidência: `Conhecimento.tsx`; commit `6e4cd19` (PR #16, enviado em 2026-12-14); `qa-homologacao.md`; e2e `qa-conhecimento.spec.ts` aprovado contra o laboratório em 2026-12-14.
- Testes: `QaF5Testes`, `conhecimento.test.ts`, REG-028 e REG-029.
- Homologação: pendente; roteiro B em `qa-homologacao.md`.

**MEL-019: erro 422 e seletores sem GUID (QA-02.4 e QA-02.5)**
- Solicitação: corrigir a causa real do 422 sem afrouxar a validação; e2e pela interface; recusas mantidas (P-QA §3.4 e §3.5).
- Evidência: commit `6e4cd19`; REG-027.
- Testes: integração em `QaF5Testes`. O e2e `qa-conhecimento.spec.ts` existe, mas **não foi executado contra o laboratório** (critério 312).
- Homologação: pendente (roteiros B e C).
- Limitação: os seletores vêm das 200 primeiras conversas visíveis; a substituição é a MEL-021.

**MEL-020: escopos unificados na tela (QA-02A)**
- Decisão 62: "esta conversa" sai da tela; a orientação interna nasce como cliente no ID controle; nada é migrado.
- Desenho: `qa-01a-01b-02a-desenho.md`, seção 4. Marco previsto: `feat/qa-02a-escopos`, junto com MEL-021 e MEL-022.
- Dependência: homologação de MEL-018 e MEL-019.

**MEL-021: "A quem se aplica este conhecimento?"**
- Solicitação: radio com os campos junto à opção, seletores com busca e paginação no servidor a partir dos cadastros, limpeza dos campos e frase-resumo antes de gravar (P-ABR §1 a §4).
- Desenho: seção 4.3 do mesmo documento. "Um número da empresa" só com a MEL-023.
- Dependências: MEL-035 (nome fantasia na frase) e MEL-036 (apelido do número).

**MEL-022: precedência e substituição declarada**
- Decisões 63 e 64: quem aprova o item específico declara quais gerais ele substitui; o servidor filtra antes do motor; o validador recusa a fonte superada (`FonteSuperada`).
- Risco atual (desenho, seção 5.1): geral e específico vão juntos ao motor, e qualquer um passa no validador. É escolha errada de conteúdo, não vazamento.
- Dependência: MEL-012 para a sugestão por identificador (até lá, pelo assunto normalizado).

**MEL-023: escopo por ID controle**
- Decisão 59: escopo novo, planejado com o QA-03, com precedência explícita e teste de não ampliação.
- Dependências: MEL-022 e MEL-036.

**MEL-078: conhecimento a partir do atendimento conforme o papel (QA-14)**
- Origem: P-LOTE03 QA-14 (2026-12-16), teste manual do lote 02.
- Solicitação (sanitizada): no atendimento, ações conforme o papel autenticado. O atendente registra sugestão, que fica pendente, sem publicar. O supervisor revisa e aprova quando as regras permitem, sem ultrapassar escopo, classificação ou publicação. O administrador cria e aprova diretamente no atendimento (assunto, conteúdo, escopo, classificação, validade, revisão e aprovação), sem navegar por várias telas. Aprovação direta não é automática: ação explícita, validada pelo backend, com responsável, versão e auditoria. Distinguir orientação interna, sugestão, conhecimento aprovado e política; política não vira conhecimento factual. Mesmos registros do Conhecimento, sem cadastro paralelo.
- Relacionadas: MEL-018 (fluxo do conhecimento), MEL-021 (abrangência), MEL-026 (detalhe do atendimento).

### UX/UI e navegação

**MEL-070: área exclusiva do laboratório**
- Solicitação (P-AVAL §6, decisão 78): Simulador, Disparador e configurações do laboratório agrupados numa área própria, disponível só no ambiente de laboratório.
- Controle pelo backend: as rotas e endpoints dessas ferramentas só existem no host do laboratório (hoje `Seceletesc.Laboratorio`); a interface só mostra o grupo quando o backend informa o ambiente. Conferir no planejamento que nenhuma rota do laboratório é registrada no host comercial.
- Entra na onda 2, junto com o menu novo (MEL-024).

**MEL-024: planejamento global de UX/UI**
- Solicitação (P-MEL §9):
  - navegação, layout, padronização, componentes, hierarquia, interações e notificações;
  - configuração da inteligência e gestão operacional, para usuários não técnicos;
  - áreas separadas para Políticas (o que pode), Conhecimento (o que sabe), Assuntos e tratamentos (como age) e Comunicação (como conversa).
- Hoje:
  - 9 telas: Visão geral, Atendimentos, Simulador, Disparador, Supervisão, Conhecimento, Políticas, Eventos, Configurações;
  - não há área de Assuntos nem de Comunicação;
  - a política mistura assuntos, classificações, validade, termos, fila e tempos numa tela só.
- Entrega: proposta de navegação e de configuração por assunto para discussão e homologação **antes** de novas regras. Documento, sem código.
- Dependências: orienta MEL-013, 026, 035, 036 e 042.
- Entregue em 2026-12-14: `docs/desenvolvimento/ux/desenho-global.md`, com navegação, áreas, componentes, fluxos, ordem e as decisões U1 a U6 para a consulta consolidada.
- Avaliação do Victor (P-AVAL §7, decisão 79): aprovado conceitualmente como base; próximos passos são protótipos visuais isolados (e navegáveis quando convier), antes das ondas 2 a 4. Condições registradas no próprio documento (seção 9).
- **Prototipação autorizada em 2026-12-15 (P-HOM1 §3 a §5)**, em paralelo à homologação. Sequência:
  - P1 estrutura global;
  - P2 configuração da secretária virtual;
  - P3 operação;
  - P4 cadastros e acompanhamento.

  P1 e P2 vêm primeiro e são avaliados antes de P3 e P4.
- **Entregue em 2026-12-15:** P1 e P2 em `docs/desenvolvimento/ux/prototipos/index.html`, uma página estática aberta com duplo clique:
  - dados fictícios;
  - sem API, banco ou build;
  - seletor de papel e de ambiente;
  - selo de situação em cada controle: existe hoje, planejado, decisão pendente ou só protótipo;
  - prévia ilustrativa separada do teste com o modelo real;
  - perguntas de avaliação em cada tela.

  Telas: Resumo da secretária (proposta nova para o objetivo do P2: o que pode, o que nunca faz, quando encaminha, a cadeia de limites e a prévia), Políticas, Assuntos, Conhecimento e Comunicação. P3 e P4 aparecem só como posição no menu.
- **Não autorizado:** implementação definitiva dos novos layouts e regras novas sem aprovação. As notas da avaliação passam pelo Supervisor de Melhorias, separadas em defeito, ajuste de experiência, melhoria planejada, novo requisito e mudança de regra.

**MEL-025: interface do laboratório**
- Solicitação: desktop-first, tema escuro, navegação lateral, faixa sandbox, componentes reutilizáveis, sem tela decorativa e com o que é indisponível identificado (P-F5 §7).
- Evidência: `src/Seceletesc.Web` (React e Vite), PR #16.
- Testes: vitest, e2e, `xss.test.tsx`.
- Homologação: em uso pelo Victor desde 2026-12-08, sem homologação formal registrada.

**MEL-076: hierarquia tipográfica e visual (QA-08)**
- Origem: P-LOTE02 QA-08 (2026-12-16), homologação manual do lote 01.
- Solicitação (sanitizada): padrões reutilizáveis para título de página, título de seção, subtítulo, rótulo, valor, texto explicativo, identificador técnico, mensagem de situação e ações principal e secundária; rótulos distinguíveis dos valores; peso, tamanho, espaçamento e contraste consistentes; prioridade em Políticas, Conhecimento, Atendimentos e Supervisão; sem redesenho completo, sem mudar o significado das cores de situação nem reduzir a acessibilidade.
- Relacionadas: MEL-024 (desenho global), MEL-025 (tema do laboratório).

**MEL-079: ajuda contextual acessível (QA-16)**
- Origem: P-LOTE03 QA-16 (2026-12-16).
- Solicitação (sanitizada): os ícones de ajuda `?` abrem a explicação ao passar o mouse e a mantêm enquanto o mouse estiver no ícone ou na explicação; fecham ao sair dos dois; posição sem corte nas bordas; abrem também pelo foco do teclado e fecham ao perder o foco ou com Esc; no toque, abrem e fecham pelo toque; mesmo comportamento em todos os ícones equivalentes, sem mudar o texto.
- Relacionadas: MEL-072 e MEL-073 (ajudas criadas no lote 01), MEL-076 (padrões visuais).

**MEL-080: termos, contatos e links como etiquetas (QA-17)**
- Origem: P-LOTE04 QA-17 (2026-12-16).
- Solicitação (sanitizada): na seção "Termos, contatos e links" da página Políticas, trocar as caixas de texto (um por linha) pelo padrão de etiquetas da seção Assuntos, separado por categoria (termos adicionais, e-mails institucionais, CEPs institucionais, domínios permitidos), com entrada, seleção para consultar e editar, Ctrl + clique (QA-15), remoção individual ou múltipla com confirmação, registros inválidos destacados com o motivo, sem duplicidade na categoria, rascunho até a publicação, histórico e auditoria. Validação por natureza: e-mail válido e institucional; CEP de 8 dígitos legível; domínio em formato válido, sem liberar subdomínios ou endereços não autorizados de forma indiscriminada; termo sujeito às restrições de compromisso. Os termos padrão continuam imutáveis; os adicionais só ampliam as restrições. As etiquetas editam os mesmos campos da política, sem fonte nova.
- Achado do planejamento: o backend aceitava "com.br" como domínio permitido, o que liberaria qualquer site .com.br (o domínio listado inclui os subdomínios).
- Achado da revisão final (2026-12-17, REG-039): provedores de armazenamento e hospedagem com subnível (`s3.us-east-1.amazonaws.com`, `conta.blob.core.windows.net`) passavam; agora são recusados com qualquer subdomínio. Limite: as listas são fechadas e versionadas; adotar a Public Suffix List completa (atualizada periodicamente) fica como evolução deste item.
- Relacionadas: MEL-009, MEL-013 (padrão de etiquetas), MEL-011 (calibragem dos termos).

**MEL-081: tabela consolidada do Conhecimento e painel lateral fixo (QA-19, QA-21)**
- Origem: P-LOTE04 QA-19 e QA-21 (2026-12-16).
- Solicitação (sanitizada): substituir os títulos por assunto com tabelas separadas por uma tabela principal, uma linha por configuração lógica vigente (Assunto, Abrangência, Situação atual, Uso pela IA, Ações), com `#id` discreto, sem números aleatórios no nome, busca, filtros (assunto, situação, abrangência, uso pela IA), ordenação e paginação. As versões só no detalhe (conteúdo, assunto, escopo, classificação, validade, versão vigente, criação, responsável, histórico, aprovações, rejeições, revogações, auditoria). Versão antiga aprovada nunca aparece como em uso se a vigente a invalidou. Distinguir versões do mesmo item, itens independentes do mesmo assunto, escopos diferentes, sugestões pendentes e arquivados, sem consolidar itens diferentes e sem perder histórico. O painel de detalhe acompanha a rolagem da lista, com rolagem própria, e se adapta a telas menores.
- Relacionadas: MEL-018, MEL-022, MEL-027 (busca no servidor).

**MEL-083: estado operacional único (QA-22)**
- Origem: P-LOTE05 QA-22 (2026-12-17).
- Solicitação (sanitizada): um assunto aparecia como "depende de autorização" em Políticas e o conhecimento dele como "aprovado" em Conhecimento, parecendo contradição. Distinguir e apresentar de forma igual nas duas páginas três dimensões: estado do conhecimento (em revisão, aprovado, rejeitado, revogado, expirado), autonomia do assunto (autorizado para IA, exige humano, fora dos autorizados) e uso efetivo (utilizável, bloqueado por política, fora do escopo, expirado ou outro impedimento real). "Aguardando autorização da IA" em vez de "pendente de aprovação" para conhecimento aprovado em assunto ainda não autorizado. Cores padronizadas (verde com a condição, amarelo pendência, vermelho bloqueio com motivo, cinza neutro), sempre com texto; "Aprovado" não se confunde com "Em uso pela IA". Fonte única calculada pelo backend; as duas telas refletem a mudança depois da operação; revalidação no envio preservada.
- P1: a contradição entre as páginas impede homologar MEL-005, MEL-071 e MEL-081 (fechamento do que já está pronto).
- Relacionadas: MEL-005 e MEL-071 (recebem o complemento: registro principal é este), MEL-075 (o "expirado" reflete o comportamento atual da decisão 80), MEL-081, MEL-010 (todos os papéis leem as Políticas).

**MEL-084: agrupamento determinístico por assunto (QA-23)**
- Origem: P-LOTE05 QA-23 (2026-12-17); decisão 81 b e c.
- Solicitação (sanitizada): assuntos equivalentes diferenciados por sufixos artificiais ("Sábados" + sequência aleatória, "Teste e2e: sábado") não podem parecer assuntos distintos. Agrupamento por algoritmo, sem IA: normalização, termos relevantes, dicionário versionado de sinônimos, identificadores canônicos, similaridade lexical documentada, restrições de escopo e regras contra agrupamentos incompatíveis ("prazo de retorno de uma solicitação" × "prazo de resultado de exame"). Nunca junta empresas; respeita ID controle, cliente, escopo, classificação e validade; agrupar não é mesclar (ids, versões, vínculos, aprovações e auditoria intactos). Interface com assunto principal legível e expansão (registros, variações, quantidade de solicitações, conhecimentos, escopos e situações, origem, justificativa); usuário autorizado corrige associações, separa e confirma equivalências sem mudar conhecimento aprovado. Sem IDs ou sufixos no título. Sem limpeza destrutiva nem renomeação de registros reais. Mesmo resultado com ou sem Ollama.
- Substitui a estrutura de grupos do MEL-082 (o Ollama sai do agrupamento).
- Requisitos herdados do MEL-082 (decisão 81 b): criar conhecimento a partir do grupo pelo fluxo existente; não agrupar unidade, cliente, validade nem regra geral × exceção; repetir o roteiro de `docs/laboratorio/qa-lote04-agrupamento.md` com o algoritmo e registrar o limite de sinônimos fora do dicionário.
- Relacionadas: MEL-082, MEL-012 (catálogo imutável, comparação pelo texto), MEL-071 (origem dos sufixos), MEL-081, MEL-015, MEL-047.

**MEL-085: detalhe do Conhecimento em duas áreas (QA-24)**
- Relacionadas: MEL-081, MEL-018, MEL-076. O bloco de orientações depende do MEL-086.
- Origem: P-LOTE05 QA-24 (2026-12-17).
- Solicitação (sanitizada): área principal com assunto canônico, conteúdo factual aprovado, abrangência, estado de uso pela IA, orientações e ações; bloco secundário recolhível com validade, proposto por, aprovado por, conversa de origem, ID controle e escopo, identificador, versão vigente, datas, histórico e auditoria. Nada removido; permissões de visualização respeitadas.

**MEL-086: orientações de resposta por conhecimento (QA-25)**
- Origem: P-LOTE05 QA-25 (2026-12-17); decisão 81 a.
- Solicitação (sanitizada): várias orientações por conhecimento, cada uma item individual (texto, identificador estável, finalidade, estado, abrir e editar, histórico, vínculo ao conhecimento e ao assunto), sem campo único com instruções misturadas; editar, revisar, aprovar e revogar conforme as permissões; seleção múltipla no padrão do QA. Vinculadas ao conhecimento canônico, sem cópia em Políticas. A orientação não concede autonomia, não altera o piso, não libera dados protegidos, não autoriza negociação nem compromisso e não contorna a aprovação. A IA recebe só as aprovadas, vigentes e aplicáveis ao assunto e ao escopo; orientação não é fato; o backend valida a resposta antes do envio; a restrição superior prevalece. Reutilizar o versionamento e a aprovação canônicos.
- Sobrepõe em parte o MEL-013: este cobre só a orientação ligada a um conhecimento; a orientação por assunto continua no MEL-013, e a linguística no MEL-007 (decisão 70). Nenhuma amplia a autonomia.
- Relacionadas: MEL-007, MEL-008 (afirmação sem número induzida pela orientação não é detectada), MEL-013, MEL-014 e MEL-017 ("encaminhar" não cria texto; "perguntar" fica no limite de esclarecimento), MEL-078 (distinguir orientação interna de orientação de resposta).

**MEL-087: pacote de transferência por lote (QA-26)**
- Origem: P-LOTE05 QA-26 (2026-12-17).
- Solicitação (sanitizada): documento versionado que permite a outro agente (Claude Code, Codex, Grok), sem acesso à conversa, executar as tarefas do lote: contexto do produto, estado atual (branch, PR, dependências, migrações, limitações), referências reais do repositório com finalidade e item do QA que pode alterá-las, contratos e dependências, divisão em frentes com ordem de integração, critérios de aceitação por item, comandos reais e seguros e um resumo inicial para colar como primeira mensagem. Sem segredos nem dados pessoais. Usar a governança e o supervisor de melhorias existentes, sem processo paralelo.
- Relacionadas: MEL-065, MEL-068 e decisão 72 (sem transcrições). Aponta para `AGENTS.md` e para o portão, sem copiar as regras.

**MEL-082: agrupamento de solicitações semelhantes (QA-20)**
- Origem: P-LOTE04 QA-20 (2026-12-16).
- Solicitação (sanitizada): agrupar pelo significado e pelo contexto as perguntas dos clientes sobre o mesmo tema, para evitar conhecimentos repetidos, usando a IA já integrada ao laboratório, sem um segundo motor. Cada grupo tem assunto principal, descrição da intenção, quantidade, situação, conhecimento aprovado relacionado e detalhe com as solicitações. A partir de um grupo, criar conhecimento pelo fluxo existente; a IA pode sugerir assunto ou estrutura, nunca o conteúdo factual; nada vira conhecimento aprovado automaticamente. Não agrupar quando há diferença material (unidade, tipo de exame, cliente, validade, regra geral × exceção); respeitar o isolamento entre empresas, números e clientes; não expor dados protegidos nem enviar dados de outros clientes ao modelo. Revisão humana: consultar, remover, separar, confirmar e criar conhecimento. Validar no laboratório com o modelo local (mesma intenção com palavras diferentes, assuntos parecidos com significados distintos, mesmo assunto em números diferentes, pedidos específicos de clientes, falta de informação, conteúdo adversarial) e registrar os erros.
- Limitações: rótulos de intenção são dado derivado da conversa, sujeitos à MEL-047.
- Substituição parcial (P-LOTE05 QA-23, decisão 81 b, 2026-12-17): sai só a classificação pelo modelo. Continuam no MEL-084, que os homologa: grupos com assunto principal e quantidade; não agrupar diferenças materiais; isolamento entre empresas, números e clientes; revisão humana; criar conhecimento a partir do grupo pelo fluxo existente; roteiro de validação. Os grupos gravados ficam no banco sem uso (MEL-047).
- Entrega (lote 04): tela "Solicitações agrupadas" (supervisor e administrador), classificação pelo mesmo Ollama sob demanda, leitura estrita com trava contra juntar pedidos materialmente diferentes, revisão humana (remover, separar, confirmar, criar conhecimento pelo formulário de sugestão e vincular). Validação e erros registrados em `docs/laboratorio/qa-lote04-agrupamento.md`.
- Limites conhecidos da entrega: dois grupos provisórios da mesma necessidade não são fundidos (o humano confirma um; não há "mover para grupo existente"); se o modelo omite a diferença no rótulo, o pedido pode cair num grupo confirmado mais genérico.
- Relacionadas: MEL-015, MEL-018, MEL-045, MEL-047.

### Atendimentos

**MEL-026: Kanban**
- Solicitação (P-MVP §8):
  - Kanban como visualização padrão, com 3 colunas: Secretária virtual, Aguardando atendimento humano, Atendimento humano;
  - cards com apelido, número, ID controle e apelido, última mensagem, assunto (sugerido ou confirmado), tempo de espera, pendência, responsável e sinais;
  - abrir a conversa pelo card; tempo real, busca, filtros e contadores;
  - lista como alternativa;
  - sem arrastar livremente: as ações continuam sendo assumir, encaminhar e liberar;
  - sem estado exclusivo da interface.
- Hoje: lista em `Atendimentos.tsx`, sem Kanban.
- Dependências:
  - CF-6 (mapear os estados);
  - MEL-027;
  - MEL-036 e MEL-015 para alguns campos do card, que podem entrar depois ("conforme disponibilidade").
- Complemento (P-LOTE03 QA-12 e QA-13, 2026-12-16): a coluna representa quem responde pela conversa. Conversa em `Automatico` que a IA não vai tratar (pendência anterior à liberação, número inativo, resposta bloqueada, envio incerto, retomada pelo celular) não aparece como atendida pela secretária; o card mostra a situação real da pendência (aguardando a IA, resposta na fila de envio, bloqueada, falha). Sem transferência pelo tempo e sem estado novo. No detalhe, o histórico com rolagem própria e o campo de resposta fixo na base da mesma área, como num aplicativo de mensagens; ações administrativas à direita; um só formulário; motivo exibido quando o usuário não pode responder.

**MEL-027: ordenação pela primeira mensagem pendente**
- Solicitação (P-MVP §9):
  - pendentes primeiro, pela primeira mensagem não respondida, da mais antiga para a mais nova;
  - nova mensagem não reinicia a espera;
  - aviso de encaminhamento e mensagem só enfileirada não contam como resposta;
  - depois, os sem pendência, por atividade recente;
  - opções de ordem; filtros por ID controle, cliente, assunto e responsável; filtro e ordem no servidor.
- Hoje: `order by cv.ultima_mensagem_cliente_em desc` (`ServicoSupervisao.cs:170`). Isso é diferente do pedido: uma mensagem nova sobe a conversa.
- Dependências: a "primeira pendente" precisa ser definida sobre os eventos reais (resposta efetivamente enviada × aviso operacional).

**MEL-028: simulador de clientes com janelas**
- Origem: P-F5 §8.
- Evidência: `Simulador.tsx` e `JanelaCliente.tsx`; critérios da F5 marcados (janelas, caminho real, isolamento).
- Testes: e2e "janela do cliente", `SessoesClienteTestes`, REG-025.
- Homologação: em uso, sem registro formal.

**MEL-029: disparador de mensagens e cenários**
- Origem: P-F5 §9.
- Evidência: `Disparador.tsx`; limites, semente e registro.
- Testes: `DisparadorTestes`.
- Homologação: pendente.
- Limitação: o P-F5 pede evoluir para regressão e carga controlada; a cobertura de cada cenário **não foi conferida** nesta auditoria.
- Requisitos do pedido (sanitizados, P-F5 §9):
  - configurar: quantidade de empresas, números, clientes simultâneos e mensagens por cliente; conteúdo; intervalos fixos, aleatórios ou simultâneos; duração e volume; cenários individuais ou combinados. Referência inicial: 2 empresas, 10 clientes, 5 mensagens por cliente, intervalos aleatórios;
  - 19 cenários: atendimento convencional; pedido fora do conhecimento aprovado; negociação comercial indevida; mensagens consecutivas; pedido ambíguo; intervenção humana; tentativa de obter dado protegido; isolamento entre empresas, contatos e números; falha de processamento e indisponibilidade; mensagens duplicadas; pausa e reativação de números; concorrência e acúmulo; manipulação das instruções da IA; limite de taxa simulado por número, empresa ou aplicativo; envio incerto; cancelamento de resposta desatualizada; mensagem humana cancelada após reativação; webhook recusado ou desconhecido; alteração operacional durante a geração e o envio;
  - iniciar, pausar e interromper respeitando o que já foi processado; registrar configuração, execução, resultados e semente; limites de volume, concorrência, duração e consumo de IA; não abrir uma janela por cliente em simulações grandes.

### Supervisão humana

**MEL-030: central de supervisão na interface**
- Origem: P-F5 §10 (assumir, responder, liberar, orientar, visto, sinais da M2, sugestões).
- Evidência: `Supervisao.tsx` e `Atendimentos.tsx`; PR #16.
- Testes: e2e de recusas do atendente; `TempoRealTestes`.
- Homologação: o módulo QA-04 ainda não começou.

**MEL-031: linha do tempo técnica por mensagem**
- Origem: P-F5 §12.
- Evidência e testes: `LinhaDoTempoPermissaoTestes`.
- Homologação: pendente.
- Dependência: a correlação ponta a ponta completa é da M5 (MEL-057).

**MEL-032, MEL-033 e MEL-034: pendências funcionais da supervisão.** Já estão em "Decisões pendentes" do `project-context.md`. Aqui só ganham um identificador para acompanhamento. Os padrões atuais: não responder as mensagens do período humano; mídia vai à supervisão; mensagem com horário anterior à liberação é registrada sem acionar ninguém.

**MEL-077: supervisão na altura da tela (QA-11)**
- Origem: P-LOTE02 QA-11 (2026-12-16).
- Solicitação (sanitizada): no desktop, os seis quadros (3 × 2) visíveis ao mesmo tempo na altura útil, descontando cabeçalho, navegação e filtros; cada quadro com rolagem interna e cabeçalho (título e contador) fixo; fila extensa não empurra as outras; fila vazia discreta e compacta sem desalinhar a grade; menos colunas em telas menores, sem reduzir texto ou cards a tamanhos ilegíveis.
- Relacionadas: MEL-030 (central de supervisão), MEL-026 (componentes compartilhados com o Kanban).

### Cadastros, números e clientes

**MEL-035: Minha empresa (QA-01A)**
- Decisão 60. Desenho: `qa-01a-01b-02a-desenho.md`, seção 2. Marco previsto: `feat/qa-01a-empresa`.
- Dependências:
  - homologação do QA-01 e do QA-02;
  - o fuso da empresa substitui o fuso global da configuração usado pela IA (limite registrado na mvp-ia).
- Complemento (P-LOTE01 QA-01, 2026-12-16): bloco "Cadastro da empresa" no primeiro acesso do administrador, separado dos atendimentos, com nome fantasia e fuso obrigatórios e a empresa em uso identificada; sem recadastro a cada acesso, sem criar empresa pela tela e sem virar conhecimento. Antecipado por instrução do Victor; os complementares (razão social, CNPJ, logotipo etc.) continuam pendentes.

**MEL-036: Números de atendimento (QA-01B)**
- Decisão 61. Desenho: seção 3. Marco previsto: `feat/qa-01b-numeros`.
- Inclui o apelido do número em Atendimentos, Supervisão e Conhecimento.
- Dependência: a verificação real é da M3 (MEL-055).

**MEL-037: nomenclatura (QA-01.1)** e **MEL-038: apelido do cliente (QA-01.2, decisão 58)**
- Evidência: commit `6e4cd19`; migração 0014.
- Testes: `QaF5Testes` e REG-030.
- Homologação: pendente (roteiro A em `qa-homologacao.md`).
- Dependência: a retenção do histórico do apelido segue MEL-047.

**MEL-039: número compartilhado ou reciclado.** Pendência funcional já registrada.

### Notificações

**MEL-040: mensagens operacionais específicas**
- Solicitação (P-MVP §7):
  - eliminar "Aceito pelo backend";
  - confirmação específica por ação (assumir, liberar, encaminhar, aprovar, rejeitar, editar cliente, pausar e reativar número, enfileirar, enviar);
  - em caso de falha, problema e ação possível; detalhe técnico só em Eventos;
  - revisão geral dos textos técnicos.
- Hoje: `ResultadoAcao` com o padrão "aceito pelo backend" (`componentes/base.tsx:98`) e "aceito pelo backend (envio sujeito à validação)" (`Atendimentos.tsx:234`).
- Agrupar com MEL-041.

**MEL-041: estados de envio distintos**
- Solicitação: distinguir na interface a mensagem enfileirada, enviada, entregue e com falha (P-MVP §7).
- Dependência: os estados já existem no backend (outbox e status da Meta simulados); a correspondência fica para o planejamento.
- Complemento (P-LOTE03 QA-12, 2026-12-16): o card do atendimento mostra a situação da pendência (aguardando a IA, resposta na fila de envio, envio incerto, resposta bloqueada). Entregue em parte no lote 03; entregue e lida (status da Meta) continuam pendentes.

**MEL-042: central de notificações operacionais**
- Solicitação: central com 10 categorias, navegação até o item respeitando permissões e sem duplicação excessiva (P-F5 §11).
- Hoje (parcial):
  - `FeedAvisos` (avisos do hub em tempo real, com link para a conversa) e `Toasts`;
  - os avisos valem só para a sessão ("Nenhum aviso recebido nesta sessão");
  - não há central persistente, leitura nem agrupamento.
- As 10 categorias pedidas (P-F5 §11, sanitizadas): pedido de intervenção humana; falha de processamento; resposta bloqueada; violação de política; mensagem sinalizada; cancelamento de resposta; envio incerto; motor de IA indisponível; alterações operacionais; início e conclusão de simulações. Navegar até o atendimento ou evento respeitando permissões; evitar duplicação excessiva sem ocultar evento relevante. A cobertura de cada categoria **não foi conferida** item por item nesta auditoria.
- Achado aceito da revisão final da F5 (seguranca 12): avisos de gestão sem filtro por supervisor. Revisto aqui se as permissões do supervisor forem restringidas.
- Dependência: MEL-024. A homologação é o módulo QA-05.

### Indicadores

**MEL-043: painel analítico com indicadores definidos**
- Origem: P-F5 §11 (operacionais, de IA e técnicos, com definição publicada; o que é indisponível aparece como indisponível).
- Evidência: `ServicoAnalise` com definições; `VisaoGeral.tsx`.
- Testes: e2e de indicadores.
- Homologação: QA-05.
- Limitação: o cálculo de cada indicador frente à definição **não foi refeito** nesta auditoria.

**MEL-044: desempenho do motor na interface**
- Solicitação:
  - Etapa B: "apresentação de informações de desempenho";
  - P-MVP §6: registrar provedor, modelo, versão, espera, latência, tokens, falhas e recursos.
- Hoje (parcial):
  - `execucoes_motor` grava provedor, modelo, digest, espera, latência, tokens, resultado e tipo, sem conteúdo, com RLS;
  - situação do motor em Configurações e no Simulador;
  - medições por empresa (A8).
- Falta: apresentação de desempenho para o usuário e consumo de recursos (CPU/GPU), que não é medido.
- Achado aceito da revisão final da mvp-ia (seguranca 15) entra aqui. Textos de custo e tokens passaram a seguir o motor em uso (RT-016, 2026-12-14).
- Origens: Etapa B e A8.

**MEL-045: avaliação humana da qualidade**
- Solicitação: "respostas incorretas identificadas", "avaliações humanas e resultados dos cenários" (P-F5 §11); a homologação conversacional não se reduz a testes (P-MVP §12).
- Hoje: não existe marcação humana de resposta incorreta; o A9 avalia fora do produto.
- Dependências: MEL-024 e MEL-047 (retenção, permissões, proteção de dados e LGPD).
- Decisão 77 (U5): positivo ou negativo, motivo categorizado (incorreta, inventada, conhecimento inadequado, interpretação, contexto, comunicação, encaminhamento indevido, violação de política, adequada), observação opcional, resposta avaliada, modelo e provedor, avaliador e data. Referencia a mensagem, sem copiar o conteúdo da conversa. Não altera nada automaticamente e não vira treinamento.
- Achado aceito da revisão final da F5 (guardião 3): paráfrases de autodeclaração como humano não são detectadas de forma determinística; limite documentado, coberto pela avaliação humana.

### Segurança e permissões

Os registros **MEL-046 a MEL-050** espelham pendências funcionais já listadas no `project-context.md` e nas decisões 26, 30 e 38. Ficam aqui só para entrar na priorização, sem repetir o texto. Fora isso, a MEL-047 carrega também os riscos de crescimento dos registros: `execucoes_motor`, apelidos e tipo de resposta. Desde o lote 04 (MEL-082), também os grupos e as classificações de solicitações (`grupos_solicitacao`, `classificacoes_solicitacao`): dado derivado da conversa, visível só para supervisor e administrador; a exclusão futura de mensagens precisa levar essas linhas junto. Desde o lote 05, também os `ajustes_agrupamento`, e os grupos do lote 04 continuam guardados sem uso.

**MEL-069: gestão de usuários e papéis**
- Solicitação (P-AVAL §2, decisão 75): cadastro, vínculo à empresa, papéis, ativação e desativação, permissões conforme as regras, auditoria e revogação de acesso.
- Hoje: chaves de desenvolvimento criadas por linha de comando; papéis conferidos no backend e no banco.
- Dependência: MEL-046 (autenticação de produção). Sem autenticação paralela nem antecipação.

### Infraestrutura e desempenho

**MEL-051: interface e Ollama no `iniciar`**
- Solicitação: reconstruir a interface quando desatualizada, com erro claro; conferir o Ollama e o modelo; documentar (P-MVP §10).
- Evidência: critério A7 e `MOTOR-IA.md`.
- Testes: `ferramentas/laboratorio/testes.cjs`.
- Homologação: pendente, junto com a A10.

**MEL-052: aviso de migração pendente no `iniciar`**
- Origem: em 2026-12-12 o laboratório subiu sem a migração 0015, e o trabalhador da IA falhou com `PostgresException`.
- Proposta: o `iniciar` compara as migrações do código com `schema_migracoes` e para com a instrução de rodar `preparar`, que não recria o banco.
- Exige editar `ferramentas/laboratorio/**`, sob confirmação.

**MEL-053: riscos remanescentes da M2** (P-F5 §2: "não considerar resolvidos só porque documentados")
- margem de 2 s na reativação;
- pausa do código 4 vale para todo o app;
- um handshake TLS por mensagem;
- crescimento dos registros (MEL-047);
- deadlock raro entre envio e desconexão.
- Registro de origem: `m2-webhook-filas.md`, seção 9. O impacto no laboratório e na operação comercial ainda **não foi avaliado**.

**MEL-054: concorrência do trabalhador da IA**
- Hoje: um trabalhador por processo e `OLLAMA_NUM_PARALLEL=1`. Uma geração lenta segura a fila (com a justiça entre empresas mantida).
- Pedido relacionado: "avaliar a concorrência suportada pelo hardware" (P-MVP §6). A medição sob carga **não foi feita**.

**MEL-060: hospedagem de produção com HTTPS**
- Decisão 30. Infraestrutura externa: depende de contratação, que não está autorizada.

### Integrações

**MEL-055 a MEL-057: M3, M4 e M5**
- Conteúdo no `plano-tecnico.md`, seção 4.13.
- Bloqueadas: não iniciar sem autorização (P-F5 §3), e a verificação empresarial na Meta é tarefa do Victor.
- A M3 herda a área de Números (MEL-036).

**MEL-058: templates fora da janela de 24h**
- Decisão 32: nada é enviado fora da janela até existir fluxo de templates autorizado. Aguarda o cliente.

**MEL-059: coexistência do app com a Cloud API**
- Decisões 31 e 34b: desligada, sem impedir a implementação futura.

### Testes e homologação

**MEL-061: fechamento do PR #16**
- Pendências de 2026-12-13, todas feitas em 2026-12-14:
  - e2e `qa-conhecimento.spec.ts` contra o laboratório: aprovado (suíte completa com o Ollama: 21 aprovados, 1 pulado de propósito; adversarial aprovado com o motor simulado);
  - capturas com `EVIDENCIAS=1` em `.local/laboratorio/evidencias`;
  - critérios do plano marcados: "QA-02.5 (422)", "Migração aditiva aplicada no laboratório sem recriar" e "Testes do portão, da interface e e2e aprovados" (citados pelo nome; os números de linha mudam);
  - commits locais enviados por push comum; PRs #17, #18 e #19 abertos em rascunho.
- Defeitos encontrados pelo e2e e corrigidos: textos de "motor simulado" fixos com o Ollama em uso (RT-016, na mvp-ia); sufixo numérico do assunto confundido com dado protegido (só no teste, na F5); seletores ambíguos (só nos testes).
- Merge: não autorizado.
- **Diagnóstico da pilha em 2026-12-14** (P-MEL2 §6). `master` = `origin/master` = `979d487`; a F5 contém a `master` inteira, sem divergência.

  | Branch | Base | Commits próprios | No GitHub | Migrações próprias | Conteúdo exclusivo |
  |---|---|---|---|---|---|
  | `feat/f5-laboratorio` | `master` | 15 (11 enviados + 4 locais) | PR #16 em `780e9bb`, fora do rascunho, CI verde (3 checks) **só até ali** | 0013 (enviada) e 0014 (no commit local `6e4cd19`) | laboratório, interface React, QA-01 e QA-02; 120 arquivos |
  | `feat/mvp-secretaria-ia` | F5 local (`596a63a`) | 2 (`df82caa`, `ff0991e`) | não | 0015 | motor Ollama, tipos de resposta, decisões 65 a 69; 56 arquivos |
  | `feat/politicas-painel` | mvp-ia | 1 (`77766c1`) | não | nenhuma | página de Políticas; 16 arquivos |
  | `docs/backlog-melhorias` | políticas | 1 commit (`65df4c8`) e a entrega de 2026-12-14 | não | nenhuma | backlog, supervisor, portão integrado; sem `src/` |

- **Atualização (fim de 2026-12-14):** a tabela acima é o retrato antes do envio. Agora as quatro branches estão no GitHub, com os PRs #16 a #19 (estado na seção 5).
- **Testes na ponta da pilha** (código das três branches), em 2026-12-14:
  - .NET: 1.070 de 1.070 (domínio 292, arquitetura 11, integração 767);
  - interface: 80 de 80;
  - portão: 28 de 28;
  - prova do portão: 15 de 16 (MEL-067).

  O CI nunca rodou sobre os 4 commits locais da F5 nem sobre as outras três branches.
- **Estratégia recomendada** (nenhum passo reescreve histórico; cada merge depende de autorização do Victor):
  1. Enviar os 4 commits da F5 por push comum (avanço rápido) para o CI rodar no #16.
  2. Enviar as outras três branches e abrir PRs **em rascunho**, cada um apontando para a branch de baixo:
     - mvp-ia → F5;
     - políticas → mvp-ia;
     - backlog → políticas.

     O CI de cada PR confere só a diferença da própria camada.
  3. Homologação da onda 0 no laboratório:
     - `preparar` aplica a 0014 e a 0015 sem recriar o banco;
     - QA-01 e QA-02;
     - A10;
     - P8.

     O e2e, as capturas e os critérios 312, 316 e 317 fecham o #16.
  4. Merge em ordem, um por vez, **com commit de merge** (como os PRs #2 a #15): #16, depois mvp-ia, políticas e backlog.
     - Squash ou rebase criariam cópias dos commits, que as branches de cima ainda contêm, e gerariam conflito.
     - Depois de cada merge, a PR seguinte passa a apontar para a `master` e recebe a `master` por merge, sem rebase.
     - A proteção exige a branch atualizada, e o CI roda de novo.
  5. ~~Nenhum marco novo com código (onda 2 em diante) antes do merge do #16, para não aumentar a pilha. A onda 1 é só documento.~~ **Superado em 2026-12-21 (P-DIV, decisão do Victor):** o desenvolvimento empilhado está permitido, com dependências declaradas, governança, testes e revisão (`governanca-orquestracao.md`, seção 3, "Desenvolvimento empilhado"). O merge continua dependendo de autorização explícita do Victor, em ordem, a partir do #16.

**MEL-062: primeira conversa real (A10) e CI da pilha (A12)**
- A10: o Victor conversa pelo laboratório com o `qwen3:8b`, com captura.
- A12:
  - PRs #17 (mvp-ia) e #18 (políticas) abertos em rascunho em 2026-12-14; o CI roda em cada camada;
  - os PRs empilhados apontam para a branch de baixo até o #16 ser integrado.
- Correção do processo (RT-016): todo marco que mexe no laboratório ou na interface roda o e2e contra o laboratório antes do PR.
- A10 preparado: Ollama local com `qwen3:8b` (primeiro modelo de homologação, P-AVAL); roteiro em `docs/laboratorio/roteiro-onda0.md`.
- **Homologação parcial (P-HOM1 §1, 2026-12-15):**
  - **R1, conversa real com a IA: APROVADO pelo Victor.** A aprovação é da experiência conversacional avaliada, não a certificação integral da segurança do motor. A segurança continua garantida pelo validador do backend e pelos testes adversariais. Os limites conhecidos estão registrados (decisão 57, MEL-007);
  - R2 (Políticas), R3 (nomes e apelido) e R4 (conhecimento a partir da conversa) aguardam a avaliação. O laboratório fica disponível para eles;
  - A10 marcado no plano do mvp-ia;
  - A12: CI verde nos PRs #17 a #19 depois da correção de identidade (2026-12-15).
- Triagem dos apontamentos da homologação (P-AVAL §9): o Supervisor confronta cada apontamento com o backlog (sem duplicar) e separa **defeito que impede a homologação** (corrigido no PR da camada) de **melhoria de experiência** (vira MEL para as ondas seguintes). Observação de UX não vira bloqueio de merge automaticamente.

**MEL-063: homologação dos módulos QA-03 a QA-07**
- Sequência do P-QA:
  - QA-03 assuntos;
  - QA-04 atendimento e supervisão;
  - QA-05 painel e notificações;
  - QA-06 inteligência conversacional;
  - QA-07 validação integrada e regressão.
- Cada módulo homologa os `MEL` do tema correspondente.

**MEL-064: piloto com a primeira empresa (F7)**
- Depende de: assuntos e textos da empresa, MEL-055, MEL-060 e MEL-046.

### Governança e desenvolvimento

**MEL-065: backlog e Supervisor de Melhorias**
- Solicitação: P-MEL §1 a §8 e §13; autorizado no P-MEL2 §1 e §3.
- Entregue:
  - este arquivo;
  - o subagente `.claude/agents/supervisor-melhorias.md` (2026-12-14): só leitura, propostas ao agente principal, sem autoridade sobre decisões, requisitos, operações sensíveis ou merge;
  - a regra G13 da governança: consultar e atualizar o backlog; não apagar registros; o Ruflo não é a única fonte;
  - a linha no `AGENTS.md` e o agente na tabela da seção 5 da governança.
- Homologação: avaliação do Victor sobre esta entrega.

**MEL-066: backlog verificado pelo portão e pelo Ruflo**
- Solicitação: tornar o procedimento verificável sem burocracia (P-MEL §10); autorizado no P-MEL2 §2.
- Entregue em 2026-12-14:
  - `comum.cjs`: lê o índice do backlog e o inclui na sincronização;
  - `governanca.cjs`, `conferirMelhorias` (hook e CI, nas duas fases):
    - linha `Melhorias:` na seção 1 do plano;
    - referência inválida em qualquer parte do plano;
    - item da linha aguardando decisão, bloqueado, adiado, superado ou incorporado;
    - na conclusão, item ainda "Registrada" ou "Planejada";
    - sem backlog, o plano não passa (a ausência não libera);
  - `contexto.cjs`: mostra as melhorias relacionadas a cada pedido, como não obrigatórias, e as do plano da branch, com a situação;
  - `sincronizar.cjs`: namespace `melhorias` no Ruflo;
  - `prova.cjs`: contagem do novo namespace e a linha no plano fictício;
  - `MODELO.md`: a linha `Melhorias:`.
  - Os planos da F5, da mvp-ia e de Políticas ganharam a linha, para continuarem válidos quando o validador novo chegar à `master`.
- Sem obrigação implícita, sem bloqueio circular: relacionados e dependências não são conferidos, e "Registrada" ou "Planejada" não impedem começar.
- Nada do que já existia foi afrouxado.
- Testes: 7 casos novos, positivos e negativos, em `testes-unitarios.cjs`. Total de 28 de 28.
- Ressalvas:
  - o CI usa o validador da branch de destino, então a conferência só vale no CI depois que esta branch chegar à `master`;
  - antes disso, vale no hook local desta branch.

**MEL-067: registros desatualizados**
- Encontrado na auditoria:
  - tarefas do Ruflo F5-E2 e F5-E3 continuam "pending", embora entregues no PR #16;
  - tarefa QA-01/02 a 90%; tarefas dos marcos mvp-ia e politicas-painel abertas;
  - `docs/setup/estado-do-projeto.md` é um retrato de 2026-11-25 (diz "sem interface" e "sem IA");
  - o registro do piloto do Ruflo (`ruflo-piloto-qa.md`) para na F4.
- Proposta: atualizar sem apagar o histórico. As tarefas do Ruflo seguem o Git (governança, seção 7: a CLI não conclui tarefas).
- **Registros atualizados em 2026-12-14 (P-AVAL §8):**
  - `docs/setup/estado-do-projeto.md`: seção nova com o estado de 2026-12-14 e a evidência de cada linha; o retrato antigo foi preservado;
  - `docs/setup/ruflo-piloto-qa.md`: revisão de 2026-12-14. As linhas de M1 a Políticas não foram reconstituídas de memória; o texto aponta para as revisões, o retrabalho e as regressões no Git;
  - tarefas do Ruflo pelas ferramentas MCP:
    - F5-E2 e F5-E3 concluídas, com a evidência do PR #16;
    - F5, QA-01/02, mvp-ia e Políticas em andamento (90 a 95%) até a homologação e o merge;
    - QA-01A/01B/02A continua pendente;
  - governança, seção 7: a conclusão de tarefas funciona pelo MCP (a CLI continua sem concluir);
  - backlog: PRs #16 a #19 e decisões 72 a 79.
- **`prova.cjs`, verificação 14:** falha em branch empilhada sobre marcos sem merge. Investigado em 2026-12-14 (P-MEL2 §7).
  - **Causa demonstrada.** O validador foi chamado com os mesmos dados da verificação, sem gravar nada. Nesta branch, o diff contra a `master` tem 171 arquivos, 104 em `src/`, 31 deles de risco alto (validador, elegibilidade, política, migração 0013...). O risco mínimo vira "alto", e o plano fictício declara "médio". Problema devolvido: `risco declarado "médio" abaixo do mínimo "alto"`. Só com o arquivo da prova (`Program.cs`), o mínimo é "médio" e o plano passa.
  - **Evidência na `master`, sem presunção.** Num checkout temporário e limpo da `origin/master` (`979d487`, dentro de `.local/`, removido depois):
    - a prova da própria `master` deu 15 de 16, com a verificação 14 **OK** ("liberou true, memória true, tarefa true");
    - com o portão novo desta entrega sobreposto, também deu 15 de 16, com a 14 **OK**;
    - a falha restante, a 3, é efeito da pasta temporária: a tabela do `ruflo memory peek` corta o caminho longo e o texto "memory.db" some. A memória existia, com 145 registros. Na pasta principal, a 3 passa.
  - **Incompatibilidade efetiva com branches empilhadas** (não é só a prova). Localmente, o portão sempre compara com a `master`; por isso, numa branch empilhada:
    1. o risco e os revisores obrigatórios das branches de baixo são exigidos do marco de cima (excesso de exigência);
    2. na conclusão, o registro de revisão da branch de baixo conta como "deste marco", porque o arquivo aparece no diff. É um afrouxamento possível;
    3. uma branch só de documentos (esta) é tratada como marco, porque o diff contém o `src/` das outras. O hook de contexto acusa "plano ausente", e abrir o PR dela seria bloqueado localmente.

    No CI, o PR que aponta para a branch de baixo já compara com ela (`GITHUB_BASE_REF`), e o PR para a `master` compara com a `master`: o CI está correto.
  - **Proposta** (depende de autorização: edita `ferramentas/portao/**`):
    - base declarada por branch, em configuração local do Git: `git config branch.<branch>.portao-base <branch de baixo>`;
    - o `governanca.cjs` a usa no lugar da `master` só se: ela for ancestral do `HEAD`; e ela ainda não estiver na `master`;
    - sem a configuração, ou com qualquer condição falhando, vale a `master`, como hoje (falha fechada);
    - o CI não muda: continua usando a base do PR;
    - a verificação 14 continua exigindo o que exige; a prova ganha um caso de branch empilhada;
    - testes positivos e negativos, inclusive "base falsa que não é ancestral" e "base já integrada".
  - **Sem a mudança:** a pilha se resolve com o merge em ordem (MEL-061); a falha some quando a F5 e a mvp-ia chegarem à `master`.
  - **Correção feita em 2026-12-14** (autorizada no P-MEL2b §2):
    - `governanca.cjs`, `validarBase`: pura, conservadora. Com qualquer condição falhando, compara com a master. A ancestralidade não basta sozinha; a base também precisa:
      - não estar integrada;
      - ser diferente do HEAD;
      - ter o código coberto pelo plano dela;
      - coincidir com a linha `Base:` do plano do marco;
      - coincidir com o destino do `gh pr create`;
    - a configuração local é `git config branch.<branch>.portao-base <base>`;
    - na conclusão, só conta o registro de revisão que cita o próprio marco;
    - no CI, o plano com `Base:` não pode ir para uma terceira branch;
    - `autorizacao.cjs`: passa o `--base` do PR;
    - `contexto.cjs`: mostra a base usada;
    - `prova.cjs`: o plano fictício declara "alto" com seguranca e guardiao-regras, o máximo, em vez de depender da branch onde roda.
  - **Testes:** 9 casos novos (37 de 37), cobrindo:
    - branch convencional;
    - branch empilhada legítima;
    - branch só de documentos;
    - base inválida;
    - base não ancestral;
    - base manipulada: igual ao HEAD, código sem plano, plano com outra base ou sem base;
    - revisão anterior reutilizada;
    - destino do PR alterado;
    - dependência incorporada à master;
    - sem configuração.
  - **Prova:** 16 de 16 nesta branch empilhada.
  - **Evidência real:** com as bases configuradas, `docs/backlog-melhorias` compara com `feat/politicas-painel` e não é mais tratada como marco. Com destino `master` ou outra branch, volta para a comparação com a master.
  - **Limites:**
    - a base da base não é conferida recursivamente: cada camada é conferida no próprio PR;
    - as branches F5, mvp-ia e Políticas ainda rodam o portão antigo, que é o da árvore delas;
    - a regra passa a valer no CI só depois que esta branch chegar à `master`.

**MEL-068: pedidos originais guardados só nas conversas**
- Os pedidos formais do Victor (P-F5 a P-MEL) não estão no Git: foram recuperados do histórico local das conversas nesta auditoria. Se o histórico se perder, só restam os resumos deste backlog e dos planos.
- Decisão 72 (P-MEL2b §3):
  - nada de transcrições, mensagens originais privadas, históricos pessoais nem arquivo paralelo de conversas, no repositório ou no Ruflo;
  - o backlog guarda, sanitizados, o resumo fiel, os requisitos, as decisões, os critérios, a data e a origem, o histórico, as dependências e as evidências;
  - a deduplicação não elimina requisitos relevantes.
- Conferido em 2026-12-14:
  - os resumos P-F5 a P-MEL2b deste backlog trazem títulos e trechos curtos dos pedidos, sem dados pessoais nem empresariais;
  - a memória do Ruflo tem 291 entradas: cópias do Git, 38 resultados de testes (cerca de 380 bytes cada), 8 registros de marcos com resumo técnico e 1 da prova. Nenhuma conversa nem dado pessoal;
  - a cópia local dos pedidos usada na auditoria ficou numa pasta temporária fora do repositório.

**MEL-088: continuidade entre agentes (P-CONT)**
- Origem: pedido do Victor "Continuidade entre agentes e independência de contexto" (2026-12-17), com prioridade máxima, antes de qualquer lote novo.
- Solicitação (sanitizada): poder alternar entre Claude Code, Codex, Grok ou outro agente, inclusive no limite de uso, sem perder decisões, progresso nem contexto. O Git é a fonte persistente. Os documentos são:
  - ponto de entrada universal (`docs/CONTEXTO-PARA-AGENTES.md`);
  - estado operacional verificado (`docs/desenvolvimento/ESTADO-ATUAL.md`), que distingue implementado, testado, homologado e integrado;
  - mapa técnico por domínio (`MAPA-TECNICO.md`);
  - protocolo de troca com checkpoints no repositório (`PROTOCOLO-HANDOFF.md`);
  - prompt universal (`PROMPT-RETOMADA.md`).

  Leitura em camadas, sem repetir regras nem copiar conversas. Atualização incremental ao fim de cada entrega (G14). Sem agente, serviço ou banco novos; Ruflo e ferramentas são só complemento. Teste real de transferência obrigatório.
- Complementa o MEL-087, que é o pacote de um lote só, e o MEL-067 (registros desatualizados).
- Relacionadas: MEL-065, MEL-068 e decisão 72 (sem transcrições).
- Homologação: aprovada pelo Victor em 2026-12-21 (P-DIV), com as três divergências resolvidas no mesmo pedido.
- Teste de transferência (2026-12-17): agente novo, sem este histórico, do mesmo fornecedor (Claude), porque nem Codex nem Grok estão instalados na máquina. Resultado no `ESTADO-ATUAL.md`, seção 10: os 10 itens foram respondidos corretamente, e as lacunas apontadas foram corrigidas. Falta o teste entre fornecedores diferentes.

## 8. Agrupamento e sequência sugerida

A ordem de registro não é a ordem de execução. Critérios, nesta ordem:
1. fechar o que já está pronto;
2. a proposta central (conversa real);
3. a operação do dia a dia;
4. as decisões já tomadas;
5. a configuração da secretária, que depende de UX e de novas decisões;
6. o que é externo.

**Ondas adotadas pelo Victor em 2026-12-14 (P-MEL2 §8).** Substituem a sequência de 2026-12-13, mantida no histórico (seção 11). As dependências reais entre os itens das ondas 3 e 4 são avaliadas antes de fixar os marcos definitivos.

| Onda | O quê | MEL | Forma | Depende de |
|---|---|---|---|---|
| 0. Estabilização e homologação | regularização da pilha (push, PRs em rascunho por camada, merge em ordem); migração 0015 no laboratório; atualização confiável do laboratório (o `iniciar` já recompila a interface desatualizada; o aviso de migração pendente é MEL-052, onda 2); evidências (e2e, capturas, critérios 312, 316, 317); homologação do QA-01 e do QA-02, da IA real (A10) e da página de Políticas (P8); defeitos efetivos encontrados | 061, 062, 067, 018, 019, 037, 038, 025, 028 a 031, 043, 001, 002, 005, 006, 009, 051, 065, 066 | sem escopo funcional novo; defeito encontrado vira correção pontual com registro | o Victor (homologação, push e merges autorizados) |
| 1. Planejamento global de UX/UI | navegação; organização dos módulos; layout; componentes reutilizáveis; hierarquia; fluxos operacionais; Kanban; notificações; configuração da IA; cadastros; conhecimento; **Políticas** (o que pode), **Conhecimento** (o que sabe), **Assuntos e tratamentos** (como age), **Comunicação** (como conversa) | 024, 007, 013, 026, 042, 016, 015 | **documento** para avaliação, em paralelo à onda 0; nada implementado antes da avaliação | decisões 59, 62 a 66 e 70 |
| 2. Experiência operacional (Etapas B e C) | Kanban; ordenação pela primeira mensagem pendente; busca e filtros; mensagens operacionais específicas; estados de envio; notificações; desempenho da IA; atualização confiável da interface | 026, 027, 040, 041, 042, 044, 052 | um marco, seguindo o desenho aprovado da onda 1 | onda 1 avaliada; CF-6 (o "merge do #16" saiu das dependências em 2026-12-21: desenvolvimento empilhado permitido) |
| 3. Cadastros | Minha empresa; Números de atendimento; identificação e personalização dos registros; o que os escopos de conhecimento exigem dos cadastros | 035, 036, 038, 039 | marcos já desenhados (`qa-01a-empresa`, `qa-01b-numeros`), ajustados à navegação da onda 1 | homologação do QA-01; onda 1 |
| 4. Configuração da inteligência | QA-02A (abrangência, precedência, substituição explícita); QA-03 (assuntos, classificação, tratamentos, autonomia, encaminhamento, esclarecimento); Comunicação | 020 a 023, 012 a 017, 007, 008 | marcos definidos depois de avaliar as dependências reais | ondas 1 e 3; homologação do QA-02 |
| 5. Homologação integrada | o produto como um todo, com o motor real e as configurações feitas pela interface; QA-04 a QA-07 | 063, 045, 053, 054 | roteiros do QA | ondas anteriores |
| Futuro | provedores externos e por empresa; M3 a M5; templates; coexistência; produção; piloto; segurança de produção | 003, 004, 055 a 060, 064, 046 a 050 | só com autorização | Victor, Meta, contratação |

**Bloqueios principais:**
- a homologação do QA-01 e do QA-02 (onda 0) segura as ondas 3 e 4;
- a pilha de branches sem merge (#16 a #25) aumenta o risco de conflito a cada marco novo. ~~Regularização em MEL-061: nenhum marco com código antes do merge do #16.~~ Desde 2026-12-21 (P-DIV) o desenvolvimento empilhado é permitido, com dependências, governança, testes e revisão; o risco é tratado com a base declarada em cada plano e o merge em ordem quando o Victor autorizar.

## 9. Supervisor de Melhorias (responsabilidade)

**Diagnóstico do que existe:**

| Mecanismo | Cobre | Não cobre |
|---|---|---|
| Agentes `arquiteto`, `seguranca`, `guardiao-regras`, `testes`, `desenvolvedor` | desenho, regras, segurança, testes e código **de um marco** | o que fica entre os marcos: pedidos não implementados, duplicidades, prioridade |
| Plano do marco (seções 1 a 9) e portão | o ciclo de **uma** mudança em `src/`, verificado pelo hook e pelo CI | pedidos que ainda não viraram marco; mudanças só de interface pedidas no QA |
| `project-context.md` (decisões e pendências) | o que foi **decidido** e o que espera decisão | pedidos aprovados "conceitualmente", sem decisão numerada (avisos por assunto, Kanban, ordenação, mensagens) |
| `qa-homologacao.md` | observações do QA-01, QA-01A, QA-01B, QA-02 e QA-02A | Etapas B e C, F5, QA-03 em diante |
| `retrabalho.md` e `regressoes.md` | defeitos e causas | melhorias |
| Ruflo (memória e tarefas) | busca por significado e ciclo dos marcos | situação confiável (tarefas desatualizadas: MEL-067) |

**O que faltava:** um lugar único para os pedidos entre os marcos, com situação e homologação, e alguém responsável por consultá-lo. As Etapas B e C, por exemplo, existiam só na conversa e em duas linhas do plano da mvp-ia.

**Proposta:** reaproveitar sem duplicar.
1. **Este backlog** é o registro: nenhum mecanismo paralelo. O `qa-homologacao.md` continua com o detalhe técnico das observações do QA, e o backlog aponta para ele.
2. **A responsabilidade é do agente principal**, que já coordena (governança, seção 5), nos quatro momentos da seção 1: pedido, planejamento, revisão e conclusão. Não há processo permanente em execução.
3. **Subagente `supervisor-melhorias`** (`.claude/agents/`), para as auditorias pesadas: consolidar um pedido longo contra o backlog, revisar o backlog no fim de um marco e procurar pendências esquecidas.
   - ferramentas: só leitura (Read, Grep, Glob);
   - entrega a proposta de registro ao agente principal, que edita o arquivo;
   - sem autoridade para mudar decisões, descartar pedidos, aprovar nada ou fazer merge.
   - **Criado em 2026-12-14** (autorizado no P-MEL2 §1): `.claude/agents/supervisor-melhorias.md`.
4. **Verificação (MEL-066, implementada em 2026-12-14, autorizada no P-MEL2 §2):** detalhe no registro MEL-066 e na seção 6 da governança. Custo: conferências de forma sobre o plano, sem etapa nova.
5. **Regra permanente:** G13 em `docs/governanca-orquestracao.md`.

## 10. Não verificado nesta auditoria

| Item | Por quê |
|---|---|
| Homologação informal | não há registro de homologação depois da F5; o que o Victor viu no uso do laboratório sem registrar não pode ser conferido |
| e2e `qa-conhecimento.spec.ts` e capturas | não foram executados contra o laboratório (exigem o servidor iniciado pelo Victor) |
| Migração 0015 no banco do laboratório | a aplicação depende do `preparar` rodado pelo Victor. Em 2026-12-14, o contêiner estava de pé, mas a consulta só de leitura exigiria as credenciais do laboratório, guardadas como segredo, e não foi feita. O `situacao` não mostra migrações; o `preparar` aplica as pendentes sem recriar o banco |
| Cobertura dos 19 cenários do disparador e das 10 categorias de notificação | exige teste funcional item por item (QA-05 e QA-07) |
| Cálculo dos indicadores frente às definições | idem |
| CI dos commits ainda não enviados do PR #16 e da pilha | o CI só roda depois do push e do PR |
| Origem de "dupla aprovação" (CF-4) | não encontrada nos documentos. Resolvido pela decisão 71; investigação na seção 6 |
| Conversas anteriores a 2026-11-24 (dois históricos antigos) | anteriores ao laboratório; as decisões delas já estão no `project-context.md` |
| Conteúdo das entradas da memória do Ruflo | conferidas a lista dos marcos e as tarefas, não o texto de cada entrada; o Git prevalece |

## 11. Histórico do backlog

- 2026-12-13: criado na auditoria (P-MEL). Fontes consultadas:
  - `project-context.md`, regras e governança;
  - os 6 planos de marco, as revisões de 2026-12, retrabalho e regressões;
  - `qa-homologacao.md`, o desenho do QA-01A, QA-01B e QA-02A, os documentos do laboratório e o plano técnico;
  - git log, branches e PRs #1 a #16;
  - código da interface e da supervisão (amostras citadas);
  - memória e tarefas do Ruflo;
  - pedidos do Victor recuperados do histórico local das conversas (P-F5 a P-MEL).
- 2026-12-14 (P-MEL2):
  - backlog adotado como referência oficial;
  - subagente `supervisor-melhorias` criado (MEL-065);
  - portão integrado (MEL-066);
  - regra G13;
  - CF-3 e CF-4 resolvidos (decisões 70 e 71);
  - diagnóstico da pilha e estratégia de regularização (MEL-061);
  - investigação do `prova.cjs` (MEL-067);
  - ondas 0 a 5 adotadas no lugar da sequência de 2026-12-13, que era: 0 fechar o pronto, 1 Etapas B e C, 2a desenho de UX, 2b cadastros e escopos, 3 QA-03, 4 qualidade.
  - MEL-068 (guardar os pedidos originais no repositório) continua aguardando decisão.
- 2026-12-14 (P-MEL2b):
  - pilha enviada por push comum; PRs #17 a #19 em rascunho, cada um para a branch de baixo;
  - MEL-067: portão com branches empilhadas (base validada);
  - decisões 72 (MEL-068) e 73 (MEL-010);
  - e2e contra o laboratório (Ollama), critérios da F5 marcados, RT-016;
  - propostas do Supervisor aplicadas: situações de MEL-010, 013, 042, 044, 004, 061, 062, 067 e 068; CF-7 registrado; CF-6 ampliado; categorias de notificação e cenários do disparador transcritos de forma sanitizada; achados aceitos de revisões ligados aos MEL;
  - roteiro da onda 0 (`docs/laboratorio/roteiro-onda0.md`) e desenho global de UX/UI (`docs/desenvolvimento/ux/desenho-global.md`, MEL-024).
- 2026-12-15 (P-HOM1):
  - R1 aprovado e R2 a R4 aguardando (MEL-062);
  - lacuna de identidade do validador corrigida no PR #17 (MEL-007, REG-034, RT-017);
  - protótipos P1 e P2 entregues para avaliação (MEL-024);
  - P3 e P4 depois da avaliação.
- 2026-12-14 (P-AVAL): decisões 74 a 79 (U1 a U6); CF-7 resolvido; MEL-069 e MEL-070 criados; MEL-007, 010, 016, 024, 045 e 062 atualizados; regra de leitura da política em `governanca-conhecimento.md` (U3); MEL-067 (registros desatualizados) tratado.
- 2026-12-16 (P-LOTE01, QA Lote 01): implementação imediata autorizada pelo Victor, sobre a pilha existente (#16 a #19), sem reorganizar o menu e sem iniciar outras ondas. Isso antecipa MEL-012, MEL-013 e MEL-015 (onda 4) e MEL-035 (onda 3), dispensando por instrução explícita a avaliação da onda 1 e a homologação prévia do QA-01 e do QA-02 (CF-5). MEL-071 a MEL-074 criados; complementos em MEL-012, 013, 015 e 035. Marco `feat/qa-lote01`.
- 2026-12-16 (conclusão técnica do QA Lote 01): MEL-012, MEL-071, MEL-072, MEL-073 e MEL-074 passam a "Aguardando homologação"; MEL-013, MEL-015 e MEL-035 também, só na parte entregue no lote. Evidências: plano `qa-lote01.md`, seção 8; revisão final em `revisoes/2026-12-16-qa-lote01.md`; testes do portão, do painel e e2e no laboratório. Falta o uso real pelo Victor.
- 2026-12-16 (decisão 80): o Victor decidiu que ampliar ou retirar o prazo máximo não devolve conhecimento ao uso sem reavaliação e aprovação humana. Registrado como MEL-075 (Planejada), sem implementação nem bloqueio do reteste. Merges da pilha (#16 a #20) ainda não autorizados; próximo passo: avaliação prática do Victor.
- 2026-12-16 (P-LOTE02, QA Lote 02): implementação imediata autorizada pelo Victor, empilhada sobre o lote 01 (#20), sem reorganizar a navegação e sem outras ondas. Antecipa o MEL-026 e parte do MEL-027 (onda 2); a dependência "merge do #16" fica dispensada por instrução explícita. Itens:
  - QA-07 complementa o MEL-013;
  - QA-09 complementa o MEL-012;
  - QA-10 entrega o MEL-026 e a espera e a ordem do MEL-027;
  - QA-08 e QA-11 são novos: MEL-076 e MEL-077.
- 2026-12-16 (conclusão técnica do QA Lote 02): MEL-026, MEL-076 e MEL-077 passam a "Aguardando homologação". O MEL-027 também, na parte entregue (espera pela primeira mensagem pendente, ordem e limite por estado); a busca e os filtros no servidor continuam pendentes. MEL-012 e MEL-013 recebem os complementos.
  - Pendência para o Victor (MEL-012, QA-09): o catálogo do laboratório tem 10 assuntos de teste com sufixo aleatório no nome ("Prazo de retorno wpcemihw", "Sábados 1797280115815"), criados pelo e2e em 2026-12-14. Não foram alterados, porque o catálogo é imutável, e "renomear" fundiria assuntos e mudaria vínculos. A causa foi corrigida no e2e, que agora usa nomes fixos ("Teste e2e: …"). Limpar os registros fica como opção, se autorizada.
- 2026-12-16 (P-LOTE03, QA Lote 03): implementação imediata autorizada pelo Victor, empilhada sobre o lote 02 (#21), sem outras ondas. Itens:
  - QA-12 complementa o MEL-026 (colunas por responsável) e entrega parte do MEL-041;
  - QA-13 complementa o MEL-026 (resposta na base do histórico);
  - QA-15 complementa o MEL-013;
  - QA-14 e QA-16 são novos: MEL-078 e MEL-079.
- 2026-12-16 (conclusão técnica do QA Lote 03): MEL-078 e MEL-079 passam a "Aguardando homologação"; o MEL-041 também, só na parte entregue (envio na fila e envio incerto no card; falha de entrega e a situação "atrasada" com o trabalhador parado continuam pendentes). MEL-026 e MEL-013 recebem os complementos. Evidências: plano `qa-lote03.md`, seção 8; revisão final em `revisoes/2026-12-16-qa-lote03.md`; regressão REG-037. MEL-032 e MEL-034 continuam sem decisão e sem mudança.
- 2026-12-16 (P-LOTE04, QA Lote 04): implementação imediata pedida pelo Victor, empilhada sobre o lote 03 (#22). QA-17 é novo (MEL-080, relacionado ao MEL-009); QA-18 complementa o MEL-009 (prazos explicados); QA-19 e QA-21 são novos (MEL-081, relacionado ao MEL-018); QA-20 é novo (MEL-082).
- 2026-12-17 (conclusão técnica do QA Lote 04): MEL-080, MEL-081 e MEL-082 passam a "Aguardando homologação"; o MEL-009 recebe o complemento dos prazos (QA-18). Evidências: plano `qa-lote04.md`, seção 8; revisão final em `revisoes/2026-12-17-qa-lote04.md`; regressão REG-038; validação do agrupamento em `docs/laboratorio/qa-lote04-agrupamento.md`. A nota de retenção dos grupos entrou no MEL-047.
- 2026-12-17 (P-LOTE05, QA Lote 05): QA-22 a QA-26 novos (MEL-083 a MEL-087), sem duplicidade no backlog. O QA-23 substitui a estrutura de grupos do MEL-082, e o Ollama sai do agrupamento (decisão 81 b). O QA-25 sobrepõe em parte o MEL-013.
- 2026-12-17 (P-LOTE05 QA-23): pendência de 2026-12-16 (MEL-012, QA-09) respondida: os assuntos de teste com sufixo não são limpos nem renomeados; o título legível vem do MEL-084. No laboratório: 13 (6 "Sábados …", 4 "Prazo de retorno …", 3 "Teste e2e: …" de nome fixo, que o catálogo não duplica).
- 2026-12-17 (conclusão técnica do QA Lote 05): MEL-083 a MEL-087 passam a "Aguardando homologação". Evidências: plano `qa-lote05.md`, seção 8; revisão final em `revisoes/2026-12-17-qa-lote05.md`; handoff em `docs/desenvolvimento/qa/qa-lote05-handoff.md`. Ficam anotados, sem implementação:
  - MEL-082: remover o código do agrupamento do lote 04 (`ServicoAgrupamento`, classificador do Ollama) depois da homologação, sem apagar os dados;
  - MEL-084: ler o painel do agrupamento numa transação só e reconhecer "regra geral × exceção";
  - MEL-086: trocar a busca por texto do teste de natureza por verificação mais forte.
- 2026-12-17 (P-CONT): MEL-088 novo. Complementa o MEL-087 (pacote por lote) com a estrutura permanente de continuidade; sem duplicidade. Regra G14 acrescentada à governança.
- 2026-12-21 (P-DIV): estrutura de continuidade aprovada pelo Victor (MEL-088). As três divergências do `ESTADO-ATUAL.md` resolvidas: (1) o portão passa a pedir confirmação para `laboratorio.cjs recriar` em qualquer forma (decisão 82), com testes positivos e negativos; (2) a regra do MEL-061 "nenhum marco com código antes do merge do #16" foi superada: desenvolvimento empilhado permitido, com dependências, governança, testes e revisão, e merge só com autorização; (3) título do PR #16 corrigido (sem "rascunho"). Sem merge, sem recriação do banco.

## Apêndice A: subagente Supervisor de Melhorias

O texto proposto em 2026-12-13 foi autorizado no P-MEL2 §1 e criado em 2026-12-14 em `.claude/agents/supervisor-melhorias.md`. O arquivo é a versão que vale; ele acrescenta ao texto proposto as responsabilidades listadas no P-MEL2 §1: preservar requisitos complementares e origens, mapear dependências, revisão periódica e pendências esquecidas ou parciais.
