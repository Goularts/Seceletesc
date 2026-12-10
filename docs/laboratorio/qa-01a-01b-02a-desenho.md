# QA-01A, QA-01B e QA-02A: diagnóstico e desenho funcional

Pedido do Victor, 2026-12-09: representar empresa, números e abrangência do conhecimento como entidades na interface, pensando na escala comercial. Autorizados: diagnóstico, desenho e planejamento. **Nada aqui está implementado.** Migrações estruturais, mudança de escopo e de permissões esperam as decisões da seção 6.

Categorias usadas em cada item:
- **[UI]** ajuste de interface, sem mudar o backend;
- **[BE]** o backend já suporta; falta expor;
- **[DOM]** funcionalidade nova de domínio (migração, regra ou permissão);
- **[M3]** depende da integração com a Meta;
- **[DEC]** decisão material de negócio.

## 1. O que existe hoje (conferido no código e no banco)

| Entidade | Onde | O que guarda | Lacunas |
|---|---|---|---|
| Empresa | tabela `tenants` | `id`, `nome`, `criado_em`. Criada só pelo operador (linha de comando; decisão 34a) | nenhum dado cadastral, nem fuso, nem logotipo, nem situação de configuração. O painel mostra o **GUID** da empresa (Configurações → Sessão) |
| Número da empresa | tabela `tenant_numeros_whatsapp` | `phone_number_id` (o "ID controle"), conta (WABA), autorização operacional, envio habilitado, `operacional_desde` (reativação) | sem telefone de exibição, apelido, finalidade ou situação de verificação. O painel mostra só o `phone_number_id` |
| Conta do WhatsApp | `contas_whatsapp` e `credenciais_whatsapp` | WABA conectada ou desconectada; credencial cifrada | — |

O ciclo do número já é separado no banco, com operador e motivo em cada etapa, pelas funções `plataforma_*` (M1, decisões 34c, 34d, 36, 37 e 40):

| Etapa | Situação |
|---|---|
| Conexão | a WABA está conectada e tem credencial vigente |
| Autorização operacional | registrada com operador e motivo |
| Ativação do envio | registrada com operador e motivo |

Não há etapa de verificação: hoje o operador confere manualmente que o número pertence à WABA. Na M3, isso passa a vir de `GET /{waba_id}/phone_numbers` (plano técnico, 4.13).

## 2. QA-01A: Minha empresa

**Desenho:**
- Nova área **Minha empresa**, com perfil e situação da configuração inicial.
- A configuração inicial vale **por empresa**: uma vez, gravada no banco, e não a cada instalação ou atualização.
- O `id` técnico não muda; o nome fantasia é só rótulo.

| Campo | Obrigatório para operar? | Observação |
|---|---|---|
| Nome fantasia | **sim** | identifica a empresa no painel, nas configurações e nos cabeçalhos. Hoje é `tenants.nome` **[BE]** |
| Fuso horário | **sim** | hoje tudo é exibido no horário do navegador e gravado em UTC; o fuso passa a valer para exibição e para regras futuras (horário de atendimento). Não muda nenhuma regra atual |
| Razão social | não | — |
| CNPJ ou identificação aplicável | não (vira obrigatório para faturamento, fora do MVP) | dado da empresa, não pessoal; validação de dígitos |
| Segmento | não | lista fechada mais "outro" |
| Descrição da atividade | não | texto livre, **nunca vai à IA** (ver abaixo) |
| Contato | não | e-mail e telefone institucionais. Contato de pessoa física é dado pessoal: entra só no papel de contato da empresa, sem ir à IA |
| Logotipo | não | arquivo PNG ou JPEG, com tamanho máximo; **SVG recusado** (pode carregar script). Guardado no banco, servido com tipo fixo |
| Situação da configuração | automático | pendente ou concluída. Fica concluída quando os obrigatórios estão preenchidos |

**Dados da empresa não viram conhecimento.** Nenhum campo do cadastro vai ao motor de IA. Para a IA usar, por exemplo, o endereço ou o horário da empresa, alguém propõe esse conteúdo como conhecimento, e um humano aprova, como hoje (invariantes 16 a 20). A tela pode oferecer o atalho "propor como conhecimento", que só cria uma sugestão REV.

