# Deploy no Azure App Service (plano Free F1)

Guia para publicar o MeetingAgent no Azure App Service usando o plano gratuito **F1**,
que oferece uma URL pública com HTTPS (`https://<nome>.azurewebsites.net`) sem custo.

Este guia cobre um cenário de demonstração/hackathon. Para produção, veja a seção
[Limitações e produção](#limitacoes-e-producao).

---

## Pré-requisitos

- Conta no Azure (o F1 é gratuito, mas a criação da conta pode exigir cartão para verificação).
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) instalada (`az`).
- .NET SDK 10 instalado (para publicar localmente).
- Um banco **PostgreSQL já existente**, acessível a partir do App Service (ver [banco de dados](#banco-de-dados)).

> Alternativa sem CLI: é possível publicar direto pelo Visual Studio
> (botão direito no projeto `MeetingAgent.Web` → **Publish** → **Azure App Service**)
> ou pela extensão **Azure App Service** do VS Code. Os *App Settings* da
> [etapa 3](#3-configurar-as-variaveis-de-ambiente-secrets) continuam sendo necessários.

---

## 1. Login

```bash
az login
```

## 2. Criar o App Service no plano gratuito

O comando `az webapp up` cria o grupo de recursos, o plano F1 e o app numa única execução.
O nome do app é **global** — escolha um nome único (ele vira o subdomínio).

```bash
az webapp up \
  --name meetingagent-SEUNOME \
  --runtime "DOTNETCORE:10.0" \
  --sku F1 \
  --location brazilsouth \
  --os-type Linux
```

Execute a partir da pasta `MeetingAgent.Web`. Ao final, a URL será:

```
https://meetingagent-SEUNOME.azurewebsites.net
```

> Se o runtime `DOTNETCORE:10.0` ainda não estiver disponível na região, publique
> **self-contained** e faça deploy por zip:
> ```bash
> dotnet publish MeetingAgent.Web -c Release -r linux-x64 --self-contained true -o ./publish
> cd publish && zip -r ../app.zip . && cd ..
> az webapp deploy --name meetingagent-SEUNOME --resource-group <rg> --src-path app.zip --type zip
> ```

## 3. Configurar as variáveis de ambiente (secrets)

Os secrets **não ficam no `appsettings.json`** (lá são apenas placeholders vazios).
O ASP.NET Core sobrescreve qualquer chave de configuração por variável de ambiente
usando o separador `__` (duplo underscore) entre seção e chave.

Defina as *App Settings* no Azure:

```bash
az webapp config appsettings set \
  --name meetingagent-SEUNOME \
  --resource-group <rg> \
  --settings \
    ASPNETCORE_ENVIRONMENT=Production \
    "ConnectionStrings__Default=Host=<host>;Database=<banco>;Username=<usuario>;Password=<senha>;SSL Mode=VerifyFull" \
    "UserAdmin__PublicBaseUrl=https://meetingagent-SEUNOME.azurewebsites.net" \
    "UserAdmin__InitialAdminEmail=<email-do-admin-inicial>"
```

Cadastre `UserAdmin__InitialAdminPassword` direto no portal do Azure (**Settings → Environment variables**),
para que a senha não fique no histórico do shell.

### Variáveis disponíveis

| Variável de ambiente | Obrigatória | Descrição |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Sim | Use `Production`. |
| `ConnectionStrings__Default` | Sim | Connection string do PostgreSQL. Sem ela a aplicação não inicia. Ver [banco de dados](#banco-de-dados). |
| `UserAdmin__PublicBaseUrl` | Sim | URL pública do app; usada nos links de credenciais por e-mail. |
| `UserAdmin__InitialAdminEmail` | Sim, no primeiro deploy | E-mail (login) do administrador inicial. Sem ele o administrador **não é criado** (e a inicialização registra um aviso). |
| `UserAdmin__InitialAdminPassword` | Sim, no primeiro deploy | Senha do administrador inicial. Sem ela o administrador **não é criado** (e a inicialização registra um aviso). Mínimo de 8 caracteres. |
| `OpenAI__ApiKey` | Não | Chave da OpenAI. Sem ela, o app usa geração por template e classificação por palavra-chave. |
| `OpenAI__Model` | Não | Modelo (padrão `gpt-4o-mini`). |
| `Waha__BaseUrl` / `Waha__ApiKey` | Não | Canal WhatsApp via WAHA, que é um serviço **externo** ao App Service (ver [WAHA](#waha-whatsapp)). Sem eles, o envio é apenas logado. |
| `Waha__Session` | Se a sessão do WAHA não se chamar `default` | Nome da sessão no WAHA, usado no envio; o padrão do app é `default`. |
| `Waha__HmacKey` | Sim, para receber mensagens | Segredo do HMAC do webhook do WAHA (`X-Webhook-Hmac`, SHA512). Sem ele o webhook responde `403` (só `Development` aceita sem chave); deve ser o mesmo valor de `WHATSAPP_HOOK_HMAC_KEY` no WAHA. |
| `Smtp__Host` / `Smtp__Username` / `Smtp__Password` / `Smtp__FromAddress` | Não | Canal de e-mail SMTP. Sem eles, o envio é apenas logado. |
| `GoogleCalendar__ServiceAccountJsonPath` | Não | Caminho do JSON da service account (ex.: `/home/data/google-sa.json`, enviado via [Kudu](https://learn.microsoft.com/azure/app-service/resources-kudu)). |

> O arquivo [`.env.example`](.env.example) lista todas as variáveis suportadas (o App Service não lê `.env`; cadastre-as como App Settings).
>
> As chaves seguem exatamente as seções do `appsettings.json`. Exemplo:
> a seção `OpenAI:ApiKey` vira a variável `OpenAI__ApiKey`.

## 4. Acessar

Abra `https://meetingagent-SEUNOME.azurewebsites.net`. O schema é criado e populado
na primeira execução (migrations + seed).

Usuário administrador inicial (criado pelo seed somente se `UserAdmin__InitialAdminEmail` e `UserAdmin__InitialAdminPassword` estiverem definidas):

- **Login:** o e-mail que você configurou em `UserAdmin__InitialAdminEmail`.
- **Senha:** a que você configurou em `UserAdmin__InitialAdminPassword`.

> Troque a senha no primeiro acesso. O seed só cria o administrador quando o usuário
> ainda não existe; alterar a variável depois não muda a senha de uma conta já criada.
> Mantenha a senha apenas nas App Settings do Azure, nunca no repositório.

## WAHA (WhatsApp)

O WAHA **não faz parte do App Service**: é um serviço externo, hospedado por você, cuja
instância (com sessão iniciada e QR escaneado) é informada ao app pelas App Settings
`Waha__BaseUrl`, `Waha__ApiKey` e `Waha__HmacKey`. O webhook da sessão do WAHA deve apontar
para `https://meetingagent-SEUNOME.azurewebsites.net/webhooks/whatsapp`.

Sem `Waha__BaseUrl` e `Waha__ApiKey`, o canal WhatsApp fica em **modo log**: as mensagens
são registradas, mas não enviadas, e o restante do fluxo continua funcionando.

---

## Banco de dados

A aplicação usa um PostgreSQL **externo ao App Service e já existente**; este guia não cobre
como provisioná-lo. Informe a connection string na App Setting `ConnectionStrings__Default`:

```
Host=<host>;Database=<banco>;Username=<usuario>;Password=<senha>;SSL Mode=VerifyFull
```

- O banco precisa aceitar conexões a partir do App Service, e o usuário precisa poder criar
  tabelas nele: as migrations pendentes são aplicadas em toda inicialização, antes do seed.
- `SSL Mode=VerifyFull` exige TLS e valida o certificado do servidor.
- Se o banco estiver inacessível ou uma migration falhar, a aplicação não inicia e o erro
  aparece no log.
- Mantenha a senha apenas nas App Settings do Azure, nunca no repositório.

## Limitações e produção

O plano **F1** é adequado para demonstração, não para produção:

- **60 minutos de CPU/dia** e recursos compartilhados.
- O app **hiberna** após inatividade — a primeira requisição depois disso é lenta (cold start).
- **Sem SSL para domínio próprio** (o subdomínio `*.azurewebsites.net` já vem com HTTPS;
  domínio customizado com certificado exige plano Basic ou superior).
- **Sem escala horizontal.**

Para produção, suba de plano.

## HTTPS atrás do proxy do Azure

O Azure encerra o TLS no front-end e encaminha a requisição ao app via HTTP. O
`Program.cs` habilita `ForwardedHeaders` (`X-Forwarded-Proto`) para que
`UseHttpsRedirection`/`UseHsts` funcionem sem entrar em loop de redirect.
