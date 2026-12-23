# Migração do SQLite para PostgreSQL com Docker Specification

**Approved**: 2026-12-23 - user: "1. a 2. sim"

## Problem Statement

O MeetingAgent persiste em SQLite (arquivo `.db`), que não suporta múltiplas instâncias nem concorrência de escrita adequada, e o e-mail do administrador inicial está fixo no código. A aplicação passa a usar PostgreSQL, provisionado por Docker Compose com volume nomeado, mantendo EF Core como camada de acesso a dados. Fonte dos requisitos: `prd.md` desta pasta, ajustado pelas decisões da seção Differences from the source.

## Goals

- [ ] `AppDbContext` configurado só com Npgsql; nenhuma referência a SQLite no código de produção, na configuração e na documentação.
- [ ] Baseline única de migration para PostgreSQL cobrindo as 6 tabelas de negócio e as 7 do Identity.
- [ ] `docker compose up` sobe aplicação e PostgreSQL, com healthcheck e dados persistidos em volume nomeado.
- [ ] Migrations aplicadas antes do seed; falha impede a inicialização; administrador inicial configurado só por variáveis de ambiente.
- [ ] Todos os testes automatizados em SQLite em memória, sem exigir Docker, e `dotnet test` completo verde; a baseline é conferida no PostgreSQL do compose.

## Out of Scope

| Feature | Reason |
| ------- | ------ |
| Migração dos dados existentes do SQLite | PRD 3.5 e 7: o banco nasce vazio |
| PostgreSQL gerenciado, replicação, cluster, pool customizado, particionamento, novos índices | PRD seção 7 |
| Automação de backup e retenção | PRD 3.10: só o procedimento manual é documentado |
| Arrays nativos, enum nativo e FKs novas | PRD 3.5 e 3.6: conversões atuais preservadas |
| Migrations em etapa de deploy independente | PRD 3.7: só não pode ser impedida no futuro |
| `deploy/user-data.sh` e `DEPLOY-AWS.md` | Não existem no repositório; o AWS foi removido na reorganização anterior. Decisão do desenvolvedor |
| Testes automatizados em PostgreSQL e Testcontainers | Decisão do desenvolvedor: todos os testes ficam em SQLite; só a aplicação usa PostgreSQL e Docker |
| Caractere nulo (U+0000) em textos recebidos | PostgreSQL o rejeita; nenhum caso real foi observado |
| Reentrega de mensagem do WhatsApp quando o banco fica fora por mais tempo que as tentativas automáticas | Risco aceito pelo desenvolvedor; fica para outra tarefa |
| Alterar Domain, regras de negócio, contratos de repositório e autenticação | PRD seção 5 |

---

## Assumptions & Open Questions

| Assumption / decision | Chosen default | Rationale | Confirmed? |
| --- | --- | --- | --- |

**Open questions:** none - all resolved or logged above. As decisões estão em Answers, nos critérios e em Differences from the source.

## Must never

| # | Must never | Criterion |
| --- | --- | --- |
| N1 | Perder dados ao recriar os containers | PG-31 |
| N2 | Perder ou rejeitar uma mensagem de cliente ou um evento de agenda por exceder o tamanho da coluna | PG-16 |
| N3 | Expor a senha do administrador em código, log ou mensagem de erro | PG-23 |
| N4 | Alterar a conta de um administrador já existente | PG-20 |
| N5 | Atender requisições com o schema desatualizado ou ausente | PG-18 |
| N6 | Expor o banco na rede pública pelo compose | PG-30 |

## External behavior

