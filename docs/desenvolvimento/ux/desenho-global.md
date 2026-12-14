# Desenho global de UX/UI (onda 1, MEL-024)

Proposta para o Victor avaliar **antes** de qualquer implementação (P-MEL §9, P-MEL2 §8, P-MEL2b §7). Nada aqui é código, e nada muda regra de negócio. Onde o desenho depende de uma decisão ainda não tomada, ela está marcada e reunida na seção 8.

**Princípio:** cada área responde a uma pergunta só.

| Área | Pergunta | Quem configura |
|---|---|---|
| **Políticas** | o que a secretária **pode** fazer | administrador (os outros papéis só leem, decisão 73) |
| **Conhecimento** | o que a secretária **sabe** | sugestão por qualquer papel; aprovação conforme o papel e a classificação |
| **Assuntos e tratamentos** | como a secretária **age** em cada assunto | administrador |
| **Comunicação** | como a secretária **conversa** | administrador; nunca afrouxa as outras três (decisão 70) |

Conhecimento aprovado não autoriza assunto, e assunto autorizado sem conhecimento não gera resposta informativa (P-QA §4; decisão 63).

## 1. Invariantes que o desenho não pode afrouxar

- Nada de botões ou listas nas mensagens ao cliente (invariante 1). A interface é só do painel.
- O backend decide; a tela nunca é a única barreira. Papel e permissão vêm da sessão do backend (invariante 26).
- Sem estado que só exista na interface: toda coluna, selo ou contador corresponde a um estado real do backend (CF-6).
- Menor privilégio: o atendente não vê conhecimento restrito, conversas atribuídas a outros nem o telefone completo da fila (decisões 24, 27, 53).
- Aviso de encaminhamento só o texto aprovado (decisão 66).
- Sinais de número inativo, cancelamentos pela reativação e eventos da conta **não** viram transferência (decisões 41, 45, 54).

## 2. Situação atual

- 9 telas no menu: Visão geral, Atendimentos, Simulador, Disparador, Supervisão, Conhecimento, Políticas, Eventos e Configurações.
- O laboratório (Simulador, Disparador) e a operação real convivem no mesmo menu.
- A política mistura assuntos, classificações, validade, termos, dados institucionais e tempos numa tela só.
- Não há área de Assuntos nem de Comunicação.
- A lista de atendimentos é a única visão, sem Kanban.
- Os avisos em tempo real valem só para a sessão.
- Os retornos das ações às vezes são genéricos ("Aceito pelo backend").

## 3. Navegação proposta

Quatro grupos no menu lateral. A visibilidade de cada item segue o papel:

```
OPERAÇÃO
  Atendimentos        Kanban (padrão) | Lista          todos (atendente: as suas + fila)
  Notificações        central persistente              todos, filtrada por permissão
SECRETÁRIA VIRTUAL
  Políticas           o que pode                       administrador edita; demais leem
  Assuntos            como age                         administrador (QA-03)
  Conhecimento        o que sabe                       todos, conforme o papel
  Comunicação         como conversa                    administrador (decisão 70; CF-7)
ACOMPANHAMENTO
  Visão geral         indicadores com definição        supervisor e administrador
  Desempenho da IA    motor, latência, tokens, falhas  supervisor e administrador
  Eventos             registro técnico                 administrador
EMPRESA
  Minha empresa       perfil (QA-01A)                  administrador
  Números             ID controle, etapas (QA-01B)     administrador (operador: etapas sensíveis)
  Usuários            papéis e chaves                  (decisão pendente, seção 8)
LABORATÓRIO (só no ambiente Laboratorio)
  Simulador · Disparador · Configurações do laboratório
```

- **Laboratório separado:** o grupo só aparece quando o backend informa o ambiente `Laboratorio`. Na produção ele não existe.
- **"Supervisão" deixa de ser tela própria.** A fila da empresa vira a coluna "Aguardando atendimento humano" do Kanban, e a gestão (atribuir, assumir) vira ação no card.
- **Atendente:** vê Atendimentos, Notificações, Conhecimento (o que o papel permite) e a leitura de Políticas.

## 4. Áreas

### 4.1 Atendimentos (MEL-026, 027, 040, 041, 015, 037, 038)

**Kanban como visão padrão**, com 3 colunas que correspondem a estados reais:

| Coluna | Estado do backend (a confirmar no marco, CF-6) |
|---|---|
| Secretária virtual | conversa sob a IA |
| Aguardando atendimento humano | transferida, sem responsável |
| Atendimento humano | sob controle humano, com responsável |

**Card:**
- Cliente (apelido) e Número;
- ID controle;
- última mensagem e tempo de espera;
- assunto, com "sugerido" ou "confirmado" quando existir (MEL-015);
- responsável;
- **sinais**, que não movem o card de coluna:
  - número inativo;
  - pendência de retomada pelo celular (decisão 23);
  - fora da janela de 24h;
  - envio incerto.

