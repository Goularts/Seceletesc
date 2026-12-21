# Motor de IA real no laboratório (Ollama local)

O laboratório pode usar dois motores: o **simulado** (determinístico, para testes e falhas) e a **IA real local** (Ollama, decisão 67). A IA real roda só nesta máquina: programa e modelos em `.local\ia` (fora do Git), sem instalação no Windows, escutando só em `127.0.0.1`. Não usa API comercial nem serviço pago.

O motor só **propõe** a resposta. Quem decide é o backend: leitor estrito, validador por tipo de resposta, estado da conversa e autorização do número. Motor indisponível nunca troca de motor; a mensagem vai para a supervisão como falha técnica.

## 1. O que já está na pasta

| Item | Onde | Conferência |
|---|---|---|
| Ollama portátil v0.40.21 (Windows, amd64) | `.local\ia\ollama\ollama.exe` | SHA-256 do `ollama.exe` versionado em `ferramentas\laboratorio\condicoes.cjs` (`OLLAMA.sha256`); a ferramenta recusa outro binário |
| Modelos | `.local\ia\modelos` | digest de cada modelo versionado em `src\Seceletesc.MotorIA\ModelosAprovados.cs` e em `condicoes.cjs`; o servidor e a ferramenta recusam outro |

Modelos aprovados: `qwen3:8b` (padrão recomendado, ver `avaliacao-motor.md`) e `deepseek-r1:8b`.

### Reinstalar do zero (só se a pasta for apagada)

1. Baixe `ollama-windows-amd64.zip` da versão v0.40.21 em <https://github.com/ollama/ollama/releases> e confira o hash do zip contra o `sha256sum.txt` da mesma página.
2. Extraia em `.local\ia\ollama` (o `ollama.exe` fica em `.local\ia\ollama\ollama.exe`).
3. Baixe os modelos (CMD, dois terminais):

```cmd
rem terminal 1: servidor temporário, só em loopback, modelos na pasta do projeto
cd /d C:\dev\Seceletesc
set OLLAMA_MODELS=C:\dev\Seceletesc\.local\ia\modelos
set OLLAMA_HOST=127.0.0.1:11434
set OLLAMA_NO_CLOUD=1
.local\ia\ollama\ollama.exe serve
```

```cmd
rem terminal 2: download (cerca de 5,2 GB cada)
cd /d C:\dev\Seceletesc
set OLLAMA_HOST=127.0.0.1:11434
.local\ia\ollama\ollama.exe pull qwen3:8b
.local\ia\ollama\ollama.exe pull deepseek-r1:8b
```

Depois, encerre o terminal 1 (Ctrl+C). Se o digest mudar (o registro publicou outra versão com o mesmo nome), a ferramenta recusa o modelo: a troca exige atualizar os dois arquivos versionados num PR revisado.

## 2. Escolher o motor e iniciar

```cmd
cd /d C:\dev\Seceletesc
node ferramentas\laboratorio\laboratorio.cjs motor ollama:qwen3:8b
node ferramentas\laboratorio\laboratorio.cjs iniciar
```

O `iniciar`, com o motor Ollama:

1. confere o hash do `ollama.exe` e se a porta 11434 está livre (outro Ollama aberto = recusa);
2. sobe o Ollama com ambiente limpo: só em `127.0.0.1:11434`, `OLLAMA_NO_CLOUD=1`, um modelo carregado por vez, uma geração por vez, sem proxy nem origens herdadas;
3. confere o digest do modelo e o **aquece** (a primeira carga do `qwen3:8b` leva cerca de 75 s; depois, cerca de 1 s por resposta);
4. sobe o servidor do laboratório com `Motor:Provedor = ollama`.

Ctrl+C encerra o servidor e o Ollama que a ferramenta iniciou (só esse processo).

Para voltar ao simulado:

```cmd
node ferramentas\laboratorio\laboratorio.cjs motor laboratorio
```

Trocar de modelo: `motor ollama:deepseek-r1:8b` e `iniciar` de novo.

## 3. Disponibilidade e medições

