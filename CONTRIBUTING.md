# Como contribuir

Obrigado pelo interesse. Este guia resume o fluxo do projeto; os detalhes estão em `docs/DADS/` (§18 a §21).

## Antes de começar

- Leia a [EFT](docs/EFT/) e a [EAS](docs/EAS/). Em conflito, a ordem de autoridade é EFT > EAS > DADS > ADRs aprovados.
- Funcionalidade nova deve estar ligada a um requisito da EFT (`RF-MDA-*`, `RNF-MDA-*`). Se não houver, abra uma issue de feature antes do código.
- Decisões listadas no DADS §21 (editor SQL, drivers, cofre de segredos, isolamento de conectores, diagramas etc.) exigem ADR aprovado antes da implementação. Use o modelo em [docs/ADR](docs/ADR/).
- Não serão aceitos conectores para Redshift, Athena, BigQuery, Firestore, NetSuite e Snowflake, nem mecanismos de plugins de terceiros (EFT §2.2).

## Ambiente

- .NET SDK 10 (fixado em `global.json`).
- Windows 11 ou uma das distribuições Linux suportadas.

```bash
dotnet restore MyDataAdministrator.sln
dotnet format MyDataAdministrator.sln --verify-no-changes
dotnet build MyDataAdministrator.sln -c Release
dotnet test --solution MyDataAdministrator.sln -c Release
```

Warnings quebram o build (`TreatWarningsAsErrors`). Tipos públicos precisam de documentação XML.

## Branches e commits

- Branches curtas a partir de `main`: `feature/<issue>-<nome-curto>`, `fix/<issue>-<nome-curto>`, `docs/<nome-curto>`.
- Todo merge em `main` passa por Pull Request com CI verde.
- Releases são tags SemVer (`v1.2.3`).

## Código

- Namespace raiz `MyDataAdministrator`; projetos `MyDataAdministrator.<Area>[.<SubArea>]`.
- Respeite as regras de dependência entre camadas (DADS §4); os testes de arquitetura falham se forem violadas.
- Falhas esperadas retornam `Result<T>`; I/O recebe `CancellationToken`; métodos assíncronos terminam em `Async`.
- Tipos de driver não aparecem em Domain, Application ou Presentation.
- Pacotes NuGet só em `Directory.Packages.props`, com o lock file atualizado e a licença registrada em `THIRD-PARTY-NOTICES.md`.

## Testes

- Unitários e de arquitetura em todo PR.
- Conector alterado: rode os testes de contrato do conector.
- Integração só com instâncias descartáveis (containers); nunca contra bancos compartilhados ou de produção.

## Segurança

Nunca inclua senhas, tokens, connection strings com credenciais ou dados reais em código, testes, logs ou issues. Vulnerabilidades seguem o [SECURITY.md](SECURITY.md).
