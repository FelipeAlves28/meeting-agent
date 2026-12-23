# Regras de Negócio — MeetingAgent

Documento **canônico** das regras de negócio do projeto. É a fonte da verdade funcional e **deve ser a base para o desenvolvimento de qualquer feature**: toda implementação, refatoração ou correção precisa respeitar e, quando necessário, atualizar este documento.

> Convenção: cada regra tem um identificador (`RFxx` funcional, `RNFxx` não funcional, `RGxx` regra derivada/complementar). Onde há divergência entre a regra e o código, a regra prevalece e o código deve ser ajustado (ou a regra revista de forma explícita).

---

## 1. Glossário e linguagem ubíqua

| Termo | Significado |
|-------|-------------|
| **Reunião** (`Meeting`) | Encontro de implantação entre um implantador e um cliente, com data/hora, tipo e (opcional) link. |
| **Cliente** (`Client`) | Contato externo da reunião. Possui nome, empresa, e-mail e/ou telefone. Deve ter **ao menos e-mail ou telefone**. |
| **Implantador** (`Implanter`) | Usuário responsável por conduzir a reunião. Recebe notificações e enxerga apenas as próprias reuniões. |
| **Administrador** (`Administrator`) | Usuário com acesso à gestão do sistema e de usuários. Enxerga todas as reuniões. |
| **Conversa** (`Conversation`) | Histórico de mensagens (entrada/saída) de uma reunião, com o canal utilizado. |
| **Intenção** (`IntentType`) | Classificação da resposta do cliente. |
| **Canal** (`MessageChannel`) | Meio de entrega: WhatsApp ou E-mail. |
| **Notificação** (`Notification`) | Aviso ao implantador quando uma reunião exige atenção humana. |
| **Risco de no-show** | Estimativa heurística de falta do cliente (Baixo/Médio/Alto). |
| **Contexto da reunião** | Conjunto estruturado de informações da reunião extraídas do Google Calendar e do sistema (cliente, empresa, representante, implantador, data/hora, link, objetivo, observações). Ver seção 2A. |
| **Contexto conversacional** | Histórico da interação: mensagens anteriores, intenções identificadas, confirmações, reagendamentos e dúvidas. Ver seção 4. |
| **Horário local da operação** | Data/hora de referência do negócio, equivalente a `DateTime.Now` no fuso configurado. Toda regra de negócio usa este horário; UTC nunca é usado diretamente como referência. Ver seção 2C (RF40). |
| **Disponibilidade** | Situação de um horário na agenda do implantador: **livre** (sem conflito, dentro do horário comercial) ou **ocupado**. É consultada no Google Calendar antes de confirmar um reagendamento (RF42/RF50). |
| **Áudio** (`InboundAudio`) | Mensagem de voz recebida do cliente pelo WhatsApp. É transcrita para texto antes de entrar no fluxo do agente. Ver seção 4A. |
| **Transcrição** (`SpeechToText`) | Texto resultante da conversão de um áudio pelo serviço de STT (Speech-to-Text). É a representação que o agente processa; o canal de entrada não altera o comportamento do agente. Ver seção 4A e RF51–RF60. |
| **Dia útil** | Dia de **segunda a sexta-feira**. Sábado e domingo não são dias úteis. (Feriados poderão ser considerados quando existir configuração de calendário — RF74.) Ver seção 2D (RF67). |
| **Horário comercial** (expediente) | Janela diária de atendimento da operação: **09:00 às 18:00** no horário local (`BusinessHourStart`/`BusinessHourEnd`). Fora dessa janela não há atendimento. Ver seção 2D (RF67). |
| **Próximo dia útil** | Primeiro dia útil **após** uma data de referência, saltando sábados e domingos. Ex.: o próximo dia útil de uma **sexta-feira** é a **segunda-feira** seguinte. Base do cálculo da rotina de confirmação (RF72/RF74). Ver seção 2D. |

### Papéis (perfis)
- **Administrador**
- **Implantador**

### Status da reunião (`MeetingStatus`)
`Scheduled` (Agendada) → `ConfirmationSent` (Confirmação enviada) → `Confirmed` (Confirmada) · `RescheduleRequested` (Reagendamento solicitado) · `Rescheduled` (Reagendada) · `AwaitingHuman` (Aguardando implantador) · `NoResponse` (Sem resposta) · `Cancelled` (Cancelada).

> **Classificação de negócio do status (RF61).** Para o usuário, o status é apresentado como o **resultado efetivo da operação** (RF66), com indicador visual. Os estados técnicos do domínio são agrupados nas categorias de negócio a seguir. **Não** existe um status "Erro": falhas técnicas são registradas no histórico/log (evento/alerta) **sem** alterar o `MeetingStatus` (ver RF65/RF66 e seção 3.3).
>
> | Categoria (RF61) | Cor | `MeetingStatus` correspondentes | Significado |
> |------------------|-----|---------------------------------|-------------|
> | **Agendada** | 🟡 | `Scheduled`, `ConfirmationSent` | Reunião cadastrada, aguardando confirmação ou processamento |
> | **Confirmada** | 🟢 | `Confirmed` | Cliente confirmou **e** a confirmação foi registrada com sucesso |
> | **Reagendamento solicitado** | 🟠 | `RescheduleRequested` | Cliente solicitou alteração de data/horário (aguardando definição) |
> | **Reagendada** | 🟠 | `Rescheduled` | Novo horário gravado com sucesso no Google Calendar |
> | **Cancelada** | 🔴 | `Cancelled` | Cliente cancelou e não reagendou |
> | **Aguardando implantador** / **Sem resposta** | 🟡 | `AwaitingHuman`, `NoResponse` | Estados operacionais que exigem acompanhamento humano |

### Intenções (`IntentType`)
`Greeting`, `Confirm`, `Reschedule`, `Cancel`, `Question`, `DelayNotice`, `NotUnderstood`.

---

## 2. Agenda e sincronização

- **RF01 — Sincronização da agenda (D-1).** O sistema sincroniza as reuniões do **dia seguinte** a partir da agenda de **cada implantador cadastrado** (nunca de todos os usuários do domínio). A agenda lida é a do e-mail do próprio implantador.
- **RG01.1 — Origem do cliente.** Em cada evento, o **cliente** é o primeiro participante cujo e-mail **não é** o do implantador, não é o organizador e não é a lista interna `all@...` (RG-CLI.6); na ausência, usa-se o organizador, desde que também não seja o implantador nem a lista interna. O evento só é ignorado quando **não há e-mail identificável nem telefone extraível da descrição** (o cliente precisa ter ao menos e-mail ou telefone — ver seção 2B).
- **RG01.2 — Idempotência.** A sincronização é idempotente por `ExternalCalendarEventId` + implantador (cria se novo, atualiza se existente).
- **RG01.3 — Link da reunião.** O link é extraído do evento (Google Meet/conferência) quando disponível.

## 2A. Contexto da reunião (extração do Calendar)

O agente trabalha com **dois contextos** independentes e complementares:

1. **Contexto da reunião** — dados do Google Calendar e do sistema: descrição do evento, participantes, data/hora, implantador, cliente, link e informações adicionais.
2. **Contexto conversacional** — mensagens anteriores, intenções identificadas, confirmações, reagendamentos e dúvidas (ver seção 4).

Toda geração de mensagem e toda resposta a perguntas sobre a reunião devem consultar **ambos** os contextos.

- **RF27 — Leitura e extração de informações do evento.** O agente interpreta a **descrição** do evento do Google Calendar, além dos demais campos do evento. A IA identifica e estrutura, **quando disponíveis**: nome do cliente; nome da empresa; nome do representante do cliente; nome do implantador; telefone/WhatsApp do cliente; data da reunião; horário de início; horário de término; link da reunião; tipo/objetivo da reunião; observações; e informações adicionais relevantes para o atendimento.
- **RF38 — Extração estruturada do contexto.** As informações extraídas da descrição são transformadas em um **contexto estruturado** para uso pelo agente. O sistema deve funcionar tanto com descrições **estruturadas** (ex.: `Cliente:`, `Empresa:`/`Razão Social:`/`Nome Jurídico:`, `Responsável:`, `Implantador:`, `Objetivo:`, `Link:`, `Telefone:`/`WhatsApp:`, `Observação:`) quanto com descrições em **texto livre** (ex.: "Reunião com a XPTO amanhã. O Carlos será o responsável pela implantação. Precisamos falar sobre o módulo financeiro."). Estrutura de referência (apenas técnica):

  ```json
  {
    "cliente":     { "nome": "João Silva", "empresa": "Empresa XPTO" },
    "representante": "João Silva",
    "implantador": { "nome": "Carlos Souza" },
    "reuniao":     { "data": "2026-08-15", "inicio": "14:00", "fim": "15:00",
                     "link": "https://meet.google.com/abc-defg",
                     "objetivo": "Treinamento do módulo financeiro" },
    "observacoes": ["Participação do time financeiro"]
  }
  ```