| Behavior relied on | Verified by | Evidence |
| --- | --- | --- |
| `postgres:19.0-alpine3.25` usa `PGDATA=/var/lib/postgresql/19/docker` e declara volume em `/var/lib/postgresql` | sandbox | 2026-12-23, `docker image inspect` |
| Durante o initdb o servidor temporário da imagem não escuta em TCP; `pg_isready` por TCP só responde com o servidor definitivo | sandbox | 2026-12-23, leitura do `docker-entrypoint.sh` da imagem (`listen_addresses=''`) |
| Npgsql rejeita `DateTime` não-Utc em `timestamptz` | doc | https://www.npgsql.org/doc/types/datetime.html |
| PostgreSQL rejeita texto maior que `varchar(n)`; `text` não tem limite declarado | doc | https://www.postgresql.org/docs/current/datatype-character.html |
| `timestamptz` tem resolução de microssegundo | doc | https://www.postgresql.org/docs/current/datatype-datetime.html |
| `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 exige EF Core >= 10.0.15 | sandbox | 2026-12-23, leitura do nuspec no nuget.org |

## Answers

- Q1 Versão do PostgreSQL (2026-12-18): "PG 19 em tudo" - criteria PG-26
- Q2 Arquivos de deploy (2026-12-18): "Criar só o compose" - criteria PG-25; Out of Scope
- Q3 E-mail do administrador (2026-12-18): "UserAdmin__InitialAdminEmail" - criteria PG-19, PG-21
- Q4 Testes em SQLite (2026-12-18): "Manter o Sqlite para testes" - criteria PG-35, PG-38; Out of Scope
- Q5 Textos acima do limite: "Coluna text sem limite (Recommended)" - criteria PG-16
- Q6 Imagem do banco: "postgres:19.0-alpine3.25 (Recommended)" - criteria PG-26
- Q7 Banco com `dotnet run`: "Override versionado (Recommended)" - criteria PG-33
- Q8 `deploy-azure.md`: "Reescrever a seção de banco (Recommended)" - criteria PG-45
- Q9 E-mail do administrador e RG-ADM.5 atualizada (2026-12-23): "1. sim" - criteria PG-19, PG-21, PG-46
- Q10 `DatabaseSeederTests` em PostgreSQL (2026-12-23): "2. não" - criteria PG-35; Out of Scope
- Q11 Só credenciais `POSTGRES_*`, sem `DB_USER` e `DB_PASSWORD` (2026-12-23): "3. não" - criteria PG-29, PG-32
- Q12 Lista N1 a N6 do que nunca pode acontecer (2026-12-23): "4. sim" - criteria PG-16, PG-18, PG-20, PG-23, PG-30, PG-31
- Q13 Testes e risco de queda longa do banco (2026-12-23): "1. não, todos os testes devem ficar em sqlite, apenas a apliação em postgres+ docker" - criteria PG-35, PG-36, PG-37, PG-38, PG-39, PG-44; Out of Scope
- Q14 Perda de mensagem em queda longa do banco e aprovação da spec ajustada e das etapas (2026-12-23): "1. a 2. sim" - criteria PG-18; Out of Scope

## User Stories

### P1: Provider PostgreSQL e configuração ⭐ MVP

**User Story**: Como operador, quero que a aplicação use apenas PostgreSQL configurado por variável de ambiente, para rodar sem arquivo de banco e sem credenciais no código.

**Acceptance Criteria**:

1. **PG-01** The system SHALL referenciar `Npgsql.EntityFrameworkCore.PostgreSQL` e nenhuma referência a `Microsoft.EntityFrameworkCore.Sqlite` em `MeetingAgent.Infrastructure.csproj`.
2. **PG-02** WHEN `AddInfrastructure` recebe `ConnectionStrings:Default` preenchida THEN the system SHALL registrar `AppDbContext` com o provider `Npgsql.EntityFrameworkCore.PostgreSQL`.
3. **PG-03** IF `ConnectionStrings:Default` está ausente ou em branco THEN the system SHALL lançar `InvalidOperationException` em `AddInfrastructure`, citando `ConnectionStrings:Default`, sem expor credenciais e sem fallback.
4. **PG-04** The system SHALL NOT conter `UseSqlite`, `EnsureSqliteDirectoryExists`, `SqliteConnectionStringBuilder` nem `Data Source` em `MeetingAgent.*` (código e `appsettings*.json`).
5. **PG-05** The system SHALL NOT conter valor padrão de `ConnectionStrings:Default` com usuário ou senha em `appsettings*.json`.

**Independent Test**: `dotnet build` verde; teste de `AddInfrastructure` sem connection string lança a exceção.

---

### P1: Baseline de migration e mapeamentos ⭐ MVP

**User Story**: Como desenvolvedor, quero uma migration inicial para PostgreSQL equivalente ao modelo atual, para provisionar o schema sem diferenças.

**Acceptance Criteria**:

1. **PG-06** The system SHALL conter uma única migration (`InitialCreate`) e o `AppDbContextModelSnapshot` do Npgsql, sem as oito migrations SQLite.
2. **PG-07** WHEN as migrations são aplicadas a um banco vazio THEN the system SHALL criar as tabelas `Meetings`, `Clients`, `Conversations`, `Messages`, `Notifications`, `AuditLogs`, `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetRoleClaims`, `AspNetUserLogins` e `AspNetUserTokens`.
3. **PG-08** The system SHALL criar um índice único em `Conversations.MeetingId` e os índices de `Meetings.ImplanterUserId` e `Meetings.ScheduledAtUtc`, além dos demais índices que o modelo atual declara.
4. **PG-09** WHEN uma reunião com conversa é excluída THEN the system SHALL excluir a conversa e as mensagens em cascata; WHEN um cliente com reunião é excluído THEN the system SHALL rejeitar a exclusão (restrict).
5. **PG-10** The system SHALL armazenar `DateTime` e `DateTime?` em colunas `timestamp with time zone` e `LockoutEnd` em `timestamp with time zone`.
6. **PG-11** WHEN um `DateTime` com `Kind` Utc é gravado e lido em cada entidade com datas THEN the system SHALL devolver o mesmo instante, com precisão de microssegundo e `Kind` Utc.
7. **PG-12** WHEN `ProposedRescheduleSlots` é gravado e lido THEN the system SHALL preservar os instantes na coluna de texto de ticks separados por `;`.
8. **PG-13** The system SHALL armazenar enums como texto (`Status`, `Channel` e demais conversões atuais) e nunca como tipo enum do PostgreSQL.
9. **PG-14** The system SHALL armazenar booleanos como `boolean` e `AspNetUsers.IsActive` com default `true`.
10. **PG-15** The system SHALL NOT adicionar FKs, índices ou tabelas que o modelo atual não declara.
11. **PG-16** The system SHALL armazenar como `text`, sem limite, `Message.Content` e `ActionTaken`; `Meeting.Title`, `MeetingType`, `Description`, `MeetingLink` e `ExternalCalendarEventId`; os textos de `Meeting.Context`; `ContactName`, `CompanyName`, `Email` e `PhoneNumber` de `Client`; `Notification.Message`; e `AuditLog.Details`.

**Independent Test**: subir o compose e inspecionar `information_schema` e `pg_indexes`, gravando e lendo registros pela aplicação.

---

### P1: Inicialização, migrations e administrador ⭐ MVP

**User Story**: Como operador, quero que a aplicação migre o schema e crie o administrador inicial na subida, sem credenciais no código.

**Acceptance Criteria**:

1. **PG-17** WHEN a aplicação inicia THEN the system SHALL aplicar as migrations pendentes antes de executar o seed, em um componente de migração separado do `DatabaseSeeder`.
2. **PG-18** IF o banco está inacessível ou uma migration falha THEN the system SHALL propagar a exceção e interromper a inicialização, sem executar o seed.
3. **PG-19** WHERE `UserAdmin:InitialAdminEmail` e `UserAdmin:InitialAdminPassword` estão preenchidos, WHEN não existe usuário com esse e-mail THEN the system SHALL criar o administrador com esse e-mail, a senha informada e o papel `Administrator`.
4. **PG-20** IF já existe usuário com o e-mail configurado THEN the system SHALL manter a conta como está, sem alterar a senha.
5. **PG-21** IF o e-mail ou a senha do administrador inicial não está configurado THEN the system SHALL não criar o administrador e registrar um aviso que cita a opção ausente e não contém a senha.
6. **PG-22** The system SHALL NOT conter `admin@meetingagent.local` nem senha no código de `MeetingAgent.*`.
7. **PG-23** IF a criação do administrador falha no Identity THEN the system SHALL lançar `InvalidOperationException` sem incluir a senha na mensagem.
8. **PG-24** The system SHALL manter o hash e a política de senha do Identity já configurados.

**Independent Test**: testes do seed em SQLite em memória, com o schema criado pelo teste, e opções preenchidas, ausentes e usuário pré-existente.

---

### P1: Docker Compose com persistência ⭐ MVP

**User Story**: Como operador, quero subir aplicação e banco com um comando, com dados que sobrevivem a reinícios.

**Acceptance Criteria**:

1. **PG-25** The system SHALL fornecer `deploy/docker-compose.yml` com os serviços `app` (build pelo `Dockerfile` da raiz, porta 8080) e `postgres`.
2. **PG-26** The system SHALL referenciar a imagem do banco por `${POSTGRES_IMAGE}`, com padrão `postgres:19.0-alpine3.25`, e obter `POSTGRES_DB`, `POSTGRES_USER` e `POSTGRES_PASSWORD` do `.env`, sem valores padrão de senha no arquivo.
3. **PG-27** The system SHALL declarar um volume nomeado montado em `/var/lib/postgresql` e uma rede compartilhada por `app` e `postgres`.
4. **PG-28** The system SHALL declarar healthcheck com `pg_isready` por TCP (`-h 127.0.0.1`) e `restart: unless-stopped` no `postgres`.
5. **PG-29** The system SHALL declarar `depends_on` do `app` com `condition: service_healthy` e entregar `ConnectionStrings__Default` com `Host=postgres`, `Username=${DB_USER}` e `Password=${DB_PASSWORD}`.
6. **PG-30** The system SHALL NOT publicar a porta 5432 no `docker-compose.yml`.
7. **PG-31** WHEN `docker compose down` e `up` rodam sem `-v` THEN the system SHALL manter os dados gravados antes.
8. **PG-32** The system SHALL listar em `.env.example` `POSTGRES_IMAGE`, `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `DB_USER`, `DB_PASSWORD` e `UserAdmin__InitialAdminEmail`, informar que `DB_USER` e `DB_PASSWORD` devem ter os mesmos valores de `POSTGRES_USER` e `POSTGRES_PASSWORD`, e SHALL NOT conter a variável antiga com `Data Source`.
9. **PG-33** WHERE o override opcional `deploy/docker-compose.dev.yml` é usado the system SHALL publicar o banco somente em `127.0.0.1:5432`.
10. **PG-34** WHEN o seed roda uma segunda vez THEN the system SHALL manter um único administrador e um registro por papel.

