# MeetingAgent

Agente de IA para **confirmação e reagendamento de reuniões de implantação**. O agente sincroniza a agenda, gera a mensagem de confirmação por IA, envia pelo canal do cliente (WhatsApp/e-mail), interpreta a resposta, confirma/reagenda/cancela, lembra o cliente antes da reunião, escala para um humano quando necessário e estima o risco de não comparecimento (no-show).

> **Roda offline por padrão.** Sem credenciais configuradas, todas as integrações externas (IA, calendário, WhatsApp, e-mail) usam fallbacks determinísticos e a aplicação sobe sem quebrar. Ao preencher as chaves (segredos, variáveis de ambiente ou `appsettings.json`), as integrações reais entram automaticamente. As reuniões, porém, só entram no sistema pela sincronização do Google Calendar (RF01).

---

## Stack

- .NET 10 · ASP.NET Core MVC + Razor
- Arquitetura em camadas: **Domain · Application · Infrastructure · Web** (+ Tests)
- EF Core + PostgreSQL 19 (Npgsql), provisionado por Docker Compose
- IA: OpenAI via `Microsoft.Extensions.AI` (`gpt-4o-mini`)
- Canais: WhatsApp via WAHA (WhatsApp HTTP API) e SMTP (MailKit)
- Calendário: Google Calendar API (service account)

---

## Fluxo do agente

```mermaid
flowchart TD
    A[Google Calendar / seed] -->|Sincroniza próximo dia útil · RF01/RF72| B[Reuniões do próximo dia útil]
    B -->|Gera confirmação por IA · RF03/RNF07| C[Mensagem de confirmação]
    C -->|Escolhe destinatário/canal · RF02/RF03.1| D{Cliente tem telefone?}
    D -->|Sim| E[WhatsApp via WAHA]
    D -->|Não| F[E-mail SMTP]
    E --> G[Cliente responde]
    F --> G
    G -->|Classifica intenção · RF05| H{Intenção}
    H -->|Confirmar| I[Reunião confirmada]
    H -->|Reagendar · RF07| J[Propõe horários]
    J --> K[Cliente escolhe horário]
    K -->|Dentro do limite · RF09| L[Reagendada]
    K -->|Excedeu 3x · RF09| M[Escala p/ humano + notifica implantador]
    H -->|Cancelar| N[Cancelada + notifica implantador]
    H -->|Dúvida / Atraso / Não entendido · RF06| O[Resposta por template]
    I -->|30 min antes · RF14| P[Lembrete]
    L -->|30 min antes · RF14| P
    I --> Q[Score de risco de no-show]

    style M fill:#f8d7da,stroke:#c00
    style N fill:#f8d7da,stroke:#c00
    style Q fill:#fff3cd,stroke:#c90
```

Todas as chamadas externas (IA, WhatsApp, e-mail, calendário) têm **fallback determinístico** — se a credencial não estiver configurada ou a chamada falhar, o fluxo continua (RNF07).

---

## Como rodar

### Pré-requisitos
- Docker com Docker Compose 2.30 ou superior (`env_file` com `format: raw`)
- SDK do .NET 10 (para rodar com `dotnet run` e para os testes)

### Aplicação e banco com Docker Compose
Copie `.env.example` para `.env`, na raiz, e preencha `POSTGRES_PASSWORD`, `DB_PASSWORD`, `UserAdmin__InitialAdminEmail` e `UserAdmin__InitialAdminPassword`. Depois, na raiz do repositório:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml up -d --build
```

A aplicação sobe em **http://localhost:8080**. O banco não é publicado na rede do host.

- `DB_USER` e `DB_PASSWORD` são as credenciais que a aplicação usa e devem ter os **mesmos valores** de `POSTGRES_USER` e `POSTGRES_PASSWORD`. Se forem diferentes, a autenticação falha e o `app` reinicia continuamente, com o erro no log.
- A imagem do PostgreSQL só aplica `POSTGRES_DB`, `POSTGRES_USER` e `POSTGRES_PASSWORD` no primeiro start, com o volume vazio. Alterá-las depois no `.env` não muda o banco existente.
- Os dados ficam no volume nomeado `meetingagent_postgres-data` e sobrevivem a `docker compose down`. O comando `down -v` **apaga** o volume e os dados.

### Aplicação com `dotnet run`
O override `deploy/docker-compose.dev.yml` publica o banco somente em `127.0.0.1:5432`:

```bash
# na raiz do repositório: sobe só o banco (o .env também é exigido aqui)
docker compose --env-file .env -f deploy/docker-compose.yml -f deploy/docker-compose.dev.yml up -d postgres

