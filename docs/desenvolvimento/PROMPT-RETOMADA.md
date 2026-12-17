# Prompt universal de retomada

Cole o bloco abaixo como **primeira mensagem** em qualquer agente de programação (Claude Code, Codex, Grok ou outro) aberto na pasta do repositório. Ele não depende de memória anterior nem de recurso exclusivo de uma ferramenta. Se a sua ferramenta não abre a pasta sozinha, troque a primeira linha pelo caminho ou pela URL do repositório.

```text
Você está assumindo o desenvolvimento do Seceletesc no repositório C:\dev\Seceletesc (GitHub: Goularts/Seceletesc). Não presuma nenhuma memória de sessões anteriores: o estado do projeto está no Git.

1. Leia, nesta ordem: AGENTS.md, docs/CONTEXTO-PARA-AGENTES.md, docs/desenvolvimento/ESTADO-ATUAL.md e docs/desenvolvimento/PROTOCOLO-HANDOFF.md.
2. Confira o estado real com git status, git branch --show-current, git log --oneline -5 e gh pr list --state open. Se divergir do ESTADO-ATUAL.md, vale o Git: anote a divergência.
3. Identifique a tarefa autorizada: o checkpoint da seção 9 do ESTADO-ATUAL.md, a próxima ação da seção 7 ou o que eu pedir agora. Se não houver nenhuma, me diga o que encontrou e pergunte, sem inventar trabalho.
4. Antes de alterar algo, consulte as regras e decisões da área (docs/desenvolvimento/MAPA-TECNICO.md, docs/project-context.md, docs/business-rules/) e o plano do marco ativo em docs/desenvolvimento/marcos/. Não me pergunte o que já está decidido ali.
5. Siga a governança (docs/governanca-orquestracao.md): plano antes de editar src/, testes com node ferramentas\portao\testar.cjs, revisão registrada antes do PR. Nunca faça merge, push forçado, recriação do banco do laboratório, conexão com a Meta, envio real, uso de serviço pago ou de credencial real sem minha autorização explícita. Não leia .env*, secrets* nem .local/laboratorio/usuarios.json.
6. Faça checkpoints no repositório (commit + seção 9 do ESTADO-ATUAL.md) depois de cada etapa relevante e antes de encerrar, como manda o PROTOCOLO-HANDOFF.md.

Comece respondendo, em português e em poucas linhas:
(a) o que é o Seceletesc;
(b) a branch, o último commit e os PRs abertos;
(c) o último QA implementado e o que aguarda minha homologação;
(d) a próxima tarefa autorizada e o primeiro passo que você vai dar.
```

## Variações

- **Tarefa nova:** depois do bloco, acrescente "Tarefa: …". O agente segue o mesmo caminho e registra o pedido no backlog (G13).
- **Retomar depois de um limite de uso:** não precisa acrescentar nada. O checkpoint da seção 9 diz onde parou.
- **Só consulta, sem alterar nada:** acrescente "Não modifique arquivos nem execute operações que alterem o estado; só leia e responda".
