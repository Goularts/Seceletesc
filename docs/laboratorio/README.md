# Laboratório de Atendimento Seceletesc (F5)

> **Primeira vez? Leia o [Manual de uso](MANUAL.md)**: roteiros passo a passo pelas telas.

Ambiente local e fictício para operar, observar e experimentar o atendimento sobre a arquitetura real. Usa os mesmos serviços da API: webhook assinado, filas, validador, gateway e travas da M2, supervisão e conhecimento.

Só duas peças são trocadas:
- **o motor de IA**, por um simulado e determinístico;
- **o transporte HTTP da Graph**, por um que não usa rede.

**Nada sai para a Meta.**

## Como iniciar (CMD do Windows)

Pré-requisitos: Docker Desktop aberto, .NET 10 SDK, Node 22+ e o certificado de desenvolvimento do .NET (`dotnet dev-certs https`, uma vez).

```cmd
node ferramentas\laboratorio\laboratorio.cjs preparar
node ferramentas\laboratorio\laboratorio.cjs iniciar
```

1. Abra **https://127.0.0.1:7443** no navegador. O certificado é o de desenvolvimento local; se o navegador avisar, aceite só para 127.0.0.1.
2. Entre com a chave de um usuário fictício, copiada de `.local\laboratorio\usuarios.json`. Cada empresa tem:
   - administrador;
   - supervisor;
   - dois atendentes;
   - dois usuários de semente, que só existem para criar o conhecimento inicial (decisão 56).
3. `Ctrl+C` encerra.

Outros comandos:

| Comando | O que faz |
|---|---|
| `node ferramentas\laboratorio\laboratorio.cjs situacao` | mostra a instância registrada e se as condições da D-LAB-1 estão atendidas |
| `node ferramentas\laboratorio\laboratorio.cjs recriar` | apaga e recria **só** o banco do laboratório registrado: empresas, números, conversas e chaves novas. **Só com autorização explícita do Victor** (decisão 82): o portão pede confirmação e a ferramenta não está mais delegada para isso |
| `node ferramentas\laboratorio\laboratorio.cjs reconhecer` | **só uma pessoa, no terminal**: reconhece o contêiner do banco depois que o Docker o recriou (ver abaixo) |

### Se aparecer "contêiner do banco diferente do registrado"

O Docker recriou o contêiner do PostgreSQL (por exemplo, depois de `docker compose up` ou de uma atualização do Docker Desktop) e o volume com o banco continuou. A delegação D-LAB-1 recusa qualquer operação até uma pessoa confirmar a troca:

```cmd
node ferramentas\laboratorio\laboratorio.cjs reconhecer
```

O comando só aceita a troca se o banco observado for o mesmo do laboratório: banco `seceletesc_lab`, marca `app.ambiente=laboratorio`, marcador igual ao registrado, mesma porta e publicação só no loopback. Mostra o contêiner antigo e o novo e só grava depois de você digitar `sim`. Não faz parte da delegação: o agente não o executa, e ele recusa rodar fora de um terminal interativo. O reconhecimento fica registrado em `delegacao.log`. Depois, rode `iniciar` normalmente.

Tudo o que é gerado fica em `.local\laboratorio\`, fora do Git:
- chaves e configuração;
- `instancia.json`;
- `execucoes\` (registro do disparador);
- `delegacao.log` (cada uso da delegação e cada reconhecimento humano).

As caixas dos clientes simulados ficam só na memória do servidor e somem ao reiniciá-lo.

## O que existe no laboratório

- **Duas empresas fictícias:**
  - Clínica Aurora, com dois números `lab-`;
  - Oficina Boreal, com um número `lab-`.

  Cada uma tem sua política, seu conhecimento aprovado pela API e sua credencial fictícia.
- **Janelas de cliente simulado (Simulador):** cada janela é um cliente (waId fictício `55000…`) num número da empresa. A janela não usa a chave de nenhum usuário. Ela tem um token de sessão que só vale para escrever como aquele cliente e ver o que chegou a ele (decisão 57).
- **Motor simulado:** responde com o conteúdo do conhecimento aprovado mais parecido, citado. O marcador `#lab:modo` no texto do cliente aciona um modo adversarial (inventar preço, citar fonte não entregue, obedecer a uma instrução do cliente etc.), para mostrar que quem bloqueia é o backend. Resultado por modo: `violacoes-motor.md`.
- **Transporte sem rede:** devolve sucesso no formato da Cloud API ou a falha programada:
  - código da Meta, como 130429;
  - conexão recusada;
  - falha depois de submeter;
  - falha de entrega.

  Os status (enviada, entregue, lida ou falhou) voltam pelo webhook real, assinados, depois de o envio ser registrado.
- **Supervisão, conhecimento e sinais:** as rotas e permissões de sempre (F2 a M2). A interface não tem permissões próprias.
- **Tempo real:** avisos de mudança (SignalR) filtrados por empresa, papel e atribuição. A interface relê tudo pela API.
- **Disparador:** cenários com semente, limites no servidor e registro em arquivo, só para o administrador e nos números da própria empresa.
- **Indicadores:** ver abaixo.

## Indicadores

Calculados sob demanda sobre as conversas que a supervisão mostra ao papel do usuário. Rótulo fixo: "medido sobre tráfego simulado". Cada indicador traz a definição na própria resposta da API (`definicao`). O que não é medido aparece como **indisponível**, nunca como zero:
- tokens e custo, porque o motor é simulado;
- satisfação, que não é medida no MVP.

A aprovação do validador mede a **estrutura** do atendimento (o que o backend deixa sair), não a qualidade conversacional. A qualidade só pode ser avaliada com um provedor de IA real, ainda pendente.

## Isolamento (decisão 55, delegação D-LAB-1)

**Na subida**, o servidor do laboratório recusa subir se qualquer condição falhar:
- ambiente diferente de `Laboratorio`;
- banco que não seja o `seceletesc_lab` da instância registrada (marcador igual ao de `instancia.json`, marca `app.ambiente=laboratorio`);
- número ou conta sem o prefixo `lab-`;
- transporte com rede;
- escuta fora do loopback;
- segredo vindo de fora da pasta do laboratório.

**Antes de cada operação sensível**, a ferramenta confere de novo as condições. O disparador também as confere antes de cada execução.

**No caminho inverso**, a API comum recusa um banco do laboratório, o ambiente `Laboratorio` e o motor simulado.

## Limites conhecidos

- **Operador da plataforma:** sem login na interface (decisão 38). As operações de operador ficam na ferramenta local, e a interface as mostra como limitação.
- **Disparador:** a semente reproduz as mensagens e o ritmo, não o desfecho, que depende da concorrência e do relógio.
- **Cenários da M2:** os que exigem operação de operador (pausar número, reativar, desconectar) são cobertos pelos testes de integração, não pela interface.
- **Caixas dos clientes:** ficam só em memória e somem ao reiniciar o servidor. O histórico real é o do banco.
- **Dados:** use só dados inventados. O risco de alguém colar uma conversa real fica ligado à pendência de retenção e LGPD.
