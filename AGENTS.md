# Instruções para Agentes

**Começo rápido (qualquer ferramenta):** `docs/CONTEXTO-PARA-AGENTES.md` (o que é o projeto e como trabalhar), `docs/desenvolvimento/ESTADO-ATUAL.md` (onde o trabalho está) e `docs/desenvolvimento/PROTOCOLO-HANDOFF.md` (como retomar e como deixar checkpoint). O estado vive no Git, não na memória de um agente: atualize o `ESTADO-ATUAL.md` ao fim de cada entrega e nos checkpoints.

Leitura em camadas (detalhes em `docs/CONTEXTO-PARA-AGENTES.md`):

1. Entrada: `docs/CONTEXTO-PARA-AGENTES.md`, `docs/desenvolvimento/ESTADO-ATUAL.md` e `docs/desenvolvimento/PROTOCOLO-HANDOFF.md`.
2. Antes de alterar uma área: as regras e decisões que a atingem, conforme o `docs/desenvolvimento/MAPA-TECNICO.md` e o plano do marco.
3. Referência completa, consultada conforme a tarefa:
   - `docs/project-context.md` (decisões e pendências);
   - `docs/business-rules/invariants.md`, `operacao-chatbot.md` e `governanca-conhecimento.md`;
   - `docs/desenvolvimento/qualidade.md`;
   - `docs/governanca-orquestracao.md` (como as demandas são planejadas, coordenadas e concluídas).

Toda mudança de comportamento do chatbot ou do conhecimento exige ler as regras completas da área, não só o resumo.

## Governança de orquestração (obrigatória)

Regras completas em `docs/governanca-orquestracao.md`. Em resumo:

- Consulte decisões e pendências antes de perguntar; não reabra o que foi decidido; resolva sozinho o que é técnico; agrupe as decisões humanas numa consulta só, antes de implementar.
- **Marco** (mudança em `src/`): branch `feat/...` ou `fix/...` e plano em `docs/desenvolvimento/marcos/<nome da branch sem prefixo>.md` (modelo: `MODELO.md`). As seções 1 a 7 (contexto, dependências, impactos e casos extremos, revisão preventiva, decisões humanas sem pendências, critérios de aceitação, agentes) vêm **antes** de editar `src/`. As seções 8 e 9 (evidências e retrabalho) vêm antes do PR.
- Revisão preventiva proporcional ao risco (`Risco: alto | médio | baixo`) e revisão final, ambas registradas.
- Retrabalho é registrado com a causa e a correção do processo em `docs/desenvolvimento/retrabalho.md`.
- Pedido de evolução do produto é confrontado com o backlog `docs/desenvolvimento/backlog-melhorias.md` antes de implementar (G13). O plano do marco cita os itens na linha `Melhorias:` da seção 1, conferida pelo portão.
- **Nunca sem autorização explícita do Victor:** merge de PR, conexão real com a Meta, ativação de envio, alteração em produção, credenciais reais, revogação de acessos, mudança nas invariantes.

## Portão de mudanças (obrigatório)

No Claude Code tudo isto é automático (hooks em `.claude/settings.json`). Em outras ferramentas (Codex etc.), rode:

```cmd
node ferramentas\portao\contexto.cjs --consulta "descrição da tarefa"
node ferramentas\portao\governanca.cjs --fase implementacao
node ferramentas\portao\impacto.cjs --arquivo caminho\do\arquivo
node ferramentas\portao\testar.cjs
node ferramentas\portao\governanca.cjs --fase conclusao
```

Bug corrigido vira linha em `docs/desenvolvimento/regressoes.md` (`node ferramentas\portao\registrar.cjs regressao ...`), com o teste que o protege. Detalhes: `docs/desenvolvimento/portao.md`. O CI confere o plano do marco em todo PR, com ou sem hooks.

## Duas coisas diferentes

- **Desenvolvimento do software: autonomia técnica**, dentro da governança acima. Crie, altere, refatore, organize, teste e decida tecnicamente sem pedir aprovação a cada passo. Siga `docs/desenvolvimento/qualidade.md`.
- **Comportamento do chatbot e conhecimento: controle rigoroso.** As regras de `docs/business-rules/` são requisitos do produto. Não invente nem amplie comportamento funcional do chatbot; lacunas funcionais vão para "Decisões pendentes" e pedem definição do Victor.

## Regras

- Implemente as restrições do chatbot como controles do backend (determinísticos sempre que possível), nunca só em prompts.
- Nenhum caminho de código pode enviar mensagem ao cliente sem a validação do backend imediatamente antes do envio.
- Nenhum caminho de código pode publicar conhecimento sem aprovação humana explícita.
- Preserve o isolamento entre empresas e entre clientes.
- Proteja as regras A e B com testes que verificam a decisão do backend. Não enfraqueça um teste de regra para fazer uma implementação passar.
- Peça confirmação para o que está na seção 4 de `docs/governanca-orquestracao.md`: mudanças materiais de comportamento, segurança, privacidade, custos, permissões, escopo ou arquitetura, operações irreversíveis, e as operações nunca autorizadas implicitamente.
- Etapa atual: preparação. Apresente um plano técnico consolidado antes de implementar funcionalidades.