- **RF37 — Atualização das informações da reunião.** Antes de **gerar uma mensagem** ou **responder perguntas** sobre a reunião, o agente utiliza os dados **mais recentes** disponíveis no Google Calendar. Quando o implantador altera data, horário, descrição, link, participantes ou informações do cliente, a próxima interação usa os valores atualizados.
- **RG-CTX.1 — Não inventar na extração.** Informação ausente permanece **vazia**: a IA **nunca** preenche campos que não existam na descrição ou nos demais campos do evento (ver RF29 e RF39).
- **RG-CTX.2 — Persistência do contexto.** O contexto estruturado extraído fica associado à reunião e é atualizado a cada sincronização (RF01) e a cada releitura pontual (RG-CTX.3), servindo de fonte para a geração de mensagens (RF03) e para as respostas na conversa (RF28/RF29).
- **RG-CTX.3 — Releitura pontual (RF37).** No **envio manual** (RF33/RF34), antes de gerar a mensagem o agente **relê o evento específico** da agenda (por `ExternalCalendarEventId`) e atualiza a reunião. Se a reunião não tem evento vinculado, o evento não existe mais ou o Calendar está indisponível, mantém-se o estado atual sem interromper o envio (RNF07).

## 2B. Dados de contato do cliente (nome, empresa, e-mail, telefone)

Os dados de contato do cliente são preenchidos a partir dos **participantes do evento** e da **extração da descrição** (RF27/RF38) e exibidos no painel do cliente na tela de detalhes.

- **RG-CLI.1 — Preenchimento do cliente.** Na sincronização (RF01) e no envio manual (RF37), o cliente é preenchido com: **Nome** (nome do participante do Calendar; na ausência, o representante/responsável, o nome do cliente ou a empresa extraídos da descrição; persistindo a ausência, o rótulo padrão **`Cliente Implantação`** — RG-CLI.6); **Empresa** (nome extraído da descrição — RG-CLI.3); **E-mail** (participante ou organizador, exceto os endereços internos descartados por RG-CLI.6); e **Telefone** (extraído da descrição — RG-CLI.4).
- **RG-CLI.2 — Atualização no re-sync (merge).** Ao re-sincronizar um evento existente, os dados do cliente são atualizados apenas quando há **valor novo**; um campo já preenchido **não** é apagado por uma extração vazia (protege contra falha transitória de extração — RNF07).
- **RG-CLI.3 — Identificação da empresa.** A empresa é reconhecida: por rótulo com dois-pontos (`Cliente:`, `Empresa:`, `Razão Social:`, `Nome Jurídico:`); pelos mesmos rótulos **sem** dois-pontos (ex.: `Empresa J.A REFORMAS E REVESTIMENTOS LTDA`); ou, sem rótulo, por uma linha terminada em **sufixo jurídico** (`LTDA`, `EIRELI`, `EPP`, `MEI`). A palavra do rótulo é removida do valor. A regra é **conservadora**: texto livre comum não gera empresa (RG-CTX.1).
- **RG-CLI.4 — Telefone: extração e normalização.** O telefone é extraído por rótulo (`Telefone:`, `Fone:`, `Tel:`, `Celular:`, `Cel:`, `WhatsApp:`, `Zap:`, `Wpp:`) e **normalizado para dígitos com DDI 55**: números com DDD e 10–11 dígitos recebem o prefixo `55`; números que já possuem o DDI são preservados; entradas fora desse padrão mantêm apenas os dígitos, sem inferir código. Esse número é o destino do WhatsApp (RF02/RF03.1).
- **RG-CLI.5 — Exibição do telefone.** Na tela de detalhes, o telefone é exibido no padrão **`+55 (DD) NNNNN-NNNN`** (celular) ou **`+55 (DD) NNNN-NNNN`** (fixo). Números fora do padrão brasileiro reconhecido são exibidos como estão.
- **RG-CLI.6 — Evento sem convidado real (lista interna "ALL").** Quando a reunião é criada sem convidados, o Google Calendar exibe apenas quem registrou o evento: a **lista de distribuição interna** (parte local `all`, ex.: `all@dominio`, nome exibido `ALL`) ou o **próprio implantador**. Nenhum dos dois é o contato do cliente: esses endereços são **descartados** como e-mail (nunca se usa nem se inventa um `all@...`). O nome do cliente vem da descrição (RG-CLI.1) e, na ausência, usa-se o rótulo **`Cliente Implantação`**. Sem e-mail nem telefone, a reunião continua sendo **ignorada** (RG01.1 / seção 2B — o cliente precisa ter ao menos e-mail ou telefone).

## 2C. Referência de horário (horário local da operação)

- **RF40 — Uso do horário local.** Todas as operações relacionadas a reuniões usam o **horário local configurado** para a operação como referência, equivalente ao comportamento de `DateTime.Now` no fuso configurado. O sistema **não** usa UTC diretamente como referência para regras de negócio. O horário local é usado para: identificar reuniões do **dia seguinte** (RF01); determinar o **horário comercial** (RF07); **disparar mensagens** (RF02/RF03/RG03.1); calcular o **lembrete de 30 minutos** (RF14); **validar disponibilidade** (RF42); **processar reagendamentos** (RF41–RF47); **calcular limites de tempo** (RF11); e **apresentar data e horário** ao cliente.
- **RG-TZ.1 — Armazenar em UTC, decidir em local.** Timestamps podem continuar sendo **armazenados em UTC** por motivos técnicos (campos `...Utc`). Antes de qualquer decisão de negócio ou exibição, o valor é **convertido para o fuso local** da operação. Exemplo: `17:00` UTC = `14:00` local → para as regras do agente, o horário considerado é **14:00**.
- **RG-TZ.2 — Fuso configurável (RNF09).** O fuso é um parâmetro (`TimeZoneId`, padrão `America/Sao_Paulo`). O relógio do sistema (`IClock`) expõe o **horário local** além do UTC, e todo cálculo de negócio passa a usar o horário local.
- **RG-TZ.3 — Exibição correta ao cliente.** O cliente **nunca** recebe um horário convertido incorretamente para UTC. Datas e horários nas mensagens e nas telas usam o horário local da operação.

## 2D. Dias úteis e horário de atendimento (RF67)

> **Regra central (PRD).** O sistema considera exclusivamente reuniões de **segunda a sexta-feira, das 09:00 às 18:00**, no **horário local da operação** (RF40/RNF21). Sábados, domingos e horários fora desse intervalo são **indisponíveis** para agendamento e reagendamento. Quando uma reunião ocorrer na **segunda-feira**, a confirmação é processada na **sexta-feira anterior**, evitando o envio no domingo. A rotina trabalha com o conceito de **próximo dia útil** (não com "D-1" fixo): assim, sexta-feira → segunda-feira funciona sem regra isolada para o domingo.

- **RF67 — Dias e horário de atendimento.** O período válido para reuniões e reagendamentos é o **horário comercial** da Obra Prima: **segunda a sexta-feira, das 09:00 às 18:00** (horário local — RF40). **Sábado e domingo são indisponíveis.** O sistema **não** permite criar nem reagendar reuniões para sábados, domingos ou horários fora do expediente. Antes de consultar a agenda, valida-se o horário comercial; só quando o horário é válido a disponibilidade é consultada no Google Calendar (RF42):

  ```txt
  Solicitação de horário
          │
          ▼
   Está em horário comercial (dia útil + 09h–18h)?
        │                 │
       SIM               NÃO
        │                 │
        ▼                 ▼
  Consulta agenda    Horário inválido
  (Google Calendar)  → informa o cliente (RF68/RF71/RF76)
  ```

- **RG-EXP.1 — Definição de horário comercial válido.** Um horário é válido quando: (1) a data é **dia útil** (segunda a sexta); (2) o **início** é **≥ 09:00**; e (3) a **duração completa** da reunião termina **≤ 18:00** (RF70). Qualquer condição falsa torna o horário inválido — o sistema não confirma e não grava no Calendar.
- **RG-EXP.2 — Cálculo do próximo dia útil.** O "próximo dia útil" de uma data é o primeiro dia entre segunda e sexta **após** ela, saltando sábado e domingo (sexta → segunda). É a base da rotina de confirmação (RF72/RF74) e substitui o antigo "D-1" fixo.
- **RG-EXP.3 — Parâmetros e feriados.** A janela é configurável (`BusinessHourStart`/`BusinessHourEnd`, padrão 9/18 — RNF09). O cálculo de dias úteis deverá considerar **feriados** caso, futuramente, exista uma configuração de calendário de feriados (RF74) — sem implementação especulativa até que a configuração exista (YAGNI).

## 3. Confirmação e comunicação

- **RF02 — Envio pelo canal do cliente.** A comunicação é entregue pelo canal correspondente ao destinatário.
- **RF03 — Geração da mensagem de confirmação por IA.** A mensagem de confirmação é gerada por IA, de forma cordial e profissional, a partir do **contexto da reunião** (RF27/RF38), sem inventar informações além das fornecidas.
- **RF03.1 — Inferência do destinatário/canal.** Regra de escolha de canal: **se o cliente tem telefone → WhatsApp; caso contrário → e-mail**.
- **RF14 — Lembrete pré-reunião.** Enviar um lembrete às reuniões **confirmadas** que começam dentro da janela de antecedência (padrão **30 minutos**). O lembrete não é reenviado (`ReminderSent`).
- **RG03.1 — Janela de confirmação (próximo dia útil).** A rotina de confirmação atua sobre reuniões **agendadas** para o **próximo dia útil** (RF72/RG-EXP.2), respeitando o horário comercial. Em dias úteis de terça a sexta, o próximo dia útil é o dia seguinte; na **sexta-feira**, é a **segunda-feira** seguinte (RF73). A rotina **não** usa "data da reunião − 1 dia" fixo.
- **RG03.2 — Registro.** Toda mensagem enviada/recebida é registrada no histórico da conversa, com a ação tomada e o resultado da entrega.
- **RG03.3 — Sem marcadores de preenchimento.** A mensagem entregue ao cliente **nunca** contém marcadores como `[Seu Nome]` ou `[Nome da Empresa]`. Quando falta a informação (ex.: dados do remetente para a assinatura), o trecho é **omitido**; a assinatura usa apenas o nome do implantador, quando disponível. Marcadores porventura gerados pela IA são removidos antes do envio, preservando links e URLs legítimos (RF03/RG-CTX.1).

