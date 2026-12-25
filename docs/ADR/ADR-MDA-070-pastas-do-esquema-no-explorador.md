# ADR-MDA-070 — Pastas do esquema no explorador

| Campo | Valor |
|---|---|
| Status | Aprovado pelo responsável pelo produto em 25/12/2026; etapas 1 a 5 implementadas |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-010, RF-MDA-015 |
| Substitui | — |

## Contexto

O explorador mostrava os esquemas direto sob a conexão, escondia o nível quando havia um só e só mostrava pastas com objetos. O responsável pelo produto pediu a pasta "Esquemas" e as pastas do esquema visíveis, mesmo vazias. Mostrar uma pasta vazia que o conector não lê afirmaria, sem saber, que não há objetos. O plano está em `docs/plano/Esquemas-no-explorador.md`.

## Opções consideradas

1. **Declaração no conector e pastas só na apresentação** — não muda identificadores nem `IMetadataProvider`; a tela sabe o que foi lido.
2. **Nós de pasta vindos do conector** — mudaria identificadores, completion, modelo e contratos.
3. **Lista de conectores na interface** — espalharia identificadores de conector pela apresentação.

## Decisão

Opção 1.

- `ConnectorDescriptor.HasSchemas` diz se há esquemas dentro de um banco; `IDatabaseConnector.SchemaFolders` diz quais pastas o conector lê.
- Pasta declarada aparece mesmo vazia; pasta não declarada só aparece com objetos. As subpastas de uma tabela continuam ocultas quando vazias.
- Falha de leitura aparece como uma linha de erro, com o motivo, no lugar onde os objetos estariam (conexão, esquema, tabela ou pasta). Nunca como contêiner vazio, e o filtro não a esconde. Abrir de novo ou atualizar repete a leitura. Exceção conhecida: no DynamoDB, a falha da amostragem de atributos ainda é ignorada, e a tabela mostra menos colunas sem avisar.
- O workspace pede até 10.001 objetos por contêiner numa só chamada e mostra 10.000, com aviso. O teto de `IListMetadataUseCase` e do `RelationalMetadataProvider` passa de 1.000 para 10.001; antes, o que passasse de 1.000 sumia sem aviso.
- Objetos na raiz (Firebird) vão nas mesmas pastas.

- Índices do esquema (etapa 3): a pasta lê só quando é aberta, por `MetadataQuery` com o identificador do esquema (ou do banco; raiz no Firebird) e `Kind = Index`. Com isso, `Kind` pedido num contêiner passa a significar "objetos daquele tipo listados numa pasta do contêiner"; com `Kind` nulo, o índice nunca aparece entre os filhos do esquema. Na tabela, `Kind` continua filtrando os filhos.
- O índice tem o mesmo identificador sob a tabela e na pasta, e a propriedade `table` (`DatabaseObject.TableProperty`) diz a tabela, mostrada como "índice (tabela)". A pasta lista o mesmo conjunto que aparece sob as tabelas, inclusive os índices de chave primária onde o conector já os mostrava.
- Recarregar o esquema ou uma tabela dele faz a pasta aberta ler de novo e a fechada esquecer o que leu.

### Etapa 4: tabelas estrangeiras, tipos de dados e funções agregadas

- Tabela estrangeira (foreign, externa, apelido do Db2) continua `Table`, com `DatabaseObject.ForeignProperty = "foreign"`, e vai para a pasta "Tabelas estrangeiras". Renomear, esvaziar, vacuum, excluir, editar a estrutura, importar, colar e ser destino de transferência ficam ocultos ou recusados; abrir dados, exportar, gerar SQL e copiar continuam. É uma prevenção de acidente na apresentação: quem autoriza é o SGBD. Os leitores de esquema (modelo e comparação) deixam essas tabelas de fora.
- `DataType` e `Aggregate` são lidos só quando a pasta é aberta, como os índices (`RelationalMetadataProvider.HasFolder` e `LoadFolderAsync`); nunca aparecem com `Kind` nulo.
- Script: PostgreSQL (domínio, enum e composto), SQL Server (tipo alias), Oracle (`DBMS_METADATA`), DuckDB (enum) e Firebird (domínio). Agregadas do PostgreSQL e do SQL Server, tipos de tabela e CLR, tipos base e de intervalo, tabelas estrangeiras (exceto no Oracle), Cassandra e Db2 devolvem "script não suportado".

