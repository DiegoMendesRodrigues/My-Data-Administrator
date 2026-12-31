# Architecture Decision Records

Decisões de arquitetura relevantes do My Data Administrator. Um ADR aprovado detalha ou substitui uma decisão marcada como pendente na EAS ou no DADS.

## Fluxo

1. Copie [`template.md`](template.md) para `ADR-MDA-NNN-titulo-curto.md`, com o próximo número livre.
2. Abra um Pull Request com o status **Proposto**; registre PoCs e medições no próprio ADR.
3. Ao aprovar, mude o status para **Aprovado** e atualize o índice abaixo.
4. Um ADR aprovado não é editado: para mudar a decisão, crie outro que o substitua.

## ADRs obrigatórios (DADS §21)

| ADR | Tema | Bloqueia | Status |
|---|---|---|---|
| ADR-MDA-001 | Editor SQL (AvaloniaEdit) e integração Avalonia | Editor SQL completo | [Aprovado](ADR-MDA-001-editor-sql.md) (AvaloniaEdit; validação no Linux na Fase 3) |
| ADR-MDA-002 | Distribuição e atualização de drivers | Empacotamento dos conectores | [Aprovado](ADR-MDA-002-distribuicao-e-atualizacao-de-drivers.md) (componentes nativos proprietários não são redistribuídos) |
| ADR-MDA-003 | Secret Service e Windows Credential Manager | Armazenamento de credenciais | [Aprovado](ADR-MDA-003-cofre-de-segredos.md) |
| ADR-MDA-004 | Isolamento de conectores nativos | Conectores que exigem isolamento | [Aprovado](ADR-MDA-004-isolamento-de-conectores-nativos.md) (processo auxiliar por sessão; PoC concluída) |
| [ADR-MDA-005](ADR-MDA-005-diagramas-er.md) | Biblioteca de diagramas | Modelagem visual | Aprovado (desenho próprio, Sprint 32) |
| ADR-MDA-006 | Retenção do histórico SQL | Política final de histórico | [Aprovado](ADR-MDA-006-historico-sql.md) |
| ADR-MDA-007 | Assinatura e atualização | Release pública | [Aprovado](ADR-MDA-007-empacotamento-assinatura-e-atualizacao.md) (assinatura ainda não contratada) |
| ADR-MDA-008 | Parsing e LSP por dialeto | Diagnósticos avançados | Pendente |

## Outros ADRs

