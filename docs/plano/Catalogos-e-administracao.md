# Plano: pastas de banco, administração e informações do sistema

Pedido do responsável pelo produto (25/12/2026): implantar as pastas que o DBeaver mostra no banco, em "Administrar" e em "Informações do sistema", para todos os bancos do aplicativo, com as funcionalidades de cada uma. Decisões em [ADR-MDA-071](../ADR/ADR-MDA-071-catalogos-do-servidor.md). Requisitos: RF-MDA-010, 012 a 015 e 050; CA-MDA-007.

## Referência (DBeaver) e o que o aplicativo já tem

| No DBeaver | No aplicativo |
|---|---|
| Bancos de dados | Pasta nova: lista os bancos do servidor; criar e excluir |
| Esquemas | Feito (ADR-MDA-070) |
| Triggers de evento, Publicações, Assinaturas, Extensões, Armazenamento | Pastas novas |
| Informações do sistema (banco e servidor) | Pasta nova |
| Papéis | Já está na pasta "Segurança" (ADR-MDA-069) |
| Administrar: Gerenciador de sessões e de bloqueios | Já estão na página "Sessões"; ganham atalho na árvore |
| Administrar: Tarefas | Tarefas salvas, executadas sob demanda, sem agendamento (removido em 22/12/2026); jobs do próprio servidor em pasta à parte |

Cada pasta lê só quando é aberta. Sobre um objeto: propriedades, definição (DDL quando o banco a fornece), atualizar e as ações do DBeaver que o banco permite. Toda escrita mostra o script, pede confirmação, respeita o perfil somente leitura e é auditada sem o texto.

## Sprints

| Sprint | Entrega |
|---|---|
| A | Contratos (`ICatalogProvider`), motor relacional, casos de uso com prévia e confirmação, pastas na árvore, janela de propriedades, formulário de ação |
| B | Família PostgreSQL |
| C | Família SQL Server |
| D | MySQL e MariaDB (SingleStore e Aurora DSQL ficam sem as pastas) |
| E | Oracle, Db2 e Firebird |
| F | SQLite e DuckDB |
| G | Bancos não relacionais (somente leitura) |
| H | Administrar: tarefas salvas, jobs do servidor, atalhos de sessões e bloqueios |
| I | Testes, documentação, PR, CI e merge |

## Pastas por banco

Legenda: (a) tem ações além da leitura.

| Banco | No banco | Informações do sistema |
|---|---|---|
| PostgreSQL e gerenciados | Bancos de dados (a), Triggers de evento (a), Publicações (a), Assinaturas (a), Extensões (a), Tablespaces (a), Jobs do pg_cron (a) | Métodos de acesso, Codificações, Ordenações, Linguagens, Extensões disponíveis (a), Parâmetros |
| SQL Server | Bancos de dados (a), Triggers de banco (a), Publicações, Assinaturas, Assemblies (a), Grupos de arquivos, Jobs do SQL Agent (a), Servidores vinculados | Ordenações, Linguagens, Configurações, Propriedades do servidor |
| MySQL e MariaDB | Bancos de dados (a), Eventos (a), Tablespaces | Engines, Conjuntos de caracteres, Ordenações, Plugins, Variáveis, Status |
| Oracle | Tablespaces, Links de banco, Diretórios, Jobs do agendador (a), Triggers de banco (a) | Parâmetros NLS, Opções, Conjuntos de caracteres |
| Db2 | Tablespaces, Buffer pools, Papéis, Monitores de eventos | Configuração |
| Firebird | Triggers de banco (a), Papéis | Ordenações, Conjuntos de caracteres, Banco |
| DuckDB | Bancos anexados, Extensões | Ordenações, Configurações |
| SQLite | Bancos anexados | Ordenações, Opções de compilação, Funções, Módulos, Pragmas |
| MongoDB e FerretDB | Bancos de dados, Usuários | Servidor |
| Redis e Valkey | Módulos, Clientes | Servidor, Configuração |
| Cassandra | Papéis | Nós do cluster |
| CouchDB | Bancos de dados, Tarefas ativas | Servidor |
| Couchbase, DynamoDB e Cosmos DB | Buckets ou tabelas com detalhes | — |

Serviços gerenciados podem recusar parte das consultas por permissão; a pasta mostra o erro do servidor, nunca vazio.

## Fora deste plano

- Agendamento pelo aplicativo (ADR-MDA-047, removido a pedido).
- Backup, replicação física, failover e outras operações de cluster.
- Edição gráfica das opções avançadas de publicação (listas de colunas, filtros de linha): usar o editor SQL com o modelo gerado.

## Validação

SQLite, DuckDB e SQL Server LocalDB são testados localmente; PostgreSQL, MySQL, MariaDB e os não relacionais com container rodam no job Ubuntu do CI. Oracle roda no workflow próprio. Db2, DynamoDB sem emulador e serviços gerenciados não são executados contra um servidor real.
