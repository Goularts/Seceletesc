# Revisão da página de Políticas: disposição dos achados

Marco `feat/politicas-painel`. Plano: `docs/desenvolvimento/marcos/politicas-painel.md`.

**Disposições possíveis:**
- corrigido (com evidência);
- aceito como risco (com motivo);
- adiado (com etapa);
- rejeitado (com motivo).

## Revisão preventiva (2026-12-12, sobre o plano, antes do código)

`seguranca` (S1 a S11) e `guardiao-regras` (G1 a G12; veredito: aprovado) revisaram o plano. A disposição de cada achado está na seção 4a do plano. Todos foram incorporados antes do código, salvo o S11 (adiado).

## Revisão final (2026-12-12, sobre a implementação)

`seguranca`: nenhum achado bloqueante. Confirmou a implementação dos achados preventivos.

| Achado | Disposição |
|---|---|
| F1 (médio) depois de um 409, a publicação desfazia em silêncio o que outro administrador mudou | corrigido: `rebasear` usa a versão nova como base e reaplica só os campos do rascunho; aponta os campos que os dois mudaram. Testes: `politica.test.ts` (conflito de versão) e `politicas.test.tsx` (segunda publicação preserva "boletos") |
| F2 (baixo) classificações "nunca" fixas na tela | corrigido: a tela usa `piso.classificacoesNuncaAutomaticas`, e a lista fixa fica só como reserva |
| F3 (baixo) sugestões de assunto de itens pendentes ou rejeitados | corrigido: só conhecimento aprovado e vigente; teste em `politicas.test.tsx` |
| F4 (baixo) aviso de encaminhamento alterado sem destaque | corrigido: selo "muda o que o cliente recebe"; teste em `politica.test.ts` |
| F5 (baixo) falha na releitura trocava o editor pelo erro | corrigido: o formulário fica, com aviso para recarregar antes de publicar de novo |
| F6 (informativo) termo adicional que já é padrão | corrigido: a tela aponta os termos que já estão na lista padrão |
| F7 (informativo) piso legível por qualquer papel autenticado | aceito: são constantes do código, que é público; coerente com o S11 |
| F8 (processo) critérios, evidências e retrabalho do plano | corrigido: seções 6, 8 e 9 do plano; F1 registrado como RT-015 |
| S11 (preventiva) GET da política sem conferência de papel | adiado: limite registrado no plano; restringir a leitura é decisão de visibilidade (decisão 24) do Victor |