**Independent Test**: `docker compose config` válido; subir o stack, gravar, reiniciar e ler.

---

### P1: Testes automatizados em SQLite ⭐ MVP

**User Story**: Como desenvolvedor, quero que todos os testes continuem em SQLite em memória, para rodá-los sem Docker.

**Acceptance Criteria**:

1. **PG-35** The system SHALL manter `MeetingRepositoryTests`, `DatabaseSeederTests`, `NotificationAppServiceTests`, `AudioPrivacyModelTests`, `NotificationServiceTests` e `UserAdminServiceTests` em SQLite em memória.
2. **PG-36** The system SHALL NOT referenciar Testcontainers nem abrir conexão com PostgreSQL no projeto de testes.
3. **PG-37** The system SHALL referenciar `Microsoft.EntityFrameworkCore.Sqlite` somente em `MeetingAgent.Tests.csproj`.
4. **PG-38** WHEN `dotnet test` roda com o Docker desligado THEN the system SHALL concluir todos os testes com sucesso.
5. **PG-39** WHEN a baseline é aplicada ao PostgreSQL do compose THEN the system SHALL apresentar as tabelas, os índices, as FKs e os tipos de PG-07 a PG-16, conferidos por consulta ao catálogo do banco antes da conclusão.

**Independent Test**: `dotnet test` com o Docker desligado; consulta ao catálogo com o compose no ar.

