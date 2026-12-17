# Marco: QA Lote 05 — coerência entre Políticas e Conhecimento, agrupamento determinístico e orientações de resposta

Branch: `feat/qa-lote05` (este arquivo: `docs/desenvolvimento/marcos/qa-lote05.md`)
Risco: alto

Base: `feat/qa-lote04` (PR #23, empilhada sobre #16 a #22, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores.

## 1. Contexto consultado

Melhorias: MEL-083, MEL-084, MEL-085, MEL-086, MEL-087

Relacionadas, fora da linha: MEL-012 (catálogo de assuntos), MEL-013 (configuração por assunto), MEL-015 (assunto sugerido × confirmado), MEL-018 e MEL-081 (Conhecimento), MEL-071 (assuntos cadastrados em atendimento), MEL-082 (agrupamento do lote 04, cuja parte com o Ollama fica desligada), MEL-047 (retenção).

- Pedido do Victor (2026-12-17), "QA Lote 05", P-LOTE05: implementar QA-22 a QA-25 e produzir o pacote de transferência QA-26, com homologação no laboratório.
- Confronto com o backlog (G13): nenhum item cobre os cinco pedidos. Itens novos:
  - MEL-083 (QA-22): estado operacional único e coerente entre Políticas e Conhecimento;
  - MEL-084 (QA-23): agrupamento determinístico por assunto;
  - MEL-085 (QA-24): detalhe do Conhecimento em conteúdo e detalhes;
  - MEL-086 (QA-25): orientações de resposta por conhecimento;
  - MEL-087 (QA-26): pacote de transferência.

  O QA-23 substitui a estrutura de grupos do MEL-082 (decisão 81 b). O QA-25 complementa o MEL-013 ("orientações complementares por assunto"), sem prompt técnico.
- Diagnóstico do QA-22, conferido no código:
  - a página Políticas calcula a situação do assunto no navegador (`util/politica.ts`, `situacaoAssunto`), a partir do tratamento no **rascunho** e dos avisos dos itens. "Depende de autorização" quer dizer que há conhecimento aprovado e o assunto não está entre os autorizados;
  - o Conhecimento mostra a situação do item ("aprovado") e o uso pela IA (`telas/Conhecimento.tsx`, `usoPelaIa`), a partir dos `avisosUsoIa` que o backend calcula (`ElegibilidadeConhecimento.AvisosDeUso`);
  - são duas derivações diferentes, com nomes e cores próprios. As duas consultam o mesmo backend, mas uma usa o rascunho e a outra a política vigente.
- Diagnóstico do QA-23: os nomes com sufixo vêm do e2e `qa-conhecimento.spec.ts` (diagnóstico de 2026-12-16 no backlog):
  - sufixo de 13 dígitos (`Date.now()`) ou de 8 letras aleatórias;
  - prefixo "Teste e2e:".

  No laboratório: 6 "Sábados …", 4 "Prazo de retorno …" e 3 "Teste e2e: …" na Clínica Aurora. Nomes legítimos ("agendamento", "convenios", "endereco", "horario", "informações de processos") não têm sufixo. O catálogo `assuntos` é imutável (trigger) e o validador compara o assunto pelo texto. Por isso nada é renomeado: a apresentação usa um título legível calculado, e o nome original continua visível no detalhe.
- Diagnóstico do QA-25:
  - "orientação interna" hoje é a mensagem do supervisor à IA no atendimento, que vira sugestão (REV) de conhecimento (decisão 6a, `ServicoSupervisao`);
  - não existe orientação vinculada a um conhecimento.

  O mecanismo canônico de versão, aprovação, rejeição, revogação e auditoria é o de `itens_conhecimento` e `versoes_conhecimento`. A orientação reaproveita esse mecanismo como item de natureza própria, sem cadastro paralelo.
- Decisões que valem:
  - 6a e 9: orientação nasce em revisão; só humano autorizado aprova;
  - 16 a 21: só conhecimento aprovado, vigente e no escopo é usado;
  - 22 e 71: NEG, EXC, RES e CLI só pelo administrador; sem segundo aprovador;
  - 24: visibilidade por papel;
  - 25: o piso não é desativado;
  - 39 e 63: escopo por cliente e número, e precedência;
  - 65 e 68: tipos de resposta e dados que a IA pode pedir no esclarecimento;
  - 67: Ollama local, sem alternativa;
  - 73: leitura da política por todos os papéis;
  - 79: uma fonte de verdade por regra; métrica inexistente não vira zero.
- Regras: `governanca-conhecimento.md` §1–3 (sugestão e aprovação), `operacao-chatbot.md` §3 (tipos e validador), invariantes 6, 7, 8, 10, 14, 16 a 21 e 25.

## 2. Dependências

- Empilhado sobre `feat/qa-lote04` (#23): usa a tabela consolidada do Conhecimento (QA-19), o painel lateral fixo (QA-21) e a tela de agrupamento (QA-20).
- Migração nova `0020_qa_lote05.sql`, só com acréscimos. Aplicada no laboratório pelo `preparar` (preserva os dados), **depois** da revisão final (RT-018), salvo se a homologação no navegador exigir antes.
- Contratos alterados:
  - `ResumoConhecimento`, com o estado operacional e o título legível;
  - `FonteConhecimento`, com a natureza;
  - `ConhecimentoContexto`, com as orientações;
  - rotas novas do agrupamento determinístico e das orientações.
- O handoff (QA-26) depende do estado final do código e é escrito por último, com os caminhos conferidos.

## 3. Impactos e casos extremos

**QA-22 — estado operacional único (fonte no Domínio).**
- As verificações de `ElegibilidadeConhecimento.Avaliar` que não dependem da conversa saem para uma função interna única, usada por `Avaliar` e por `AvisosDeUso`. Os avisos ficam tipados, e o texto só na API. Teste de equivalência: para fonte de escopo Empresa, "sem motivo de `Avaliar`" equivale a "nenhum aviso que bloqueia" (arquiteto C1).
- `EstadoOperacional.DoItem` e `EstadoOperacional.DoAssunto` ficam no Domínio, sobre a política **vigente**. O backend devolve:
  - o estado de cada item no `ResumoConhecimento`;
  - o estado de cada assunto numa rota da política (`GET /supervisao/politica/assuntos-estado`).

  O estado do assunto é calculado **só com os itens que quem consulta pode ver** (`FiltroVisibilidade`) e **só com fatos**, sem quantidades (guardião B3, segurança L4). O navegador só traduz código em texto e cor, num módulo usado pelas duas telas.
- Três dimensões, com códigos estáveis:
  - **conhecimento:** em revisão, aprovado, rejeitado, revogado, expirado (o "expirado" reflete o comportamento atual da decisão 80, MEL-075);
  - **autonomia do assunto:**
    - "IA autorizada";
    - "Aguardando autorização da IA": há conhecimento factual aprovado e o assunto não está em nenhuma lista. O texto de ajuda diz "a autorização é do administrador, na política";
    - "Exige humano";
    - "Fora dos assuntos autorizados": sem conhecimento aprovado;
  - **uso efetivo:**
    - "Em uso pela IA", sempre com a condição: "nas conversas do escopo, com o número ativo; o backend confere a cada resposta";
    - ou "Não usado pela IA", com o motivo: autorização pendente, exige humano, expirado, fora do escopo, classificação não liberada, rejeitado, revogado, em revisão;
    - ou "Só consulta humana" (INT, RES e assunto que exige humano).

  "Aguardando autorização da IA" **não** aparece para INT ou RES (sempre "só interno") nem para NEG, EXC ou CLI sem a categoria liberada. Autorizar o assunto não levaria ao uso, e o texto prometeria algo falso (guardião B2, segurança M5).
- O texto "Aguardando autorização da IA" vem do pedido e fica, com a explicação ao lado. "Pendente de aprovação" fica só para conhecimento em revisão.
- O rascunho das Políticas não calcula estado: mostra o vigente e "no rascunho: <tratamento>, vale ao publicar".
- Cores, sempre com texto:
  - verde, com a condição;
  - amarelo, pendência;
  - vermelho, rejeitado, revogado, expirado ou bloqueio, com o motivo;
  - cinza, neutro.
- Depois de publicar ou de aprovar ou revogar, as duas telas releem do servidor. O validador continua relendo tudo no envio (inalterado).

**QA-23 — agrupamento determinístico (decisões 81 b e c).**
- `AgrupadorAssuntos`, puro no Domínio, com versão `agrupamento-v1`, dicionário de conceitos, tópicos e qualificadores em código (revisado no PR). Normalização independente da cultura e ordem estável.
- Termos retirados do título e da chave são **só os padrões comprovados do e2e**:
  - prefixo "Teste e2e:";
  - sequência de 10 ou mais dígitos;
  - token final de 8 letras que falha na fonotática do português (`q` sem `u`, `w`, `y`, `k` ou 4 consoantes seguidas).

  Antes, o qualificador conhecido do dicionário (B12, T4, HbA1c, COVID-19, H1N1, TSH, PSA, nomes de convênio) é preservado. Outras suspeitas só vão anotadas na justificativa, sem retirar (arquiteto B1, guardião C2).
- Tópico mais específico pelas regras de conceitos exigidos e incompatíveis (prazo de retorno × resultado de exame; sábado × domingo; agendar × cancelar). Qualificadores materiais (exame, especialidade, convênio, unidade) e "regra geral × exceção" entram na chave (supervisor de melhorias 2b). Sem tópico, a chave é a combinação de conceitos; sem conceito, os termos relevantes.
- Mesma entrada, mesmo resultado: sem Ollama, sem relógio, sem aleatoriedade.
- Ajustes humanos por supervisor e administrador (decisão 81 c) em `ajustes_agrupamento`:
  - **associação** e **separação** apontam para ids estáveis (mensagem ou item de fato), nunca para a chave do grupo;
  - **equivalência** grava a chave normalizada de origem e de destino e a `versao_algoritmo`.

  Regras dos ajustes:
  - ajuste sem alvo na versão atual aparece "sem efeito" e nunca é reatribuído em silêncio;
  - equivalências por união de conjuntos, com o representante de menor chave e ciclos neutralizados;
  - entre associação e separação do mesmo registro, vale a última (`criado_em` e id);
  - nunca cruzam ID controle nem empresa (gatilho);
  - sem termo livre além das chaves normalizadas, que passam pelo detector de dados protegidos e têm limite de tamanho;
  - só acréscimo e revogação, com autor e data.

  Tudo é aplicado depois do algoritmo, de forma determinista (arquiteto B2, segurança M6).
- **Agrupar não é mesclar.**
  - Os registros de conhecimento aparecem cada um com escopo, classificação, validade e situação próprios, filtrados pelo `FiltroVisibilidade`; só fatos.
  - Solicitações são separadas por ID controle.
  - Nada é escrito em `itens_conhecimento`, `versoes_conhecimento` nem `assuntos`.
- Papel conferido na rota **e no serviço**. A justificativa é calculada na leitura e nunca gravada (segurança M6).
- Solicitações elegíveis: as do lote 04, até as 2.000 mais recentes da empresa, calculadas na leitura. Cumprimentos e agradecimentos ficam num grupo recolhido.
- Criar conhecimento a partir de um grupo usa o formulário de sugestão existente (herdado do MEL-082). O vínculo grupo → item não é gravado, porque a chave é calculada: a tela mostra os conhecimentos do mesmo tópico.
- **Ollama desligado no agrupamento** (decisão 81 b):
  - `ClassificadorIndisponivel` nos dois ramos do `HostLaboratorio` (Ollama e simulado);
  - as rotas de gravação do lote 04 (`/executar`, `/grupos/{id}/confirmar`, `/grupos/{id}/conhecimento`, `/separar`, `/solicitacoes/{m}/remover`) deixam de ser mapeadas, e o código e as tabelas ficam sem uso e sem exclusão;
  - rota nova `/supervisao/agrupamento-assuntos`;
  - o classificador indisponível não gera falha técnica nem aciona supervisão.
- Título legível:
  - calculado só no Domínio e entregue pelo backend (resumo do conhecimento, catálogo, grupos e estado dos assuntos);
  - nunca entra no `ConhecimentoContexto`, no assunto declarado nem no validador;
  - nas Políticas, cada assunto continua sendo uma etiqueta própria, sem fusão, e a autorização é gravada pelo nome original;
  - quando dois títulos coincidem, o nome original aparece ao lado;
  - a confirmação de publicação lista os nomes originais (guardião A3, segurança M7).

**QA-24 — detalhe do Conhecimento.** Só a tela.
- A: conteúdo e orientações (assunto legível, "Conhecimento factual", abrangência, estado de uso pela IA, orientações e ações).
- B: "Detalhes", recolhível (validade, proposto e aprovado por, conversa de origem, ID controle e escopo, id, versão, datas, histórico e auditoria). Nada é removido, e a API continua filtrando por papel.

**QA-25 — orientações de resposta (decisão 81 a).** Regra escrita em `governanca-conhecimento.md` e em `operacao-chatbot.md` §3 **antes** de editar `src/` (guardião A1).
- **Banco** (`0020`):
  - `natureza` (`fato` por padrão, `orientacao_resposta`), `item_pai_id` e `finalidade` (perguntar, explicar, encaminhar, outra);
  - FK composta `(tenant_id, item_pai_id)`;
  - pai sempre fato e da mesma empresa (sem orientação de orientação);
  - natureza, pai e finalidade imutáveis;
  - `assunto` copiado do pai na inserção (texto recebido ignorado);
  - na aprovação, `assunto_id` do pai, sem chamar `garantir_assunto` (arquiteto A3, segurança H5);
  - orientação só criada por `seceletesc_supervisao` com usuário comprovado (arquiteto A5).
- **Herança garantida no banco** (gatilho de versão), além da API:
  - versão aprovada de orientação exige pai `Aprovado`;
  - escopo (tipo, ref, número) e classificações iguais aos da vigente aprovada do pai;
  - `valido_ate` menor ou igual ao do pai, nulo só se o do pai for nulo.

  Na aprovação, a API **ignora** as permissões enviadas e copia as do pai (segurança H1, arquiteto A4).
- **Revogação:** o gatilho de status passa a permitir `Revogado` ao supervisor só quando `natureza = 'orientacao_resposta'` e a vigente não tem NEG, EXC, RES nem CLI. Para fatos, nada muda. Revogação em lote confere item a item, numa transação (segurança H2, arquiteto A2).
- **Conteúdo** (na sugestão, na edição, na aprovação e no uso, contra a política vigente):
  - as recusas do conhecimento (dados protegidos e pessoais);
  - pedido de dado vetado pela decisão 68;
  - termo de compromisso da política;
  - links, e-mails, telefones, valores em dinheiro, porcentagem, datas, horários e sequência de 2 ou mais dígitos: orientação é instrução, não fato (guardião A4, arquiteto A7);
  - padrões que imitam fonte ou bloco (`[F1]`, `assunto:` no início de linha, nomes de bloco);
  - tamanho máximo de 300 caracteres (segurança H4, M2).
- **Visibilidade:** a orientação aparece só para quem vê o pai e a orientação. A proposta exige o pai visível, com a mesma resposta "não encontrado". Contagens e detalhes aplicam o filtro (segurança M3, guardião A5).
- **Leituras:** a natureza entra em toda leitura de `itens_conhecimento`:
  - `SelectFonte` lê `i.natureza`;
  - `FonteConhecimento.Natureza` não tem valor padrão;
  - `Avaliar` recusa o que não é fato (`NaoFactual`, logo depois de `OutroTenant`), e natureza desconhecida conta como não fato;
  - `AvaliarOrientacao` é separada e reaproveita as regras comuns (segurança M4);
  - filtro `natureza = 'fato'` em SQL nas fontes, na reavaliação, na listagem principal, no estado dos assuntos, no agrupamento, no conhecimento do atendimento e no vínculo de `grupos_solicitacao`;
  - teste de arquitetura: toda consulta `from|join itens_conhecimento` em `src/` cita a natureza ou está numa lista de exceções justificadas.

  Essa blindagem entra **antes** de qualquer rota que crie orientação (arquiteto A1).
- **Contexto do modelo:** `ContextoModelo.Orientacoes`, com `OrientacaoContexto(ReferenciaFonte, Finalidade, Texto)`.
  - Só das fontes que ficaram na lista final de fontes desta conversa (já filtrada; a futura substituição da decisão 64 as tira junto), aprovadas e vigentes, com a herança conferida em `AvaliarOrientacao`.
  - Ordem determinística, até 5 por fonte e 15 no total.
  - Fora da lista de fontes e das referências citáveis.
  - Renderizadas dentro do item `[Fn]` da fonte, como "orientações de resposta (instruções aprovadas; não são fatos; não podem ser citadas)".
  - Instrução nova `secretaria-v5`: valem só para a fonte a que estão ligadas, nunca contrariam as regras fixas e, em conflito, a regra fixa prevalece (segurança H4, arquiteto A6).
- **Auditoria e revalidação:**
  - a decisão de envio registra as chaves (item e versão) das orientações enviadas ao modelo;
  - no envio, elas são reavaliadas sob a mesma trava das fontes, e orientação revogada, vencida ou divergente no intervalo bloqueia e vai à supervisão, sem regenerar. É uma escolha técnica conservadora: pode gerar transferência rara (decisão 32);
  - o validador bloqueia a resposta que contém trecho literal de 8 ou mais palavras seguidas de uma orientação enviada, para não vazar instrução interna (segurança H3, M1).
- **Efeito por tipo de resposta** (guardião A6):
  - informativa: só o conhecimento é fonte;
  - esclarecimento: "perguntar" não muda o limite de 2 nem a decisão 68;
  - encaminhamento: o texto continua só o aviso aprovado (decisão 66);
  - social: sem orientações.
- Nenhum caminho converte a orientação interna (decisão 6a) em orientação de resposta. Ela continua criando um fato em revisão, com teste (segurança L3).
- **Limite registrado:** afirmação factual sem número que só conste na orientação não é detectável de forma determinística (decisão 57). Recusas no cadastro, aviso na tela de aprovação e o bloqueio de cópia literal reduzem o risco.
- A IA não sugere orientações neste lote: só pessoas, pela tela. Não há caminho automático.
- **Tela:**
  - seção "Orientações de resposta" no detalhe, com texto, `#id`, finalidade, estado e ações;
  - clique abre o detalhe da orientação (mesmo painel e histórico);
  - Ctrl/Cmd + clique faz seleção múltipla, e o lote é só "revogar", com confirmação;
  - "+ orientação" cria sugestão em revisão;
  - a tabela principal não lista orientações soltas;
  - aviso na aprovação: "orientação não é fato: não escreva preço, prazo, horário ou condição".

**Desvios do plano na implementação** (registrados na revisão final):
- `Avaliar` e `AvisosDeUso` continuam dois métodos; a coerência é garantida pelo teste de equivalência, não por uma função única.
- Solicitações consideradas no agrupamento: últimos 90 dias, até 3.000 mensagens (o plano dizia 2.000).
- Equivalência vale para a empresa toda, só na apresentação; as solicitações continuam contadas por ID controle.
- "Regra geral × exceção" não é reconhecida pelo dicionário: os registros mostram escopo e classificação próprios, e a pessoa separa.
- Validade da orientação **igual** à do conhecimento, mais estrita que "menor ou igual".
- Nas etiquetas das Políticas, o nome é sempre o original, porque é ele que a autorização grava; o título legível fica no Conhecimento e no agrupamento.
- Estado do grupo com registros divergentes: "situações diferentes", em vez do mais restrito.

**Riscos e casos extremos.**
- Pai revogado, expirado, fora do escopo ou com escopo, classificação ou validade diferentes da orientação: a orientação deixa de ser usada até nova aprovação, com a permissão da classificação nova (guardião A2).
- Orientação de cliente: o escopo herdado mantém o isolamento (decisão 39).
- Citar orientação como fonte: `NaoFactual`, que vai à supervisão sem regenerar.
- Dados antigos: viram `fato` pelo padrão, sem reescrita. Os 13 assuntos de teste continuam no banco, sem limpeza nem renomeação: responde à pendência de 2026-12-16 (MEL-012 e MEL-071). Os 3 "Teste e2e: …" têm nome fixo, e o catálogo não duplica pela chave.
- Retenção: os grupos do lote 04 sem uso e os ajustes da 0020 entram na pendência MEL-047.

## 4. Revisão preventiva

Plano revisado em 2026-12-17, antes de editar `src/`, por `guardiao-regras`, `seguranca`, `arquiteto` e `supervisor-melhorias`. Os achados foram incorporados na seção 3 e nos critérios. Nenhum exige decisão nova do Victor: a decisão 81 cobre todos.
- `guardiao-regras`: BLOQUEADO na forma original, liberado com os ajustes.
  - A1: regra escrita antes do código, nos dois documentos de regras.
  - A2: mudança de classificação também suspende a orientação.
  - A3: título legível sem afetar a autorização nas Políticas.
  - A4: orientação sem números, links ou valores, e teste adversarial no envio com orientação gravada direto no banco.
  - A5: visibilidade e filtros por natureza.
  - A6: efeito por tipo de resposta.
  - B1 e B2: textos de estado que não prometem mais que o backend.
  - B3: estado do assunto só com itens visíveis.
  - C1: visibilidade no agrupamento.
  - C2: heurística preservando nomes próprios.
- `seguranca`, 5 altos.
  - H1: herança no banco e permissões ignoradas na aprovação.
  - H2: revogação do supervisor só para orientação.
  - H3: reconferência das orientações no envio.
  - H4: prompt v5 e recusa de padrões que imitam fonte.
  - H5: filtros por natureza em todas as leituras e assunto copiado do pai.

  7 médios.
  - M1: cópia literal bloqueada.
  - M2: recusas também na aprovação e no uso.
  - M3: pai visível.
  - M4: `Avaliar` sempre recusa o que não é fato.
  - M5: selo com a condição.
  - M6: papel no serviço e ajustes por ids.
  - M7: colisão de títulos.

  5 baixos.
  - L1: rotas e dois ramos do laboratório.
  - L2: decisão 64.
  - L3: orientação interna continua fato.
  - L4: estado só com o visível.
  - L5: handoff sem conversa nem segredos.

  Todos foram incorporados.
- `arquiteto`: aprovado com ajustes, todos incorporados.
  - A1: defesa em camadas e teste de arquitetura.
  - A2 a A5: gatilhos de revogação, assunto, herança e criação.
  - A6: contexto separado, versão da instrução, auditoria e revalidação.
  - A7: recusas de fato no cadastro.
  - A8: `orientacao_resposta`.
  - A9: decisão 64.
  - B1 a B4: heurística, ajustes estáveis, rotas e título no backend.
  - C1 e C2: fonte única no Domínio e critério da autonomia.

  A ordem de implementação recomendada é a dos critérios abaixo.
- `supervisor-melhorias`: sem duplicidade nem conflito. Ajustes registrados no backlog:
  - MEL-082 superado em parte, com os requisitos herdados pelo MEL-084;
  - fechamento da pendência dos assuntos de teste;
  - relações do MEL-083 e do MEL-086;
  - MEL-086 em P2;
  - "sobrepõe em parte" o MEL-013.

## 5. Decisões humanas

Consulta única em 2026-12-17 (G4), respondida pelo Victor (decisão 81):
- a) Aprovação e revogação das orientações: por quem pode aprovar o conhecimento a que pertencem, com escopo, classificações e validade herdados. **Decidida.**
- b) Ollama no agrupamento: desligado; agrupamento só algorítmico; os grupos gravados ficam no banco sem uso. **Decidida.**
- c) Confirmar equivalências e associar ou separar itens no agrupamento: supervisor e administrador. **Decidida.**

