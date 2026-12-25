# Pasta "Esquemas" e pastas do esquema no explorador (RF-MDA-010, 011 e 015)

Plano proposto em 25/12/2026. Etapas 1 a 4 implementadas em 25/12/2026 ([ADR-MDA-070](../ADR/ADR-MDA-070-pastas-do-esquema-no-explorador.md)), sem verificação na tela; a consulta de índices da etapa 3 foi testada em SQLite, DuckDB e SQL Server, não nos demais servidores. Na etapa 4, a matriz que vale é a do ADR (diferenças do plano: tabela externa do SQL Server não aparecia antes; Aurora DSQL e agregadas do Db2 ficaram de fora). A etapa 5 também foi implementada (pacotes, sinônimos e triggers do esquema; os eventos do MySQL e do MariaDB ficam no catálogo do banco, ADR-MDA-071). O nível "Bancos de dados" foi implementado em 25/12/2026 ([ADR-MDA-072](../ADR/ADR-MDA-072-nivel-bancos-de-dados.md)). Em 25/12/2026 o responsável pelo produto testou o aplicativo no Windows, com um roteiro sobre o nível de bancos e as pastas Triggers e Sinônimos, e informou que funcionou; as demais pastas, o Linux e os outros servidores não foram conferidos na tela.

## Objetivo

```
Conexão
└─ Esquemas
   └─ public
      ├─ Tabelas
      ├─ Tabelas estrangeiras
      ├─ Views
      ├─ Views materializadas
      ├─ Índices
      ├─ Funções
      ├─ Procedimentos
      ├─ Sequências
      ├─ Tipos de dados
      └─ Funções agregadas
```

"Procedimentos" não está no exemplo, mas já é lido hoje (em "Rotinas") e precisa de pasta própria.

Hoje os esquemas ficam direto sob a conexão e, quando há um só, o nível dele é escondido (`ConnectionNodeViewModel.ShowObjects`).

## Quem ganha a pasta "Esquemas"

| Conectores | Pasta "Esquemas" |
|---|---|
| PostgreSQL e derivados (Aurora PostgreSQL, Aurora DSQL, AlloyDB, Cloud SQL) | Sim, sob a conexão |
| SQL Server e derivados (Azure SQL, Managed Instance, Cloud SQL) | Sim, sob a conexão |
| Oracle, Db2 | Sim, sob a conexão |
| DuckDB | Sim, dentro de cada catálogo (`banco > Esquemas > main`) |
| MySQL, MariaDB, Aurora MySQL, Cloud SQL MySQL, SingleStore | Não: o "schema" é o próprio banco de dados |
| SQLite | Não: `main` e bancos anexados |
| Firebird | Não: sem esquemas |
| Demais | Não |

Os conectores sem a pasta "Esquemas" também ganham as pastas de objetos abaixo, sob o banco ou, no Firebird, sob a conexão.

## Pastas por banco

**Lido** = o conector já lê. **Falta** = a implementar. **Misturado** = lido hoje dentro de outra pasta. **–** = o banco não tem o conceito. **(?)** = fonte a confirmar.

| Pasta | PostgreSQL | SQL Server | Oracle | Db2 | DuckDB |
|---|---|---|---|---|---|
| Tabelas | Lido | Lido | Lido | Lido | Lido |
| Tabelas estrangeiras | Misturado (`relkind 'f'`) | Misturado (`sys.tables.is_external`) | Misturado (`ALL_EXTERNAL_TABLES`) | Falta (`SYSCAT.TABLES` tipo `N`) | – |
| Views | Lido | Lido | Lido | Lido | Lido |
| Views materializadas | Misturado | – | Misturado | Misturado | – |
| Índices | Falta (`pg_index`) | Falta (`sys.indexes`) | Falta (`ALL_INDEXES`) | Falta (`SYSCAT.INDEXES`) | Falta (`duckdb_indexes()`) |
| Funções e procedimentos | Lido | Lido, sem CLR | Lido | Lido | Lido (macros) |
| Sequências | Lido | Lido | Lido | Lido | Lido |
| Tipos de dados | Falta (`pg_type`) | Falta (`sys.types`) | Falta (`ALL_TYPES`) | Falta (`SYSCAT.DATATYPES`) | Falta (`duckdb_types()`) (?) |
| Funções agregadas | Falta (`prokind 'a'`) | Falta (`sys.objects` `AF`, CLR) | Misturado (`ALL_PROCEDURES`) | Misturado (?) | – |

| Pasta | MySQL | MariaDB | SQLite | Firebird | Cassandra |
|---|---|---|---|---|---|
| Tabelas | Lido | Lido | Lido | Lido | Lido |
| Tabelas estrangeiras | – | – | – | Misturado (`RDB$EXTERNAL_FILE`) | – |
| Views | Lido | Lido | Lido | Lido | – |
| Views materializadas | – | – | – | – | Lido |
| Índices | Falta (`STATISTICS`) | Falta (`STATISTICS`) | Falta (`sqlite_schema`) | Falta (`RDB$INDICES`) | Falta (`system_schema.indexes`) |
| Funções e procedimentos | Lido | Lido | – | Lido | Falta (`system_schema.functions`) |
| Sequências | – | Lido | – | Lido | – |
| Tipos de dados | – | – | – | Falta (domínios, `RDB$FIELDS`) | Falta (`system_schema.types`) |
| Funções agregadas | – | Opcional (?) | – | – | Falta (`system_schema.aggregates`) |

Couchbase, MongoDB, FerretDB, Cosmos DB, CouchDB, DynamoDB, Redis e Valkey ficam como estão.