---

### P2: Documentação e backup

**User Story**: Como operador, quero a documentação coerente com PostgreSQL e o procedimento de backup.

**Acceptance Criteria**:

1. **PG-40** The system SHALL NOT mencionar SQLite, `meetingagent.db`, `/home/data` de banco ou `Data Source` em `README.md`, `CLAUDE.md`, `deploy-azure.md`, `.env.example`, `.gitignore`, `.dockerignore` e `.claude/rules/TestingConventions.md`, exceto a ressalva dos testes mantidos em SQLite.
2. **PG-41** The system SHALL atualizar `.specs/features/ai-development-harness/spec.md` para o provider PostgreSQL.
3. **PG-42** The system SHALL documentar backup com `pg_dump -Fc` e restore com `pg_restore --clean --if-exists`, com o `app` parado durante o restore, gravando o arquivo fora do volume do banco e sem senha nos comandos.
4. **PG-43** The system SHALL remover a senha do administrador do `deploy-azure.md` e documentar `UserAdmin__InitialAdminEmail`.
5. **PG-44** The system SHALL manter em `TestingConventions.md` os testes de repositório em SQLite em memória e registrar que a aplicação usa PostgreSQL.
6. **PG-45** The system SHALL reescrever a seção de banco do `deploy-azure.md` para um PostgreSQL externo já existente, informado por App Settings, sem ensinar a provisioná-lo.
7. **PG-46** The system SHALL atualizar RG-ADM.5 em `regras-negocio.md` e o `README.md` para o e-mail do administrador vindo de `UserAdmin:InitialAdminEmail`.