dotnet build MeetingAgent.slnx

# configuração guardada em User Secrets, fora do repositório
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=meetingagent;Username=meetingagent;Password=<senha-do-banco>" --project MeetingAgent.Web
dotnet user-secrets set "UserAdmin:InitialAdminEmail" "<seu-email>" --project MeetingAgent.Web
dotnet user-secrets set "UserAdmin:InitialAdminPassword" "<senha-forte>" --project MeetingAgent.Web

# subir a aplicação web
dotnet run --project MeetingAgent.Web --launch-profile http
```

A aplicação sobe em **http://localhost:5095**.

`ConnectionStrings:Default` é obrigatória: sem ela a aplicação não inicia. Em toda subida, as migrations pendentes são aplicadas antes do seed; se o banco estiver inacessível ou uma migration falhar, a inicialização é interrompida. Apenas o usuário administrador é provisionado — não há reuniões ou dados de exemplo pré-inseridos.

### Usuário inicial

| Papel          | E-mail                            | Senha                                        |
|----------------|-----------------------------------|----------------------------------------------|
| Administrador  | o definido em `UserAdmin:InitialAdminEmail` | a definida em `UserAdmin:InitialAdminPassword` |

- O e-mail e a senha **não** ficam no repositório. Defina-os por User Secrets (comandos acima, válidos em desenvolvimento) ou pelas variáveis de ambiente `UserAdmin__InitialAdminEmail` e `UserAdmin__InitialAdminPassword` (`.env` do compose ou App Settings no Azure). Senha com mínimo de 8 caracteres.
- Sem o e-mail ou a senha, o administrador **não é criado** e a inicialização registra um aviso no log. Uma conta já existente nunca é alterada pelo seed.
- O **Administrador** vê todas as reuniões e pode executar a rotina do agente.
- O **Implantador** vê apenas as próprias reuniões e recebe as notificações.

### Rodar os testes
```bash
dotnet test
```

Os testes com banco usam SQLite em memória e não exigem Docker.

### Backup e restore do banco
Com o compose no ar, na raiz do repositório. O `pg_dump` conecta pelo socket local do container e não pede senha:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml exec postgres sh -c 'pg_dump -Fc -U $POSTGRES_USER -d $POSTGRES_DB -f /tmp/meetingagent.dump'
docker compose --env-file .env -f deploy/docker-compose.yml cp postgres:/tmp/meetingagent.dump ./meetingagent.dump
```

O arquivo copiado fica no host, fora do volume do banco. Ele contém dados de clientes: guarde-o em local protegido e não o versione. Use `cp`, e não o redirecionamento `>`, que no Windows PowerShell 5.1 corrompe o dump.

O restore **substitui** os dados atuais e roda com o `app` parado:

```bash
docker compose --env-file .env -f deploy/docker-compose.yml stop app
docker compose --env-file .env -f deploy/docker-compose.yml cp ./meetingagent.dump postgres:/tmp/meetingagent.dump
docker compose --env-file .env -f deploy/docker-compose.yml exec postgres sh -c 'pg_restore --clean --if-exists --single-transaction -U $POSTGRES_USER -d $POSTGRES_DB /tmp/meetingagent.dump'
docker compose --env-file .env -f deploy/docker-compose.yml start app
```

---

## Roteiro de demonstração

