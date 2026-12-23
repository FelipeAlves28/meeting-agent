# AI Development Harness Specification

**Approved**: 2026-12-16 - user: "aprovado"

## Problem Statement

O repositório não tem instruções de projeto para o Claude Code: não existe `CLAUDE.md` e `.claude/` está no `.gitignore`. A IA decide arquitetura, nomes e testes sem regras versionadas. O harness registra as convenções reais do MeetingAgent, conforme `prd.md`, para que a IA as siga e para que o time as revise.

## Goals

- [ ] `CLAUDE.md` na raiz e seis arquivos em `.claude/rules/` versionados no git.
- [ ] Cada regra documentada reflete o código atual verificado (csproj, pastas, testes), sem contradição entre arquivos.
- [ ] Zero arquivo de código, teste ou configuração de build alterado.

## Out of Scope

| Feature | Reason |
| ------- | ------ |
| Criar projetos, solução, pastas ou testes do PRD §3 e §12 | O repositório já tem a solução `MeetingAgent.slnx`, cinco projetos e testes; a feature só documenta |
| Adotar FluentValidation, `Validators/`, `Endpoints/`, `Components/`, `Extensions/` | Não existem no código; escolha "Código real"; PRD §13 proíbe biblioteca sem justificativa |
| Criar `.claude/skills/tlc-spec-driven/` no repositório | A skill vive em `~/.claude/skills/`; escolha "Código real" |
| Reorganizar Domain em `Entities/`, `Enums/`..., repositórios em `Repositories/<Módulo>/`, ou Tests em `Domain/Application/Infrastructure/Web` | Refatora código; as regras documentam a estrutura real |
| Refatorar os usos de Infrastructure na Web fora de `Program.cs` (`AccountController`, `UsersController`, `ForcePasswordChangeFilter`, `WhatsAppWebhookController`) | A correção do código existente é feature separada |
| Renomear testes existentes | Convenção documentada é a já usada |
| Editar o `CLAUDE.md` global do usuário | Fora do repositório |
| Medir se implementações futuras da IA respeitam as regras (PRD §12) | Só observável em trabalho futuro |

---

## Assumptions & Open Questions

| Assumption / decision | Chosen default | Rationale | Confirmed? |
| --------------------- | -------------- | --------- | ---------- |
| Fonte | `prd.md` desta pasta (cópia do PRD informado em 2026-12-16); substitui o PRD anterior | Usuário pediu reescrever a spec com este PRD | y |
| Nome dos projetos e solução | `MeetingAgent.*` e `MeetingAgent.slnx` | Código real; PRD cita `.sln` | y (fato do código) |
| PRD vs código | Regras refletem o código real; itens do PRD sem correspondência no código ficam fora | Usuário escolheu "Código real" | y |
| Pasta das specs | `.specs/features/<feature>/` (PRD §9 usa `.spec/feature/{feature-name}/`) | Usuário escolheu manter `.specs/features/` | y |
| Versionar spec e PRD | `spec.md` e `prd.md` da feature são commitados com a feature | Pedido do usuário em 2026-12-16 | y |
| Versionar regras | `.gitignore` libera só `.claude/rules/` | Escolha anterior do usuário "Liberar só .claude/rules/" | y |
| Estrutura do Domain | Por módulo de negócio, como existe | Escolha anterior "Documentar a estrutura real" | y |
| Contratos de repositório | `Domain/Repositories/` plano (`IMeetingRepository`, `INotificationRepository`); implementação no módulo de Infrastructure (`Infrastructure/Meetings/MeetingRepository.cs`) | Código inspecionado; PRD §8 prevê `Repositories/<Módulo>/` | y (fato do código) |
| Padrão de nome de teste | `MethodName_WhenScenario_ShouldResult` | Escolha anterior; é o padrão dos testes existentes | y |
| Testes por módulo | `tests/MeetingAgent.Tests/<Módulo>/`, com `Fakes/` onde há; Tests não referencia Web | Código inspecionado; PRD §4.5 prevê pastas por camada | y (fato do código) |
| Web acessa Infrastructure | Só em `Program.cs`; sem exceções listadas | Escolha anterior "Proibir sem exceções"; PRD §4.4 "não acessar diretamente os repositórios" | y |
| "Casos de uso" | São os serviços de `MeetingAgent.Application` (`*Service`, `*AppService`) | Nenhuma classe `*UseCase` no código | y (fato do código) |
| Web | ASP.NET Core MVC + Razor, sem `Endpoints/`, `Components/` nem `Extensions/` | `MeetingAgent.Web` tem Controllers/Views/Models | y (fato do código) |
| Fluxo de desenvolvimento | Passos derivados do PRD §6.3, §9 e §10 (prd e spec, tlc-spec-driven, testes, commit); o fluxo global do usuário continua valendo | PRD §6.1 pede o fluxo sem enumerá-lo | n (decisão técnica proposta) |
| Cobertura | Sem limite numérico; rodar testes relacionados e `dotnet test` completo | Código: só `coverlet.collector`, sem limiar configurado; PRD §6.2 não fixa número | y (fato do código) |
| Idioma | Prosa em português, identificadores e títulos de seção em inglês | README e `regras-negocio.md` estão em português | y |
| Carregamento pelo Claude Code | Arquivos `.claude/rules/*.md` sem frontmatter `paths`; `CLAUDE.md` os referencia por link | Mecanismo do Claude Code para regras de projeto | y |

