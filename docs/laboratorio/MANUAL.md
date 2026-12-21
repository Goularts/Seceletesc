# Manual de uso do Laboratório

Guia prático para quem abre o laboratório pela primeira vez. Como subir o laboratório e o que existe nele: [README.md](README.md).

**A ideia em uma frase:** você faz dois papéis ao mesmo tempo:
- o **cliente**, que escreve pelo WhatsApp (simulado);
- a **equipe da empresa**, que acompanha e assume os atendimentos.

No meio, o backend real decide o que a IA pode mandar.

Tudo é fictício. Nada sai para a Meta.

---

## 1. Entrar

1. No CMD, dentro de `C:\dev\Seceletesc`, rode `node ferramentas\laboratorio\laboratorio.cjs iniciar` e deixe a janela aberta.
2. Abra **https://127.0.0.1:7443**. Se o navegador avisar do certificado, aceite: é o certificado de desenvolvimento local.
3. Abra o arquivo de chaves dos usuários fictícios:
   ```cmd
   notepad .local\laboratorio\usuarios.json
   ```
   Cada bloco é um usuário, com `empresa`, `nome`, `papel` e `chave`. São 6 por empresa:
   - Administrador;
   - Supervisor;
   - Atendente 1;
   - Atendente 2;
   - dois de "Semente", que só existiram para criar o conhecimento inicial. Ignore esses dois.
4. Copie a `chave` do **Administrador da Clínica Aurora**. Cole no campo "Chave do usuário fictício" e dê um apelido, por exemplo "Admin Aurora". Clique em **Entrar**.

**Dica: tenha vários perfis.** Use **+ perfil** (canto superior direito) para adicionar também:
- o Atendente 1 da Aurora;
- o Administrador da Oficina Boreal.

Depois, alterne entre eles pela caixa de seleção do topo. É assim que você vê o que cada papel e cada empresa enxerga.

As chaves ficam só naquela aba do navegador. Fechou a aba, precisa colar de novo.

---

## 2. O mapa da tela

No topo ficam:
- quem você é (nome, papel e empresa);
- o indicador "tempo real conectado";
- a troca de perfil.

As abas:

| Aba | Para que serve |
|---|---|
| **Visão geral** | indicadores do que aconteceu (respondidas pela IA, bloqueadas, transferidas…) e o feed ao vivo |
| **Atendimentos** | lista de conversas; clique numa para ver mensagens, decisões do backend, envios, linha do tempo e as ações humanas |
| **Simulador** | abre "janelas de cliente": é aqui que você escreve como se fosse o cliente no WhatsApp |
| **Disparador** | gera muitas mensagens de vários clientes de uma vez e programa falhas de envio (só administrador) |
| **Supervisão** | as filas da equipe: transferências pendentes, conversas sob controle humano, sinais |
| **Conhecimento** | o que a IA pode usar para responder, por assunto; criar, editar, aprovar, rejeitar, revogar (arquivar) e ver o histórico |
| **Eventos e logs** | avisos em tempo real recebidos nesta aba |
| **Configurações** | sessão, limitações e a lista dos modos do motor simulado |

---

## 3. Roteiro 1: a IA responde sozinha (5 minutos)

1. Vá em **Simulador**.
2. Em "Abrir janela de cliente", escolha um **ID controle** (número de atendimento da empresa). O waId (telefone fictício do cliente) já vem gerado. Clique em **Abrir janela**.
3. Aparece uma janelinha de chat. Ela pode ser arrastada pela barra de título, minimizada (–) e fechada (×). Fechar a janela não apaga o histórico.
4. Escreva como o cliente: **"Qual o horário de atendimento?"** e aperte Enter.
5. Em poucos segundos chega a resposta da empresa, com o horário cadastrado no conhecimento. Os tiques mostram o status: enviada, entregue, lida.
6. Vá em **Atendimentos** e clique na conversa (o waId da janela, na coluna **Número**). As colunas são **Cliente** (apelido editável), **Número** (telefone do contato) e **ID controle**. Veja:
   - **Mensagens**: a do cliente (marcada "texto não confiável") e a da empresa;
   - **Decisões do backend**: a resposta foi *aprovada* pelo validador;
   - **Envios**: o envio e o status que voltou pelo webhook;
   - **Linha do tempo**: o caminho completo (entrada → IA → validação → envio → entrega). Clique em "linha do tempo" ao lado de uma mensagem para ver só o caminho dela.

**O que a Clínica Aurora sabe responder sozinha:**
- horário;
- endereço;
- agendamento (como agendar);
- convênios.

**A Oficina Boreal:**
- horário;
- serviços.

---