Escolhas técnicas conservadoras dentro da decisão 81, registradas aqui e no relatório (G3):
- recusas de números, valores e links no texto da orientação;
- bloqueio por cópia literal;
- bloqueio no envio quando a orientação usada muda no intervalo;
- a IA não sugere orientações.

Nenhuma amplia autonomia. A regra nova entra em `docs/business-rules/` com o texto da decisão 81 (a edição pede confirmação).

## 6. Plano e critérios de aceitação

Ordem de implementação recomendada pelo arquiteto.

- [x] A0. Regra das orientações de resposta em `governanca-conhecimento.md` (texto da decisão 81 a, com a exceção da revogação pelo supervisor na tabela 3a) e em `operacao-chatbot.md` §3 (não é fonte, revalidada no envio, motivo `NaoFactual`, distinção da orientação interna), antes de editar `src/`.
- [x] A1. QA-22 no Domínio:
  - verificações comuns de `Avaliar` e `AvisosDeUso`, com teste de equivalência;
  - `EstadoOperacional.DoItem` e `DoAssunto`, com testes da tabela do pedido (aprovado × autorizado, aguardando, exige humano; rejeitado; expirado; INT, RES e NEG sem categoria não aparecem como "aguardando"; em revisão; orientação não conta);
  - rota do estado dos assuntos só com itens visíveis, com teste do atendente.