**Open questions:** none - the only default not yet confirmed is "Fluxo de desenvolvimento", presented for correction at approval.

Dimensions sweep (Medium): remaining dimensions N/A because the feature entrega apenas documentação Markdown, sem entrada de usuário, estado, concorrência ou dependência externa.

---

## User Stories

### P1: Ponto de entrada e estrutura versionada ⭐ MVP

**User Story**: As a desenvolvedor, I want `CLAUDE.md` e `.claude/rules/` versionados so that qualquer clone do repositório entrega as mesmas instruções ao Claude Code.

**Why P1**: Sem os arquivos versionados não há harness.

**Acceptance Criteria**:

1. The system SHALL contain exactly six files in `.claude/rules/`: `Architecture.md`, `DependencyRules.md`, `DevelopmentPrinciples.md`, `DirectoryStructure.md`, `NamingConventions.md`, `TestingConventions.md`.
2. The system SHALL contain `CLAUDE.md` at the repository root with the sections `Descrição`, `Tecnologias`, `Arquitetura`, `Estrutura`, `Regras`, `Comandos` and `Fluxo de desenvolvimento`.
3. The `Tecnologias` section of `CLAUDE.md` SHALL list .NET 10, ASP.NET Core MVC with Razor, Entity Framework Core with PostgreSQL (Npgsql) and xUnit, and SHALL NOT list FluentValidation.
4. The `Estrutura` section of `CLAUDE.md` SHALL list the five projects (`Domain`, `Application`, `Infrastructure`, `Web`, `Tests`) in one line each and link `DirectoryStructure.md` for the folder trees.
5. The `Regras` section of `CLAUDE.md` SHALL link each of the six rule files.
6. The `Comandos` section of `CLAUDE.md` SHALL list `dotnet build MeetingAgent.slnx`, `dotnet test` and `dotnet run --project src/MeetingAgent.Web --launch-profile http`.
7. The `Fluxo de desenvolvimento` section of `CLAUDE.md` SHALL state that the spec-driven process (`tlc-spec-driven`) guides each new feature using the documents in `.specs/features/<feature>/`, and that the global workflow of the user remains in force.
8. The `Fluxo de desenvolvimento` section of `CLAUDE.md` SHALL state that the `spec.md` created for a feature and a copy of the PRD informed by the user (when there is one), saved as `prd.md` in the same folder, are committed with the feature.
9. The `Fluxo de desenvolvimento` section of `CLAUDE.md` SHALL state that commits follow Conventional Commits and branches follow `<type>/<description>` with preferably 4 to 5 words in the description.
10. `CLAUDE.md` SHALL NOT exceed 100 lines.
11. WHEN `git check-ignore` runs on a file in `.claude/rules/` THEN the system SHALL report it as not ignored, and `.claude/settings.local.json` SHALL remain ignored.

**Independent Test**: Clonar o branch, listar `.claude/rules/` e `CLAUDE.md`; `git status` mostra os arquivos como rastreáveis.

---

