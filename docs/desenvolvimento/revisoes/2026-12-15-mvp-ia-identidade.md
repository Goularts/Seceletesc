# Revisão da correção de identidade em todos os tipos (MEL-007)

Marco `feat/mvp-secretaria-ia` (mvp-secretaria-ia), correção autorizada pelo Victor em 2026-12-15 (P-HOM1 §2), antes do merge do PR #17. Plano: `docs/desenvolvimento/marcos/mvp-secretaria-ia.md`, seção 3 ("Correção autorizada em 2026-12-15") e critério A13.

**O que mudou:**
- a apresentação com nome próprio (invariante 13) passou a ser conferida num ponto único, antes da validação por tipo, para todos os tipos gerados pela IA, inclusive a informativa;
- novas variações foram incluídas;
- todas as ocorrências do texto são conferidas;
- social e esclarecimento mantêm a regra anterior como piso;
- o nome configurável (decisão 74) não foi antecipado.

**Disposições possíveis:**
- corrigido (com evidência);
- aceito como risco (com motivo);
- adiado (com etapa);
- rejeitado (com motivo).

## Primeira rodada (sobre a primeira versão da correção)

**Resultado:**
- `guardiao-regras`: BLOQUEADO (1 alta, 1 média, 1 baixa);
- `seguranca`: 1 alto, 4 médios e 3 baixos.

| Origem | Achado | Disposição |
|---|---|---|
| guardião 1 (alta) e seguranca 1 (alto) | só a primeira ocorrência era conferida: "Aqui é a Clínica Aurora. Sou a Clara..." passava pela ressalva da organização | corrigido: todas as ocorrências são conferidas. Teste: caso em `Organizacao_fora_da_fonte_ou_em_primeira_pessoa_e_bloqueada` |
| guardião 2 (média) e seguranca 2 (médio) | bastava a palavra genérica ("clínica") na fonte: "Aqui é a Clínica Boreal" passava com a fonte da Clínica Aurora | corrigido: a fonte citada precisa ter a palavra e a seguinte, e ainda ter sido entregue e ser elegível. Testes: caso "Clínica Boreal" e `Ressalva_da_organizacao_com_fonte_nao_entregue_e_bloqueada` |
| seguranca 3 (médio) | muitas variações passavam ("me chame de", "chamo-me", "meu nome:", "assistente virtual Clara", "IA chamada Clara", "você está falando com a Clara", reticências, advérbio) | corrigido em grande parte: `Informativa_com_variacoes_da_revisao_e_bloqueada`. Formas sem verbo ("Clara aqui!", "Att., Clara") e pontuação colada ficaram como limite registrado (decisão 57), no plano e no MEL-007 |
| seguranca 4 (médio) | as exclusões novas podiam afrouxar a social e o esclarecimento | corrigido: a regra anterior continua como piso nesses tipos. Teste: `Social_nao_fica_mais_permissiva` |
| seguranca 5 (médio) | falsos positivos na informativa ("o horário aqui é de segunda", "atendemos aqui e pelo telefone") | corrigido: "aqui é" ancorado e lista de palavras que não são nome. Teste: `Informativa_sem_apresentacao_nao_e_confundida` |
| seguranca 6 (baixo) | a conferência antes da validação por tipo muda o motivo registrado quando a fonte também é inválida | aceito: o bloqueio continua e só o motivo muda para `AutodeclaracaoHumana`; anotado na seção 3 do plano |
| seguranca 7 (baixo) | risco de ReDoS | sem ação: confirmado baixo na segunda rodada (sem quantificador aninhado; tempo esgotado bloqueia) |
| seguranca 8 (baixo) | `ValidarTextoFixo` (aviso aprovado) não aplica a regra de apresentação | adiado e registrado no MEL-007: o aviso é texto aprovado por humano (decisão 66), fora do escopo autorizado |
| guardião 3 a 7 | ressalva não cria regra nova; decisões 65 e 66 e REG-024, REG-026 e REG-031 preservados | conferido, sem ação |
| guardião 8 (baixa) | "é a X falando" pode gerar falso positivo | aceito: forma rara em texto informativo, e o falso positivo transfere (falha fechada) |

## Segunda rodada (sobre a versão corrigida)

**Resultado:**
- `guardiao-regras`: APROVADO, com ressalvas não bloqueantes;
- `seguranca`: aprovável; recomendou corrigir o achado 1 antes do PR.

| Origem | Achado | Disposição |
|---|---|---|
| seguranca 1 (médio) e guardião 7 (média) | "aqui é" no meio da frase escapava na informativa ("Oi Maria, aqui é a Clara", "Obrigado pelo contato, aqui é a Clara", "... e aqui é a Clara") | corrigido: âncora aceita vírgula, agradecimento, "prazer", "tudo bem", "então" e "e". Quebra de linha sem pontuação continua como limite (a normalização junta as linhas). Testes: 4 casos novos em `Informativa_com_variacoes_da_revisao_e_bloqueada` |
| seguranca 2 (baixo) | falso positivo na social: "Sou a assistente virtual, tudo bem?" | corrigido: "tudo", "fico", "me", "seja", "qual", "pode", "tenho", "sempre" e "automatizada" não são nome depois de "assistente virtual". Teste em `Social_e_esclarecimento_legitimos_continuam_aprovados` |
| seguranca 3 (baixo) | contornos restantes ("É a Clara quem te atende", "Você fala com Clara", "Me chame Clara", "Sou: Clara", dois advérbios) | "quem te atende": corrigido, com teste. Os demais: aceitos como limite registrado (decisão 57). Ampliar sem artigo ou sem "de" gera falsos positivos ("me chame quando precisar"). Estão no plano e no MEL-007 |
| seguranca 4 (baixo) e guardião 8 (baixa) | com conector, bastava a palavra genérica ("Aqui é a clínica da Boreal") | corrigido: com conector, a sequência inteira ("clinica da aurora") precisa constar na fonte. Teste em `Organizacao_fora_da_fonte_ou_em_primeira_pessoa_e_bloqueada` |
| seguranca 5 (informativo) e guardião 9 (baixa) | falsos positivos: "você fala com a recepção", "a equipe que te atende" | corrigido: "recepção", "equipe" e "atendente" excluídos nos dois padrões. Teste em `Informativa_sem_apresentacao_nao_e_confundida` |
| guardião 1 a 6 | achados da primeira rodada fechados; decisões 65, 66 e 74 e REG-024, REG-026 e REG-031 preservados | conferido, sem ação |

## Evidência

- Domínio: 348/348 sobre o código final. Trocando o validador pela versão anterior, os testes novos falham.
- O portão completo (`node ferramentas/portao/testar.cjs`) foi aprovado sobre o código final.
- Regressão REG-034.
- O CI fica no PR #17.
- As revisões de subagentes do mesmo modelo não substituem o CI (`qualidade.md`, seção 5).