**Regras do quadro:**
- **Ordenação:** a primeira mensagem não respondida, da mais antiga para a mais nova. Nova mensagem não reinicia a espera; aviso de encaminhamento e mensagem só enfileirada não contam como resposta (MEL-027).
- **Sem arrastar:** as ações continuam sendo assumir, encaminhar e liberar, no card ou na conversa. O backend decide.
- **Lista** como alternativa, com os mesmos filtros: ID controle, responsável, sinal, assunto e busca por apelido ou número.
- **Contadores** por coluna, com as permissões aplicadas: o atendente vê o resumo da fila com o telefone parcialmente oculto (decisão 53).

**Conversa aberta:**
- linha do tempo com as mensagens e as decisões do backend;
- estado de cada mensagem enviada: enfileirada, enviada, entregue ou falha (MEL-041);
- orientação interna;
- apelido.

**Retornos das ações** (MEL-040):
- mensagem específica por ação, por exemplo "Conversa assumida. A IA não responde até você liberar.";
- na falha: o problema e o que fazer;
- o detalhe técnico fica em Eventos.

**Pode se perder se não for cuidado:**
- a pendência de retomada (23) não pode sumir ao liberar;
- o sinal de número inativo não pode virar transferência;
- a fila do atendente não pode mostrar o apelido nem o telefone completo das não atribuídas.

### 4.2 Notificações (MEL-042)

- Central persistente, com lida ou não lida por usuário e agrupamento por conversa e categoria, sem ocultar evento relevante.
- As 10 categorias pedidas estão no backlog, MEL-042.
- Cada notificação leva ao atendimento ou ao evento, conferindo a permissão de novo ao abrir.
- **Não confundir:**
  - o "visto" compartilhado da mensagem sinalizada (decisão 52) é do atendimento;
  - a leitura da notificação é do usuário.
- Toasts continuam para o que acabou de acontecer.
- **Pode se perder:** o resumo de conversas não atribuídas, que o atendente vê sem conteúdo. Avisos de gestão sem filtro por supervisor são achado aceito; serão revistos se as permissões do supervisor mudarem.

### 4.3 Políticas (MEL-009, MEL-010)

A página atual é reorganizada em seções recolhíveis, cada uma com uma frase do que ela controla:
- assuntos autônomos e que exigem humano: migram para **Assuntos** quando o catálogo existir (MEL-012); até lá ficam aqui;
- tipos de resposta;
- aviso de encaminhamento;
- classificações liberadas;
- validade;
- termos adicionais;
- dados institucionais;
- tempos.

**Funcionamento:**
- Leitura para todos os papéis da empresa: mostra só a versão vigente, sem rascunho nem auditoria (decisão 73).
- Publicação como hoje: resumo das diferenças, destaque do que amplia o que a IA faz e confirmação.
- O piso (o que ninguém desativa, decisão 25) fica visível em bloco fixo, sem controle de edição.

### 4.4 Assuntos e tratamentos (QA-03: MEL-012 a 017)

**Catálogo de assuntos** com identificador único. Para cada assunto:
- **Autonomia:** a secretária responde, pede esclarecimento ou encaminha.
- **Conhecimento ligado:** os itens aprovados do assunto e a situação de cada um ("em uso" ou "a IA não usa porque...", MEL-005).
- **Encaminhamento:** o aviso aprovado do assunto, ou o padrão (MEL-014).
- **Esclarecimento:** ligado ou desligado, no limite de 2 por pedido (MEL-017; decisões 65 e 68).
- **Orientações complementares** em linguagem comum, sem prompt técnico (MEL-013). Elas nunca concedem o que a política não concede.
- **Prioridade:** decisão pendente (MEL-016, seção 8).

**Prévia:** "como a secretária trata uma mensagem deste assunto", em texto, com as regras que valem.

### 4.5 Conhecimento (MEL-018 a 023)

- Por assunto e configuração, com o histórico dentro (já entregue no QA-02).
- **"A quem se aplica este conhecimento?"** com três níveis (decisões 62 e 64):
  - toda a empresa;
  - um número da empresa, só quando o QA-03 existir;
  - um cliente num ID controle.
- Campos junto à opção, seletores com busca e frase-resumo antes de gravar.
- **Substituição declarada:** quem aprova um item específico marca quais itens gerais ele substitui. A tela mostra "substitui: ..." nos dois itens.
- **Pode se perder:**
  - itens antigos com escopo `Atendimento` continuam válidos e aparecem como "cliente no ID controle", sem migração (decisão 62);
  - a ampliação de escopo continua destacada e exclusiva do administrador.

### 4.6 Comunicação (MEL-007, decisão 70)

