# Marco: <nome curto>

Branch: `feat/<nome>` (este arquivo: `docs/desenvolvimento/marcos/<nome>.md`)
Risco: alto | médio | baixo

<!-- Só em branch empilhada sobre outra ainda sem merge (MEL-067). Escreva a linha "Base:" com a branch de dependência
     e configure: git config branch.<esta branch>.portao-base <branch de dependência>. O PR aponta para ela. -->

<!-- Regras: docs/governanca-orquestracao.md. As seções 1 a 7 são exigidas antes de editar src/; 8 e 9, antes do PR.
     Seja breve e verdadeiro. Comentários como este não contam como conteúdo. -->

## 1. Contexto consultado

Melhorias: MEL-nnn, MEL-nnn | nenhuma

<!-- Linha "Melhorias:" (conferida pelo portão): os itens do backlog (docs/desenvolvimento/backlog-melhorias.md) que
     este marco entrega. Só os entregues; relacionados ou dependências vão no texto, fora da linha, e não são
     obrigatórios. Todo MEL citado no plano precisa existir no backlog. Item "Aguardando decisão", "Bloqueada",
     "Adiada", "Superada" ou "Incorporada" não entra na linha; antes do PR, os itens da linha saem de "Registrada" e
     "Planejada".
     Decisões, regras, pendências, regressões e revisões anteriores que valem para este marco (cite os números). -->

## 2. Dependências

<!-- Marcos, migrações, PRs, decisões ou serviços de que este depende, e o que depende dele. -->

## 3. Impactos e casos extremos

<!-- Dados existentes, banco, supervisão, motor de IA, envio, isolamento; estados intermediários, concorrência,
     falhas, reativação, outros números e empresas. Como cada um é tratado. -->

## 4. Revisão preventiva

<!-- Quem revisou o plano antes do código (arquiteto, seguranca, guardiao-regras), o que apontou e o que mudou.
     Risco baixo: "dispensada: <motivo>". -->

## 5. Decisões humanas

<!-- Só o que depende do Victor (governança, seção 4), consolidado numa consulta. "Nenhuma" quando for o caso.
     Nenhum item pode estar pendente para implementar: escreva "decidida (decisão N)" quando ele responder. -->

## 6. Plano e critérios de aceitação

<!-- Passos e critérios verificáveis. Marque [x] só com evidência. -->
- [ ] 

## 7. Agentes

<!-- Quem faz o quê (principal, desenvolvedor, testes, revisores) e tarefa do Ruflo. -->

## 8. Evidências

<!-- Testes do portão (contagem), CI, demonstração, registro de revisão: docs/desenvolvimento/revisoes/<arquivo>.md.
     Ao concluir: docs/desenvolvimento/ESTADO-ATUAL.md atualizado (G14). -->

## 9. Problemas e retrabalho

<!-- O que deu errado, achados da revisão final que a preventiva deveria ter pegado e a causa. "Nenhum" quando for
     o caso. Retrabalho também vai para docs/desenvolvimento/retrabalho.md. -->
