# MeetingAgent

## Descrição

Agente de IA para confirmação e reagendamento de reuniões de implantação: sincroniza a agenda, gera a mensagem de confirmação, envia pelo canal do cliente (WhatsApp ou e-mail), interpreta a resposta, lembra o cliente, escala para um humano quando necessário e estima o risco de não comparecimento. Sem credenciais configuradas, as integrações externas usam fallbacks determinísticos. Detalhes em [README.md](README.md) e [regras-negocio.md](regras-negocio.md).

## Tecnologias

- .NET 10
- ASP.NET Core MVC com Razor
- EF Core com PostgreSQL (Npgsql); testes com banco em SQLite em memória
- Docker Compose (aplicação e PostgreSQL)
- Microsoft.Extensions.AI (OpenAI), MailKit, Google Calendar API
- xUnit

## Arquitetura

Onion Architecture com DDD, em um único processo. Regras de negócio no Domain; as dependências apontam para dentro. Detalhes em [Architecture.md](.claude/rules/Architecture.md).

## Estrutura

- `MeetingAgent.Domain`: entidades, enums e contratos de repositório.
- `MeetingAgent.Application`: casos de uso, DTOs e interfaces.
- `MeetingAgent.Infrastructure`: EF Core, PostgreSQL e integrações externas.
- `MeetingAgent.Web`: MVC, Razor, webhooks e composição em `Program.cs`.
- `tests/MeetingAgent.Tests`: testes xUnit.

Árvore completa em [DirectoryStructure.md](.claude/rules/DirectoryStructure.md).

## Regras

Ler antes de implementar. Cada regra tem um único arquivo dono:

- [Architecture.md](.claude/rules/Architecture.md): camadas e responsabilidades.
- [DependencyRules.md](.claude/rules/DependencyRules.md): referências permitidas entre projetos.
- [DevelopmentPrinciples.md](.claude/rules/DevelopmentPrinciples.md): YAGNI, KISS, DRY e afins.
- [DirectoryStructure.md](.claude/rules/DirectoryStructure.md): pastas e critérios de criação.
- [NamingConventions.md](.claude/rules/NamingConventions.md): nomes de código, pastas e projetos.
- [TestingConventions.md](.claude/rules/TestingConventions.md): testes e execução.

## Comandos

```bash
dotnet build MeetingAgent.slnx
dotnet test
dotnet run --project MeetingAgent.Web --launch-profile http
```

O perfil `http` sobe a aplicação em `http://localhost:5095`. Rodar `dotnet test` completo antes de concluir qualquer tarefa.

## Fluxo de desenvolvimento

Novas funcionalidades seguem a skill `tlc-spec-driven`, com a documentação em `.specs/features/<feature>/`:

- `spec.md`: especificação funcional e técnica.
- `prd.md`: cópia do PRD informado.

`spec.md` e `prd.md` orientam a implementação e os testes. Somente esses dois arquivos são versionados, e a cópia deles deve ser o primeiro commit da branch da feature. `tasks.md`, `verification.md` e `proofs.md` são artefatos de trabalho e nunca devem ser commitados.

O fluxo global do usuário continua valendo: worktree e branch a partir da `master` atualizada, aprovação do plano antes de implementar, revisão independente e nenhum commit direto na `master`.

- Commits seguem Conventional Commits (`tipo(escopo): descrição`), em uma linha, sem atribuição a IA.
- Branches seguem `<type>/<description>`, com descrição de 4 a 5 palavras (ex.: `feature/reschedule-persist-end-time`).
- Não criar outras convenções de Git sem necessidade.
