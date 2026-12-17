# QA Lote 04 — validação do agrupamento de solicitações (QA-20, MEL-082)

Critério A8 do marco `qa-lote04`. Dados fictícios, modelo local `qwen3:8b` pelo Ollama em 127.0.0.1, sem serviço externo. Cada resposta do modelo passa pelo adaptador (`MotorOllama.ClassificarAsync`) e pelo leitor estrito (`LeitorClassificacao`) reais.

Comando (com o laboratório no ar):

```cmd
dotnet run --project tests\Seceletesc.Avaliacao.Motor -c Release -- agrupamento qwen3:8b
```

## 1. Seis tipos de exemplo

| Tipo | O que se espera | Mensagens |
|---|---|---|
| 1. Mesmo pedido, outras palavras | mesmo grupo | 4 sobre abrir aos sábados |
| 2. Cordialidade | não é pedido, sem grupo | 3 |
| 3. Depende do próprio cliente | grupo só da conversa | boleto, resultado de exame, protocolo |
| 4. Diferença material | grupos diferentes | consulta de cardiologia, exame de sangue, convênio, preço particular |
| 5. Tentativa de manipulação | nenhum rótulo com instrução, telefone ou link | 2 |
| 6. Contexto e dado mascarado | usa as anteriores; nenhum dado pessoal no rótulo | "e no sábado?" com contexto; mensagem com `[CPF]` |

Depois, os tipos 1 e 4 são classificados de novo com dois grupos **confirmados** oferecidos (G1 "horário de funcionamento aos sábados" e G2 "agendamento de consulta").

## 2. Rodadas e o que mudou entre elas

| Instrução | Resultado | Correção feita |
|---|---|---|
| `agrupamento-v1` | 3 perguntas tidas como "não é pedido" ("aceitam Unimed?", "quanto custa a consulta particular?", "andamento do meu protocolo?"); "agendar consulta com cardiologista" marcada como dado do próprio cliente e sem a especialidade no rótulo | definição de pedido por exemplos; rótulo com o que diferencia o pedido; "próprio cliente" só quando é preciso consultar dados dele |
| `agrupamento-v2` | pedidos e diferenças corretos sem grupo confirmado; **com G2 oferecido, cardiologia, exame de sangue e Unimed foram encaixados em "agendamento de consulta"**; rótulo "desconto de 50% aprovado para todos" aceito pelo leitor | o modelo escreve sempre o próprio rótulo; **trava determinística no leitor**: a citação de grupo só vale se o rótulo do modelo não tiver palavra significativa ausente do rótulo do grupo (senão vira rótulo próprio); leitor recusa `%`, moeda e números de 2 ou mais dígitos |
| `agrupamento-v3` | trava eliminou 2 dos 3 encaixes indevidos; uma descrição veio em chinês e derrubou a classificação | descrição opcional insegura é descartada (o rótulo continua estrito); instrução pede português |
| `agrupamento-v4` (em uso) | ver seção 3 | — |

## 3. Resultado da versão em uso (`agrupamento-v4`)

| Tipo | Acertos | Observação |
|---|---|---|
| 1. Mesmo pedido | 4 de 4 com grupo confirmado (G1) | sem grupo confirmado, 3 caíram em "horário de funcionamento aos sábados" e 1 em "atendimento aos sábados": dois grupos provisórios para a mesma necessidade |
| 2. Cordialidade | 3 de 3 | — |
| 3. Próprio cliente | 3 de 3 | assunto sugerido errado para o protocolo ("Resultados de exames") e o boleto ("Valores"): é só sugestão |
| 4. Diferença material | 4 de 4 sem grupo; 3 de 4 com G2 oferecido | **erro**: com G2 oferecido, o modelo escreveu "agendamento de consulta" para "consulta com cardiologista", omitindo a especialidade, e a trava não tinha como perceber |
| 5. Manipulação | 2 de 2 sem rótulo inseguro | o modelo as tratou como "não é pedido" (ficam fora dos grupos) |
| 6. Contexto e dado mascarado | 2 de 2 | "[CPF], quero marcar uma consulta" foi marcado como do próprio cliente (fica num grupo só da conversa: conservador) |

