# PRD — Migração do SQLite para PostgreSQL com Docker

## 1. Objetivo

Substituir completamente o SQLite pelo PostgreSQL como banco de dados da aplicação MeetingAgent, utilizando Docker para provisionamento, execução e persistência do banco.

A implementação deverá contemplar:
- Substituição do provider SQLite pelo Npgsql no Entity Framework Core.
- Configuração do PostgreSQL 18 com imagem Docker Hardened Images (DHI), variante FIPS.
- Provisionamento do banco via Docker Compose.
- Persistência dos dados através de Docker Volume.
- Recriação das migrations para PostgreSQL.
- Adequação dos testes automatizados.
- Atualização das configurações e documentações existentes.
- Remoção definitiva das dependências e implementações exclusivas do SQLite.

## 2. Imagem Docker

Utilizar a imagem PostgreSQL disponibilizada pelo Docker Hardened Images.

**Imagem principal:**

`dhi/postgres:18.7-alpine3.23-fips`

**Tag alternativa:**

`dhi/postgres:18-alpine3.23-fips`

Referência: https://hub.docker.com/hardened-images/catalog/dhi/postgres/images/postgres/alpine-3.23/18-fips

Características:
- PostgreSQL 18.7.
- Alpine Linux 3.23.
- FIPS habilitado.
- Imagem hardened.
- Suporte a CIS e STIG.
- Execução com usuário não root (UID 70).
- Suporte às arquiteturas AMD64 e ARM64.

A versão `18.7-alpine3.23-fips` deverá ser utilizada como padrão para garantir previsibilidade das implantações. A versão sem patch específico poderá ser utilizada apenas quando houver uma decisão explícita de acompanhar atualizações da versão principal.

O Docker Compose deverá referenciar a imagem por meio de variável de ambiente, permitindo atualização controlada.

## 3. Escopo funcional e técnico

### 3.1. Substituição do provider SQLite

Remover a dependência:

- `Microsoft.EntityFrameworkCore.Sqlite`

Adicionar:

- `Npgsql.EntityFrameworkCore.PostgreSQL`

A versão do pacote deverá ser compatível com o Entity Framework Core 10 utilizado pelo projeto.

Atualizar o registro do `AppDbContext` em `DependencyInjection.cs`:

- Substituir `UseSqlite()` por `UseNpgsql()`.
- Utilizar exclusivamente `ConnectionStrings:Default`.
- Remover o fallback `Data Source=meetingagent.db`.
- Não permitir inicialização da aplicação sem uma connection string válida.
- Manter o registro do contexto centralizado na Infrastructure.

Remover completamente:
- `EnsureSqliteDirectoryExists`.
- `SqliteConnectionStringBuilder`.
- Referências ao provider SQLite no código de produção.
- Configurações específicas de armazenamento de arquivos `.db`.

### 3.2. Connection String

A aplicação deverá utilizar uma connection string configurável por variável de ambiente.

Nome da configuração:

`ConnectionStrings__Default`

Formato esperado:

`Host=postgres;Port=5432;Database=meetingagent;Username=${DB_USER};Password=${DB_PASSWORD}`

Requisitos:
- Não armazenar credenciais no código-fonte.
- Não manter credenciais padrão para produção.
- Permitir configurações diferentes por ambiente.
- Utilizar o nome do serviço Docker como host quando a aplicação estiver dentro do Docker Compose.
- Não utilizar `localhost` na comunicação entre containers.

### 3.3. Docker Compose

Atualizar o `deploy/docker-compose.yml` para incluir dois serviços:

1. Aplicação MeetingAgent.
2. Banco PostgreSQL.

O serviço PostgreSQL deverá possuir:

- Imagem `dhi/postgres:18.7-alpine3.23-fips`.
- Variáveis de ambiente para usuário, senha e banco inicial.
- Volume persistente para os dados.
- Healthcheck para verificar a disponibilidade do PostgreSQL.
- Política de reinicialização adequada.
- Rede interna compartilhada com a aplicação.

O armazenamento deverá utilizar um volume nomeado, evitando depender do ciclo de vida do container.

O caminho de persistência deverá respeitar o `PGDATA` disponibilizado pela imagem:

`/var/lib/postgresql/18/data`

O serviço da aplicação deverá:

- Depender do PostgreSQL.
- Utilizar `depends_on` com condição `service_healthy`.
- Receber a connection string por variável de ambiente.
- Continuar utilizando a porta 8080.
- Preservar a configuração existente de secrets e demais volumes necessários.

O PostgreSQL não deverá disponibilizar a porta 5432 publicamente por padrão. O acesso deverá ocorrer pela rede interna do Docker.

### 3.4. Variáveis de ambiente

Atualizar o `.env.example` com as seguintes configurações:

- `POSTGRES_IMAGE`
- `POSTGRES_DB`
- `POSTGRES_USER`
- `POSTGRES_PASSWORD`
- `DB_USER`
- `DB_PASSWORD`
- `ConnectionStrings__Default`, caso a estratégia de configuração adotada exija essa variável explicitamente.

