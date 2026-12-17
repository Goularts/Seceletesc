# Mapa técnico

Onde está o código de cada funcionalidade, o que ele garante e como testá-lo. Não é um inventário: lista o que um agente precisa abrir para alterar a área sem quebrar regra. Para cada arquivo, o portão (`ferramentas/portao/impacto.cjs`, com `docs/desenvolvimento/mapa-impacto.json`) informa a área, as regras, os revisores exigidos e o risco mínimo do plano.

Prefixos usados abaixo:
- `D/` = `src/Seceletesc.Dominio/`
- `I/` = `src/Seceletesc.Infraestrutura/`
- `A/` = `src/Seceletesc.Api/`
- `L/` = `src/Seceletesc.Laboratorio/`
- `W/` = `src/Seceletesc.Web/src/`
- `TD/` = `tests/Seceletesc.Dominio.Testes/`
- `TI/` = `tests/Seceletesc.Integracao.Testes/`

Atualize este mapa só quando a arquitetura mudar (área nova, arquivo responsável novo, contrato novo).

## Camadas e dependências

```
Dominio (regras puras, sem I/O)
  ↑ Aplicacao (IGatewayWhatsApp)
  ↑ Infraestrutura (PostgreSQL/RLS, núcleo, supervisão, WhatsApp, criptografia)
  ↑ MotorIA (Ollama)    ↑ Api (rotas, trabalhadores hospedados, comandos)    ↑ Laboratorio (host local; reaproveita a Api)
Web (React) → só HTTP e SignalR
```

As fronteiras são conferidas por `tests/Seceletesc.Arquitetura.Testes/FronteirasTestes.cs`. Por exemplo:
- o Domínio não depende de infraestrutura;
- o agrupamento não entra no núcleo, no motor nem no envio.

## Por domínio

### Empresas e usuários
- **Arquivos:**
  - `D/Tenants/Tenant.cs` e `FusosHorarios.cs`;
  - `I/Supervisao/ServicoCadastro.cs` (perfil "Minha empresa", decisão 60);
  - `I/Supervisao/AdministracaoSupervisao.cs` e `A/Supervisao/ComandosAdministracao.cs` (usuários e papéis por linha de comando);
  - `W/telas/Empresa.tsx`.
- **Contratos:** papéis Atendente, Supervisor e Administrador (decisão 21). Chave de API por usuário (desenvolvimento). Identidade comprovada no banco por transação (`autenticar_transacao`, migração 0005).
- **Regras:** invariante 26 (menor privilégio); decisões 24, 38 e 75.
- **Testes:** `TI/Supervisao/PosF3Testes.cs`, `QaLote01Testes.cs`.

### Contas e números do WhatsApp
- **Arquivos:**
  - `I/Supervisao/OperacoesPlataforma.cs` e `A/Supervisao/ComandosPlataforma.cs` (conectar, credencial, número, autorizar, habilitar);
  - `I/WhatsApp/CredenciaisWhatsApp.cs` e `I/Criptografia/CifradorCredenciais.cs`;
  - `I/Nucleo/MarcoReativacao.cs`.
- **Contratos:** conexão, autorização operacional e ativação do envio são etapas separadas (decisão 34 d). Número inativo registra a mensagem, sem IA (decisões 36, 40, 41 e 54).
- **Regras:** nada real sem autorização (decisões 31 e 34 f).
- **Testes:** `TI/WhatsApp/ContasWhatsAppTestes.cs`, `WebhookM2Testes.cs`.

### Conversas e atendimentos
- **Arquivos:**
  - `D/Conversas/Conversa.cs` (estados, controle humano);
  - `D/Conversas/ResponsabilidadeAtendimento.cs` (coluna do Kanban);
  - `I/Supervisao/ServicoSupervisao.cs` (assumir, liberar, responder, orientar, atribuir);
  - `W/telas/Atendimentos.tsx`, `W/componentes/Quadro.tsx`, `W/util/quadro.ts`.
- **Contratos:** conversa por empresa, contato e número (decisão 35). Versão esperada nas ações (409 em conflito). A orientação interna vira sugestão de conhecimento (decisão 6a).
- **Regras:** invariantes 4, 5 e 24; decisões 23, 27 e 53.
- **Testes:** `TI/Supervisao/SupervisaoApiTestes.cs`, `QaLote02Testes.cs`, `QaLote03Testes.cs`; `TD/ResponsabilidadeAtendimentoTestes.cs`; `W/testes/quadro.test.tsx`, `atendimento.test.tsx`.

