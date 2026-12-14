# Marco: página de Políticas no painel

Branch: `feat/politicas-painel` (este arquivo: `docs/desenvolvimento/marcos/politicas-painel.md`)
Risco: alto

Base: `feat/mvp-secretaria-ia` (declarada em 2026-12-14 para o portão de branches empilhadas, MEL-067). O PR aponta para essa branch e muda para a `master` depois dos merges anteriores.

<!-- A página em si é de risco médio (interface), mas a branch parte de feat/mvp-secretaria-ia, cujas áreas são de risco alto, e a política controla o que a IA responde. -->


## 1. Contexto consultado

Melhorias: MEL-009 (vinculada depois, no backlog criado em 2026-12-13)

Relacionada, fora deste marco: MEL-010 (leitura da política por papel, aguarda decisão).

- Pedido do Victor (2026-12-12): página para o administrador alterar a política. Surgiu no QA: o aviso do Conhecimento diz "(Políticas)", mas o painel não tinha essa tela, e a política só mudava pela API.
- Decisão 14: o painel controla os assuntos que o agente responde sozinho e os que exigem humano.
- Decisões 21 e 24 e `governanca-conhecimento.md`, seção 3a: só o administrador gerencia a política. Supervisor e atendente não alteram (menor privilégio).
- Decisão 22: só o administrador altera a política que libera NEG, EXC, RES e CLI.
- Decisão 25 e invariante 25: há um piso que nem o administrador desativa. INT e RES nunca vão para resposta automática, os termos de compromisso padrão sempre valem e a política só acrescenta restrições. O backend já recusa pedir INT ou RES.
- Decisão 28: validade máxima por classificação, configurável na política.
- Decisões 29, 65, 66 e 68: e-mails institucionais; social e esclarecimento ligados por padrão (a política só desliga); aviso de transferência aprovado na política e validado como mensagem automática.
- Backend existente: `GET /supervisao/politica` e `PUT /supervisao/politica` (`ServicoSupervisao.PublicarPoliticaAsync`). Ele exige administrador, versões imutáveis, `versaoEsperada` (conflito 409), forma canônica, validação dos assuntos, domínios, dado protegido e aviso, reavaliação do conhecimento por validade e evento `politica_publicada`.
- Regressões ligadas: REG-003 (supervisor não rebaixa conhecimento comercial). Nada muda no backend que a afete.

## 2. Dependências

- Base: `feat/mvp-secretaria-ia` (commit ff0991e), por causa dos campos `respostaSocialPermitida` e `esclarecimentoPermitido` (decisão 65). O PR deste marco entra depois daquele, ou com base nele.
- Nenhuma migração. Única mudança no backend: `GET /supervisao/politica/piso`, só leitura, que devolve as classificações que nunca são automáticas e os termos de compromisso padrão direto do código (`PoliticaTenant`). Assim a tela mostra o piso sem copiá-lo (achados S8 e G6).

## 3. Impactos e casos extremos