Itens a avaliar no desenho:
- tom (formal, natural, informal);
- nível de detalhe;
- emojis;
- forma de tratamento;
- saudação;
- orientações linguísticas;
- prévia.

**Limites:**
- Nada aqui altera política, conhecimento, permissões, encaminhamento ou proteção de dados.
- O validador continua o mesmo para qualquer tom.
- **Nome da secretária:** depende do CF-7 (seção 8). Até lá, a tela não oferece nome próprio.

### 4.7 Acompanhamento (MEL-043, 044, 045)

- **Visão geral:** os indicadores atuais, cada um com a sua definição. O que não é medido aparece como "indisponível", com o motivo.
- **Desempenho da IA:** provedor, modelo, latência, tokens, falhas e tipos de resposta, por empresa e sem conteúdo. CPU e GPU só se forem medidos.
- **Avaliação humana (MEL-045):** marcar "resposta inadequada" na conversa, com motivo. Exige dado novo, então fica sujeita a autorização (seção 8).

### 4.8 Empresa (MEL-035, 036)

Desenho já feito em `qa-01a-01b-02a-desenho.md`. Aqui só a posição no menu:
- **Minha empresa:** obrigatórios nome fantasia e fuso horário.
- **Números:** etapas separadas: conexão, verificação, autorização e envio. O administrador edita só o apelido e a finalidade (decisão 61).

## 5. Componentes reutilizáveis

- **Card de conversa:** usado no Kanban e na lista.
- **Selos:**
  - estado;
  - sinal;
  - classificação;
  - situação do conhecimento ("em uso", "a IA não usa", "em revisão", "arquivado");
  - estado de envio.
- **Seletor com busca:** cliente, ID controle e assunto, a partir dos cadastros, paginado no servidor.
- **Resumo antes de confirmar:** frase-resumo e diferenças. Usado em Políticas, aprovação de conhecimento e Assuntos.
- **Retorno de ação:** sucesso específico e falha com o que fazer.
- **Bloco "o que não muda":** limites fixos, como o piso da política e a separação da Comunicação.

## 6. Fluxos principais

1. **Cliente pede algo fora do conhecimento:**
   - o card vai para "Aguardando atendimento humano" e chega a notificação;
   - o atendente assume e responde;
   - se quiser, orienta (a orientação vira sugestão REV);
   - libera a conversa.
2. **Ensinar a secretária:**
   - a orientação vira sugestão;
   - o administrador aprova em Conhecimento, escolhendo a quem se aplica;
   - em Assuntos, confere a autonomia;
   - em Conhecimento, o item aparece "em uso".
3. **Mudar o que a secretária pode:**
   - em Políticas, publica com o resumo das diferenças;
   - em Conhecimento, os avisos "a IA não usa" se atualizam.

## 7. Ordem de implementação (depois da avaliação)

| Onda | O quê |
|---|---|
| 2 | Atendimentos (Kanban, ordenação, estados de envio, retornos), Notificações e Desempenho da IA (MEL-026, 027, 040, 041, 042, 044, 052) |
| 3 | Empresa (MEL-035, 036, 038, 039) |
| 4 | Assuntos, escopos do Conhecimento e Comunicação (MEL-012 a 017, 020 a 023, 007, 008) |

O menu novo entra na onda 2, com os itens que ainda não existem ocultos, para não mostrar área vazia.

## 8. Decisões para a consulta consolidada

| # | Questão | Recomendação |
|---|---|---|
| U1 | CF-7: nome próprio da secretária × invariante 13 | (a) sem nome próprio agora; (b) nome com declaração de assistente virtual, validada pelo backend, como evolução |
| U2 | Tela de **Usuários e papéis** (não há MEL; hoje as chaves são criadas por linha de comando) | registrar como MEL nova, ligada à pendência de autenticação de produção; sem implementar antes dela |
| U3 | `governanca-conhecimento.md` §3a: acrescentar "consultar a política vigente" para atendente e supervisor (decisão 73) | aprovar a linha (edita `docs/business-rules/`) |
| U4 | MEL-016, prioridade por assunto: quem autoriza; se age só na ordenação da supervisão ou também na fila; mecanismo contra espera indefinida | administrador autoriza; só na ordenação da supervisão; prioridade perde efeito depois de um tempo máximo configurável |
| U5 | MEL-045, avaliação humana guarda dado novo (marcação ligada à conversa) | aprovar, com retenção pela pendência de LGPD (MEL-047) |
| U6 | Separar o menu do laboratório do da operação | aprovar (técnico, mas muda o que o usuário vê) |

**Pendências funcionais** que limitam partes do desenho e continuam abertas:
- MEL-032 a 034;
- MEL-050;
- MEL-039;
- MEL-047 (retenção e LGPD);
- MEL-003.

O desenho não as presume.