### 3.4 Rotina automática de confirmação (próximo dia útil) — RF72, RF73, RF74, RF75

A rotina automática de confirmação busca as reuniões do **próximo dia útil** (não "data − 1 dia"), respeitando o horário comercial.

- **RF72 — Rotina baseada no próximo dia útil.** A rotina busca as reuniões que ocorrerão no **próximo dia útil** a partir do dia atual (RG-EXP.2), e não simplesmente no dia seguinte de calendário. Assim, sexta-feira aponta para segunda-feira, e o domingo nunca é usado como gatilho.
- **RF73 — Regra especial de segunda-feira.** Para reuniões de **segunda-feira**, a confirmação é enviada na **sexta-feira anterior**, durante o horário comercial. O sistema **não** aguarda o domingo para executar a rotina. Exemplo: reunião **segunda 10/08 às 14:00** → confirmação enviada **sexta 07/08**, em horário comercial.
- **RF74 — Cálculo do dia de envio.** O dia de envio da confirmação é o dia útil imediatamente anterior ao dia da reunião:

  | Dia da reunião | Dia de envio da confirmação |
  |----------------|-----------------------------|
  | Segunda-feira | Sexta-feira anterior |
  | Terça-feira | Segunda-feira |
  | Quarta-feira | Terça-feira |
  | Quinta-feira | Quarta-feira |
  | Sexta-feira | Quinta-feira |
  | Sábado | Não permitido |
  | Domingo | Não permitido |

  Reuniões em sábado/domingo não existem (RF67), portanto não geram confirmação. A regra deverá considerar **feriados** caso exista futuramente uma configuração de calendário (RG-EXP.3).
- **RF75 — Busca antecipada das reuniões de segunda-feira.** Na **sexta-feira**, a rotina realiza a busca das reuniões previstas para a **segunda-feira seguinte**: identifica que é sexta-feira; consulta o Google Calendar da segunda; valida o horário comercial (RF67); extrai as informações da descrição (RF27/RF38); identifica cliente e canal (RF03.1); gera a mensagem (RF03); envia a confirmação (RF02); e registra o envio (RG03.2). A **sincronização da agenda** (RF01) usa a mesma janela de **próximo dia útil**, de modo que as reuniões de segunda já estejam disponíveis na sexta.
- **RG-CONF.1 — Fluxo geral da rotina.**

  ```txt
  Rotina automática
        │
        ▼
  Identifica o dia atual (horário local — RNF21)
        │
        ▼
  É sexta-feira? ── SIM → busca reuniões de segunda-feira
        │                          │
        └── NÃO → busca reuniões do próximo dia útil
                                   │
                                   ▼
                    Valida horário comercial (RF67)
              dia útil? 09h–18h? ── NÃO → ignora (inválido)
                                   │ SIM
                                   ▼
                 Busca informações no Google Calendar (RF27/RF38)
                                   │
                                   ▼
                        IA gera a mensagem (RF03)
                                   │
                                   ▼
                        WhatsApp / E-mail (RF02/RF03.1)
  ```

- **RG-CONF.2 — Sem execução em fim de semana.** A rotina **não** despacha confirmações no sábado nem no domingo: as reuniões de segunda já foram tratadas na sexta (RF73) e não há dia útil-alvo nesses dias. Isso evita envio duplicado e notificação em horário indevido (RNF21).

### 3.3 Status da reunião e confirmação efetiva (RF61, RF64, RF65, RF66)

O status apresentado ao usuário representa o **resultado efetivo** da operação no sistema, nunca apenas a intenção detectada pela IA.

- **RF61 — Controle do status da reunião.** O sistema controla o status conforme o estado real do fluxo, com o indicador visual da categoria de negócio (ver tabela em "Status da reunião" no glossário): 🟡 **Agendada**, 🟢 **Confirmada**, 🟠 **Reagendamento solicitado** / **Reagendada**, 🔴 **Cancelada**. **Regra central:** o status **Confirmada** só é atribuído quando a operação necessária for concluída com **sucesso**. A identificação da intenção do cliente pela IA, por si só, **não** altera o status para Confirmada.
- **RF64 — Confirmação somente após sucesso da operação.** Quando o cliente confirma, o sistema **executa a operação de confirmação** (marcar a presença como aceita no evento do Google Calendar — RSVP `accepted`) e **valida o sucesso** antes de mudar o status. Fluxo: `cliente confirma → IA identifica "Confirmar" → sistema executa a operação → Google Calendar → sucesso ⇒ Confirmada 🟢 / erro ⇒ mantém Agendada 🟡`.
- **RF65 — Erro ao registrar a confirmação.** Se a operação de confirmação no Google Calendar falhar, o sistema: **não** altera o status para Confirmada; **mantém** a reunião como Agendada (🟡); **registra o erro** nos logs; **registra a tentativa** no histórico da conversa; **permite nova tentativa** (o cliente pode confirmar novamente); e **notifica** o administrador/implantador conforme o fluxo de notificações (RG-NOTIF). Exemplo: cliente envia *"Confirmado!"*, o Calendar retorna erro → a reunião **permanece 🟡 Agendada** (nunca 🟢 Confirmada).
- **RF66 — Consistência entre status e operação.** Intenção da IA **≠** status final. A intenção representa **o que o cliente solicitou**; o status representa **o que efetivamente aconteceu**. Exemplos: *"Confirmo a reunião."* → intenção `Confirm`, mas Calendar com erro → status **Agendada**; *"Quero cancelar."* → intenção `Cancel`, cancelamento processado → status **Cancelada** 🔴.
- **RG-STATUS.1 — Sem status "Erro".** Não existe um `MeetingStatus` de erro. Uma falha técnica durante a confirmação **não** deve substituir "Agendada" por "Erro": a reunião continua existindo no Google Calendar e **não** foi efetivamente confirmada, então **Agendada** é o estado correto. O erro é registrado como **evento/alerta no histórico e nos logs** (RF65), preservando a consistência (RF66).
- **RG-STATUS.2 — Reconciliação com RNF07 (fallback offline).** A operação de confirmação segue o fallback determinístico (RNF07): **com** Google Calendar configurado, a confirmação exige sucesso na escrita (RSVP); **erro** de chamada mantém Agendada (RF65). **Sem** Calendar configurado (modo offline padrão), a operação é tratada como **sucesso determinístico** e a reunião é confirmada normalmente — a indisponibilidade de credenciais nunca interrompe o fluxo. O sistema **nunca** marca Confirmada quando uma operação de Calendar configurada falhou.
- **RG-STATUS.3 — Lembrete após confirmação.** Após a reunião passar a Confirmada (RF06/RF64), ela se torna elegível ao lembrete de 30 minutos (RF14), disparado pela varredura do scheduler. O lembrete não é reenviado (`ReminderSent`).

### 3.1 Envio manual da confirmação (Administrador)

- **RF33 — Envio manual pelo administrador.** Um usuário com perfil **Administrador** pode enviar manualmente a **confirmação** e o **lembrete** de uma reunião, sem aguardar a rotina automática (Scheduler). As ações ficam disponíveis na **tela de detalhes da reunião**.
- **RF34 — Envio imediato.** Ao acionar "Enviar confirmação agora" (ou "Enviar lembrete agora"), o sistema, na mesma operação: busca os dados atualizados da reunião (RF37); lê a descrição do evento e extrai o contexto (RF27/RF38); identifica o destinatário e o canal (RF03.1); gera a mensagem por IA (RF03); envia imediatamente por WhatsApp ou e-mail conforme disponibilidade; e registra o envio no histórico (RF36). O administrador **não** precisa aguardar o próximo ciclo do Scheduler.
- **RF35 — Controle de envio manual.** O sistema controla o estado de cada envio manual (confirmação e lembrete): `Aguardando` → `Enviando…` → `Sucesso` (`Enviado`) ou `Erro` (`Falha no envio`). Após o sucesso, a ação passa a ser **"Reenviar confirmação"** / **"Reenviar lembrete"**. Caso a mensagem já tenha sido enviada automaticamente, o administrador consegue visualizar essa informação.
- **RF36 — Histórico de envios.** Na tela de detalhes é possível visualizar o histórico das mensagens relacionadas à confirmação, diferenciando: **envio automático**; **envio manual** (pelo administrador); **resposta do cliente**; **lembrete**; e **reagendamento**.

### 3.2 Estilo de comunicação (RF48, RF49)