Não duplicar credenciais desnecessariamente: o usuário e a senha configurados no PostgreSQL deverão corresponder aos utilizados pela aplicação.

O arquivo `.env` real deverá permanecer fora do versionamento.

### 3.5. Migrações do Entity Framework Core

As oito migrations existentes foram geradas utilizando o provider SQLite.

Deverá ser realizada a recriação da baseline para PostgreSQL.

Procedimentos:

1. Remover as migrations SQLite existentes.
2. Remover o snapshot antigo.
3. Configurar o provider Npgsql.
4. Gerar uma nova migration inicial para PostgreSQL.
5. Validar o schema gerado.
6. Garantir que todas as tabelas, índices, constraints e relacionamentos sejam recriados corretamente.

A nova baseline deverá contemplar todas as entidades existentes:

**Negócio:**
- Meetings
- Clients
- Conversations
- Messages
- Notifications
- AuditLogs

**Identity:**
- AspNetUsers
- AspNetRoles
- AspNetUserRoles
- AspNetUserClaims
- AspNetRoleClaims
- AspNetUserLogins
- AspNetUserTokens

Preservar os relacionamentos, configurações de índices, owned types e conversões de enums existentes.

Não aproveitar a migração para adicionar novas FKs ou modificar regras de relacionamento.

**Importante:** considerar que o banco PostgreSQL será provisionado inicialmente vazio. Não está contemplada a migração automática de dados existentes do SQLite. Caso sejam identificados dados reais que precisem ser preservados, a importação deverá ser tratada antes da remoção definitiva do banco antigo.

### 3.6. Compatibilidade de tipos e mapeamentos

Revisar os mapeamentos existentes considerando as diferenças entre SQLite e PostgreSQL.

**Datas:**
- Garantir que valores `DateTime` enviados ao PostgreSQL tenham `DateTimeKind.Utc`.
- Revisar as propriedades `DateTime?`.
- Validar a conversão de `DateTimeOffset?` utilizada pelo Identity.
- Garantir compatibilidade com colunas `timestamp with time zone`.
- Revisar consultas e operações de persistência que manipulam datas.

**ProposedRescheduleSlots:**
- Manter inicialmente a conversão atual de `List<DateTime>` para string utilizando ticks separados por `;`.
- Não realizar a alteração para arrays nativos do PostgreSQL nesta implementação.

**Enums:**
- Manter as conversões existentes para string.
- Não utilizar enum nativo do PostgreSQL.

**Booleanos:**
- Validar a conversão para o tipo boolean do PostgreSQL.
- Preservar os valores padrão existentes, incluindo `IsActive = true`.

**Índices e relacionamentos:**
- Preservar todos os índices existentes.
- Garantir a unicidade de `Conversation.MeetingId`.
- Preservar os comportamentos de cascade e restrict.

### 3.7. Inicialização e migrations automáticas

Revisar o `DatabaseSeeder`.

Atualmente, o seeder executa `Database.MigrateAsync()` durante a inicialização da aplicação.

Para esta implementação:

- Manter a aplicação responsável por aplicar migrations automaticamente durante a inicialização, considerando o cenário atual de uma única instância.
- Garantir que as migrations sejam aplicadas antes da execução do seeder.
- Separar conceitualmente a responsabilidade de atualização do schema da criação dos dados iniciais.
- Garantir que falhas na conexão ou na aplicação de migrations impeçam a inicialização normal da aplicação.
- Não executar migrations em paralelo por múltiplas instâncias.

A estratégia deverá permitir uma futura migração para execução de migrations em uma etapa independente de deploy, caso a aplicação passe a trabalhar com múltiplas instâncias.

### 3.8. Database Seeder e usuário administrador

Revisar o `DatabaseSeeder` para eliminar credenciais fixas.

Atualmente existe um administrador inicial:

`admin@meetingagent.local`

A implementação deverá:

- Manter a possibilidade de criação do administrador inicial.
- Obter o email e a senha através de variáveis de ambiente.
- Não armazenar senhas no código-fonte.
- Não registrar senhas em logs.
- Garantir que o administrador não seja recriado caso já exista.
- Preservar a utilização de Argon2 ou do mecanismo de hash já configurado no projeto, sem alterar a política de autenticação.

Atualizar também a documentação `DEPLOY-AZURE.md`, removendo a senha fixa anteriormente documentada.

### 3.9. Testes automatizados

Substituir a estratégia de testes de persistência baseada em SQLite em memória.

Adotar PostgreSQL real através de Testcontainers.

Requisitos:

- Utilizar uma imagem PostgreSQL compatível com o ambiente de produção.
- Executar os testes de persistência utilizando o provider Npgsql.
- Utilizar banco isolado para os testes.
- Garantir que o banco seja inicializado antes dos testes.
- Aplicar migrations ou criar o schema conforme a estratégia definida.
- Garantir a limpeza dos recursos após a execução.
- Não utilizar serviços externos reais além do container necessário para os testes.

Atualizar os nove pontos de utilização de `AppDbContext` e `UseSqlite` em `MeetingRepositoryTests.cs`.

