# ADR-MDA-013 — Driver do conector DuckDB

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-003, RF-MDA-004, RF-MDA-005, RF-MDA-006, RF-MDA-010, RF-MDA-011, CA-MDA-009 |
| Substitui | — |

## Contexto

DuckDB é o conector prioritário da Fase 2 para análise local (EFT §3.5 e §25): consultas sobre arquivos de banco DuckDB e diretamente sobre CSV, Parquet e JSON, sem servidor. É um motor embutido, como o SQLite: roda no processo e lê arquivos do usuário.

## Opções consideradas

1. **DuckDB.NET (`DuckDB.NET.Data.Full`)**, MIT, comunidade: provider ADO.NET sobre a API C oficial. O pacote `Full` traz a biblioteca nativa do DuckDB para Windows, Linux e macOS (x64 e arm64), com as extensões parquet, json e icu embutidas.
2. **`DuckDB.NET.Data` sem binários**: exigiria que o usuário instalasse a biblioteca nativa. Isso contraria a experiência de instalação e cairia no ADR-MDA-002 (distribuição de drivers, pendente).
3. **CLI do DuckDB como processo externo**: sem ADO.NET, com parsing de saída e cancelamento frágil.

## Decisão

Opção 1, versão 2.0.x (motor DuckDB 2.0). Projeto `Connectors/Relational/DuckDb`, conector `duckdb`, autenticação `None`. Regras:
- `Endpoint` é o caminho de um arquivo existente ou `:memory:`. O conector **nunca cria arquivo**: um caminho inexistente dá `duckdb.file_not_found` (o DuckDB criaria o arquivo).
- Perfil somente leitura abre com `ACCESS_MODE=READ_ONLY`, e o motor rejeita escrita no banco. O DuckDB não abre `:memory:` somente leitura, então essa combinação é recusada na validação (`duckdb.read_only_memory`).
- Extensões: `autoinstall_known_extensions=false` e `allow_community_extensions=false`. O conector nunca baixa nada por conta própria (ADR-MDA-002); parquet, json e icu vêm embutidas. Um `INSTALL` digitado pelo usuário é SQL dele: o classificador o trata como `Unknown`, bloqueado em perfis somente leitura.
- Escrita em arquivos externos (`COPY ... TO`, `EXPORT DATABASE`) não é barrada pelo `READ_ONLY` do motor. Em perfis somente leitura, o `ConservativeStatementClassifier` bloqueia `COPY` (administrativo) e `EXPORT` (desconhecido).
- Os métodos assíncronos do DuckDB.NET bloqueiam a thread. A sessão (`AdoNetSession.BlockingDriver`) roda o trabalho no thread pool, e o executor liga o token a `DbCommand.Cancel`, que interrompe a consulta (testado: menos de 1 s).
- Erros são mapeados pela classe na mensagem (`Parser Error:`, `Catalog Error:` etc.), porque o motor informa quase tudo com o tipo genérico. Transações só aceitam isolamento snapshot. Valores aninhados (LIST, STRUCT, MAP) viram texto no formato do CLI (`[1, NULL, 3]`, `{x: 5}`), e HUGEINT vira `decimal` quando cabe.
- Metadados vêm das funções `duckdb_*()`: bancos anexados, schemas, tabelas, views, sequences, macros, colunas, índices e constraints. Os scripts saem da coluna `sql` do catálogo; sequences e macros são reconstruídas com nome qualificado. Constraints não têm script próprio, pois fazem parte da tabela.

**Isolamento (ADR-MDA-004, pendente):** a biblioteca nativa roda no processo, como o SQLite da Fase 1. O ADR-004 decide quando um componente nativo precisa de processo auxiliar; até lá vale a regra da EAS de conector em processo. Uma falha nativa do DuckDB derruba o aplicativo, e isso entra como insumo do ADR-004.

## Consequências

- O pacote acrescenta cerca de 60 MB de binário nativo por plataforma (só o RID publicado vai no instalador). O tamanho entra na avaliação do ADR-MDA-002.
- No mesmo processo, um arquivo aberto em leitura e escrita não pode ser aberto somente leitura ao mesmo tempo (configuração diferente). O erro do motor é repassado.
- `CommandTimeout` não é aplicado pelo driver; o cancelamento é pelo token.

## Validação

`ConnectorContractTests` e `Integration.DuckDb` rodam em todas as plataformas do CI, pois não precisam de servidor. Cobrem arquivos CSV, Parquet e JSON, somente leitura, scripts reexecutados em outro banco, valores aninhados, cancelamento e mapeamento de erros.

**Aprovação:** o merge do PR que introduz este ADR o aprova; ao mergear, mude o status para Aprovado.