- **Permissão:** a aba aparece só para o administrador. Se outro papel abrir a rota pelo endereço, vê um aviso e nenhuma chamada de escrita. A autoridade continua no backend (403 para não administrador), que é o controle real.
- **Piso:** INT e RES aparecem desabilitados ("nunca, políticas fundamentais"), e a página não os envia. Os termos padrão não são editáveis: a página edita só os termos adicionais (o backend grava só os adicionais).
- **Concorrência:** a página envia a versão que carregou. Se receber 409, avisa que a política mudou e recarrega, sem sobrescrever a versão nova.
- **Validação:** a recusa do backend (assunto duplicado nas duas listas, domínio genérico, dado protegido, aviso recusado pelo validador do envio) aparece com o texto do backend. A página não tenta reproduzir essas regras; só confere o formato (números inteiros positivos, listas sem item vazio).
- **Campos desconhecidos ou ausentes:** a página publica sobre o JSON vigente e substitui só os campos que o administrador alterou. Campo que a página não conhece ou não foi tocado segue como está, e campo ausente continua ausente, para o backend aplicar o próprio padrão. Na tela, social e esclarecimento ausentes aparecem ligados: é o padrão da decisão 65, não o mais restritivo. Sem política (404), a publicação cria a versão 1 com `versaoEsperada` 0, e o resumo avisa que ela **ativa o atendimento automático**, porque sem política toda mensagem vai para humano (G2).
- **Leitura do GET:** hoje qualquer papel da empresa lê a política pela API (S11, G fora do escopo). A página só chama o GET para o administrador. Restringir a leitura no backend seria uma decisão de visibilidade (decisão 24): fica registrado como limite, sem mudança neste marco.
- **Troca de perfil:** a página é recriada por usuário e empresa, e resposta que chega depois da troca é descartada (S6).
- **Efeito no chatbot:** a página publica a mesma política que a API já aceitava. Não cria comportamento novo. Antes de publicar, mostra o resumo do que muda, porque cada publicação muda o que a IA responde.
- **Dados:** e-mails e CEPs institucionais são dados da empresa (decisão 29). O texto vindo do servidor é exibido escapado (sem `dangerouslySetInnerHTML`).
- **Isolamento:** a API resolve a empresa pela chave; a página não envia nenhum identificador de empresa.
- **Conhecimento:** os avisos "(Políticas)" da tela de Conhecimento passam a apontar para a página.

## 4. Revisão preventiva

- `seguranca` e `guardiao-regras` (2026-12-12): revisaram este plano. Veredito do guardião: aprovado. Nenhum achado bloqueante.

### 4a. Achados e disposição

| Achado | Disposição |
|---|---|
| S1 risco declarado médio | corrigido: risco alto |
| S2 seção 4a inexistente | corrigido: esta seção |
| S3 409 com dois sentidos; reenvio e clique duplo | corrigido no plano (P4): só o 409 com `versaoAtual` é mudança de versão; guarda o rascunho, relê a vigente, mostra a diferença e pede nova confirmação; nunca reenvia sozinho; botão desligado durante o envio |
| S4 e G4 destacar o que afrouxa e o efeito da validade | corrigido no plano (P4) |
| S5 papel do backend | corrigido no plano (P5): usa `sessao.papel`, sem GET para outros papéis |
| S6 troca de perfil com formulário aberto | corrigido no plano (seção 3, P3) |
| S7 diferenças na forma canônica; valores fora da faixa | corrigido no plano (P2): normaliza como o backend; relê depois do sucesso; validade da mensagem entre 30 e 3600 s |
| S8 e G5 padrões divergentes; campos não tocados | corrigido: publica sobre o JSON vigente, só os campos alterados |
| S8 e G6 termos padrão (não copiar × mostrar) | corrigido: endpoint de leitura do piso, que vem do código |
| S9 e G10 assuntos iguais após normalizar | corrigido no plano (P3): aviso na tela, sugestões dos assuntos existentes; a regra continua no backend |
| S10 422 com conteúdo; nada vira link | corrigido no plano (P4): texto escapado, sem `href`, sem log |
| S11 GET sem conferência de papel | adiado: limite registrado (seção 3); decisão de visibilidade, se o Victor quiser |
| G1 texto de NEG, EXC e CLI | corrigido no plano (P3): "a IA só informa uma condição já aprovada para aquele cliente; não negocia nem oferece" |
| G2 primeira política ativa o automático | corrigido no plano (seção 3, P4) |
| G3 assunto fora das listas | corrigido no plano (P3): só os autônomos são respondidos; "exige humano" prevalece |
| G7 CLI depende de dois controles | corrigido no plano (P3): texto explica a dependência e a decisão 39 |
| G8 e G9 textos de e-mails, domínios, social, esclarecimento e aviso | corrigido no plano (P3); o limite de 2 esclarecimentos continua fixo, sem controle na tela |
| G11 links "(Políticas)" só para administrador | corrigido no plano (P6) |
| G12 "padrão conservador" | corrigido: seção 3 |