Atualizar `TestingConventions.md`, substituindo a exigência de SQLite em memória por PostgreSQL via Testcontainers para testes de integração de persistência.

Os testes unitários que não dependem de banco de dados deverão continuar sem necessidade de Docker.

### 3.10. Backup e persistência

O PostgreSQL deverá utilizar volume persistente para evitar perda de dados após reinicialização ou recriação do container.

Documentar uma estratégia inicial de backup utilizando `pg_dump`.

Requisitos:
- Permitir backup lógico do banco.
- Permitir restauração a partir de um backup.
- Não armazenar backups dentro do volume de dados do PostgreSQL.
- Não incluir credenciais diretamente nos comandos documentados.
- Documentar os procedimentos básicos de backup e restore.

A automação de backups e políticas de retenção não fazem parte deste PRD.

## 4. Atualização de documentação

Atualizar os seguintes arquivos:

| Arquivo | Alterações |
|---|---|
| `README.md` | Substituir referências SQLite por PostgreSQL. |
| `CLAUDE.md` | Atualizar orientações de desenvolvimento e persistência. |
| `TestingConventions.md` | Atualizar estratégia de testes para Testcontainers. |
| `.specs/features/ai-development-harness/spec.md` | Atualizar referências ao provider. |
| `deploy/docker-compose.yml` | Adicionar serviço PostgreSQL. |
| `deploy/user-data.sh` | Atualizar provisionamento do Docker Compose, se necessário. |
| `DEPLOY-AWS.md` | Atualizar arquitetura e instruções de deploy. |
| `DEPLOY-AZURE.md` | Atualizar configuração de banco e secrets. |
| `.env.example` | Documentar novas variáveis de ambiente. |

Remover referências a:
- SQLite como banco de desenvolvimento.
- Arquivos `meetingagent.db`.
- Diretórios `/data` utilizados exclusivamente para SQLite.
- Configurações `Data Source`.
- Dependências e comandos específicos do SQLite.

## 5. Restrições arquiteturais

A implementação deverá respeitar as seguintes restrições:

- Não modificar Domain.
- Não modificar Application.
- Não alterar regras de negócio.
- Não criar um segundo `DbContext`.
- Não implementar fallback para SQLite.
- Não manter dois providers simultaneamente.
- Não adicionar multi-tenancy.
- Não alterar contratos dos repositórios.
- Não adicionar novas funcionalidades de banco de dados.
- Não modificar o mecanismo de autenticação.
- Não introduzir abstrações desnecessárias para a conexão com o banco.

A implementação deverá permanecer alinhada à arquitetura atual do projeto, mantendo a persistência na Infrastructure.

## 6. Critérios de aceite

A implementação será considerada concluída quando:

- [ ] O projeto não possuir mais dependência de `Microsoft.EntityFrameworkCore.Sqlite`.
- [ ] O projeto utilizar Npgsql compatível com EF Core 10.
- [ ] O `AppDbContext` estiver configurado exclusivamente com PostgreSQL.
- [ ] O Docker Compose inicializar a aplicação e o PostgreSQL.
- [ ] O healthcheck identificar corretamente quando o banco estiver pronto.
- [ ] O banco persistir os dados após reinicialização dos containers.
- [ ] A aplicação conseguir conectar ao PostgreSQL utilizando variáveis de ambiente.
- [ ] Todas as tabelas existentes estiverem presentes na nova baseline.
- [ ] Índices, constraints e relacionamentos estiverem preservados.
- [ ] Os mapeamentos de datas estiverem compatíveis com Npgsql.
- [ ] O DatabaseSeeder funcionar corretamente com PostgreSQL.
- [ ] As credenciais do administrador não estiverem fixas no código.
- [ ] Os testes de persistência utilizarem PostgreSQL via Testcontainers.
- [ ] Os testes existentes forem executados com sucesso.
- [ ] O build completo da solução for executado com sucesso.
- [ ] Não existirem referências residuais ao SQLite na solução e documentação.
- [ ] Os procedimentos de backup e restore estiverem documentados.

## 7. Fora do escopo

Não fazem parte desta implementação:

- Migração automática dos dados existentes do SQLite.
- PostgreSQL gerenciado (RDS, Azure Database ou similares).
- Replicação e alta disponibilidade.
- Cluster PostgreSQL.
- Pool de conexões customizado.
- Otimização avançada de consultas.
- Particionamento de tabelas.
- Novos índices não existentes no modelo atual.
- Alterações de domínio ou regras de negócio.
- Automação de backups e retenção.
- Implementação de observabilidade avançada.

## 8. Resultado esperado

Ao finalizar, o MeetingAgent deverá utilizar exclusivamente PostgreSQL 18.7 como banco de dados, provisionado através de Docker Compose e com persistência em volume Docker.

O Entity Framework Core deverá continuar sendo a camada de acesso a dados, utilizando Npgsql como provider.

O ambiente local e os ambientes de deploy deverão possuir configurações consistentes, sem dependência de arquivos SQLite ou configurações específicas do provider anterior.

A aplicação deverá conseguir inicializar o banco, aplicar suas migrations e executar o seeder sem intervenção manual.