### Supervisão e sinais
- **Arquivos:** `I/Supervisao/ServicoSinais.cs` (números inativos, visto compartilhado), `W/telas/Supervisao.tsx`, `W/telas/Eventos.tsx`.
- **Regras:** decisões 41 a 43 e 50 a 53.
- **Testes:** `TI/Supervisao/PainelM2Testes.cs`.

### Políticas
- **Arquivos:**
  - `D/Politicas/PoliticaTenant.cs` (piso fixo, termos padrão);
  - `D/Politicas/RegrasListasPolitica.cs` (e-mails, CEPs, domínios);
  - `I/Nucleo/PoliticaJson.cs`;
  - `W/telas/Politicas.tsx`, `PoliticasPaineis.tsx`, `W/util/politica.ts`.
- **Contratos:** `GET/PUT /supervisao/politica` (com versão esperada); `GET /supervisao/politica/assuntos-estado`.
- **Regras:** invariante 25 (o piso não é desativado); decisões 20, 25, 73 e 80. Só o administrador publica.
- **Testes:** `TD/PoliticasFundamentaisTestes.cs`, `RegrasListasPoliticaTestes.cs`; `W/testes/politicas.test.tsx`, `politica.test.ts`.

### Conhecimento
- **Arquivos:**
  - `D/Conhecimento/ElegibilidadeConhecimento.cs` (`Avaliar`, `AvisosDeUso`, `AvaliarOrientacao`);
  - `D/Conhecimento/FonteConhecimento.cs`;
  - `D/Conhecimento/EstadoOperacional.cs` (estado em três dimensões, QA-22);
  - `I/Supervisao/ServicoConhecimento.cs` (sugerir, editar, aprovar, rejeitar, revogar; visibilidade por papel);
  - `W/telas/Conhecimento.tsx`, `W/componentes/EstadoOperacional.tsx`.
- **Contratos:** `/supervisao/conhecimento…` (lista na seção 4 de `qa/qa-lote05-handoff.md` e no `README.md`). Tabelas `itens_conhecimento` e `versoes_conhecimento` (gatilhos de aprovação por papel).
- **Regras:** invariantes 15 a 21; decisões 9 a 12, 22, 28, 39, 62 a 64 e 80. NEG, EXC, RES e CLI só pelo administrador.
- **Testes:** `TD/ElegibilidadeConhecimentoTestes.cs`, `AvisosUsoConhecimentoTestes.cs`; `TI/Conhecimento/` (`ConhecimentoApiTestes`, `ConhecimentoTravasTestes`, `RevisaoF3Testes`); `W/testes/conhecimento-tabela.test.tsx`.

### Orientações de resposta (lote 05)
- **Arquivos:**
  - `D/Conhecimento/RegrasOrientacao.cs` (conteúdo permitido, `PedeDadoVetado`, cópia literal);
  - `I/Supervisao/ServicoConhecimento.Orientacoes.cs`;
  - `I/Nucleo/ProcessadorMensagemRecebida.cs` (entrega ao modelo) e `ProcessadorEnvio.cs` (revalidação e trava);
  - `W/telas/Orientacoes.tsx`.
- **Contratos:** item com `natureza = 'orientacao_resposta'` e `item_pai_id`. Nunca é fonte citável. Chaves gravadas em `decisoes_envio.orientacoes_entregues`.
- **Regras:** decisão 81 a; `governanca-conhecimento.md` e `operacao-chatbot.md` §3. Toda consulta a `itens_conhecimento` diz a natureza.
- **Testes:** `TD/QaLote05Testes.cs`; `TI/Conhecimento/QaLote05Testes.cs`; `tests/Seceletesc.Arquitetura.Testes/NaturezaConhecimentoTestes.cs`; `W/testes/orientacoes.test.tsx`.