Derivados e versões:

- **Aurora DSQL:** só Tabelas, Views, Índices, Funções, Procedimentos e Sequências. Tipos a confirmar.
- **Azure SQL Database:** sem CLR, portanto sem Funções agregadas.
- **SingleStore:** agregadas próprias a verificar antes de declarar.
- **PostgreSQL:** `prokind` exige a versão 11, inclusive nas rotinas lidas hoje.
- **Db2:** nunca foi executado contra um servidor real.

## Desenho

### Declaração no conector

- `ConnectorDescriptor` e `ConnectorDto` ganham `HasSchemas` (padrão `false`), ligado em PostgreSql, SqlServer, Oracle, Db2 e DuckDb.
- `IDatabaseConnector` ganha `IReadOnlyList<SchemaFolder> SchemaFolders` (padrão vazio), como `Plans` e `Backup`. `SchemaFolder` é um enum em `Application.Abstractions`. Derivados sobrescrevem.
- Os dois valores chegam ao `SessionWorkspaceViewModel` na criação da sessão.

### Pasta "Esquemas"

- `SchemasFolderViewModel` (em `ExplorerNodes.cs`), com template próprio. É só de apresentação: IDs e `workspace.Objects` não mudam.
- O atalho de esquema único deixa de valer onde `HasSchemas` é verdadeiro. A pasta nasce expandida.

### Pastas vazias

| Situação | Tela |
|---|---|
| Pasta não declarada | Não aparece |
| Declarada, lida e vazia | Aparece sem seta, "nenhum objeto visível para este usuário" |
| Declarada, ainda não lida | Aparece com seta |
| Leitura falhou | Linha com o erro, nunca "vazia" |

As subpastas de uma tabela continuam ocultas quando vazias.

### Tipos de objeto e carga

- Novos `DatabaseObjectKind`: `DataType` e `Aggregate`.
- Tabela estrangeira continua `Table`, com a propriedade `foreign=true`; renomear, esvaziar, excluir, editar e criar índice ficam ocultos nela.
- Expandir o esquema lê o mesmo de hoje. Índices, Tipos e Agregadas são lidos só ao expandir a pasta, com `MetadataQuery.Kind`; o `RelationalMetadataProvider` passa a repassar o `Kind` ao conector.
- Índices do esquema usam o mesmo ID do índice sob a tabela e aparecem como `nome (tabela)`.
- **Truncamento:** hoje o workspace lê só a primeira página de 1.000 objetos. Ler até o fim, com teto de 10.000 e aviso na pasta, antes de mostrar pastas vazias.

## Pontos de atenção

- O filtro precisa percorrer a pasta "Esquemas" e os itens das pastas lidas sob demanda.
- Atualizar (F5) deve manter a expansão; criar ou excluir índice deve invalidar a pasta Índices.
- `SelectedSession` deve reconhecer as pastas novas. Menu: abrir editor, filtrar e atualizar.
- DDL: agregadas e tipos precisam de script próprio; onde não houver, devolver `ScriptUnsupported`.
- Declarar só o que a versão do servidor suporta: no PostgreSQL, uma consulta de catálogo com erro invalida a transação aberta.
- Firebird: agrupar as pastas sob a conexão, sem o menu "Nova tabela", que exige um esquema.

## Etapas

| Etapa | Entrega | ADR |
|---|---|---|
| 1 | Pasta "Esquemas" | Não |
| 2 | `SchemaFolders`, correção do truncamento, pastas vazias, separar Views materializadas, Funções e Procedimentos, agrupar o Firebird | ADR-MDA-070 |
| 3 | Índices do esquema em todos os conectores da matriz | ADR-MDA-070 |
| 4 | Tabelas estrangeiras, Tipos e Agregadas: PostgreSQL e SQL Server; depois Oracle, DuckDB, Firebird e Cassandra; Db2 por último | ADR-MDA-070 |
| 5 (opcional) | Triggers do esquema, Sinônimos, Pacotes (Oracle, Firebird), Eventos (MySQL, MariaDB) | ADR-MDA-070 |
| Separada | Nível "Bancos de dados" (várias bases por conexão): sessão por banco, limites, credencial, banco ativo do editor, confirmação e auditoria | ADR-MDA-072 |

O **ADR-MDA-070 "Pastas do esquema no explorador"** decide a declaração no conector, a carga por pasta, o teto, os novos tipos, a tabela estrangeira por propriedade e a regra de pasta vazia. É necessário porque muda o contrato de todos os conectores. A etapa 1 não depende dele.

## Correção relacionada

No DuckDB, `ShellViewModel.NewTableAsync` e `ImportWizardViewModel` procuram esquemas só na raiz, onde há catálogos. Sem a pasta Tabelas selecionada, "Nova tabela" não faz nada e a importação não lista esquemas. Achado por leitura de código, ainda não reproduzido.

## Testes

- **View models:** um e vários esquemas; catálogo com esquemas; SQLite e MySQL sem a pasta; os quatro estados de pasta; filtro; F5; mais de 1.000 objetos; Segurança por último.
- **Conectores:** `HasSchemas` e `SchemaFolders` esperados de cada um.
- **Contrato:** toda pasta declarada responde por `Kind` sem erro; `Kind` nulo não traz índices do esquema, tipos nem agregadas; o ID do índice é igual nos dois lugares.
- **Smoke:** o SQLite passará a mostrar pastas vazias; conferir as capturas.
- **Documentos:** `docs/ui/Interface-v1.md` e `docs/connectors/`.
