# ADR-MDA-009 — Driver do conector SQLite

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-001, RF-MDA-004, RF-MDA-006, CA-MDA-009 |
| Substitui | — |

## Contexto

O SQLite é o conector de referência da Fase 1 (EAS, DADS §3.2): é com ele que o Connector Registry, o Session Manager e a suíte `ConnectorContractTests` são validados. Cada conector deve encapsular um driver oficial ou maduro. O banco local do app já usa EF Core sobre `Microsoft.Data.Sqlite`.

## Opções consideradas

1. **Microsoft.Data.Sqlite** (MIT, mantido pela equipe do .NET, motor nativo pelo SQLitePCLRaw `bundle_e_sqlite3`, Apache-2.0) — ADO.NET leve, assíncrono na API, suporta `Mode=ReadOnly`, `sqlite3_interrupt` via `SqliteConnection` e coleções de metadados por `PRAGMA`. Já está no grafo de dependências.
2. **System.Data.SQLite** (domínio público) — maduro, mas com distribuição nativa própria e histórico de suporte multiplataforma mais irregular no .NET moderno.
3. **SQLitePCLRaw direto** — controle total, mas sem ADO.NET; reimplementaria o que o driver já oferece.

## Decisão

Opção 1, na mesma versão do EF Core usada pela persistência local (uma única cópia nativa do SQLite no processo). Regras do conector:
- `Endpoint` do perfil é o caminho do arquivo; o conector não cria arquivos (`Mode=ReadWrite` ou `Mode=ReadOnly`), para que um caminho digitado errado falhe em vez de criar um banco vazio;
- perfil somente leitura abre com `Mode=ReadOnly` (defesa em profundidade além do bloqueio da aplicação, RF-MDA-004);
- sem pool (`Pooling=False`), para que fechar a sessão libere o arquivo;
- cancelamento usa `SqliteCommand.Cancel()` (interrupção do motor).

## Consequências

- Sem pacote novo além de declarar `Microsoft.Data.Sqlite` explicitamente no conector.
- Atualizações do motor nativo seguem as do EF Core; avisos de segurança do SQLite chegam pelo Dependabot.
- Result sets são materializados pelo conector até um limite por conjunto, porque o contrato expõe a lista de result sets antes da leitura; o streaming de grandes volumes vem com a grade de resultados paginada.

## Validação

`ConnectorContractTests` e os testes de integração do SQLite rodam no CI em Windows e Ubuntu com arquivos temporários.

**Aprovação:** o merge do PR que introduz este ADR o aprova; ao mergear, mude o status para Aprovado.