| Conector | Estrangeiras | Tipos | Agregadas |
|---|---|---|---|
| PostgreSQL, Aurora PostgreSQL, AlloyDB, Cloud SQL | sim | sim | sim |
| SQL Server, Managed Instance, Cloud SQL | sim | sim | sim |
| Azure SQL Database | sim | sim | não (sem CLR) |
| Oracle | sim | sim | sim |
| Db2 | sim (apelidos) | sim | não (o catálogo mistura funções de coluna; não confirmado) |
| Firebird | sim | sim (domínios) | não |
| DuckDB | não | sim | não |
| Cassandra | não | sim | sim |
| Aurora DSQL, MySQL, MariaDB, SingleStore, SQLite | não | não | não |

### Etapa 5: pacotes (Oracle e Firebird)

- `DatabaseObjectKind.Package` e `SchemaFolder.Packages`, declarada só por `oracle` e `firebird`. A pasta é lida só quando aberta, como `DataType` e `Aggregate`.
- O pacote não tem filhos: um membro não tem script próprio e, no Oracle, há sobrecargas. No Firebird, as rotinas de pacote continuam fora das pastas "Funções" e "Procedimentos".
- Script no Oracle: `DBMS_METADATA` com `PACKAGE_SPEC` e, se houver corpo visível, `PACKAGE_BODY`, cada bloco terminado por `/`. No Firebird: o texto de `RDB$PACKAGES` entre `SET TERM`; sem cabeçalho guardado, "script não suportado". Firebird 3 ou superior.
- Testado contra Firebird 5.0.4 e Oracle Free 23 (pacote com e sem corpo; o script é dividido pelo dialeto e recria o pacote). Não testados: usuário sem acesso ao corpo ou ao `DBMS_METADATA`, e Firebird 3 e 4. Não verificado na tela.

### Etapa 5: sinônimos e triggers do esquema

- `DatabaseObjectKind.Synonym` e `SchemaFolder.Synonyms`: Oracle e SQL Server (e derivados), lida só quando aberta. Script por `DBMS_METADATA` no Oracle e `CREATE SYNONYM` a partir de `sys.synonyms` no SQL Server. Sinônimos públicos do Oracle não aparecem. Apelidos do Db2 continuam em "Tabelas estrangeiras".
- `SchemaFolder.Triggers`: triggers de todas as tabelas do esquema (ou do banco; raiz no Firebird), lida só quando aberta, com o mesmo identificador de sob a tabela e mostrada como "trigger (tabela)". No SQL Server inclui os de views, que também aparecem sob elas. Triggers de banco continuam na pasta do catálogo (ADR-MDA-071).
- Declaram a pasta "Triggers" os conectores relacionais, menos DuckDB, Aurora DSQL e SingleStore.
- Eventos do MySQL e do MariaDB já são listados pelo catálogo do banco (ADR-MDA-071) e não ganham pasta no esquema.
- Testados: triggers em PostgreSQL, SQL Server, MySQL, MariaDB, SQLite, Firebird e Oracle; sinônimos em SQL Server e Oracle, em containers. Db2 não foi executado contra um servidor real. Não verificado na tela.

## Consequências

- Conector novo precisa declarar as pastas que lê.
- Um esquema com milhares de objetos cria milhares de nós ao ser expandido.
- Sem permissão no catálogo, o servidor costuma omitir objetos sem erro: a dica da pasta vazia diz "nenhum objeto visível para este usuário".

## Validação

Testes de interface (`ExplorerSchemaTests`), o teste de declaração em `CapabilityMatrixTests` e o contrato da pasta de índices em `ConnectorContractTests`, executado em SQLite, DuckDB e SQL Server (LocalDB); os tipos de dados também são criados, lidos e têm o script conferido em DuckDB e SQL Server. Não verificado na tela. As consultas de MySQL, MariaDB, Oracle, Db2, Firebird e Cassandra não foram executadas aqui contra um servidor; tabela externa e função agregada do SQL Server não foram criadas em teste.