- **RF48 — Comunicação natural e objetiva.** O agente se comunica de forma **respeitosa, natural, amigável, objetiva, direta e contextualizada**. Evita: textos excessivamente longos; explicações desnecessárias; repetições; frases genéricas; excesso de emojis; "encher linguiça"; e informações não relacionadas à pergunta ou ação solicitada. Exemplo esperado: *"Esse horário não está disponível. Tenho amanhã às 17h. Pode ser?"* (em vez de um parágrafo longo de cortesia).
- **RF49 — Respostas contextuais e concisas.** O agente responde **apenas o necessário** para atender à solicitação. Exemplos: *"Qual horário mesmo?" → "Amanhã, às 14h."*; *"Quem vai fazer a implantação?" → "O Carlos Souza."*; *"Oi" → "Oi! Tudo bem? 😊"*.
- **RG-COM.1 — Uma resposta, uma intenção.** Cada resposta atende à mensagem atual sem reabrir fluxos encerrados. Quando a ação exige uma consulta que leva tempo (ex.: disponibilidade), o agente sinaliza brevemente (*"Vou verificar a disponibilidade."*) e informa o resultado em seguida, sem confirmar antes da validação (RF47/RF50).
- **RG-COM.2 — Aplicação transversal.** RF48/RF49 valem para toda resposta ao cliente (RF06, RF28–RF32, seção 5). Os templates determinísticos (RNF07) e os prompts de IA seguem este estilo.

## 4. Fluxo de conversa (resposta do cliente)

- **RF05 — Classificação de intenção.** A resposta do cliente é classificada em uma das intenções. O resultado inclui um **grau de confiança**.
- **RF06 — Resposta conforme a intenção.** O agente responde ao cliente de acordo com a intenção detectada:
  - `Greeting` → responde à saudação de forma natural, **sem** reiniciar o fluxo (ver RF30–RF32).
  - `Confirm` → executa a **operação de confirmação** e só altera o status para **Confirmada após o sucesso** (ver fluxo abaixo e RF64/RF65).
  - `Cancel` → cancela a reunião e **notifica o implantador** (ver seção 4.3 — RF62/RF63).
  - `Reschedule` → inicia o fluxo de reagendamento (ver seção 5).
  - `Question` → responde a dúvida consultando o **contexto da reunião** (ver RF28/RF29).
  - `DelayNotice` → registra o aviso de atraso e tranquiliza o cliente.
  - `NotUnderstood` → pede reformulação da mensagem.
- **RF06 (fluxo de confirmação).** Quando o cliente confirma, o sistema, **nesta ordem**: (1) identifica a intenção de confirmação (RF05); (2) executa a operação necessária (RF64); (3) **valida** se a operação foi concluída com sucesso; (4) **somente após o sucesso**, altera o status para **Confirmada** (🟢); (5) registra a confirmação no histórico (RG06.1); (6) torna a reunião elegível ao lembrete de 30 minutos (RF14/RG-STATUS.3); (7) envia a resposta de confirmação ao cliente. **Em caso de erro:** não altera o status, mantém **Agendada** (🟡), registra o erro, permite nova tentativa e notifica (RF65). O cliente **nunca** recebe uma confirmação falsa (RF66).
- **RG06.1 — Memória e auditoria.** Cada interação registra a mensagem recebida (com intenção e confiança), a resposta enviada e uma entrada de **auditoria** correspondente à decisão.
- **RG06.2 — Reunião cancelada.** Uma reunião cancelada não sofre novas ações de negócio; o agente apenas informa que está cancelada.

### 4.1 Contexto da reunião durante a conversa

- **RF28 — Contexto da reunião durante a conversa.** O agente usa as informações extraídas do Google Calendar (RF27/RF38) para responder perguntas sobre a reunião — por exemplo: data, horário, implantador responsável, objetivo e link. As respostas são naturais e contextualizadas (ex.: "Nossa reunião está agendada para 15 de agosto, às 14h.").
- **RF29 — Respostas baseadas em dados reais.** Ao responder perguntas sobre a reunião, o agente **prioriza** as informações vindas do evento do Google Calendar e do contexto armazenado no sistema. **Não** cria nem assume informações indisponíveis. Quando não encontra o dado solicitado, informa de maneira natural, por exemplo: *"Não encontrei essa informação nos dados da reunião. Posso te ajudar com a data, horário ou link da reunião?"*
- **RF39 — Tratamento de informação ausente.** O agente diferencia **informação existente** (pode responder) de **informação inexistente** (não deve inventar). Quando o dado não existe no contexto, responde de forma natural reconhecendo a ausência (ex.: *"Não tenho o telefone do Carlos disponível nos dados dessa reunião."*). A IA **nunca** inventa informações para completar uma resposta.

### 4.2 Cumprimentos (saudações)

- **RF30 — Reconhecimento de cumprimentos.** O agente reconhece diferentes formas de saudação usadas naturalmente pelos clientes (ex.: "Oi", "Olá", "Oie", "Oiee", "Oiii", "Bom dia", "Boa tarde", "Boa noite", "Tudo bem?", "Opa", "E aí", "Olá, tudo bem?", "Oi, tudo bom?") como a intenção `Greeting`, **não** como solicitação desconhecida (`NotUnderstood`).
- **RF31 — Resposta natural a cumprimentos.** Ao receber uma saudação, o agente responde de maneira **amigável e contextualizada**, sem reiniciar desnecessariamente o fluxo. Evita respostas robóticas como *"Não entendi sua solicitação."* para mensagens que sejam claramente cumprimentos.
- **RF32 — Manutenção do contexto após cumprimento.** O reconhecimento de uma saudação **não** reinicia o contexto da conversa. Mensagens subsequentes (ex.: "Qual o horário da reunião mesmo?") são compreendidas como parte da **mesma conversa** e respondidas com base no contexto da reunião (RF28).
- **RG-SAUD.1 — Saudação não altera o estado.** A intenção `Greeting` é apenas informativa: **não** muda o `MeetingStatus` nem dispara ação de negócio; preserva o contexto conversacional (RF32).

### 4.3 Cancelamento sem reagendamento (RF62, RF63)

- **RF62 — Cancelamento sem reagendamento.** Quando o cliente informa que deseja cancelar e **não** deseja reagendar, o sistema: identifica a intenção como cancelamento (RF05); confirma o cancelamento com o cliente, quando necessário; atualiza o status para **Cancelada** (🔴); registra o cancelamento no histórico (RG06.1); **notifica o implantador** responsável (RG-NOTIF, `ClientCancelled`); e informa ao implantador que deverá **entrar em contato diretamente** com o cliente. Exemplo: cliente *"Não vou conseguir participar e prefiro cancelar."* → agente *"Tudo bem. Reunião cancelada."* → status **🔴 Cancelada** → notificação: *"O cliente cancelou a reunião e não solicitou reagendamento. É necessário entrar em contato diretamente com o cliente."*
- **RF63 — Cancelamento não gera novo horário.** Quando o cliente cancela e **não** demonstra interesse em reagendar, o agente **não** apresenta automaticamente os três horários disponíveis (seção 5.1). O fluxo é **encerrado** após o cancelamento. Só há proposta de horários quando o cliente demonstra intenção de reagendar (`Reschedule` — seção 5).
- **RG-CANCEL.1 — Prioridade e encerramento.** O cancelamento (`Cancel`) prevalece em qualquer estado (exceto sobre uma reunião já `Cancelled`, que apenas informa — RG06.2) e **encerra** o fluxo: nenhuma sugestão de reagendamento é apresentada (RF63). A distinção entre "cancelar" e "reagendar" vem da classificação de intenção (RF05): `Cancel` encerra; `Reschedule` inicia a seção 5.

## 4A. Entrada por áudio (WhatsApp)

O cliente pode interagir por **mensagens de voz**, além de texto. O áudio é convertido em texto por um serviço de transcrição (STT) e, a partir daí, segue **exatamente o mesmo fluxo** das mensagens de texto.

> **Regra central do canal (RG-CANAL).** O canal de entrada **não** altera o comportamento do agente. Mensagens de texto e áudio são convertidas para uma representação compreensível pelo agente (texto) e processadas com o **mesmo contexto conversacional** (seção 4) e as **mesmas regras de negócio**. O agente compreende Português do Brasil em linguagem natural, incluindo sotaques, gírias e expressões informais. Quando não há confiança suficiente para compreender a mensagem, o agente **solicita que o cliente repita ou reenvie**, **sem** realizar suposições.