- [x] A2. QA-23 no Domínio: `AgrupadorAssuntos` com testes de equivalência, não equivalência, plural, sinônimos, abreviações, sufixos do e2e (13 dígitos e 8 letras), nomes e siglas preservados (B12, HbA1c, convênios), escopos e IDs controle diferentes, colisões, ajustes (união, ciclos, órfãos, último vale) e reprodutibilidade.
- [x] A3. Migração 0020 e gatilhos:
  - natureza, pai e finalidade;
  - herança (escopo, classificações, validade);
  - assunto copiado;
  - imutáveis;
  - revogação do supervisor só em orientação comum;
  - criação só pela supervisão;
  - `ajustes_agrupamento` com RLS por papel, só acréscimo e revogação, sem cruzar ID controle.

  Testes de integração diretos no banco: supervisor não aprova orientação PUB de pai CLI; supervisor não revoga fato nem orientação RES; orientação não cadastra assunto.
- [x] A4. Blindagem das leituras: `Natureza` em `FonteConhecimento`, `NaoFactual`, `AvaliarOrientacao`, filtros SQL e teste de arquitetura das consultas. Teste: o validador recusa uma orientação citada, mesmo com chave forjada.
- [x] A5. Serviços e rotas.
  - Orientações: sugerir, editar, aprovar com permissões copiadas, rejeitar, revogar e revogar em lote, com as recusas de conteúdo. Testes de várias orientações num conhecimento; aprovação conforme a classificação; atendente só sugere; pai invisível; versão e auditoria preservadas; pai revogado ou expirado; outra empresa.
  - Agrupamento: rotas novas, papel no serviço, rotas de gravação do lote 04 desmapeadas, classificador indisponível nos dois ramos do laboratório. Testes de isolamento entre empresas, atendente recusado, nada muda em conhecimento ou assuntos, e mesmo resultado com o classificador do Ollama registrado ou não.