### Assuntos e agrupamento
- **Arquivos:**
  - `D/Assuntos/NomeAssunto.cs` (comparação pelo texto) e `D/Assuntos/AgrupadorAssuntos.cs` (dicionário `agrupamento-v1`, título legível);
  - `I/Supervisao/ServicoAgrupamentoAssuntos.cs` (painel, ajustes humanos);
  - `A/Supervisao/EndpointsAgrupamento.cs`;
  - `W/telas/Agrupamento.tsx`.
  - Sem uso desde o lote 05: `I/Supervisao/ServicoAgrupamento.cs` e `D/Agrupamento/LeitorClassificacao.cs` (lote 04, Ollama).
- **Contratos:** `/supervisao/agrupamento-assuntos` e `/ajustes`. Tabela `ajustes_agrupamento`. O catálogo `assuntos` é imutável.
- **Regras:** decisão 81 b e c: só apresentação; nada é renomeado nem mesclado; mesmo resultado com ou sem o Ollama.
- **Testes:** `TD/QaLote05Testes.cs`; `TI/Supervisao/QaLote04AgrupamentoTestes.cs`; `W/testes/agrupamento.test.tsx`.

### Motor de IA
- **Arquivos:**
  - `D/Contratos/IMotorIA.cs` (`ContextoModelo`, contrato do provedor);
  - `src/Seceletesc.MotorIA/` (`MotorOllama.cs`, `MontadorPrompt.cs` com a versão `secretaria-v5`, `ModelosAprovados.cs`);
  - `I/Nucleo/MotorIaIndisponivel.cs`;
  - `L/Motor/` (motor determinístico e medições).
- **Contratos:** o motor só **propõe**. O rascunho é lido de forma estrita (`D/Respostas/RascunhoResposta.cs`). Motor indisponível vira falha registrada e vai à supervisão, nunca a outro motor (decisão 67).
- **Regras:** decisões 65 a 69; raciocínio do modelo nunca guardado; dados protegidos nunca vão ao modelo (invariante 23).
- **Testes:** `TI/MotorIA/MotorOllamaTestes.cs`; `TD/LeitorRascunhoTestes.cs`, `LeitorRascunhoV2Testes.cs`; avaliação comparativa em `tests/Seceletesc.Avaliacao.Motor` e `docs/laboratorio/avaliacao-motor.md`.

### Validação de respostas
- **Arquivos:** `D/Envio/ValidadorEnvio.cs` (tipos social, informativa, esclarecimento e encaminhamento; fontes; identidade; dados; compromissos) e `D/DadosProtegidos/DetectorDadosProtegidos.cs`.
- **Regras:** invariantes 1, 6 a 9, 11, 13, 23 e 25. Motivo de bloqueio registrado; nunca regenerar.
- **Testes:** `TD/ValidadorEnvioTestes.cs`, `TiposRespostaTestes.cs`, `IdentidadeTodosOsTiposTestes.cs`, `DetectorDadosProtegidosTestes.cs`; adversariais em `TI/Laboratorio/MotorAdversarialTestes.cs`. O projeto `tests/Seceletesc.Adversarial.Testes` existe sem testes próprios.

### Filas e envio
- **Arquivos:**
  - `I/Nucleo/TrabalhadorIa.cs` e `ProcessadorMensagemRecebida.cs` (fila da IA, contexto, decisão);
  - `I/Nucleo/ProcessadorEnvio.cs` (revalidação imediatamente antes do envio, travas, envio incerto);
  - `I/Nucleo/RepositorioNucleo.cs`;
  - `src/Seceletesc.Aplicacao/Envio/IGatewayWhatsApp.cs`;
  - `I/WhatsApp/GatewayWhatsAppCloud.cs` e `ClassificacaoErroMeta.cs`;
  - hospedagem em `A/WhatsApp/EndpointsWhatsApp.cs` (`TrabalhadorIaHospedado`, `TrabalhadorEnvioHospedado`).
- **Contratos:** tabelas `fila_ia`, `decisoes_envio`, `outbox`, `fila_envio`, `status_entrega` e `pausas_envio`.
- **Regras:** invariantes 5, 6 e 24; decisões 45 a 49 (reativação, nova tentativa só com evidência, resposta desatualizada). A chave global de envio fica desligada fora do laboratório.
- **Testes:** `TI/Pipeline/PipelineEnvioTestes.cs`, `EnvioM2Testes.cs`, `TravasDoBancoTestes.cs`. Classificação dos erros da Meta em `docs/desenvolvimento/classificacao-erros-meta.md`.