- **RF51 — Recebimento e processamento de áudio.** Ao receber um áudio, o sistema: recebe o arquivo enviado pelo cliente; encaminha para o serviço de transcrição; converte em texto; identifica a intenção a partir da transcrição; utiliza o contexto da conversa e da reunião; executa o fluxo correspondente; e responde ao cliente. **Após a transcrição, o áudio segue o mesmo fluxo de processamento das mensagens de texto** (RF05/RF06).
- **RF52 — Transcrição em pt-BR.** O serviço de transcrição interpreta **Português do Brasil**, considerando variações naturais da fala: sotaques regionais, velocidade, pausas, repetições, informalidade, gírias, abreviações faladas, pronúncia regional e ruídos moderados de fundo. Mesmo em linguagem informal, o agente compreende a intenção e responde de forma profissional e natural.
- **RF53 — Interpretação do conteúdo transcrito.** O agente interpreta o **significado** da mensagem, não apenas as palavras exatas. Ex.: *"amanhã nesse horário eu não vou conseguir não, será que dá pra colocar mais pro final da tarde?"* → intenção **Reagendamento**, data **amanhã**, preferência **final da tarde** → consulta a disponibilidade no Google Calendar (seção 5).
- **RF54 — Áudio com solicitação de reagendamento.** Quando o cliente pede reagendamento por áudio, aplicam-se **as mesmas regras do texto** (seção 5): identifica data/horário, consulta o Calendar (RF42/RF50), reagenda se disponível (RF43/RF47) ou oferece alternativa (RF44).
- **RF55 — Áudio não compreendido.** Quando a transcrição tem **baixa confiabilidade** ou o agente não determina com segurança o conteúdo, o sistema **não** assume nem inventa interpretação: solicita que o cliente **repita/reenvie** a informação (ex.: *"Não consegui entender. Pode me enviar novamente, por favor?"*).
- **RF56 — Solicitação de repetição contextual.** O pedido de repetição é **objetivo e específico** sempre que possível. Quando o agente identifica a intenção mas não o dado necessário, prefere a forma contextual: *"Entendi que você quer reagendar, mas não consegui identificar o horário. Pode me informar novamente?"* em vez de *"Não entendi sua mensagem."* Alinha-se ao estilo de comunicação (RF48/RF49).
- **RF57 — Gírias e linguagem informal.** O agente compreende expressões informais brasileiras sem exigir linguagem formal. Ex.: *"Dá pra remarcar?"*/*"Tem como jogar pra amanhã?"*/*"Pode deixar pra mais tarde?"* → reagendamento; *"Fechou!"*/*"Demorô"*/*"Beleza"*/*"Tranquilo"*/*"Pode pá"* → confirmação (conforme o contexto); *"Não vai dar pra mim"* → indisponibilidade/reagendamento. A interpretação considera o **contexto da conversa**, sem classificar expressões isoladamente.
- **RF58 — Contexto entre áudio e texto.** O agente mantém o mesmo contexto independentemente do formato. A troca entre texto e áudio **não** reinicia o contexto da conversa (seção 4).
- **RF59 — Registro da transcrição.** A transcrição é registrada no histórico da conversa para auditoria e continuidade do contexto, **identificando que a mensagem original foi recebida como áudio** (`MessageKind.ClientAudio`). O conteúdo registrado é a transcrição; o **arquivo de áudio não é armazenado** (RNF20).
- **RF60 — Falha na transcrição.** Se o serviço de transcrição está indisponível ou falha, o agente **não** responde com base em conteúdo não interpretado: informa de forma objetiva (*"Não consegui processar seu áudio. Pode enviar novamente ou escrever a mensagem?"*). O erro é registrado para monitoramento e auditoria.

### Regras derivadas do processamento de áudio

- **RG-AUDIO.1 — Transcrição antes do núcleo.** A transcrição ocorre **antes** do fluxo de conversa. O núcleo (`ProcessAsync`) permanece agnóstico de canal: recebe texto (digitado ou transcrito) e aplica RF05/RF06 sem ramificação por formato (RG-CANAL).
- **RG-AUDIO.2 — Estados da transcrição.** O resultado do STT é **`Transcribed`** (texto confiável → segue o fluxo), **`LowConfidence`** (texto vazio/insuficiente → RF55/RF56) ou **`Failed`** (indisponível/erro → RF60). Sem STT configurado, o resultado é **`Failed`** e o agente convida o cliente a **escrever** (RNF07/RF60).
- **RG-AUDIO.3 — Repetição sem suposição.** Em `LowConfidence`, o agente classifica a intenção sobre o texto parcial: se identifica a intenção mas falta o dado (ex.: reagendar sem data/hora), usa a forma **contextual** (RF56); caso contrário, o pedido **genérico** (RF55). Nenhum reagendamento ou confirmação é executado a partir de transcrição de baixa confiança.
- **RG-AUDIO.4 — Resolução da reunião.** Assim como no texto, o áudio só é processado quando há reunião ativa associada ao telefone do remetente (RG-CTX/RF02). Sem reunião correspondente, nada é respondido.
- **RG-CANAL.1 — Autenticação do webhook do WhatsApp.** Toda entrega em `/webhooks/whatsapp` (endpoint anônimo) é autenticada pela assinatura `X-Webhook-Hmac` (HMAC-SHA512 do corpo, hexadecimal minúsculo) calculada com `Waha:HmacKey`; assinatura ausente ou inválida resulta em **403** e a mensagem não é processada. Com `Waha:HmacKey` **vazia**, a entrega é **rejeitada com 403** em qualquer ambiente, **exceto** em `Development` (demonstração local sem o WAHA). O aviso registrado na rejeição não inclui o corpo da mensagem nem segredos (RNF08).

## 5. Reagendamento

O reagendamento tem **dois caminhos**, escolhidos conforme o cliente informe ou não uma data/horário explícito:

- **Fluxo A — sem horário informado:** o cliente pede para remarcar sem indicar data/hora; o agente **propõe** até N horários (padrão 3) e o cliente escolhe (proposta → confirmação).
- **Fluxo B — com horário informado:** o cliente indica um horário (ex.: *"Pode ser amanhã às 16h?"* ou apenas *"pode mudar para 11:30?"*); o agente **valida a disponibilidade real** no Google Calendar e, se disponível, **pergunta se o cliente confirma** antes de gravar; se indisponível, oferece a melhor alternativa (mesma data de preferência).

> **Regra central do reagendamento (RG-REAG).** Os três horários são **sugestões padrão, não uma restrição** do agente. Quando o cliente informa (ou já inicia a conversa pedindo) outro horário, o agente **ignora os três horários** e consulta a disponibilidade real do horário solicitado no Google Calendar. Se disponível, **pergunta ao cliente se confirma** e só reagenda após o "sim" (RF47/RF50); se indisponível, procura e oferece **uma** alternativa próxima, **priorizando o mesmo dia** e, na ausência, o **dia seguinte**. O agente é **flexível**: não insiste nos três horários apresentados nem exige que o cliente informe data e horário juntos — quando só o horário é dito, assume a **data atual da reunião**.

### 5.1 Fluxo A — cliente não informa horário (proposta → escolha)

- **RF07 — Sugestão de horários.** Ao pedir para remarcar sem indicar horário, o agente propõe **N horários** (padrão **3**) em **dias úteis**, em horário local (RF40), consultando a disponibilidade do implantador (RF42). A distribuição padrão dos três horários é: **opção 1 — D+1 no período da manhã** (`MorningSlotHour`, padrão **10h**); **opção 2 — D+1 no período da tarde** (`AfternoonSlotHour`, padrão **15h**); **opção 3 — D+2**, alternando entre manhã e tarde. Os horários propostos ficam registrados na reunião (status `RescheduleRequested`), **sem** incrementar o contador de reagendamentos.
- **RG07.1 — Escolha do horário.** Na resposta seguinte, o agente interpreta a escolha do cliente (ordinal, número da opção ou dia do mês). Identificado o horário, o agente **revalida a disponibilidade** (RF50) e **atualiza o evento no Calendar** (RF43) antes de confirmar; então a reunião é efetivamente reagendada (`ConfirmReschedule`): novo horário, **contador incrementado**, status `Rescheduled`, propostas limpas.
- **RG07.2 — Escolha não identificada.** Se não for possível identificar a escolha e o cliente não recusou as opções, o agente reapresenta as mesmas opções.
- **RG07.3 — Recusa das opções (variação por rodada).** Quando o cliente **recusa** e pede outros horários (ex.: *"nenhum, pode ser outro?"*), o agente propõe uma **rodada nova**, avançando os dias/períodos (a partir do último horário já proposto) em vez de repetir os mesmos. É assim que a opção 3 (D+2) **varia** entre manhã e tarde ao longo das rodadas. Uma recusa **não** incrementa o contador de reagendamentos.
- **RF46 — Fluxo padrão com três horários.** Os três horários continuam sendo sugestões padrão. O fluxo é: consultar disponibilidade → apresentar até 3 opções → cliente escolhe → **confirmar disponibilidade novamente** (RF50) → atualizar o Google Calendar (RF43) → confirmar o novo horário ao cliente (RF47).

### 5.2 Fluxo B — cliente informa data/horário

- **RF41 — Reagendamento por horário solicitado.** Quando o cliente informa um horário (com ou **sem** data — na ausência, assume-se a **data atual da reunião**, ex.: *"pode mudar para 11:30?"*), o agente **ignora** os três horários padrão. Ele: identifica a data e o horário solicitados; consulta a disponibilidade no Google Calendar (RF42); e, se disponível, **pergunta ao cliente se confirma** antes de gravar (RF47/RF50).
- **RF45 — Prioridade do horário solicitado.** O horário **explicitamente solicitado** pelo cliente tem prioridade sobre os horários sugeridos automaticamente **e** sobre a classificação fraca da mensagem (uma frase como *"pode mudar para 11:30?"*, ainda que soe como pergunta/confirmação, é tratada como proposta de horário). Mesmo que o sistema tenha apresentado 3 opções, se o cliente responde *"Nenhum desses funciona. Pode ser amanhã às 16h?"*, o agente consulta o Calendar para o horário solicitado, sem insistir nas 3 opções.
- **RF44 — Horário indisponível.** Se o horário solicitado não está disponível, o agente busca alternativa: **prioridade 1** o mesmo dia; na ausência, o **dia seguinte**. Oferece **uma** alternativa por vez. Exemplos: *"Às 16h não está disponível. Tenho 17h amanhã. Posso reagendar para esse horário?"* ou, sem opção no mesmo dia, *"Às 16h não está disponível. Tenho disponibilidade amanhã às 10h. Posso reagendar para esse horário?"*.

