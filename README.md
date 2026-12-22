# My Data Administrator

> Open-source desktop database administration, SQL development and data exploration for Windows and Linux.

Plataforma desktop gratuita e de código aberto para administrar, desenvolver, explorar e analisar bancos de dados relacionais, de documentos, chave-valor, distribuídos, embutidos e serviços de dados em nuvem, numa interface única.

**Situação:** Fases 1 a 8 concluídas no código (fundação, conectores, editor SQL, administração e dados, modelagem, conectores adicionais e nuvem, monitoramento e IA opcional). Parte do aceite manual continua pendente (leitores de tela, IME, servidores e provedores reais; veja os arquivos `Fase-*-aceite*.md` em [docs/plano](docs/plano/)). A Fase 9 (consolidação e lançamento) está planejada. Ainda não há versão publicada.

## Princípios

- **Desktop-first:** roda localmente, sem servidor central nem conta obrigatória.
- **Conectores oficiais:** mantidos pelo próprio projeto, com drivers oficiais ou maduros; sem marketplace de plugins.
- **Capacidades explícitas:** cada conector declara o que suporta, suporta em parte ou não suporta.
- **Segurança por padrão:** senhas no cofre do sistema operacional, TLS validado, logs sem segredos e operações destrutivas protegidas.
- **IA opcional e supervisionada:** sugestões passam por revisão; a IA nunca executa comandos sozinha.

## Plataformas

Windows 11 e as distribuições Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora.

## Tecnologia

.NET 10 (C#), Avalonia UI 12, MVVM, SQLite local, xUnit. Editor SQL da Fase 3: AvaloniaEdit.

## Compilar

Requer o [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (a versão está fixada em `global.json`).

```bash
dotnet restore MyDataAdministrator.sln
dotnet build MyDataAdministrator.sln -c Release
dotnet test --solution MyDataAdministrator.sln -c Release
dotnet run --project src/Desktop/Desktop
```

Os dados locais (banco SQLite e logs) ficam em `%LOCALAPPDATA%\MyDataAdministrator` no Windows e em `~/.local/share/MyDataAdministrator` no Linux; a variável `MDA_DATA_DIR` aponta outra pasta.

Na tela de conexões é possível criar, editar, duplicar (com cópia da senha no cofre) e excluir perfis, agrupá-los e filtrá-los; o ambiente (produção, homologação, desenvolvimento) aparece em cor. No workspace, o explorador filtra os objetos carregados e mostra as propriedades e o DDL do objeto selecionado, que pode ir para o editor.

Conectores disponíveis: SQLite, PostgreSQL, SQL Server, MySQL, MariaDB e DuckDB. Os testes de contrato e integração de servidores usam um banco descartável e só rodam com a variável de ambiente correspondente (por exemplo `MDA_TEST_POSTGRES` com uma string de conexão de administração); sem ela, são pulados. No CI, os servidores sobem em containers no job Ubuntu.

Senhas de conexão ficam no cofre do sistema: Windows Credential Manager ou, no Linux, o Secret Service (GNOME Keyring, KWallet, KeePassXC) acessado pelo `secret-tool`, do pacote `libsecret-tools` (ADR-MDA-003). Sem ele, conexões com senha não podem ser salvas.

## Documentação

| Documento | Conteúdo |
|---|---|
| [EFT](docs/EFT/) | Especificação Funcional e Técnica: requisitos, catálogo de bancos, roadmap |
| [EAS](docs/EAS/) | Especificação de Arquitetura de Software |
| [DADS](docs/DADS/) | Arquitetura Detalhada da Solução: projetos, contratos, testes, CI |
| [ADR](docs/ADR/) | Registros de decisões de arquitetura (editor SQL: ADR-MDA-001; histórico de SQL: ADR-MDA-006) |
| [POC-01](poc/POC-01-editor/) | Prova de conceito do editor SQL (AvaloniaEdit e CodeMirror 6), fora da solution |
| [Plano da Fase 2](docs/plano/Fase-2-conectores-prioritarios.md) | Sprints 5 a 10: conectores prioritários |
| [Plano da Fase 3](docs/plano/Fase-3-editor-sql.md) | Sprints 11 a 15: editor SQL profissional |
| [Plano da Fase 4](docs/plano/Fase-4-administracao-e-dados.md) | Sprints 16 a 21: administração e dados (Security Engine, grade, edição, importação e exportação) |
| [Planos das Fases 5 a 9 e aceites](docs/plano/) | Modelagem, conectores adicionais e nuvem, monitoramento, IA, consolidação e lançamento |
| [Conectores](docs/connectors/) | Matriz de capacidades e comportamento de cada conector |

## Contribuir

Veja [CONTRIBUTING.md](CONTRIBUTING.md) e o [Código de Conduta](CODE_OF_CONDUCT.md). Vulnerabilidades: [SECURITY.md](SECURITY.md).

## Licença

[Apache License 2.0](LICENSE). Componentes de terceiros: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
