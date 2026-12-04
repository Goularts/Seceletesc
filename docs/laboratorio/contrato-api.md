# Contrato da API do Laboratório (F5)

Fonte única para a interface (`src/Seceletesc.Web`) e o servidor (`src/Seceletesc.Laboratorio`). Tudo na mesma origem (`https://127.0.0.1:7443`), sem CORS. A interface **nunca autoriza**: ela só exibe o que a API devolve. Qualquer 401, 403 ou 404 é mostrado como recusa do backend.

## Autenticação

- **Operacional** (`/supervisao/**`): cabeçalho `Authorization: Bearer <chave do usuário>`. As chaves dos usuários fictícios ficam em `.local/laboratorio/usuarios.json`. A interface pede a chave na entrada, guarda só em memória ou `sessionStorage` (nunca em `localStorage`, nunca em URL) e permite alternar entre perfis salvos na sessão.
- **Cliente simulado** (`/laboratorio/cliente/**`): cabeçalho `X-Sessao-Cliente: <token>`. O token vem de `POST /supervisao/laboratorio/simulador/sessoes`. Ele não vale em `/supervisao/**` nem no hub, e a chave do usuário não vale nas rotas do cliente (decisão 57).
- **Tempo real**: `POST /supervisao/laboratorio/tempo-real/ingresso` devolve `{ ingresso, expiraEm }`, de uso único e válido por 30 s. A conexão SignalR em `/laboratorio/tempo-real/hub` usa `accessTokenFactory: () => ingresso`; peça um ingresso novo a cada (re)conexão.

## Rotas existentes da supervisão (F2 a M2)

Ver `src/Seceletesc.Api/Supervisao/EndpointsSupervisao.cs`. As principais:

| Rota | Uso |
|---|---|
| `GET /supervisao/conversas?estado=&foraDeOperacao=&sinalPendente=` | lista (com `estado` = Automatico, TransferenciaPendente ou Humano) |
| `GET /supervisao/conversas/{id}` | detalhe: mensagens, decisões, envios, sinais |
| `POST /supervisao/conversas/{id}/assumir`, `/liberar` `{versaoEsperada}`, `/responder` `{texto}`, `/orientar` `{texto, assunto}`, `/atribuir` `{responsavel}`, `/sinais/visto` `{mensagens: [ids]}` | ações humanas |
| `GET /supervisao/minhas-mensagens-nao-enviadas`, `GET /supervisao/whatsapp/ocorrencias` (só administrador) | sinais da M2 |
| `GET/POST /supervisao/conhecimento...`, `GET/PUT /supervisao/politica` | conhecimento e política |

## Rotas do laboratório

| Rota | Resposta |
|---|---|
| `GET /laboratorio/ambiente` (sem autenticação) | `{ laboratorio: true, motor, transporte, aviso }`: base da faixa "SANDBOX" |
| `GET /supervisao/laboratorio/sessao` | `{ usuario, empresa, papel, limitacoes: string[] }` |
| `GET /supervisao/laboratorio/numeros` | `[{ numero, operacional }]` da empresa do usuário |
| `GET /supervisao/laboratorio/motor/modos` | `[{ modo, descricao, marcador }]`. O marcador `#lab:modo` no texto do cliente aciona o modo adversarial |
| `GET /supervisao/laboratorio/motor/medicoes` | `{ rotulo, latenciaMediaMs: number|null, tokens: "indisponível", custo: "indisponível" }`. O motor é compartilhado entre as empresas do laboratório, por isso não há contagens nem modos por empresa |
| `POST /supervisao/laboratorio/simulador/sessoes` `{ numero, waId }` | `{ token, numero, waId, expiraEm }`. O waId fictício casa com `^55000\d{6,8}$` |
| `POST /laboratorio/cliente/mensagens` `{ texto }` (até 1000 caracteres) | `{ id }` |
| `GET /laboratorio/cliente/mensagens` | `{ versao, numero, waId, itens: [{ id, direcao: "cliente"\|"empresa", texto, em, status: null\|"aceita"\|"enviada"\|"entregue"\|"lida"\|"falhou" }] }`. Consultar a cada 1 s |
| `DELETE /laboratorio/cliente/sessao` | encerra a sessão |
| `POST /supervisao/laboratorio/transporte/falhas` `{ numero, tipo, codigoMeta?, quantidade }` (só administrador) | `tipo`: `codigo-meta`, `conexao-recusada`, `excecao` ou `falha-entrega` |
| `GET /supervisao/laboratorio/conversas/{id}/linha-do-tempo` | `{ conversaId, itens: [{ em, categoria, tipo, mensagemId?, descricao }] }`. A categoria é `entrada`, `ia`, `validacao`, `envio`, `entrega`, `humano`, `estado` ou `sinal` |
| `GET /supervisao/laboratorio/indicadores?horas=1..24` | `{ rotulo, de, ate, indicadores: [{ id, nome, valor: number\|null, unidade, definicao, disponivel, motivo? }], serie: [{ minuto, entrada, saida }], bloqueiosPorMotivo: [{ motivo, total }], conversasPorEstado: [{ estado, total }] }` |
| `GET /supervisao/laboratorio/disparos/cenarios` | `[{ id, nome, descricao }]` |
| `GET /supervisao/laboratorio/disparos/limites` | `{ numeros, clientes, mensagens, duracaoMaximaS, simultaneos, intervaloMinimoMs }` |
| `POST /supervisao/laboratorio/disparos` `{ cenario, numeros: string[], clientes, mensagensPorCliente, intervaloMs, semente, duracaoMaximaS }` (só administrador) | `{ id }`; 400 acima dos limites; 409 com outra execução em andamento |
| `GET /supervisao/laboratorio/disparos` e `GET /supervisao/laboratorio/disparos/{id}` | `{ id, cenario, situacao: "agendada"\|"rodando"\|"pausada"\|"concluida"\|"interrompida", enviadas, total, respondidas, erros, inicio, fim, semente, parametros, observacao, empresa, iniciadaPor }`. O `id` não é GUID: tem o formato `AAAAMMDD-hhmmss-xxxxxx` e casa com `^[A-Za-z0-9][A-Za-z0-9-]{0,63}$` |
| `POST /supervisao/laboratorio/disparos/{id}/pausar`, `/retomar`, `/interromper` | situação nova |

## Avisos do tempo real (método `aviso` do hub)

`{ tipo, conversaId?, evento, em }`. O `tipo` é:

- `conversa`, com `conversaId`;
- `fila`, sem id e com `evento: "fila"`;
- `empresa`: evento sem conversa (conta, cadastro, conhecimento), só para o administrador.

O `evento` é o tipo do evento do histórico, por exemplo `resposta_aprovada` ou `transferencia_iniciada`.

O aviso só diz que algo mudou: a interface relê pela API autorizada, sem confiar no aviso. Ela relê também o que está aberto a cada 30 s e a cada reconexão. O atendente recebe só avisos de conversas que pode ver; para as demais recebe `{ tipo: "fila" }` sem id.