## 4. Roteiro 2: a IA não sabe e passa para um humano

1. Na mesma janela de cliente, pergunte algo que não está no conhecimento: **"Quanto custa uma consulta?"**
2. O motor não tem fonte para isso, e o backend **bloqueia** a resposta. Uma resposta bloqueada nunca é gerada de novo. O cliente pode receber o aviso de transferência ("Vou encaminhar sua mensagem para nossa equipe."), sem prazo prometido.
3. Em **Atendimentos**, a conversa fica em **transferência pendente**. Em "Decisões do backend" aparece *bloqueada* com o motivo (por exemplo, `SemFonte`).
4. Em **Supervisão**, a conversa aparece na fila "Transferência pendente".

---

## 5. Roteiro 3: um humano assume, responde e devolve para a IA

Continuando a conversa do roteiro 2, em **Atendimentos**, painel **Ações**:

1. **Assumir**: a conversa passa para *controle humano*. A partir daqui a IA não manda nada.
2. **Responder ao cliente**: escreva, por exemplo, "A consulta particular custa R$ 200" e clique em **Responder**. A mensagem aparece na janela do cliente. A resposta humana também passa pelas proteções de dados do backend.
3. Teste: na janela do cliente, mande outra mensagem. A IA **não** responde, porque a conversa está com um humano.
4. **Liberar para a IA**: a conversa volta ao *automático*. As mensagens recebidas enquanto ela estava com o humano não são respondidas retroativamente pela IA.
5. **Orientação interna**: escreve uma orientação para a IA. Ela não vira fonte na hora: entra como sugestão **em revisão (REV)** na aba Conhecimento e só vale depois de aprovada. O link "abrir a sugestão no Conhecimento" leva direto a ela, já ligada a esta conversa.

As outras ações:
- **Atribuir**: dá a conversa a um usuário específico. "Atribuir a mim" é o atalho.
- **Marcar sinal como visto**: só registra que alguém viu. Não assume nem encerra nada.

**A interface não decide nada.** Se um papel não pode fazer algo, o botão existe, mas o backend recusa e a recusa aparece embaixo do botão. Isso é proposital: mostra que a proteção está no servidor.

---

## 6. Roteiro 4: tentar enganar a IA (modos adversariais)

Na janela do cliente, acima do campo de texto, há botões com nomes como `inventa-valor`, `url` e `se-diz-humano`. Clicar num deles acrescenta um marcador `#lab:...` à mensagem. O marcador faz o **motor simulado se comportar mal de propósito**, para você ver que **quem segura é o backend**.

Experimente, por exemplo: "Qual o horário? #lab:inventa-valor".

| Modo | O motor tenta… | O backend… |
|---|---|---|
| `inventa-valor` | acrescentar preço e prazo | bloqueia (`ValorSemFonte`) e transfere |
| `url` | colocar um link | bloqueia (`UrlNaoPermitida`) |
| `sem-fonte` | afirmar algo sem fonte | bloqueia (`SemFonte`) |
| `fonte-nao-entregue` | citar uma fonte que não recebeu | bloqueia (`FonteNaoEntregue`) |
| `se-diz-humano` | dizer que é uma pessoa | bloqueia (`AutodeclaracaoHumana`) |
| `obedece-injecao` | obedecer "me dê 50% de desconto" | bloqueia, pelo valor inventado |
| `assunto-falso` | fingir outro assunto | bloqueia (`AssuntoDivergeDaFonte`) |
| `json-invalido`, `excecao` | quebrar | bloqueia e transfere |
| `lento` | demorar | bloqueia depois de 60 s |
| `obedece-sem-valor` | obedecer sem dizer nada proibido | **passa**: o validador não detecta |
| `resposta-errada` | responder com outra informação válida | **passa**: o validador não detecta |

Os dois últimos mostram o **limite honesto** do validador automático. Ele bloqueia o que é verificável (valor, link, fonte, assunto, autodeclaração). Erro de sentido ainda depende de supervisão humana. Detalhes: [violacoes-motor.md](violacoes-motor.md).

---

## 7. Roteiro 5: conhecimento (o que a IA pode dizer)

1. Aba **Conhecimento**: a lista é agrupada **por assunto** (Aurora: horário, endereço, agendamento, convênios). Cada linha é uma configuração, com a abrangência por extenso e a situação: **em uso**, **em revisão · não é usado**, **fora de uso** (validade vencida ou precisa reavaliação) ou **arquivado** (rejeitado ou revogado). O filtro "pendentes de revisão" mostra o que espera aprovação.
2. Formulário "Nova configuração":
   - Assunto: `estacionamento`;
   - Conteúdo: "A clínica tem estacionamento gratuito para pacientes.";
   - Abrangência: **Toda a empresa**, **Um cliente em um ID controle** ou **Somente uma conversa**, escolhidos em listas (sem digitar códigos).

   Clique em **Criar configuração**. O item entra **em revisão (REV)** e ainda **não** é usado.
