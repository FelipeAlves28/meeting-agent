# TestingConventions

## Ferramentas

- xUnit 2.9.3; sem biblioteca de mock.
- Dependências são substituídas por fakes escritos à mão, com prefixo `Fake` (`FakeClock`, `FakeMessageChannel`).
- Testes de repositório usam SQLite em memória (`DataSource=:memory:`) com `AppDbContext`, nunca o banco real. A aplicação usa PostgreSQL; o pacote do SQLite existe só no projeto de testes, e nenhum teste abre conexão com PostgreSQL.

## Organização

- Local: `tests/MeetingAgent.Tests/<Module>/<Class>Tests.cs`, espelhando o módulo do código testado.
- Fakes de um módulo ficam em `<Module>/Fakes/`; fakes usados por vários módulos ficam em `Common/`.
- Nome do método: `MethodName_WhenScenario_ShouldResult`, por exemplo `ClassifyAsync_WhenMessageAgrees_ShouldReturnConfirm`.

## Critérios

- Testes independentes, determinísticos e sem serviços externos reais (rede, OpenAI, WAHA, SMTP, Google). Relógio e tempo entram por fake.
- Cobrir comportamento e regras de negócio, incluindo cenários negativos.
- Não enfraquecer nem excluir testes para fazer uma implementação passar.

## Execução e cobertura

- Antes de concluir uma mudança, rodar os testes relacionados e depois `dotnet test` completo.
- Não há limite numérico de cobertura; `coverlet.collector` está configurado sem limiar.
- Não existem testes de endpoints ou middlewares da Web: o projeto de testes não referencia a Web.