**Quem faz o quê** (decisão D-QA-2):
- o operador da plataforma cria a empresa;
- o administrador da empresa completa e edita o perfil;
- supervisor e atendente só veem o nome e o logotipo.

**Laboratório:**
- a ferramenta cria uma empresa fictícia nova com a configuração pendente, para experimentar o primeiro acesso;
- as empresas de demonstração atuais ficam como estão, com a configuração marcada como concluída a partir do nome que já têm.

**Categorias:**
- exibir o nome no lugar do GUID: **[UI] + [BE]**;
- os campos novos, o logotipo e a situação da configuração: **[DOM]**;
- o administrador da empresa editar o perfil: **[DEC]**, por ser permissão nova.

## 3. QA-01B: Números de atendimento

**Desenho:**
- Nova área **Números de atendimento**. Uma linha por número, com uma coluna por etapa, sem misturar cadastro, conexão, verificação, autorização e ativação.

| Campo | Origem | Categoria |
|---|---|---|
| ID controle | `phone_number_id` (imutável) | [BE] |
| Telefone | telefone de exibição. No laboratório, a ferramenta o gera; na operação real, vem da Meta | [DOM]; [M3] na operação real |
| Apelido do número (ex.: "Vendas Centro") | editável, com histórico, sem dado protegido; mesma proteção do apelido do cliente | [DOM] |
| Finalidade operacional | texto curto ou lista (vendas, suporte, unidade...) | [DOM] |
| Empresa proprietária | `tenant_id`, mostrado pelo nome fantasia | [BE] |
| Conexão | conta conectada com credencial vigente | [BE] |
| Verificação | no laboratório, simulada pela ferramenta; na operação real, **só pela evidência da Meta**, nunca por confirmação na tela | [DOM]; [M3] na operação real |
| Autorização operacional | quem, quando e motivo | [BE] |
| Ativação do envio | quem, quando e motivo | [BE] |
| Identificadores da Meta | WABA, business id. Visíveis só ao administrador (decisão 51) | [BE] |

**Regras preservadas, sem mudança:**
- envio desligado por padrão (34c);
- etapas separadas (34d);
- número inativo não vai à IA (36);
- desconexão revoga a autorização (37);
- reativação como marco (40, 44 a 47);
- login de operador antes de número real (38).

**A verificação não substitui nenhuma etapa.** A autorização e a ativação continuam exigindo a conexão. A verificação vira mais uma condição para autorizar, mas só quando houver evidência da Meta (M3). No laboratório, a ferramenta a simula.

**Quem faz o quê** (decisão D-QA-3):
- conectar, verificar, autorizar e ativar continuam sendo **do operador da plataforma** (decisão 34a). No laboratório, quem faz é a ferramenta, dentro da D-LAB-1;
- o administrador da empresa edita o apelido e a finalidade dos números dela e vê as situações.

**Embedded Signup:** a área terá o botão "Conectar número", inicialmente desativado com o aviso "disponível com a integração oficial (M3)". A interface do Embedded Signup é a F6 (plano técnico); nada é antecipado.

**Apelido do número nas outras telas** **[UI]**, depois do [DOM] acima:
- em Atendimentos, Supervisão e Conhecimento, a coluna "ID controle" passa a mostrar "Vendas Centro · lab-...";
- o apelido do número não vai à IA nem ao cliente.

## 4. QA-02A: os escopos "cliente no ID controle" e "atendimento"

### 4.1 Diferença efetiva hoje

| Aspecto | Cliente no ID controle | Atendimento (conversa) | Diferença? |
|---|---|---|---|
| Identidade | `escopo_ref` = cliente, `escopo_numero` = ID controle | `escopo_ref` = conversa | a conversa é **única** por empresa, cliente e número (`uq_conversa_contato_numero`, migração 0009) |
| Encerramento e reabertura | — | a conversa nunca é encerrada nem recriada. "Encerrar" existe só para a pendência de retomada; liberar e assumir mudam o estado, não a conversa | não |
| Várias sessões de atendimento | — | não existem: uma conversa por cliente e número, para sempre | não |
| Persistência | versões append-only | idem | não |
| Validade | as mesmas regras (só PUB pode ser indefinida; NEG e EXC exigem validade) | idem | não |
| Recuperação (motor) | `escopo_ref = cliente and escopo_numero = número da conversa` | `escopo_ref = conversa` | mesmo conjunto de conversas |
| Permissões (atendente) | vê e aponta se uma conversa daquele cliente naquele número está atribuída a ele | vê e aponta se a conversa está atribuída a ele | mesmo resultado, porque a conversa é única |
| Depois do "encerramento" | — | — | não há encerramento de conversa |