### Webhook do WhatsApp
- **Arquivos:** `I/WhatsApp/WebhookWhatsApp.cs`, `ProcessadorWebhookWhatsApp.cs` e `A/WhatsApp/EndpointsWhatsApp.cs`.
- **Regras:** assinatura obrigatória, idempotência, eventos sem empresa comprovada restritos à plataforma (decisão 50).
- **Testes:** `TI/WhatsApp/WebhookTestes.cs`, `WebhookM2Testes.cs`.

### Laboratório
- **Arquivos:**
  - `ferramentas/laboratorio/laboratorio.cjs` e `condicoes.cjs` (comandos e condições da D-LAB-1; editar pede confirmação);
  - `L/HostLaboratorio.cs`, `L/TravasLaboratorio.cs`;
  - `L/Transporte/` (Graph sem rede), `L/Simulador/`, `L/Disparador/`, `L/TempoReal/` (SignalR);
  - `L/EndpointsLaboratorio.cs`;
  - telas `W/telas/Simulador.tsx`, `Disparador.tsx`, `VisaoGeral.tsx`, `Configuracoes.tsx`.
- **Contratos:** `https://127.0.0.1:7443`, banco `seceletesc_lab`, dados em `.local/laboratorio` (fora do Git; contém chaves fictícias, **não ler**).
- **Regras:** decisões 55 a 57 e 78. As ferramentas do laboratório não existem no ambiente comercial.
- **Testes:** `TI/Laboratorio/`, `ferramentas/laboratorio/testes.cjs`. Manuais: `docs/laboratorio/README.md`, `MANUAL.md`, `MOTOR-IA.md`.

### Frontend (geral)
- **Arquivos:**
  - `W/App.tsx`, `W/util/rotas.ts` (menu);
  - `W/api/http.ts`, `supervisao.ts` e `tipos.ts` (cliente e tipos; mantenha-os iguais aos contratos da API);
  - `W/componentes/base.tsx` (Painel, Selo, `TextoExterno` contra XSS);
  - `W/contexto.tsx`.
- **Regras:** a interface nunca autoriza nada; o backend decide e a tela mostra a recusa. Texto externo sempre por `TextoExterno`. Política de CSP estrita.
- **Testes:** `W/testes/*.test.ts(x)` (Vitest; `xss.test.tsx`, `lint.test.ts`) e `src/Seceletesc.Web/e2e/*.spec.ts` (Playwright, contra o laboratório; ajuda em `e2e/apoio.ts`).

### Migrações
- **Arquivos:** `I/Banco/Migracoes/0001_…sql` a `0020_qa_lote05.sql`; `I/Banco/Migrador.cs`, `Provisionamento.cs`, `ExecutorTenant.cs` (RLS por transação).
- **Regras:** só acréscimo; migração aplicada (inclusive no laboratório) não se edita; RLS forçada e papéis mínimos; autoria comprovada no banco (invariante 26). Risco do plano sempre alto.
- **Testes:** `TI/Pipeline/TravasDoBancoTestes.cs`, `TI/Supervisao/SupervisaoTravasTestes.cs` e os testes do lote que criou a migração.

### Governança e ferramentas
- **Arquivos:**
  - `ferramentas/portao/` (hooks e comandos do portão; editar pede confirmação), `docs/desenvolvimento/portao.md`;
  - `docs/governanca-orquestracao.md`;
  - `docs/desenvolvimento/marcos/`, `revisoes/`, `regressoes.md`, `retrabalho.md`, `backlog-melhorias.md`, `mapa-impacto.json`, `cobertura-obrigatoria.txt`;
  - `.claude/agents/` (arquiteto, guardiao-regras, seguranca, testes, desenvolvedor, supervisor-melhorias);
  - `.github/workflows/` (CI: build e testes, "proteção das regras não diminui", varredura de segredos).
- **Ruflo:** `package.json` (versão travada), `.mcp.json` (servidor `claude-flow`), memória local `.swarm/`. É cópia para busca; a verdade é o Git.
- **Testes:** `node ferramentas\portao\testes-unitarios.cjs`, `node ferramentas\portao\prova.cjs`.