### 5.3 Disponibilidade e atualização do Google Calendar (RF42, RF43, RF47, RF50)

- **RF42 — Validação de disponibilidade no Google Calendar.** Antes de confirmar qualquer novo horário solicitado pelo cliente, o sistema consulta a API do Google Calendar para verificar se o horário está disponível. A validação considera: data solicitada; horário inicial; horário final/duração da reunião; agenda do implantador; outros eventos existentes; horário comercial; e regras de disponibilidade configuradas. O agente **não** confirma um horário antes de validar a disponibilidade.
- **RF50 — Consulta de disponibilidade e confirmação do cliente.** Sempre que o cliente sugerir explicitamente um horário (Fluxo B), o agente consulta a disponibilidade **atualizada** e, quando o horário está livre, **pede a confirmação do cliente** antes de gravar — não reagenda de forma automática. Ex.: *"Pode ser sexta às 10h?"* → consulta o Calendar → *"05/09 às 10:00 está disponível. Posso confirmar o reagendamento?"* → cliente: *"sim"* → o agente grava e responde *"Pronto! Reunião reagendada para 05/09 às 10:00."*. Se indisponível: *"Esse horário não está disponível. Tenho 05/09 às 11:00. Posso reagendar para esse horário?"* (a alternativa também aguarda o "sim"). Na **escolha** dentro do Fluxo A, o horário escolhido é revalidado antes de gravar.
- **RF43 — Reagendamento automático no Google Calendar.** Se o horário solicitado está disponível, o sistema atualiza o **evento existente**: identifica o evento original (`ExternalCalendarEventId`); valida o novo horário; atualiza data e horário; **preserva as demais informações** do evento; atualiza o evento no Google Calendar; registra o reagendamento no histórico; e informa o cliente.
- **RF47 — Confirmação após atualização do evento.** O agente só informa ao cliente que o reagendamento foi confirmado **após** o Google Calendar retornar sucesso na alteração do evento. O fluxo correto é: solicitação → consulta de disponibilidade → horário disponível → atualiza o Calendar → Calendar confirma → o agente informa o cliente (*"Pronto! Reunião reagendada para 16h."*). Se a atualização falhar: *"Não consegui concluir o reagendamento agora. Vou precisar verificar isso antes de confirmar o novo horário."* O cliente **nunca** recebe uma confirmação falsa.

### 5.4 Regras derivadas e limites

- **RF09 — Limite de reagendamentos.** O número máximo de reagendamentos consecutivos é configurável (padrão **3**). Ao **exceder** o limite, o agente **não** propõe novos horários nem valida novos pedidos: escala para atendimento humano (`AwaitingHuman`) e **notifica o implantador**.
- **RG-REAG.1 — Validação obrigatória (RF42/RF47/RF50).** Nenhum horário sugerido pelo cliente é confirmado sem validação prévia no Google Calendar **e** atualização bem-sucedida do evento (RF43). A confirmação ao cliente ocorre por último.
- **RG-REAG.2 — Busca de alternativa (RF44).** Quando o horário solicitado está ocupado, a busca prioriza o **mesmo dia** (a partir do horário solicitado, dentro do horário comercial local) e, na ausência, o **próximo dia útil** (saltando fins de semana — RG-EXP.2); o agente oferece **uma** alternativa por vez e aguarda a resposta do cliente.
- **RG-REAG.3 — Duração da reunião.** A validação usa a duração do evento (`fim − início`); quando o evento não tem término definido, usa a duração padrão configurável (`DefaultMeetingDurationMinutes`, padrão **60**).
- **RG-REAG.4 — Fallback offline (RNF07).** Quando o Google Calendar não está configurado ou está indisponível: no **Fluxo A**, o agente mantém a sugestão determinística de horários (sem validação de conflito) e reagenda localmente; no **Fluxo B**, como não é possível validar a disponibilidade nem atualizar o evento, o agente **não** confirma o horário — informa que precisará verificar (RF47) e, quando aplicável, escala para atendimento humano. O sistema **nunca** emite confirmação falsa.

### 5.5 Fins de semana e horário fora do expediente (RF68, RF69, RF70, RF71, RF76)

Antes de consultar a agenda, o agente valida o horário solicitado contra o horário comercial (RF67/RG-EXP.1). Quando o horário é **inválido**, a resposta explica o motivo de forma **curta e natural** e, quando possível, já oferece alternativas válidas — sem "encher linguiça" (RF48/RF49).

- **RF70 — Validação do horário solicitado.** Quando o cliente solicita um horário específico para reagendamento, o agente valida, **nesta ordem**: (1) a data é **dia útil**; (2) o **início** está entre 09:00 e 18:00; (3) a **duração completa** da reunião termina até as 18:00; (4) o **implantador** tem disponibilidade; (5) **não** há conflito no Google Calendar. Exemplo: *"Pode ser sexta às 17h30?"* com reunião de 1 hora → 17:30–18:30 **ultrapassa** as 18:00 → **indisponível**; o agente sugere outro horário válido (RF71).
- **RF68 — Reagendamento para sábado/domingo.** Quando o cliente pede sábado ou domingo, o agente informa de forma objetiva e respeitosa que não há expediente nesses dias. Exemplos: *"Podemos deixar para sábado?"* → *"Aos sábados não temos expediente. Posso verificar um horário na segunda-feira para você."*; para domingo, mensagem análoga citando domingo. Evita respostas longas ou desnecessárias.
- **RF69 — Sugestão para a semana seguinte.** Quando o cliente solicita horário no fim de semana, o agente consulta a agenda da **segunda-feira seguinte** e, se necessário, dos próximos dias úteis, e oferece horários **dentro do horário comercial**. A quantidade respeita o limite já definido de **até três** horários (RF07/`SuggestedSlotsCount`). Exemplo: *"Pode ser domingo às 14h?"* → *"Aos domingos não temos expediente. Na segunda-feira tenho 10h ou 14h disponíveis. Qual prefere?"*.
- **RF71 — Horário fora do expediente (dia útil).** Quando o cliente pede horário **antes das 09:00** ou **depois das 18:00** em dia útil, o agente informa que está fora do expediente e se oferece para buscar um horário dentro da janela. Exemplo: *"Pode ser às 19h?"* → *"Às 19h estamos fora do horário de atendimento. Posso verificar um horário disponível até às 18h."*.
- **RF76 — Mensagem sobre expediente.** A comunicação sobre indisponibilidade de fim de semana é curta e natural. Resposta padrão sem horários encontrados: *"Aos sábados e domingos não temos expediente. Posso verificar um horário disponível a partir de segunda-feira."*. Com horários encontrados: *"No fim de semana não temos expediente. Na segunda-feira tenho 10h, 14h e 16h disponíveis. Qual prefere?"* (segue RF48/RF49 — direto, sem "encher linguiça").
- **RG-EXP.4 — Motivo da indisponibilidade no Fluxo B.** O agente distingue o **porquê** de um horário solicitado ser recusado: **fim de semana** (RF68 → oferece a segunda seguinte, RF69/RF76), **fora do expediente em dia útil** (RF71 → oferece horário até as 18h) ou **conflito de agenda** (RF44 → oferece uma alternativa próxima). A distinção é aplicada **antes** de consultar o Calendar para os casos de dia/horário inválido (RG-EXP.1) e depois, para conflito.

- **RF11 — Cliente sem resposta.** Uma reunião com **confirmação enviada** cujo cliente não interage dentro do prazo (`NoResponseTimeoutHours`, padrão **4h**, contado a partir da última interação da conversa) é marcada como `NoResponse` por uma varredura periódica do scheduler, e o **implantador é notificado** (`ClientNoResponse`) para acompanhamento. O prazo é reiniciado por qualquer nova interação do cliente.
- **RG-RISCO — Score de risco de no-show (heurística).** Cada reunião recebe um nível **Baixo/Médio/Alto** com base em:
  - Status: `NoResponse` +50 · `AwaitingHuman` +40 · `RescheduleRequested` +30 · `ConfirmationSent` +25 · `Rescheduled` +20 · `Scheduled` +15.
  - Reagendamentos: +15 por reagendamento (teto +30).
  - Cliente sem telefone (só e-mail): +10.
  - Proximidade: reunião em **menos de 24h sem confirmação**: +15.
  - `Confirmed` e `Cancelled` → **Baixo** (0).
  - Faixas: **≥ 50 Alto**, **≥ 25 Médio**, senão **Baixo**.

## 7. Notificação ao implantador