| ADR | Tema | Status |
|---|---|---|
| [ADR-MDA-009](ADR-MDA-009-driver-sqlite.md) | Driver do conector SQLite | Aprovado |
| [ADR-MDA-010](ADR-MDA-010-driver-postgresql.md) | Driver do conector PostgreSQL | Aprovado |
| [ADR-MDA-011](ADR-MDA-011-driver-sqlserver.md) | Driver do conector SQL Server | Aprovado |
| [ADR-MDA-012](ADR-MDA-012-driver-mysql-mariadb.md) | Driver dos conectores MySQL e MariaDB | Aprovado |
| [ADR-MDA-013](ADR-MDA-013-driver-duckdb.md) | Driver do conector DuckDB | Aprovado |
| [ADR-MDA-015](ADR-MDA-015-security-engine.md) | Security Engine: risco e confirmação de comandos | Aprovado |
| [ADR-MDA-016](ADR-MDA-016-auditoria-local.md) | Auditoria local de operações | Aprovado |
| [ADR-MDA-017](ADR-MDA-017-componente-de-grade.md) | Componente de grade de dados | Aprovado |
| [ADR-MDA-018](ADR-MDA-018-edicao-de-dados.md) | Edição de dados e identificação de registros | Aprovado |
| [ADR-MDA-019](ADR-MDA-019-importacao-e-exportacao.md) | Importação e exportação de dados | Aprovado (Sylvan.Data.Excel para ler XLSX) |
| [ADR-MDA-020](ADR-MDA-020-administracao-e-previa-de-ddl.md) | Administração básica e prévia de DDL | Aprovado |
| [ADR-MDA-021](ADR-MDA-021-edicao-de-dados-v2.md) | Edição de dados, versão 2 | Aprovado (emenda o ADR-018) |
| [ADR-MDA-023](ADR-MDA-023-conectores-de-documentos-mongodb.md) | Família de documentos: MongoDB (somente leitura primeiro) | Aprovado |
| [ADR-MDA-024](ADR-MDA-024-conectores-chave-valor-redis.md) | Família chave-valor: Redis (somente leitura primeiro) | Aprovado |
| [ADR-MDA-022](ADR-MDA-022-importacao-em-volume.md) | Importação em volume (INSERT multilinha; carga nativa adiada) | Aprovado (emenda o ADR-019) |
| [ADR-MDA-025](ADR-MDA-025-modelo-de-esquema.md) | Modelo de esquema estruturado e arquivo do modelo | Aprovado |
| [ADR-MDA-026](ADR-MDA-026-ddl-comparacao-e-sincronizacao.md) | DDL a partir do modelo, comparação e sincronização de esquema | Aprovado (implementado nas Sprints 28 a 30) |
| [ADR-MDA-027](ADR-MDA-027-transferencia-de-tabelas.md) | Transferência de tabelas entre conexões | Aprovado (Sprint 31) |
| [ADR-MDA-028](ADR-MDA-028-opcoes-do-conector-e-identidade-externa.md) | Opções do conector e autenticação por identidade externa | Aprovado (opções na Sprint 34; tokens na Sprint 36) |
| [ADR-MDA-029](ADR-MDA-029-valkey-e-ferretdb.md) | Valkey e FerretDB | Aprovado (Sprint 34) |
| [ADR-MDA-030](ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md) | Serviços gerenciados com usuário e senha | Aprovado (Sprint 35) |
| [ADR-MDA-031](ADR-MDA-031-autenticacao-por-identidade-da-nuvem.md) | Autenticação por identidade da nuvem | Aprovado (Sprint 36) |
| [ADR-MDA-032](ADR-MDA-032-driver-oracle.md) | Driver do conector Oracle (ODP.NET) | Aprovado (Sprint 37; licença do driver aprovada em 22/12/2026, ADR-MDA-002) |
| [ADR-MDA-033](ADR-MDA-033-driver-firebird.md) | Driver do conector Firebird (FirebirdClient) | Aprovado (Sprint 38) |
| [ADR-MDA-034](ADR-MDA-034-couchdb.md) | Conector CouchDB (HTTP, sem pacote), somente leitura | Aprovado (Sprint 39) |
| [ADR-MDA-035](ADR-MDA-035-driver-cassandra.md) | Driver do conector Cassandra (DataStax), somente leitura | Aprovado (Sprint 39) |
| [ADR-MDA-036](ADR-MDA-036-couchbase.md) | Conector Couchbase por HTTP (SQL++), somente leitura | Aprovado (Sprint 40) |
| [ADR-MDA-037](ADR-MDA-037-driver-dynamodb.md) | Driver do conector DynamoDB (AWSSDK.DynamoDBv2), somente leitura | Aprovado (Sprint 41) |
| [ADR-MDA-038](ADR-MDA-038-driver-cosmosdb.md) | Driver do conector Cosmos DB (API NoSQL, modo Gateway), somente leitura | Aprovado (Sprint 41) |
| [ADR-MDA-039](ADR-MDA-039-provedor-ado-net-remoto.md) | Provedor ADO.NET remoto e host auxiliar (refina o ADR-MDA-004) | Aprovado (Sprint 42) |
| [ADR-MDA-040](ADR-MDA-040-driver-db2.md) | Driver do conector IBM Db2 (cliente do usuário, carregado no host) | Aprovado (Sprint 42) |
| [ADR-MDA-041](ADR-MDA-041-informix-reservado.md) | Informix adiado até haver servidor e cliente para validar | Aprovado (Sprint 42) |
| [ADR-MDA-042](ADR-MDA-042-porta-de-monitoramento.md) | Porta de monitoramento: origem, granularidade e sessão própria | Aprovado (Sprint 44) |
| [ADR-MDA-043](ADR-MDA-043-historico-de-metricas.md) | Histórico local de métricas | Aprovado (Sprint 45) |
| [ADR-MDA-044](ADR-MDA-044-consultas-planos-e-indices.md) | Consultas custosas, planos e índices | Aprovado (Sprint 46) |
| [ADR-MDA-045](ADR-MDA-045-alertas-locais.md) | Alertas locais | Aprovado (Sprint 47) |
| [ADR-MDA-046](ADR-MDA-046-backup-e-restauracao.md) | Backup e restauração | Aprovado (Sprint 48) |
| [ADR-MDA-047](ADR-MDA-047-agendamento-local.md) | Agendamento local de tarefas | Substituído: funcionalidade removida em 22/12/2026 |
| [ADR-MDA-048](ADR-MDA-048-provedores-de-ia-locais.md) | Porta de IA, provedores locais e adesão | Aprovado (Sprint 51) |
| [ADR-MDA-049](ADR-MDA-049-context-broker-e-mascaramento.md) | Context Broker, mascaramento, prévia e consentimento | Aprovado (Sprint 52) |
| [ADR-MDA-050](ADR-MDA-050-sql-assistant-devolve-texto.md) | SQL Assistant devolve texto | Aprovado (Sprint 53) |
| [ADR-MDA-051](ADR-MDA-051-provedores-em-nuvem.md) | Provedores de IA em nuvem por HTTP | Aprovado (Sprint 54) |
| [ADR-MDA-052](ADR-MDA-052-assistentes-e-documentacao.md) | Assistentes e documentação | Aprovado (Sprints 55 e 56) |
| [ADR-MDA-053](ADR-MDA-053-banco-local-cifrado.md) | Banco local cifrado | Aprovado (22/12/2026); implementado (Fase 9) |
| [ADR-MDA-054](ADR-MDA-054-compatibilidade-de-sgbd-e-drivers.md) | Compatibilidade de SGBDs e drivers | Proposto (31/12/2026) |
| [ADR-MDA-055](ADR-MDA-055-pasta-de-dados-configuravel.md) | Pasta de dados escolhida pelo usuário | Aprovado (25/12/2026, com ressalva); implementado |
| [ADR-MDA-056](ADR-MDA-056-reconexao-de-sessoes.md) | Reconexão e manutenção de sessões | Aprovado (25/12/2026, com ressalva); implementado |
| [ADR-MDA-057](ADR-MDA-057-edicao-no-resultado-e-filtros-da-grade.md) | Edição no resultado, rodapé de ações e filtros da grade | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-058](ADR-MDA-058-mais-provedores-de-ia.md) | Mais provedores de IA remotos | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-059](ADR-MDA-059-backup-por-programas-do-banco.md) | Backup pelos programas do próprio banco | Aprovado (25/12/2026, com ressalva); implementado |
| [ADR-MDA-060](ADR-MDA-060-tela-de-nova-tabela.md) | Tela de nova tabela | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-061](ADR-MDA-061-download-das-ferramentas-de-backup.md) | Download das ferramentas de backup | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-062](ADR-MDA-062-menus-de-tabela-e-pastas.md) | Menus da tabela e das pastas do explorador | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-063](ADR-MDA-063-tls-com-certificados.md) | Modo SSL e certificados por conexão | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-064](ADR-MDA-064-copia-de-banco.md) | Cópia dos dados de um banco inteiro | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-065](ADR-MDA-065-duckdb-em-servidor.md) | DuckDB em servidor pelo protocolo do PostgreSQL | Aprovado (25/12/2026, com ressalva) |
| [ADR-MDA-066](ADR-MDA-066-arvore-do-plano-estimado.md) | Árvore do plano estimado | Aprovado (24/12/2026); implementado |
| [ADR-MDA-067](ADR-MDA-067-variaveis-e-parametros-nos-scripts.md) | Variáveis e parâmetros nos scripts | Aprovado (24/12/2026); implementado |
| [ADR-MDA-068](ADR-MDA-068-execucao-real-do-plano.md) | Execução real para medir o plano | Aprovado (24/12/2026); implementado |
| [ADR-MDA-069](ADR-MDA-069-gestao-de-usuarios-papeis-e-permissoes.md) | Gestão de usuários, papéis e permissões | Aprovado (24/12/2026); implementado (Sprints 58 a 62 da Fase 10; aceite manual parcial) |
| [ADR-MDA-070](ADR-MDA-070-pastas-do-esquema-no-explorador.md) | Pastas do esquema no explorador | Aprovado |
| [ADR-MDA-071](ADR-MDA-071-catalogos-do-servidor.md) | Catálogos do servidor, administração e tarefas salvas | Aprovado |
| [ADR-MDA-072](ADR-MDA-072-nivel-bancos-de-dados.md) | Nível "Bancos de dados": várias bases por conexão | Aprovado |
| [ADR-MDA-073](ADR-MDA-073-transferencia-em-lote-com-criacao.md) | Transferência em lote com criação das tabelas | Aprovado (25/12/2026; substitui a decisão 1 do ADR-027); implementado (Fase 11) |
| [ADR-MDA-074](ADR-MDA-074-busca-no-banco-inteiro.md) | Busca de objetos e de texto no banco inteiro | Aprovado (25/12/2026); implementado (Fase 11) |
| [ADR-MDA-075](ADR-MDA-075-agrupamento-e-graficos.md) | Agrupamento, cálculos e gráficos sobre o resultado | Aprovado (25/12/2026); implementado (Fase 11) |
| [ADR-MDA-076](ADR-MDA-076-comparacao-e-sincronizacao-de-dados.md) | Comparação e sincronização de dados | Aprovado (25/12/2026); implementado (Fase 11) |
| [ADR-MDA-077](ADR-MDA-077-gerador-de-dados-ficticios.md) | Gerador de dados fictícios | Aprovado (25/12/2026); implementado (Fase 11) |
| [ADR-MDA-078](ADR-MDA-078-imagens-e-documentos.md) | Imagens e documentos no painel Valor | Aprovado (25/12/2026; estende o ADR-057); implementado (Fase 11) |
| [ADR-MDA-079](ADR-MDA-079-dados-espaciais.md) | Dados espaciais em mapa | Aprovado (25/12/2026); implementado (Fase 11) |
| [ADR-MDA-080](ADR-MDA-080-edicao-mongodb.md) | Edição de documentos no MongoDB | Aprovado (25/12/2026; estende o ADR-023); implementado (Fase 11) |
| [ADR-MDA-081](ADR-MDA-081-edicao-redis.md) | Edição de chaves no Redis | Aprovado (25/12/2026; estende o ADR-024); implementado (Fase 11) |
| [ADR-MDA-082](ADR-MDA-082-transferencia-para-tabela-com-linhas.md) | Transferência para tabela que já tem linhas | Aprovado (27/12/2026; complementa o ADR-027); implementado |
| [ADR-MDA-083](ADR-MDA-083-busca-em-dados-sem-diferenciar-maiusculas.md) | Busca em dados sem diferenciar maiúsculas | Aprovado (27/12/2026; substitui em parte o ADR-074); implementado |
| [ADR-MDA-084](ADR-MDA-084-criar-e-excluir-colecao-mongodb.md) | Criar e excluir coleção no MongoDB | Aprovado (27/12/2026; estende o ADR-080); implementado |
| [ADR-MDA-085](ADR-MDA-085-projetos-favoritos-e-marcadores.md) | Projetos, favoritos e marcadores | Aprovado (27/12/2026; Fase 12) |
| [ADR-MDA-086](ADR-MDA-086-integracao-git.md) | Integração com o Git do sistema | Aprovado (27/12/2026; Fase 12) |
| [ADR-MDA-087](ADR-MDA-087-repositorio-nao-confiavel-e-publicacao.md) | Repositório não confiável e proteção na publicação | Aprovado (27/12/2026; Fase 12) |
| [ADR-MDA-088](ADR-MDA-088-tunel-ssh-e-proxy-socks.md) | Túnel SSH e proxy SOCKS | Aprovado (27/12/2026; Fase 13) |
| [ADR-MDA-089](ADR-MDA-089-controle-manual-de-transacao.md) | Controle manual de transação | Aprovado (27/12/2026; Fase 13) |
| [ADR-MDA-090](ADR-MDA-090-driver-generico-odbc.md) | Driver genérico por ODBC | Aprovado (27/12/2026; Fase 13) |
| [ADR-MDA-091](ADR-MDA-091-depurador-de-procedures-plpgsql.md) | Depurador de procedures PL/pgSQL | Aprovado (27/12/2026; Fase 13) |
| [ADR-MDA-092](ADR-MDA-092-criacao-de-bancos.md) | Criação de bancos de dados | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-093](ADR-MDA-093-objetos-do-esquema-relacional.md) | Objetos do esquema relacional | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-094](ADR-MDA-094-edicao-relacional-v3.md) | Edição relacional v3 | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-095](ADR-MDA-095-usuarios-e-permissoes-v2.md) | Usuários e permissões v2 | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-096](ADR-MDA-096-contrato-de-escrita-nao-relacional.md) | Contrato de escrita não relacional | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-097](ADR-MDA-097-edicao-mongodb-e-ferretdb-v2.md) | Edição completa no MongoDB e FerretDB | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-098](ADR-MDA-098-edicao-redis-e-valkey-v2.md) | Edição completa no Redis e Valkey | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-099](ADR-MDA-099-escrita-couchdb.md) | Criação e edição no CouchDB | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-100](ADR-MDA-100-escrita-couchbase.md) | Criação e edição no Couchbase | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-101](ADR-MDA-101-escrita-cassandra.md) | Criação e edição no Cassandra | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-102](ADR-MDA-102-escrita-dynamodb.md) | Criação e edição no DynamoDB | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-103](ADR-MDA-103-escrita-cosmosdb.md) | Criação e edição no Cosmos DB | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-104](ADR-MDA-104-usuarios-nos-nao-relacionais.md) | Usuários nos não relacionais | Aprovado (27/12/2026; Fase 14) |
| [ADR-MDA-105](ADR-MDA-105-contas-em-servicos-git.md) | Contas no GitHub | Aprovado (27/12/2026; Fase 15) |