- [x] A6. Contexto, montador (`secretaria-v5`) e validador.
  - Só orientações aplicáveis no contexto, dentro do item da fonte.
  - Chaves registradas na decisão e reavaliadas no envio.
  - Cópia literal bloqueada.
  - Testes:
    - orientação revogada entre a geração e o envio;
    - orientação que imita fonte;
    - orientação gravada direto no banco mandando pedir CPF ou prometer prazo, bloqueada no envio;
    - orientação não libera assunto, dado nem compromisso;
    - a orientação interna continua criando um fato em revisão.
- [x] A7. Telas.
  - Módulo único de estado e selos nas Políticas e no Conhecimento, com título legível e o nome original quando coincide.
  - QA-24 (conteúdo e detalhes recolhíveis).
  - QA-25 (orientações, seleção múltipla e revogação em lote confirmada).
  - Agrupamento por assunto (grupos, registros, variações, quantidade, conhecimentos visíveis, escopos e situações, origem, justificativa, equivalência, associação, separação, revogação, criar conhecimento pelo fluxo existente).
  - Testes do painel.
- [x] A8. QA-26: `docs/desenvolvimento/qa/qa-lote05-handoff.md`, com os oito itens do pedido, caminhos conferidos no repositório e sem conversas, telefones ou segredos (decisão 72).
- [x] A9. Validação integrada 1 a 12 no navegador contra o laboratório real (banco preservado, `preparar` para a 0020 depois da revisão final), roteiro do agrupamento repetido com o algoritmo, regressão do e2e e portão aprovado.