- **RG-NOTIF — Gatilhos.** O implantador responsável é notificado quando:
  1. a reunião é **escalada para humano** (`EscalatedToHuman`);
  2. o **cliente cancela** a reunião (`ClientCancelled`) — a mensagem orienta o implantador a **entrar em contato diretamente** com o cliente (RF62);
  3. a reunião fica **sem resposta** do cliente após o prazo (`ClientNoResponse`, RF11);
  4. a **operação de confirmação falha** (`ConfirmationFailed`, RF65) — a reunião permanece Agendada e o erro é sinalizado para acompanhamento. O texto da notificação informa que a confirmação **não foi registrada** no Calendar e que a reunião **permanece Agendada**; não usa o texto de escalada.
- **RG-NOTIF.1 — Canais.** A notificação é **persistida no painel** (fonte da verdade, com contador de não-lidas) e **enviada por e-mail em melhor esforço** ao implantador.
- **RG-NOTIF.2 — Visibilidade.** Cada implantador vê e gerencia apenas as próprias notificações (marcar como lida exige ser o dono).

---

## 8. Administração de usuários (PRD)

- **RF19 — Gerenciamento de usuários.** Área acessível **exclusivamente** por Administradores. O administrador pode: **visualizar** usuários cadastrados; **criar** novos usuários; **alterar informações** dos usuários; **alterar o perfil** do usuário; **ativar ou desativar** usuários; **excluir** usuários; **consultar informações básicas**.
  - **Regras de segurança (RG19):**
    - **RG19.1** — Somente Administradores gerenciam usuários. Implantadores **não** podem: ver a área de gerenciamento; excluir usuários; desativar usuários; alterar permissões/perfil; excluir a própria conta.
    - **RG19.2** — Na lista, o administrador **não** vê a opção de **revogar/desativar o próprio acesso** (ver RF25).
    - **RG19.3** — O administrador **pode excluir a própria conta**, quando a funcionalidade estiver disponível (ver RF24/RF26).
    - **RG19.4** — Um administrador **pode excluir outros administradores** e usuários com perfil **Implantador**.
    - **RG19.5** — O sistema **nunca** fica sem Administrador ativo: não é permitido **excluir**, **desativar** nem **rebaixar de perfil** o último Administrador ativo (inclusive a própria conta).
- **RG-ADM.4 — Revogar ≠ Excluir.** *Revogar/desativar* é **reversível** (o usuário pode ser reativado); *excluir* é uma operação **destrutiva** e irreversível. As duas devem ser oferecidas e auditadas separadamente.
- **RF20 — Criação de usuário.** Campos obrigatórios: **Nome completo, E-mail, Perfil, Status**. Perfis iniciais: **Administrador** e **Implantador**. O sistema valida se o e-mail já está cadastrado; existindo, **impede a criação** e informa o administrador.
- **RF21 — Geração automática de senha.** No cadastro, o sistema gera automaticamente uma senha aleatória e segura que deve: ser gerada automaticamente; ter **tamanho mínimo configurável**; conter combinação de **letras, números e caracteres especiais**; **não** usar informações pessoais do usuário; ser **diferente a cada criação**. O administrador **não** define a senha manualmente.
- **RF22 — Envio das credenciais por e-mail.** Após a criação, o sistema envia automaticamente um e-mail contendo: **nome do usuário; e-mail de login; senha temporária; endereço de acesso; orientação para alterar a senha no primeiro acesso**.
- **RF23 — Primeiro acesso.** Ao acessar pela primeira vez com a senha temporária, o usuário é **obrigatoriamente** direcionado à tela de alteração de senha. Enquanto não trocar a senha temporária, **não** consegue acessar as demais funcionalidades.
- **RF24 — Exclusão de usuário.** Operação **exclusiva de Administradores**. Antes de excluir, o sistema apresenta uma **confirmação explícita** (ex.: "Excluir usuário? Você está prestes a excluir o usuário X. Essa ação removerá o acesso desse usuário. [Cancelar] [Excluir usuário]").
  - **Excluir outro usuário:** confirmada a operação, o usuário é excluído e seu acesso revogado.
  - **Excluir a própria conta:** confirmada a operação, a conta é excluída, a **sessão é invalidada**, o usuário é **deslogado automaticamente** e **redirecionado para a tela de login** (ver RF26).
- **RF25 — Proteção contra revogação do próprio acesso.** Na lista, ao visualizar o próprio registro, a opção **"Revogar acesso"/"Desativar" não deve aparecer**. Deve existir, porém, a opção **"Excluir minha conta"**. Para os demais usuários, aparecem Editar · Revogar/Ativar · Excluir.
- **RF26 — Logout após exclusão da própria conta.** Ao excluir a própria conta, o sistema deve: concluir a exclusão; invalidar a sessão atual; remover tokens/sessão do cliente; realizar logout automático; redirecionar para a tela de autenticação. O usuário **não** pode continuar usando o sistema após a exclusão.

### Parâmetros de administração (defaults)
- Tamanho da senha temporária: **12** (`TemporaryPasswordLength`).
- Validade da senha temporária: **48h** (`TemporaryPasswordTtlHours`).
- Endereço público no e-mail de credenciais: `PublicBaseUrl`.
- Senha do administrador inicial: `UserAdmin:InitialAdminPassword` (sem valor padrão; ver RG-ADM.5).

### Regras complementares
- **RG-ADM.1 — Reenvio de credenciais.** O administrador pode reenviar o acesso: gera nova senha temporária, reinicia a validade e reenvia o e-mail.
- **RG-ADM.2 — Desativação.** Desativar um usuário invalida suas sessões ativas. Usuário inativo não consegue autenticar.
- **RG-ADM.3 — A senha temporária não deve ser exibida no formulário de criação.** É gerada pelo sistema; pode ser apresentada **uma única vez** no momento da criação e enviada por e-mail, nunca recuperável depois.
- **RG-ADM.5 — Administrador inicial por configuração.** Na inicialização, o sistema cria o administrador (perfil Administrador) com o e-mail de `UserAdmin:InitialAdminEmail` **somente** se esse e-mail e `UserAdmin:InitialAdminPassword` estiverem configurados (segredo/variável de ambiente, nunca no repositório — RNF08) **e** o usuário ainda não existir; contas existentes nunca são alteradas. Sem o e-mail ou a senha, o administrador **não** é criado e a inicialização registra um aviso que cita a opção ausente (sem conter senha). A senha é armazenada apenas como hash (RNF15) e não é registrada em log nem em mensagens de erro.

---

## 9. Requisitos não funcionais

- **RNF07 — Resiliência / fallback.** Toda integração externa (IA, calendário, WhatsApp, e-mail) possui **fallback determinístico**; a indisponibilidade de credenciais ou falha de chamada **não** interrompe o fluxo. O sistema opera **offline** por padrão.
- **RNF08 — Credenciais seguras.** Integrações usam credenciais fora do código (configuração/segredos). Google via *service account* com *domain-wide delegation*.
- **RNF09 — Parâmetros configuráveis.** Limites, janelas, horários e intervalos são configuráveis (seção `Agent`).
- **RNF14 — Lembrete confiável.** O agendamento é determinístico (relógio abstraído por `IClock`) e coberto por testes.
- **RNF15 — Proteção de senhas.** Senhas **nunca** são armazenadas em texto puro — apenas o **hash** (algoritmo apropriado do Identity). A senha temporária é apresentada/enviada **somente** na criação e **não** é recuperável depois.
- **RNF16 — Restrição de administração.** Criar, alterar, ativar, desativar e gerenciar usuários é **exclusivo** de Administradores. Implantador que tentar acessar recebe **acesso negado**, e a tentativa de um usuário autenticado é **auditada** (`access.denied`, com o usuário e o caminho do recurso — sem query string, que pode conter identificadores/tokens).
- **RNF17 — Segurança do e-mail de credenciais.** A senha temporária enviada por e-mail tem **validade limitada** (ver `TemporaryPasswordTtlHours`).
- **RNF18 — Integridade da sessão.** O sistema valida a **existência e o status** da conta em operações autenticadas. Se uma conta for **excluída ou desativada** enquanto tiver sessão ativa, novas operações são **impedidas** e a sessão é **invalidada** — inclusive quando um administrador exclui/desativa outro administrador que esteja logado.
- **RNF19 — Precisão da transcrição.** O sistema usa um serviço de transcrição adequado para **Português do Brasil** (STT com `Language=pt`), buscando boa performance diante de sotaques, gírias e variações naturais da fala. A qualidade é monitorável por logs (erros/estados do STT) e pelo feedback das conversas. Sem STT configurado, o canal recorre ao fallback (RF60/RNF07).
- **RNF20 — Privacidade dos áudios.** Áudios e suas transcrições são tratados como **dados de comunicação do cliente**. O sistema **não mantém o arquivo de áudio**: o áudio é processado **em memória** e descartado após a transcrição; apenas a **transcrição** é registrada no histórico (necessária para RF59/auditoria). Bytes de áudio **não** são gravados em disco/banco nem em logs.
- **RNF21 — Consistência de fuso horário.** Todas as regras relacionadas a **dias úteis**, **horário comercial**, **confirmações**, **reagendamentos**, **lembrete de 30 minutos** e **execução da rotina** usam o **horário local da operação** (RF40/RG-TZ), **nunca** UTC diretamente. Timestamps podem ser armazenados em UTC (RG-TZ.1), mas toda decisão de "que dia é hoje", "é dia útil", "está no expediente" e "qual o próximo dia útil" é tomada após a conversão para o fuso local (`TimeZoneId`).