## 5. Decisões humanas

- Inclusão da página: decidida pelo Victor (2026-12-12).
- Quem vê a página: só o administrador, porque o papel é o único que gerencia a política (seção 3a) e esta é a leitura conservadora do menor privilégio. Não é decisão nova.
- Nenhuma pendente.

## 6. Plano e critérios de aceitação

- [x] P1. Backend: `GET /supervisao/politica/piso` (autenticado, só leitura, do código), com teste de integração. Cliente da API: `politica()`, `pisoPolitica()` e `publicarPolitica(versaoEsperada, conteudo)`.
- [x] P2. Conversão pura entre o JSON e o formulário, e cálculo das diferenças, com testes: a publicação parte do JSON vigente e só troca os campos alterados (campo desconhecido preservado, ausente não tocado continua ausente); INT e RES nunca são enviados; normalização como o backend (e-mail em minúsculas, CEP só dígitos, listas aparadas, sem vazios nem repetidos); classificação do que afrouxa; faixas numéricas.
- [x] P3. Tela "Políticas": assuntos autônomos e que exigem humano; tipos de resposta (social, esclarecimento); aviso de transferência; classificações liberadas (INT e RES desabilitadas); conhecimento de cliente ao modelo; validade máxima por classificação; termos adicionais (com nota sobre o piso); e-mails, CEPs e domínios; atrasos e validade da mensagem automática.
- [x] P4. Publicar mostra o resumo das diferenças, com destaque para o que amplia o que a IA faz ou o que sai da empresa (conhecimento de cliente ao modelo, classificações, assuntos autônomos, domínios), o aviso sobre validade reduzida e o caso da primeira política, e pede confirmação. Botão desligado durante o envio. 409 com `versaoAtual`: guarda o rascunho, relê a vigente, mostra a diferença e pede nova confirmação, sem reenviar sozinho. Outro 409 ou 422: mostra o motivo do backend como texto. Sucesso: relê pelo GET e mostra a nova versão.
- [x] P5. A aba só aparece com `sessao.papel` de administrador (vem do backend), e a rota mostra aviso para os outros papéis sem chamar a API da política (teste).
- [x] P6. Os avisos "(Políticas)" do Conhecimento levam à página para o administrador; para os outros papéis, dizem que o ajuste é do administrador.
- [x] P7. `tsc -b --noEmit`, vitest e o portão (`testar.cjs`) passam. O teste de lint (sem `dangerouslySetInnerHTML`) continua passando.
- [ ] P8. Demonstração no laboratório: o administrador libera um assunto e a mudança aparece na API. Feita pelo Victor no QA.

## 7. Agentes

- Principal: plano, implementação e testes (mudança pequena, sem divisão).
- `seguranca`: revisão preventiva do plano e revisão final.
- Ruflo: memória `marcos/politicas-painel`.

## 8. Evidências

- Portão (`node ferramentas/portao/testar.cjs`) sobre o código atual: domínio 292, arquitetura 11, integração 767 (inclui `Piso_da_politica_vem_do_codigo_e_exige_autenticacao`). A contagem final está no registro do portão.
- Interface: `tsc -b --noEmit` sem erros; vitest 80 de 80 (novos: `politica.test.ts` com leitura, publicação sobre o vigente, piso, normalização, resumo, faixas, conflito; `politicas.test.tsx` com papel do backend, publicação, 409 com e sem `versaoAtual`, 422 escapado, primeira política e sugestões só de aprovados).
- Revisões: `docs/desenvolvimento/revisoes/2026-12-12-politicas-painel.md` (preventiva na seção 4a; final de `seguranca`, F1 a F8).
- P8 (demonstração no laboratório) fica com o Victor no QA. CI quando o PR for aberto.

## 9. Problemas e retrabalho

- RT-015: a revisão final achou que a publicação depois de um 409 desfazia as mudanças do outro administrador. O S3 previa só mostrar a diferença, não mesclar por campo. Corrigido antes do PR (F1).
- Nenhum outro retrabalho.