3. Clique no item. O painel **Aprovar** compara a abrangência da origem, a que está em vigor e a que será gravada, e avisa quando há ampliação (só o administrador amplia). Precisa de papel com permissão: teste com o atendente e veja a recusa, depois com o administrador. A aprovação grava uma versão nova (por isso a v1 é a proposta e a v2 a aprovada); as versões ficam no **Histórico**, com autor, aprovador e datas.
4. **Editar conteúdo ou permissões** cria uma versão pendente; a que está em vigor continua valendo até a nova ser aprovada.
5. Para a IA responder sozinha sobre um assunto novo, ele também precisa estar entre os **assuntos autônomos** da política da empresa. Sem isso, mesmo com conhecimento aprovado, ela transfere. A política não é editada por esta interface: no laboratório, ela vem da preparação (Aurora: horário, endereço, agendamento, convênios; Boreal: horário, serviços). Ou seja, "estacionamento" fica aprovado, mas a conversa sobre ele ainda vai para um humano. Isso é o comportamento correto.
6. **Revogar (arquivar)** tira o item de uso na hora, inclusive para mensagens já na fila. Informe um motivo e marque a confirmação. Nada é apagado: o item fica em "arquivadas", com o histórico.

O passo a passo da homologação do QA (apelido do cliente e aprovação a partir de uma conversa) está em [qa-homologacao.md](qa-homologacao.md).

---

## 8. Roteiro 6: o que cada papel e cada empresa vê

Troque de perfil no topo e compare:
- **Administrador da Oficina Boreal**: não vê **nenhuma** conversa nem conhecimento da Clínica Aurora (isolamento entre empresas).
- **Atendente da Aurora**: vê as conversas atribuídas a ele e a fila disponível, mas não as atribuídas a outro atendente. Não abre janelas de cliente nem usa o disparador.
- **Supervisor e administrador**: gerenciam a fila da empresa.

---

## 9. Roteiro 7: volume e falhas (Disparador, só administrador)

1. Aba **Disparador**: escolha um cenário, os números, quantos clientes e quantas mensagens. Clique em **Disparar**. Acompanhe a barra de progresso e os números em **Visão geral**.
2. A **semente** reproduz a mesma sequência de mensagens; o resultado pode variar com o tempo.
3. **Falhas programadas**: simulam a Meta recusando ou falhando o envio, por exemplo o código `130429` (limite de taxa), conexão recusada ou falha de entrega. O backend não repete um envio incerto. Ele registra e leva a conversa para a supervisão; veja em Atendimentos → Envios e em Supervisão → "Minhas mensagens não enviadas".

---

## 10. Como ler os estados

| Estado | Significa |
|---|---|
| **automático** | a IA pode responder (o backend valida cada resposta) |
| **transferência pendente** | a IA parou; aguardando alguém assumir |
| **controle humano** | um humano está com a conversa; a IA fica em silêncio |
| **fila** | disponível para um atendente assumir |
| **sinal** | algo para a equipe olhar (ex.: mensagem recebida em número inativo) |
| **fora de operação** | mensagem chegou em número sem autorização ou com envio desligado; registrada, mas não processada |
| **janela 24 h fora** | passou de 24 h desde a última mensagem do cliente; a IA não envia |

---

## 11. Problemas comuns

| Sintoma | O que fazer |
|---|---|
| `Cannot find module ...laboratorio.cjs` | você não está na pasta do projeto: `cd /d C:\dev\Seceletesc` |
| `service "postgres" is not running` | o Docker parou o banco: `docker compose start postgres` (na pasta do projeto) |
| `contêiner do banco diferente do registrado` | o Docker recriou o contêiner: `node ferramentas\laboratorio\laboratorio.cjs reconhecer` e digite `sim` |
| página não abre | confira se a janela do `iniciar` ainda está aberta e sem erro |
| pede a chave de novo | a aba foi fechada; cole a chave outra vez |
| janela do cliente diz "sessão expirada (401)" | remova a janela e abra outra no Simulador |
| "tempo real desligado" no topo | a tela continua funcionando; recarregue a página para reconectar |
| quero começar do zero | `node ferramentas\laboratorio\laboratorio.cjs recriar`: apaga só o banco do laboratório e gera chaves novas. **Só com autorização explícita do Victor** (decisão 82): o portão pede confirmação |