> Sugestão: comece logado como **Administrador** para acionar a rotina e depois use o **Implantador** para ver as notificações.
>
> Pré-requisito: as reuniões só existem depois da sincronização com o **Google Calendar** (seção `GoogleCalendar` configurada). Sem ela a sincronização retorna uma agenda vazia e não há reuniões para demonstrar.

### 1. Executar a rotina do agente
1. Entre como **Administrador** e vá em **Reuniões**.
2. Clique em **Executar rotina do agente**. Isso, em uma passada:
   - sincroniza a agenda do próximo dia útil (Google Calendar),
   - dispara as **confirmações** das reuniões desse dia (mensagem por IA ou template),
   - envia os **lembretes** das reuniões confirmadas que começam em breve.
3. Observe o status das reuniões mudando (ex.: *Agendada → Confirmação enviada*) e a coluna **Risco no-show**.

Também é possível usar **Sincronizar agenda** na lista e, nos **Detalhes** de uma reunião, **Enviar confirmação agora** / **Enviar lembrete agora** (cartão "Envio manual", somente Administrador). Cada envio fica no **Histórico da conversa**.

### 2. Resposta do cliente (fluxo de conversa)
A resposta do cliente entra pelo **webhook do WAHA** (`POST /webhooks/whatsapp`), com o telefone do cliente cadastrado na reunião. Em um ambiente real, o WAHA envia cada mensagem recebida para esse endereço (ver [WhatsApp via WAHA](#whatsapp-via-waha-whatsapp-http-api)).

Para demonstrar localmente sem o WAHA, envie ao webhook um payload no mesmo formato (o telefone deve corresponder ao do cliente de uma reunião ativa, em dígitos). Sem `Waha:HmacKey`, o webhook só aceita entregas em `Development`; em qualquer outro ambiente responde `403` (RG-CANAL.1). Para o exemplo abaixo, rode com `ASPNETCORE_ENVIRONMENT=Development` e `HmacKey` vazia:

```bash
curl -X POST http://localhost:5095/webhooks/whatsapp \
  -H "Content-Type: application/json" \
  -d '{"event":"message","payload":{"from":"5511999990001@c.us","fromMe":false,"body":"Sim, pode confirmar"}}'
```

Com `Waha:HmacKey` configurada, a entrega precisa do header `X-Webhook-Hmac` com o HMAC-SHA512 do corpo em hexadecimal minúsculo (senão a resposta é `403`):

```bash
SIG=$(printf '%s' "$BODY" | openssl dgst -sha512 -hmac "$HMAC_KEY" -hex | sed 's/^.* //')
curl -X POST http://localhost:5095/webhooks/whatsapp -H "Content-Type: application/json" -H "X-Webhook-Hmac: $SIG" -d "$BODY"
```

O endpoint responde `200` mesmo quando nenhuma reunião ativa casa com o telefone. Abra os **Detalhes** da reunião para ver a intenção detectada, a ação do agente e a resposta no **Histórico da conversa**.

Cenários para demonstrar (valor de `body`):

| Envie algo como…                 | O agente…                                                        |
|----------------------------------|------------------------------------------------------------------|
| `Sim, pode confirmar`            | confirma a reunião (status **Confirmada**)                       |
| `Preciso remarcar`               | propõe horários e fica **Reagendamento solicitado**              |
| `Pode ser a opção 1`             | efetiva o reagendamento (status **Reagendada**)                  |
| `Qual é o link da reunião?`      | responde a dúvida                                                |
| `Vou me atrasar uns 10 minutos`  | registra o aviso de atraso                                       |
| `Quero cancelar`                 | cancela e **notifica o implantador**                             |

Mensagens de voz seguem o mesmo caminho: o webhook recebe o evento com a mídia de áudio, baixa o arquivo do WAHA, transcreve (STT) e processa a transcrição como texto.

### 3. Limite de reagendamentos e escalonamento (RF09)
Peça para remarcar e escolha um horário **repetidas vezes** (`Preciso remarcar` → `opção 1`, e repita). Ao ultrapassar o limite de reagendamentos (padrão **3**), o agente **escala para um humano** (status **Aguardando implantador**) e **notifica o implantador**.

### 4. Notificações do implantador
Entre como **Implantador**. Na navbar, **Notificações** mostra um **contador de não-lidas**. Abra a página para ver os avisos de escalonamento/cancelamento, ir direto à reunião e marcar como lida.

### 5. Score de risco de no-show
Na lista e nos detalhes das reuniões, o badge **Risco no-show** (Baixo/Médio/Alto) resume a probabilidade de falta com base em heurística (status, reagendamentos, ausência de telefone, proximidade sem confirmação). Nos detalhes, os **fatores** que compõem a nota são listados.

---

## Configuração das chaves (integrações reais)

O arquivo [`.env.example`](.env.example) lista todas as variáveis de ambiente suportadas (`Secao__Chave`). O ASP.NET Core **não lê `.env` sozinho**: use-o como referência, com o Docker Compose, com `docker run --env-file .env`, ou exportando as variáveis no shell. Localmente prefira `dotnet user-secrets`; no Azure use App Settings ([deploy-azure.md](deploy-azure.md)). O `.env` real é ignorado pelo git.

Todas as integrações são opcionais e configuradas nas seções do arquivo `MeetingAgent.Web/appsettings.json`, mostradas abaixo. **Seção vazia = fallback offline** (a aplicação continua funcionando sem a credencial).

Basta preencher a seção desejada no `appsettings.json` e rodar o projeto — nenhum passo adicional. Em produção, essas mesmas chaves podem ser definidas nas App Settings do Azure (ver [deploy-azure.md](deploy-azure.md)).

> Segurança: se o repositório for compartilhado ou público, não faça commit de segredos reais no `appsettings.json`.

### OpenAI (geração de mensagem e classificação de intenção)
```json
"OpenAI": {
  "ApiKey": "sk-...",
  "Model": "gpt-4o-mini"
}
```
- **Vazio →** mensagens por template e classificação de intenção por palavras-chave (determinístico).
- **Configurado →** geração e classificação por IA, com fallback automático em caso de erro.

### WhatsApp via WAHA (WhatsApp HTTP API)
```json
"Waha": {
  "BaseUrl": "http://localhost:3000",
  "ApiKey": "sua-chave-do-waha",
  "Session": "default",
  "HmacKey": "um-segredo-qualquer",
  "ResolveChatId": true
}
```
`Session` deve ser o nome da sessão iniciada no WAHA (padrão `default`; defina `Waha__Session` se a sua tiver outro nome, pois o envio usa esse valor).

Pré-requisito: uma instância do WAHA no ar com uma **sessão iniciada e QR escaneado** (WhatsApp Web). Segredos ficam fora do repositório (User Secrets em dev; variáveis de ambiente / App Settings em produção).

- **Envio (saída):** com `BaseUrl` + `ApiKey` preenchidos, o canal resolve o `chatId` pelo `GET /api/contacts/check-exists` (recomendado para números brasileiros, por causa do nono dígito) e envia por `POST /api/sendText`. Vazio → o canal registra a entrega em log (simulada), mantendo o fluxo (RNF07). `ResolveChatId: false` monta o `chatId` direto a partir dos dígitos, sem o check-exists.
- **Recebimento (webhook):** aponte o webhook da sessão do WAHA para `https://<seu-host>/webhooks/whatsapp`, assinando o evento `message` (via `WHATSAPP_HOOK_URL`/`WHATSAPP_HOOK_EVENTS` ou na config da sessão).
  - `HmacKey` (`WHATSAPP_HOOK_HMAC_KEY`): quando preenchido, a assinatura `X-Webhook-Hmac` (HMAC-SHA512) de cada entrega é validada. Vazio → a entrega é rejeitada com `403`, exceto em `Development` (demonstração local); fora dele, `Waha__HmacKey` é obrigatória para receber mensagens.
  - Mensagens próprias (`fromMe`) e de grupo são ignoradas; a resposta é roteada para a reunião ativa mais recente do cliente pelo telefone (comparação por dígitos).

### SMTP (e-mail ao cliente e ao implantador)
```json
"Smtp": {
  "Host": "smtp.seuprovedor.com",
  "Port": 587,
  "UseStartTls": true,
  "Username": "usuario",
  "Password": "senha",
  "FromAddress": "no-reply@suaempresa.com",
  "FromName": "MeetingAgent",
  "DefaultSubject": "Confirmação de reunião de implantação"
}
```
- **Vazio (`Host`/`FromAddress`) →** o canal de e-mail registra a entrega em log (simulada).

### Google Calendar (sincronização da agenda)
```json
"GoogleCalendar": {
  "ServiceAccountJsonPath": "C:/caminho/para/service-account.json",
  "ApplicationName": "MeetingAgent",
  "ImpersonateUsers": true
}
```
- Use uma **service account** com *domain-wide delegation* para ler a agenda de cada implantador (o e-mail do implantador é usado como `calendarId`).
- **Vazio →** a sincronização é ignorada (retorna agenda vazia), sem quebrar o fluxo.

### Parâmetros operacionais do agente
Seção `Agent` (ajustáveis): horário comercial, **máximo de reagendamentos** (`MaxConsecutiveReschedules`, padrão 3), quantidade de horários sugeridos, passo da busca de alternativas (`AlternativeSearchStepMinutes`, padrão 30), timeout sem resposta, minutos de antecedência do lembrete e intervalo do scheduler.

### Administração de usuários
```json
"UserAdmin": {
  "TemporaryPasswordLength": 12,
  "TemporaryPasswordTtlHours": 48,
  "PublicBaseUrl": "http://localhost:5095",
  "InitialAdminEmail": "",
  "InitialAdminPassword": ""
}
```
- Senha temporária gerada automaticamente e **enviada por e-mail** (reaproveita o canal SMTP; offline cai no log). `PublicBaseUrl` é o endereço incluído no e-mail de credenciais.
- `InitialAdminEmail` e `InitialAdminPassword` são o e-mail e a senha do administrador inicial. Mantenha-os vazios no arquivo e informe os valores por User Secrets ou variável de ambiente (ver [Usuário inicial](#usuário-inicial)).

---

## Como o agente decide o canal

Prioriza **WhatsApp** quando o cliente tem telefone; caso contrário usa **e-mail**. A entrega real depende da configuração do canal correspondente (senão cai no fallback de log).

---

## Estrutura da solução

```
MeetingAgent.Domain           Entidades e regras (Meetings, Conversations, Clients, Notifications, Identity, Auditing, Repositories)
MeetingAgent.Application      Casos de uso por área de regra (AI, Calendar, Conversations, Scheduling,
                              Messaging, Notifications, Risk, Users, Meetings, Common/Time)
MeetingAgent.Infrastructure   EF Core (Persistence), OpenAI (AI), WhatsApp/SMTP (Messaging), Google Calendar,
                              Identity, Scheduling (hosted service), Time
MeetingAgent.Web              MVC + Razor (Controllers, Views, Webhooks, Filters)
tests/
  MeetingAgent.Tests            Testes xUnit organizados por módulo: AI, Abstractions, Calendar, Clients, Common, Conversations, Meetings,
                                Messaging, Notifications, Persistence, Risk, Scheduling, Time, Users, Webhooks
docs/
  planos/                       Planos históricos de implementação (plano-rfxx-rfyy.md)
regras-negocio.md            Fonte canônica das regras de negócio
deploy/                         Docker Compose da aplicação com PostgreSQL e override de desenvolvimento
deploy-azure.md                 Guia de deploy no Azure App Service
Dockerfile                      Imagem de container da aplicação web (não usada pelo deploy no Azure)
```

---

## Observações conhecidas

- `GoogleCredential.FromFile` gera **CS0618** (obsoleto) no provider de calendário — não bloqueia.
- A entrada de mensagens do cliente é recebida de verdade pelo **webhook do WAHA** (`/webhooks/whatsapp`); a simulação pela tela de detalhes foi removida. O webhook de inbound de e-mail não faz parte deste MVP.