## 7. Agentes

- `seguranca`, `guardiao-regras` e `arquiteto`: revisão preventiva (feita) e revisão final.
- `supervisor-melhorias`: backlog (feito) e conferência da conclusão.
- Implementação pelo agente principal; tarefa do Ruflo do marco `qa-lote05`.

## 8. Evidências

- Portão (`testar.cjs`) sobre o código final: domínio 521, arquitetura 16 e integração 855, sem falhas. Painel: 152 testes, tipos e lint sem erros.
- Revisão final: `docs/desenvolvimento/revisoes/2026-12-17-qa-lote05.md`.
- Laboratório: `0020` aplicada com `preparar`, sem recriar o banco.
- Navegador contra o laboratório real (motor Ollama): a regressão completa deu 37 aprovados, 7 pulados e 1 falha. A falha era corrida do teste `qa-lote03` (atribuir antes de a IA encaminhar, recusado com 409); corrigido, ele passou na repetição isolada. Os pulados são 6 que exigem o motor simulado ou a geração de evidências e o QA-20 do lote 04, substituído pela decisão 81 b.
- Validação integrada:

| # | Validação | Evidência |
|---|---|---|
| 1 | aprovado e não autorizado coerente nas duas telas | e2e `qa-lote05`, capturas 01a e 01b |
| 2 | mudança refletida nas duas telas | e2e, captura 02a |
| 3 | agrupamento reproduzível sem Ollama | e2e e testes do domínio |
| 4 | distintos não se juntam | e2e, captura 03a |
| 5 | nada de outra empresa ou escopo | e2e e integração |
| 6 | conteúdo separado dos metadados | e2e, captura 06a |
| 7 | várias orientações | e2e, captura 07a |
| 8 | versões e auditoria | e2e, capturas 08a e 08b |
| 9 | orientação não altera autonomia | e2e, captura 09a, e integração |
| 10 | só conteúdo aprovado, vigente e aplicável | testes de integração (não no navegador) |
| 11 | validador bloqueia | testes de integração (não no navegador) |
| 12 | handoff | `docs/desenvolvimento/qa/qa-lote05-handoff.md` |

As validações 10 e 11 não foram exercitadas no navegador porque exigiriam publicar política no laboratório durante o QA. As capturas ficam em `.local/laboratorio/evidencias/qa-lote05` (fora do Git).

## 9. Problemas e retrabalho

- RT-021: achados da revisão final e da validação pelo navegador que a preventiva deveria ter coberto. Tudo corrigido antes do PR.
- O e2e cria conhecimentos de teste na Clínica Aurora ("Teste e2e: …"). Nada foi apagado.
- Corrigidos testes antigos: `qa-lote02` (o `#id` saiu da tabela, QA-24) e `qa-lote03` (corrida com a IA).