---

## 10. Parâmetros configuráveis (defaults)

| Parâmetro | Default | Regra relacionada |
|-----------|---------|-------------------|
| `TimeZoneId` | America/Sao_Paulo | RF40/RNF21 (horário local da operação) |
| `BusinessHourStart` / `BusinessHourEnd` | 9 / 18 | RF07/RF67 (horário comercial, em horário local) |
| `MorningSlotHour` / `AfternoonSlotHour` | 10 / 15 | RF07 (períodos das sugestões: manhã / tarde) |
| `DefaultMeetingDurationMinutes` | 60 | RF42/RG-REAG.3 (duração quando o evento não tem término) |
| `MaxConsecutiveReschedules` | 3 | RF09 |
| `SuggestedSlotsCount` | 3 | RF07 |
| `AlternativeSearchStepMinutes` | 30 | RF44 (passo da busca de horários alternativos; deve ser > 0) |
| `NoResponseTimeoutHours` | 4 | RF11 |
| `ReminderMinutesBefore` | 30 | RF14 |
| `SchedulerPollSeconds` | 60 | Scheduler |
| `TemporaryPasswordLength` | 12 | RF21 |
| `TemporaryPasswordTtlHours` | 48 | RNF17 |
| `UserAdmin:SessionTimeoutMinutes` | 30 | RNF09/RNF18 (inatividade até a sessão expirar; deve ser > 0) |
| `UserAdmin:InitialAdminEmail` | (vazio — admin inicial não é criado) | RG-ADM.5 |
| `UserAdmin:InitialAdminPassword` | (vazio — admin inicial não é criado) | RG-ADM.5/RNF08/RNF15 |
| `Waha:HmacKey` | (vazio — webhook rejeitado com 403 fora de Development) | RG-CANAL.1/RNF08 |

---

## 11. Máquina de estados da reunião

```
Scheduled ──confirmação enviada──▶ ConfirmationSent
Scheduled/ConfirmationSent ──cliente confirma + operação de confirmação OK──▶ Confirmed
Scheduled/ConfirmationSent ──cliente confirma + operação de confirmação FALHA──▶ mantém o estado atual (Agendada)
Confirmed/ConfirmationSent ──cliente pede remarcar (Fluxo A)──▶ RescheduleRequested ──escolhe horário + Calendar OK──▶ Rescheduled
Confirmed/ConfirmationSent ──cliente informa horário disponível (Fluxo B)──▶ RescheduleRequested ──cliente confirma + Calendar OK──▶ Rescheduled
qualquer estado ──excede limite de reagendamento / não entendido crítico──▶ AwaitingHuman
qualquer estado ──cliente cancela──▶ Cancelled
ConfirmationSent ──sem interação após timeout (RF11)──▶ NoResponse
```
- **Invariante:** uma reunião `Cancelled` não pode ser alterada. Por isso `AwaitingHuman` ("qualquer estado" acima) **não** se aplica a reunião `Cancelled`: a invariante prevalece e a tentativa de escalar uma reunião cancelada lança `DomainException`.
- **Invariante de confirmação (RF64–RF66):** a transição para `Confirmed` só ocorre **após** o sucesso da operação de confirmação (RSVP `accepted` no Google Calendar — RF64), ou de forma determinística quando o Calendar não está configurado (modo offline — RG-STATUS.2). Falha de uma operação de Calendar **configurada** mantém o estado atual (apresentado como Agendada), registra o erro (RF65) e **não** confirma. Não há status "Erro" (RG-STATUS.1).
- **Invariante de reagendamento (RF47):** a transição para `Rescheduled` (com novo horário) só ocorre **após** a atualização bem-sucedida do evento no Google Calendar (RF43). Falha na atualização mantém o estado atual e o cliente não recebe confirmação. No **Fluxo B**, o horário solicitado disponível leva a reunião a `RescheduleRequested` (o horário fica registrado como proposta única) e só vai a `Rescheduled` **após o cliente confirmar** e o Calendar retornar sucesso — o cliente **nunca** recebe uma confirmação antes do "sim".
- **Interações sem transição:** as intenções `Greeting` (RF30–RF32) e `Question` (RF28/RF29) são **informativas** — o agente responde consultando o contexto da reunião, mas o `MeetingStatus` **não** muda. O envio manual da confirmação (RF33–RF35) leva `Scheduled → ConfirmationSent`, igual ao envio automático.

---

## 12. Diretrizes de desenvolvimento (derivadas destas regras)

1. **Fallback sempre (RNF07):** toda nova integração externa deve ter um caminho determinístico que mantenha o fluxo funcionando offline.
2. **Regra no domínio:** invariantes e transições de estado pertencem às entidades (ex.: `Meeting`), não a controllers ou infraestrutura.
3. **Segurança por padrão:** senhas com hash (RNF15), autorização por papel (RNF16), segredos fora do código (RNF08).
4. **Auditoria:** decisões relevantes do agente, ações administrativas e acessos negados a usuários autenticados (RNF16) devem ser auditáveis.
5. **Configurável, não hard-coded (RNF09):** limites e janelas vêm de opções.
6. **Toda feature nova deve mapear-se a uma regra deste documento** — se não existir, a regra deve ser adicionada aqui antes/junto da implementação.

---

## 13. Situação de implementação (referência rápida)

| Área | Regras | Situação |
|------|--------|----------|
| Sincronização de agenda | RF01 | Implementado |
| Contexto da reunião — extração da descrição, contexto estruturado, atualização pré-uso | RF27, RF37, RF38 | Implementado |
| Confirmação e canais | RF02, RF03, RF03.1, RF14 | Implementado |
| Envio manual de confirmação e lembrete (admin) + histórico de envios | RF33, RF34, RF35, RF36 | Implementado |
| Fluxo de conversa | RF05, RF06 | Implementado |
| Contexto da reunião na conversa — respostas com dados reais e ausência de dados | RF28, RF29, RF39 | Implementado |
| Cumprimentos — reconhecimento, resposta natural e manutenção de contexto | RF30, RF31, RF32 | Implementado |
| Autenticação do webhook do WhatsApp (HMAC; sem chave só em Development) | RG-CANAL.1, RNF08 | Implementado |
| Entrada por áudio — transcrição pt-BR, reuso do fluxo de texto, gírias, repetição contextual, registro e falha | RF51–RF60, RG-CANAL, RG-AUDIO | Implementado |
| Reagendamento — proposta e escolha (Fluxo A) | RF07, RF09 | Implementado |
| Horário local da operação (referência de negócio, mensagens ao cliente e telas administrativas) | RF40, RG-TZ | Implementado |
| Reagendamento por horário solicitado (Fluxo B) | RF41, RF45, RF44 | Implementado |
| Validação de disponibilidade e atualização no Google Calendar | RF42, RF43, RF47, RF50, RF46, RG-REAG | Implementado |
| Estilo de comunicação natural e conciso | RF48, RF49, RG-COM | Implementado |
| Sem resposta | RF11 | Implementado |
| Risco de no-show | RG-RISCO | Implementado |
| Notificação ao implantador | RG-NOTIF | Implementado |
| Administração de usuários (criar/listar/ativar/desativar/primeiro acesso) | RF19–RF23 | Implementado |
| Administração — editar, alterar perfil, excluir, auto-proteção | RF19 (revisado), RF24, RF25, RF26 | Implementado |
| Integridade da sessão (exclusão/desativação de logado) | RNF18 | Implementado |
| Administrador inicial com e-mail e senha por configuração | RG-ADM.5, RNF08, RNF15 | Implementado |
| Não funcionais | RNF07–RNF09, RNF14–RNF17 | Implementado |
| Status da reunião como resultado efetivo + confirmação após sucesso da operação | RF61, RF64, RF65, RF66, RF06 (revisado), RG-STATUS | Implementado |
| Cancelamento sem reagendamento (encerra o fluxo, não sugere horários, notifica) | RF62, RF63, RG-CANCEL | Implementado |
| Horário comercial na validação de disponibilidade (dia útil + 09h–18h + duração completa) | RF67, RF70, RG-EXP.1 | Implementado |
| Mensagens de fim de semana e fora de expediente no reagendamento | RF68, RF69, RF71, RF76, RG-EXP.4 | Implementado |
| Rotina de confirmação por próximo dia útil (segunda tratada na sexta) | RF72, RF73, RF74, RF75, RG-CONF, RG-EXP.2 | Implementado |
| Consistência de fuso na sincronização e na rotina | RNF21 | Implementado |

_A entrada de mensagens do cliente é recebida de verdade pelo **webhook do WAHA** (`/webhooks/whatsapp`); a simulação pela tela de detalhes foi removida. O WhatsApp (envio e recebimento) usa o **WAHA (WhatsApp HTTP API)** como provider do canal (RF02); sem credenciais, o canal recorre ao fallback de log (RNF07). Mensagens de **áudio** recebidas pelo WAHA são baixadas e transcritas (OpenAI/Whisper, `Language=pt`) antes de entrarem no mesmo fluxo do texto (RF51–RF60); sem STT configurado, o agente pede para o cliente escrever (RF60/RNF07)._