### P1: Arquitetura e dependências

**User Story**: As a desenvolvedor, I want a arquitetura e as referências permitidas documentadas so that a IA não viole camadas.

**Why P1**: É o núcleo do PRD (§4 e §5).

**Acceptance Criteria**:

1. `Architecture.md` SHALL have one section per project (`Domain`, `Application`, `Infrastructure`, `Web`, `Tests`) listing the contents and rules of PRD §4.1 to §4.5.
2. `Architecture.md` SHALL state the principles of Onion Architecture and DDD and that business rules are concentrated in Domain.
3. `Architecture.md` SHALL state that Web is ASP.NET Core MVC + Razor, that frontend and backend run in the same process, and that no microservice or independent frontend application is created.
4. `Architecture.md` SHALL state that inbound webhooks live in `MeetingAgent.Web/Webhooks` as controllers of the same monolith.
5. `DependencyRules.md` SHALL contain a table of allowed project references equal to the csproj files: Domain none; Application → Domain; Infrastructure → Domain, Application; Web → Application, Infrastructure; Tests → Domain, Application, Infrastructure.
6. `DependencyRules.md` SHALL state that Web files use Infrastructure only in `Program.cs` and reach use cases through Application interfaces, with no exceptions.
7. `DependencyRules.md` SHALL forbid circular references and require user approval for any `ProjectReference` outside the table.
8. `DependencyRules.md` SHALL state that Domain has no `ProjectReference` and no `PackageReference`.
9. `DependencyRules.md` SHALL state that Domain and Application do not depend on Web and Infrastructure does not depend on Web.

**Independent Test**: Comparar a tabela de `DependencyRules.md` com os `ProjectReference` dos cinco csproj.

---

### P1: Convenções de código, pastas e testes

**User Story**: As a desenvolvedor, I want nomes, pastas e testes documentados como o código os usa so that código novo seja consistente com o existente.

**Why P1**: PRD §6.2, §7, §8 e §11.

**Acceptance Criteria**:

1. `DirectoryStructure.md` SHALL document the Domain by business module (`Auditing`, `Clients`, `Common`, `Conversations`, `Identity`, `Meetings`, `Notifications`, `Repositories`) and state that new type-based folders are created only when needed.
2. `DirectoryStructure.md` SHALL document Application by module with `Dtos/` subfolders, Infrastructure by responsibility, Web as MVC (`Controllers`, `Views/<Controller>`, `Views/Shared`, `Models`, `Filters`, `Middleware`, `Webhooks`, `Infrastructure`, `wwwroot/css|js|img`) and Tests mirroring the module folders with `Fakes/`.
3. `DirectoryStructure.md` SHALL state that repository contracts live in `Domain/Repositories/`, implementations live in the Infrastructure module folder, and generic repositories are not created without real need.
4. `DirectoryStructure.md` SHALL state that empty or generic folders are not created, and SHALL document `.specs/features/<feature>/` holding `spec.md` and `prd.md`.
5. `NamingConventions.md` SHALL contain the table of PRD §7 (PascalCase for classes, methods, properties, enums, constants and folders; `IPascalCase` for interfaces; camelCase for variables and parameters; `MeetingAgent.Name` for projects).
6. `NamingConventions.md` SHALL contain rows for: entity, repository (`I<Name>Repository` / `<Name>Repository`), service (`<Name>Service`, `I<Name>AppService`), DTO (`<Name>Dto`), ViewModel (`<Name>ViewModel`), controller (`<Name>Controller`), view and partial (`_` prefix), options (`<Name>Options`), private field (`_camelCase`) and tests (pointing to `TestingConventions.md`).
7. `TestingConventions.md` SHALL state xUnit 2.9.3, no mocking library, hand-written fakes (`Fake` prefix) and in-memory SQLite for repository tests, while the application uses PostgreSQL.
8. `TestingConventions.md` SHALL define the test name `MethodName_WhenScenario_ShouldResult` with the example `ClassifyAsync_WhenMessageAgrees_ShouldReturnConfirm` and the location `tests/MeetingAgent.Tests/<Module>/<Class>Tests.cs`.
9. `TestingConventions.md` SHALL require tests that are independent, deterministic and free of real external services, and SHALL require running the tests related to the change and the full `dotnet test` before reporting completion.
10. `TestingConventions.md` SHALL state that no numeric coverage threshold is configured and that tests for Web endpoints and middlewares do not exist in the test project today.
11. `DevelopmentPrinciples.md` SHALL contain the sections `YAGNI`, `KISS`, `DRY`, `Single Responsibility`, `Separation of Concerns` and `Soluções simples`.
12. `DevelopmentPrinciples.md` SHALL state that no pattern, abstraction, interface, layer or library is added without technical justification.