**Independent Test**: `git grep -i sqlite`, sem contar `docs/planos/` e `.specs/`, limitado ao projeto de testes e à ressalva documentada.

---

## Differences from the source

Só o que o `prd.md` diz e este spec muda; cada item foi decidido pelo desenvolvedor na conversa.

| PRD says | Spec does | Confirmed |
| -------- | --------- | --------- |
| PostgreSQL 18.7, `dhi/postgres:18.7-alpine3.23-fips` | `postgres:19.0-alpine3.25` pública, sem FIPS nem hardening DHI | y - Q1, Q6 |
| PGDATA `/var/lib/postgresql/18/data` | Volume em `/var/lib/postgresql` | y - caminho da imagem escolhida em Q6 |
| Preservar os mapeamentos existentes | `HasMaxLength` removido das colunas de PG-16 | y - Q5 |
| Regras de negócio inalteradas | RG-ADM.5 deixa de fixar `admin@meetingagent.local`; sem e-mail configurado o administrador não é criado | y - Q3, Q9 |
| `deploy/user-data.sh` e `DEPLOY-AWS.md` atualizados | Não existem; não criados | y: "Criar só o compose" |
| `DEPLOY-AZURE.md` | Arquivo real `deploy-azure.md` | y: verificado |
| Não modificar Application | `UserAdminOptions` (Application) ganha `InitialAdminEmail` | y: "UserAdmin__InitialAdminEmail" |
| Atualizar os nove usos em `MeetingRepositoryTests.cs`; sem SQLite residual; sem dois providers | Nenhum teste migra; os pacotes do SQLite ficam só no projeto de testes | y: Q13 |

## Sources

- `prd.md` desta pasta: requisitos, restrições e critérios de aceite.
- Respostas do desenvolvedor na conversa de planejamento (2026-12-18): compose apenas, `UserAdmin__InitialAdminEmail`, testes parciais em SQLite, PostgreSQL 19 `19.0-alpine3.25`.
- Código inspecionado: `DependencyInjection.cs`, `DatabaseSeeder.cs`, `Program.cs`, `MeetingConfiguration.cs`, `ApplicationUserConfiguration.cs`, `Dockerfile`, `.env.example`, `deploy-azure.md`, testes de persistência.

---

## Success Criteria

- [ ] `dotnet build MeetingAgent.slnx` e `dotnet test` completos verdes com Docker desligado.
- [ ] `docker compose --env-file .env -f deploy/docker-compose.yml up` sobe app e banco saudáveis, migra, semeia e persiste após reinício.
- [ ] `git grep -i sqlite`, sem contar `docs/planos/` e `.specs/`, só encontra o projeto de testes e a ressalva documentada.