**Diferenças residuais (bordas):**
1. **Troca de escopo.**
   - A orientação interna nasce no escopo Atendimento (`ServicoSupervisao`).
   - Aprovar a orientação em "cliente no ID controle" conta como *troca* de escopo, e trocar o escopo de conhecimento vindo de cliente ou atendimento exige administrador.
   - Resultado: um supervisor não consegue aprovar uma orientação em "este cliente neste ID controle", embora a abrangência seja idêntica. Isso apareceu no e2e do QA-02: o supervisor só aprova em "esta conversa".
2. **Conversa sem número.**
   - Conversas anteriores à M1 têm `numero_empresa` nulo: aceitam o escopo Atendimento, mas não o escopo Cliente, que exige número.
   - Essas conversas nunca enviam (o gateway recusa), então o conhecimento nelas não tem efeito prático.
3. **Evolução futura.** Se um dia existirem várias sessões ou tíquetes por conversa, os dois escopos passam a divergir. Hoje isso não existe nem está planejado.

**Exemplo em que os dois produzem resultados diferentes:** não há, no uso atual. A única diferença observável é a de permissão da borda 1.

### 4.2 Proposta (decisão D-QA-4)

Unificar na experiência do usuário. O conhecimento permanente passa a ter três níveis:

1. **Global**: todos os clientes e números da empresa (`Empresa`, existente).
2. **Por ID controle**: todos os clientes de um número (escopo novo, decisão 59, planejado com o QA-03).
3. **Por cliente no ID controle**: um cliente naquele número (`Cliente` com número, existente).

**O que muda:**
- "Esta conversa" sai das opções da tela.
- A orientação interna passa a nascer como "cliente no ID controle", com a mesma abrangência de hoje. Isso resolve a borda 1 sem dar permissão nova a ninguém.

**O que não muda:**
- o valor `Atendimento` **continua no banco**. Nada é migrado nem apagado;
- a elegibilidade continua aceitando os itens existentes, que aparecem na tela como "cliente no ID controle (registrado como conversa)";
- a auditoria e as versões continuam como estão.

**Informação temporária de uma conversa:**
- não vira escopo; é contexto do atendimento (histórico) ou conhecimento TMP com validade curta, aprovado por humano;
- nada é promovido automaticamente (invariante 18).

**Não ampliação:**
- o escopo de cliente continua preso ao número (decisão 39);
- nenhum item passa a outro número ou empresa;
- testes de não ampliação acompanham a mudança.

## 5. Precedência do conhecimento

### 5.1 Hoje

Não há precedência:
- o motor recebe **todos** os itens elegíveis, de empresa, cliente e conversa, ordenados por assunto (`RepositorioNucleo.ListarFontesCandidatasAsync`);
- o validador aceita a resposta que cite qualquer fonte elegível do mesmo assunto declarado (`ValidadorEnvio`, passo 3).

**Risco concreto:**
- a empresa aprova "Prazo de entrega: 10 dias" (global), e o administrador aprova, para a cliente Maria no número de Vendas, "Prazo de entrega: 5 dias";
- hoje o motor recebe os dois, e qualquer um passa no validador;
- a Maria pode receber "10 dias", e outro cliente não recebe "5 dias", porque o isolamento funciona;
- o problema é a escolha errada, não vazamento.

### 5.2 Proposta (decisão D-QA-5)

Escolher, **por assunto normalizado**, só o nível mais específico que tenha item elegível para aquela conversa: cliente no ID controle, depois ID controle (quando existir), depois empresa.