- **Configurações** e **Simulador** mostram a situação do motor: disponível ou indisponível, com o motivo (Ollama parado, modelo ausente, modelo diferente do aprovado). O modelo aparece só para o administrador.
- **Configurações → Medições do motor**: chamadas, falhas técnicas por tipo, latência (média e p90) e tokens médios das últimas 24 h, só da própria empresa e das conversas que o usuário vê. Vêm da tabela `execucoes_motor`, que guarda só metadados (provedor, modelo, digest, versão da instrução, tokens, durações, resultado). Nunca o texto da conversa, o rascunho ou o raciocínio do modelo.
- Cada decisão registra o tipo de resposta declarado (social, informativa, esclarecimento, encaminhamento) e a intenção.

## 4. O que a IA pode responder (decisões 65 a 69)

| Tipo | Quando | Controle do backend |
|---|---|---|
| Social | a mensagem do cliente é só cumprimento, agradecimento ou despedida (não vale depois de um esclarecimento: "ok" ali é resposta) | o backend confere que a mensagem é só cordialidade; texto curto, sem nada sobre a empresa, sem número, data, link, promessa, concordância ("sim", "pode", "com certeza") nem apresentação com nome |
| Informativa | o conhecimento aprovado responde | fonte aprovada do assunto autônomo, citada pela referência curta (F1, F2...); números e termos de compromisso só os da fonte; os números da data informada pelo backend (hoje e amanhã) valem só em forma de data ("12/12", "12 de dezembro", "dia 12"), nunca soltos |
| Esclarecimento | o pedido está vago | só perguntas (até 2), com abertura opcional só "Entendi." ou saudação; nunca pede documento, dado financeiro, e-mail, endereço, CEP, telefone, senha ou saúde; no máximo 2 seguidos, depois encaminha |
| Encaminhamento | sem informação, assunto que exige humano, pedido do cliente | a IA não escreve nada: sai só o aviso aprovado na política |

Se o conhecimento aprovado não aparece nas respostas, a tela **Conhecimento** diz por quê ("A IA não vai usar este item: ..."): assunto fora dos autônomos, classificação não liberada, validade, conhecimento de cliente minimizado.

## 5. Diagnóstico

| Sintoma | Causa provável | O que fazer |
|---|---|---|
| `a porta 11434 já está em uso` | outro Ollama aberto (instalado no Windows ou de outro terminal) | feche-o (ícone do Ollama na bandeja ou o terminal) e rode `iniciar` de novo |
| `ollama.exe com hash diferente do versionado` | binário trocado ou corrompido | reinstale pela seção 1 |
| `modelo ... não está instalado` | pasta de modelos vazia | baixe pela seção 1 |
| `modelo ... instalado é diferente do aprovado` | o modelo foi baixado de novo e mudou | volte ao modelo aprovado ou atualize os digests num PR revisado |
| motor **indisponível** na tela, mensagens indo para a supervisão com `FalhaTecnicaMotor` | Ollama caiu, ficou sem memória de vídeo ou demorou mais de 90 s | veja o detalhe da decisão (`Indisponivel`, `TempoEsgotado`, `Sobrecarga`...) e reinicie o laboratório |
| resposta demorando na primeira mensagem | modelo descarregado (30 min sem uso) | a primeira resposta recarrega o modelo; se passar de 90 s, vira falha técnica |

Conferências rápidas (CMD, com o laboratório no ar):

```cmd
curl http://127.0.0.1:11434/api/version
curl http://127.0.0.1:11434/api/ps
```

## 6. Limites conhecidos

- Uma geração por vez: uma resposta lenta segura a fila da IA, com a ordem e a justiça entre empresas preservadas.
- Afirmação sem número reformulada fora da fonte (por exemplo, um convênio que não está na fonte, sem valor) não tem detecção determinística: a taxa é medida na avaliação, e a supervisão vê tudo na linha do tempo.
- Páginas abertas no navegador desta máquina conseguem chamar o Ollama local (ele aceita origens `localhost`). O Ollama não guarda dados das conversas, e o digest do modelo é conferido.
- Fuso horário da data informada à IA: `America/Sao_Paulo` para todas as empresas até o perfil da empresa (QA-01A).
- O motor real só existe no ambiente `Laboratorio`; a API comum continua com o motor indisponível.