**Independent Test**: Escolher cinco arquivos reais (uma entidade, um repositório, um serviço, um DTO, um teste) e confirmar que o nome e o local seguem as regras.

---

### P2: Consistência do harness

**User Story**: As a mantenedor, I want regras sem contradição nem duplicação so that a IA receba uma instrução única por assunto.

**Why P2**: PRD §6.1 e §13 (sem regras duplicadas entre `CLAUDE.md` e Rules).

**Acceptance Criteria**:

1. The system SHALL define each rule topic in exactly one file: the test name pattern only in `TestingConventions.md`, the project reference table only in `DependencyRules.md`, and the folder trees only in `DirectoryStructure.md`.
2. IF a rule file or `CLAUDE.md` needs content owned by another file THEN it SHALL link that file instead of repeating the content.
3. The change SHALL add or modify only `CLAUDE.md`, `.gitignore`, `.claude/rules/*.md` and `.specs/**`.
4. The change SHALL include `.specs/features/ai-development-harness/spec.md` and `.specs/features/ai-development-harness/prd.md`, the latter being a copy of the PRD informed by the user.
5. WHEN `dotnet build MeetingAgent.slnx` and `dotnet test` run THEN the system SHALL finish with zero errors and zero failed tests.

**Independent Test**: `git diff --name-only master...HEAD` lista só os caminhos permitidos; build e testes passam.

---

## Edge Cases

- IF o `.gitignore` liberar `.claude/rules/` por padrão amplo THEN `.claude/settings.local.json` SHALL continuar ignorado (critério P1 Ponto de entrada 11).
- IF um arquivo de regra citar uma pasta ou tipo que não existe no código THEN the Verifier SHALL record it as a finding, because P1 Arquitetura AC 5 and P1 Convenções AC 1-3 are checked against the csproj files and the folder tree.

---

## Requirement Traceability

| Requirement ID | Story | Phase | Status |
| -------------- | ----- | ----- | ------ |
| HARN-01 | P1: Ponto de entrada (AC 1) | Execute | Pending |
| HARN-02 | P1: Ponto de entrada (AC 2-6) | Execute | Pending |
| HARN-03 | P1: Ponto de entrada (AC 7-10) | Execute | Pending |
| HARN-04 | P1: Ponto de entrada (AC 11) | Execute | Pending |
| HARN-05 | P1: Arquitetura (AC 1-4) | Execute | Pending |
| HARN-06 | P1: Arquitetura (AC 5-9) | Execute | Pending |
| HARN-07 | P1: Convenções (AC 1-4) | Execute | Pending |
| HARN-08 | P1: Convenções (AC 5-6) | Execute | Pending |
| HARN-09 | P1: Convenções (AC 7-10) | Execute | Pending |
| HARN-10 | P1: Convenções (AC 11-12) | Execute | Pending |
| HARN-11 | P2: Consistência (AC 1-2) | Execute | Pending |
| HARN-12 | P2: Consistência (AC 3-5) | Execute | Pending |

**Coverage:** 12 total, 12 mapped to the single implementation step, 0 unmapped

---

## Sources

- `prd.md` (PRD "MeetingAgent | Harness e Estrutura do Projeto", informado em 2026-12-16) - settles scope, files, responsibilities, principles, naming, git and spec folders.
- `src/*/*.csproj`, `MeetingAgent.slnx`, árvore de `src/` e `tests/`, `.gitignore`, `README.md` - settle names, dependencies, folders and test conventions.

---

## Success Criteria

- [ ] `git ls-files` lista `CLAUDE.md` e os seis arquivos de `.claude/rules/`.
- [ ] Nenhuma regra contradiz o csproj, a árvore de pastas ou os testes existentes.