**Como funciona:**
- os itens dos níveis mais gerais no mesmo assunto não vão ao motor;
- o validador passa a recusar uma fonte superada, com o novo motivo `FonteSuperada`, e a resposta bloqueada vai à supervisão, sem regenerar.

**Limites que não mudam:**
- o item específico só é considerado depois de passar em todas as regras atuais: aprovado, vigente, escopo, validade, classificação permitida pela política, NEG e EXC só de cliente com validade, CLI só se a política permitir;
- a política continua acima de tudo: "assunto exige humano" prevalece, os termos de compromisso, as proibições fundamentais (decisão 25) e os valores conferidos contra as fontes valem igual;
- **conhecimento específico nunca concede autoridade.** Ele não libera assunto, classificação nem compromisso que a política não libere: só substitui o conteúdo geral do mesmo assunto;
- item específico expirado ou revogado deixa de ser elegível, e o geral volta a valer automaticamente. Isso é o comportamento esperado; a tela avisa quando um geral está "coberto" por específicos.

**Limitação:**
- a precedência depende de o assunto estar escrito igual (normalizado);
- com assuntos diferentes ("prazo" e "prazo de entrega"), os dois itens continuam indo ao motor;
- a lista fechada de assuntos do QA-03 resolve isso. Até lá, a tela de aprovação avisa quando já existe item aprovado de outro nível com assunto parecido.

**Alternativas avaliadas:**
- entregar os dois, marcados com o nível, e deixar o modelo escolher: depende do modelo, por isso é rejeitada;
- em conflito, sempre transferir para um humano: é mais seguro, mas gera transferência desnecessária, contra a decisão 32.

## 6. Decisões materiais (consulta única; decididas em 2026-12-09 conforme as recomendações: decisões 60 a 63)

| Id | Decisão | Recomendação |
|---|---|---|
| D-QA-2 | Quem edita "Minha empresa" e quais campos são obrigatórios | o operador cria; o **administrador da empresa** completa e edita; obrigatórios só nome fantasia e fuso; os demais são complementares; logotipo PNG ou JPEG |
| D-QA-3 | Etapas do número e o painel do laboratório | as etapas continuam **só do operador** (no laboratório, a ferramenta, dentro da D-LAB-1); o administrador da empresa edita o apelido e a finalidade; o painel mostra as situações e, no laboratório, o comando exato da ferramenta. *Alternativa:* ampliar a D-LAB-1 para botões no painel do laboratório, que é delegação nova |
| D-QA-4 | Unificar "esta conversa" com "cliente no ID controle" na tela, sem migrar dados | sim |
| D-QA-5 | Precedência do mais específico, por assunto | sim, com `FonteSuperada` no validador |

## 7. Plano de execução (depois das decisões e da homologação do QA-01/QA-02)

Proposta de sequência, cada etapa com plano de marco próprio. Nenhuma toca o PR #16.

| Ordem | Marco (branch) | Conteúdo | Risco |
|---|---|---|---|
| 1 | `feat/qa-01a-empresa` | perfil da empresa, configuração inicial, nome no lugar do GUID, laboratório com empresa nova | alto (migração e permissão) |
| 2 | `feat/qa-01b-numeros` | telefone de exibição, apelido e finalidade do número, verificação simulada no laboratório, área Números, apelido nas telas | alto (números e envio) |
| 3 | `feat/qa-02a-escopos` | unificação na tela; orientação nasce como cliente no ID controle; precedência e `FonteSuperada` | alto (conhecimento e envio) |
| 4 | com o QA-03 | escopo por ID controle (decisão 59) e lista fechada de assuntos | alto |

**Dependências e reaproveitamento:**
- o apelido do número reaproveita o desenho de `apelidos_cliente` (append-only, autoria pelo banco, validação de dado protegido);
- a verificação entra como mais uma coluna e mais uma função `plataforma_*`, no mesmo padrão;
- a precedência reaproveita `ElegibilidadeConhecimento` e entra num passo novo depois dela, sem mudar os critérios atuais;
- a M3 herda a área Números pronta e só troca a fonte da verificação e do telefone de exibição.

**Laboratório:**
- todas as migrações só acrescentam colunas e tabelas;
- `preparar` as aplica sem recriar o banco; os dados atuais e o QA manual continuam.