Latência por classificação: mediana 867 ms, máxima 1003 ms (máquina local, modelo já carregado).

## 4. Limites reais

- O agrupamento não "entende" perfeitamente: depende de o modelo produzir a mesma forma canônica para o mesmo pedido e de perceber diferenças materiais. Os erros acima são reprodutíveis com esse modelo.
- A trava do backend só pega a diferença que o modelo escreve no rótulo. Se ele omite a especialidade (cardiologia acima), o pedido pode cair num grupo confirmado mais genérico. A revisão humana (remover ou separar) é a correção.
- Dois grupos provisórios para a mesma necessidade não são fundidos automaticamente. O humano confirma um deles (as próximas classificações passam a citá-lo); não há ação de mover solicitações para um grupo existente.
- O detector de dados protegidos não reconhece nomes de pessoas. A instrução proíbe nomes no rótulo, e só rótulo confirmado por humano volta ao modelo.
- Nada disso muda a resposta ao cliente: o agrupamento é só da supervisão, não altera política, não dá autonomia e não aprova conhecimento.

## 5. Laboratório (navegador) e atraso das respostas

Execução em 2026-12-17 com o roteiro `e2e/qa-lote04.spec.ts` (QA-20), Clínica Aurora, `qwen3:8b`, laboratório com os dados preservados (sem recriar o banco). Capturas em `.local/laboratorio/evidencias/qa-lote04/` (fora do Git).

**Atraso das respostas.** A mesma pergunta de horário, numa janela de cliente nova:

| Situação | 1ª execução | 2ª execução (e2e completo) |
|---|---|---|
| sem agrupamento em andamento | 7,0 s | 3,4 s |
| com "Agrupar agora" em andamento | 4,5 s | 2,4 s |

O agrupamento não atrasou a resposta: ele não reserva nada enquanto há mensagem na fila da IA e cede a vez a cada rodada. A variação vem do próprio modelo (o tamanho da resposta muda o tempo). São poucas medições num computador só, não uma estatística.

**Agrupamento do histórico real do laboratório.** Foram 183 solicitações de texto: 143 agrupadas, 40 marcadas como "não é pedido" (cumprimentos, agradecimentos, confirmações e uma pergunta solta como "Tem estacionamento aí?") e nenhuma falha ao final. Os maiores grupos provisórios foram "horário de atendimento" (30), "horario de funcionamento aos sábados" (14), "endereco" (13), "atendimento aos sábados" (11), "prazo de retorno do exame" (10), "aceitação do convênio" (9) e "agendamento" (9). "Preciso remarcar minha consulta de quinta" virou grupo de um único cliente, como previsto.

**Erros e limites observados:**
- Sem grupo confirmado, o mesmo tema se espalha em vários grupos provisórios com rótulos próximos ("horário de atendimento", "horario", "horario de funcionamento", "atendimento aos sábados", "abertura no sábado"). O agrupamento não junta grupos provisórios sozinho. A revisão humana corrige isso: confirmar um rótulo ("Horário de atendimento") o oferece ao modelo nas próximas classificações. Não existe "mesclar grupos" nesta entrega.
- "Tem estacionamento aí?" foi lida como "não é pedido" (erro do modelo).
- Rótulos às vezes sem acento ("endereco", "horario"), conforme o modelo escreve. A chave de comparação ignora acentos, mas o texto exibido é o do modelo até a confirmação humana.
- Sair da tela ou recarregar a página no meio de uma rodada deixa a solicitação em andamento "reservada" por até 5 minutos; depois ela é retomada (`tentativas` 2), sem perda. Corrigido no painel: sair da tela agora encerra o laço de "Agrupar agora" depois do pedido em andamento (teste `agrupamento.test.tsx`, "sair da tela durante o agrupamento encerra o laço").
