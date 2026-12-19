# Third-party notices

Componentes de terceiros distribuídos com o My Data Administrator e suas licenças.

Esta lista é atualizada sempre que um pacote entra em `Directory.Packages.props` ou um driver passa a ser redistribuído. Pacotes com licença incompatível com a Apache 2.0, ou cuja redistribuição não esteja confirmada, não entram sem ADR (EFT §4.2; EAS §7.4).

| Componente | Versão | Licença | Uso | Origem |
|---|---|---|---|---|
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | Contratos de injeção de dependências | https://github.com/dotnet/dotnet |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | Contratos de logging | https://github.com/dotnet/dotnet |

Pacotes usados só nos testes (xunit.v3, NetArchTest.Rules, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.TimeProvider.Testing) não são distribuídos com o aplicativo.
