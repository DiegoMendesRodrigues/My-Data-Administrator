# Fase 6: Conectores adicionais e conectividade cloud (Sprints 34 a 43)

**Atualização:** plano aprovado e executado; a fase está encerrada no código, com aceite manual pendente em [Fase-6-aceite.md](Fase-6-aceite.md). O texto abaixo é o do plano.

**Situação (21/12/2026): plano proposto, aguardando a aprovação do responsável pelo produto** (decisões no fim do documento). Une as fases 6 (conectores adicionais) e 7 (conectividade cloud) do roadmap da EFT §13 em uma só, porque a maior parte dos serviços gerenciados reaproveita conectores que já existem e a parte nova de verdade (autenticação por identidade da nuvem) é pequena e transversal.

**Condição de saída da fase (EFT §25):** os conectores do escopo abaixo funcionando com capacidades, limites e documentação por conector, autenticação em nuvem sem segredo persistido e sem servidor central. Nenhuma fase conta como concluída só pela interface (EFT §25): exige implementação funcional, testes, documentação e evidência de aceite.

**Requisitos:** catálogo da EFT §3.1 a §3.4 (Oracle, Firebird, Db2, Informix, Cassandra, Couchbase, CouchDB, FerretDB, Valkey e os serviços de nuvem da §3.2), RF-MDA-003 e RF-MDA-007 (conexão e autenticação), RNF-MDA-003 e RNF-MDA-004 (segredos), RNF-MDA-012 e RNF-MDA-014 (driver e licença), CA-MDA-001 e CA-MDA-010, EFT §2.3 (sem servidor central) e §10.1.

**Princípio da fase:** cada conector é oficial, declara suas capacidades por operação e herda a suíte comum `ConnectorContractTests`; o que o serviço ou o banco não faz fica `Unsupported` com explicação, nunca simulado. Conectores novos de documentos e chave-valor começam **somente leitura**, no desenho dos ADR-023 e ADR-024. Nenhuma credencial de nuvem é guardada pelo aplicativo: tokens ficam só em memória.

## Estado de partida (verificado no código)

- 8 conectores: SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, DuckDB (relacionais), MongoDB e Redis (somente leitura). `MySql` e `MariaDB` são dois IDs no mesmo projeto (ADR-012): é o modelo para os serviços gerenciados.
- `ConnectionOptions.ProviderOptions` existe em `IConnectionFactory.cs`, mas `FromProfile` passa um dicionário vazio: o perfil **não grava opções do conector** (região, perfil da nuvem, tenant). Isto bloqueia a autenticação em nuvem e é a primeira entrega.
- `AuthenticationKind` já tem `Token` e `ExternalIdentity`; nenhum conector os usa.
- Os ADR-MDA-002 (distribuição e atualização de drivers) e ADR-MDA-004 (isolamento de conectores nativos) estão **Pendentes**. Bloqueiam só Db2 e Informix (drivers nativos).
- Matriz de capacidades, mapa de dialetos do SQL Engine (`ISqlDialectRegistry`) e `ConnectorRegistry` são organizados por ID de conector; um teste em `Integration.Desktop` exige dialeto explícito para todo conector registrado.
- Exclusões da EFT §2.2 continuam valendo: Redshift, Athena, BigQuery, Firestore, NetSuite, Snowflake e plugins de terceiros.

## Sprints

| Sprint | Entrega | Depende de |
|---|---|---|
| 34 | **Base.** Opções do conector gravadas no perfil (`provider_options`, ADR novo); Valkey (`valkey`, no projeto `Redis`) e FerretDB (`ferretdb`, no projeto `MongoDb`). Nenhum pacote novo | ADR de opções |
| 35 | **Gerenciados com usuário e senha.** `aurora-postgresql`, `aurora-mysql`, `alloydb`, `cloudsql-postgresql`, `cloudsql-mysql`, `cloudsql-sqlserver`, `azure-sql`, `azure-sql-mi`, `singlestore`: subclasses com manifesto, dialeto e documentação próprios | 34 |
| 36 | **Autenticação em nuvem.** `IAccessTokenProvider`; token IAM do RDS (Aurora), Entra ID (Azure SQL) e Google IAM (Cloud SQL, AlloyDB); entra também `aurora-dsql`, que exige IAM | 35, ADR de autenticação |
| 37 | **Oracle**, completo: metadados, `schema.read`, abrir dados, edição, administração; perfil do lexer e divisor de blocos PL/SQL terminados por `/` | ADR do driver |
| 38 | **Firebird**, completo, com divisor PSQL e `SET TERM` | ADR do driver |
| 39 | **Cassandra (CQL) e CouchDB**, somente leitura | ADR dos drivers |
| 40 | **Couchbase (SQL++)**, somente leitura | ADR do driver |
| 41 | **DynamoDB e Cosmos DB (só a API NoSQL)**, somente leitura | 36, ADR dos drivers |
| 42 | **Db2 e Informix**, só se os ADR-002 e ADR-004 forem aprovados antes; senão a sprint fica "Reservada" e a fase fecha sem eles. **Reservada em 21/12/2026**; os dois ADR foram aprovados no mesmo dia e a sprint foi reestimada em cinco entregas (host auxiliar, segurança do host, Db2, Informix, encerramento) em [`Sprint-42-db2-informix.md`](Sprint-42-db2-informix.md) | ADR-002, ADR-004 |
| 43 | **Encerramento:** matriz de capacidades, `docs/connectors/`, `docs/plano/Fase-6-aceite.md`, `CLAUDE.md` | todas |

## Decisões de desenho

1. **Um ID de conector por serviço.** Aurora, Cloud SQL, AlloyDB, Azure SQL e SingleStore têm manifesto e documentação próprios, no projeto do conector que reaproveitam. As capacidades mudam de verdade: Azure SQL Database não tem `USE` entre bancos; SingleStore não aplica chaves estrangeiras; Aurora DSQL não tem chave estrangeira e aceita um DDL por transação (sincronização de esquema `Unsupported`). A alternativa de um "tipo de serviço" dentro do perfil foi descartada: o conector de um perfil não muda ao editar e a matriz ficaria escondida.
2. **Opções do conector no perfil** (ADR novo "Opções do conector e autenticação por identidade externa"): coluna `provider_options` (JSON) em `connection_profiles` (migration nova), com lista de chaves permitidas por manifesto e recusa de qualquer chave com cara de segredo. Valores não sensíveis (região, nome do perfil da nuvem, tenant, serviço) ficam no perfil; segredo nunca.
3. **Autenticação em nuvem.** Porta `IAccessTokenProvider` em `Application.Abstractions`; um adaptador por provedor em projetos novos `Infrastructure/Cloud.Aws`, `Cloud.Azure` e `Cloud.Google`. Origem das credenciais: só a cadeia padrão do SDK (perfil ou SSO da AWS, Azure CLI ou navegador, gcloud ADC); o aplicativo não guarda chave de nuvem. O token é gerado ao abrir a conexão, mantido só em memória (`SecretLease`) e injetado pelos ganchos dos drivers (`UsePeriodicPasswordProvider` no Npgsql, `ProvidePasswordCallback` no MySqlConnector, `AccessTokenCallback` no SqlClient). Chave estática, se o usuário quiser, vai para o `ISecretStore`, como a senha. Cache do MSAL só em memória nesta fase; cache persistente só por ADR. Sem credencial na cadeia, erro `Dependency` com mensagem clara.
4. **Drivers** (um ADR por driver, proposto no mesmo PR; licenças e versões abaixo são prováveis e **precisam ser confirmadas em cada ADR**, RNF-MDA-012 e RNF-MDA-014):

| Banco | Driver | Licença provável | Código nativo |
|---|---|---|---|
| Oracle | `Oracle.ManagedDataAccess.Core` | Oracle Free Use Terms (não OSI; redistribuição a revisar) | Não |
| Db2 | `Net.IBM.Data.Db2` | IBM proprietária | Sim (clidriver por sistema operacional) |
| Informix | o mesmo driver do Db2, por DRDA | IBM proprietária | Sim |
| Firebird | `FirebirdSql.Data.FirebirdClient` | IDPL (estilo MPL) | Não, sem modo embutido |
| Cassandra | `CassandraCSharpDriver` | Apache 2.0 | Não |
| Couchbase | `CouchbaseNetClient` | Apache 2.0 | Não |
| CouchDB | `HttpClient` + `System.Text.Json` (sem pacote) | n/a | Não |
| DynamoDB | `AWSSDK.DynamoDBv2` | Apache 2.0 | Não |
| Cosmos DB | `Microsoft.Azure.Cosmos` | MIT | DLL nativa opcional no Windows; o ADR deve provar o modo Gateway sem ela no Linux |

   Pacotes de autenticação (Sprint 36): `AWSSDK.RDS`, `AWSSDK.DSQL`, `Azure.Identity`, `Google.Apis.Auth`; o suporte Entra do `Microsoft.Data.SqlClient` mudou de pacote na série 7 (confirmar).
5. **NoSQL novo é somente leitura**, com envelope validado e dialeto que só classifica leitura (ADR-023 e 024); DynamoDB e Cosmos têm operações próprias, não uma simulação relacional (EFT §3.2).

## Riscos

1. **Licenças Oracle e IBM.** Mitigação: revisão no ADR do driver antes de qualquer pacote; sem aprovação, o conector não entra.
2. **Db2 e Informix dependem de ADR pendente.** Não se contorna: a Sprint 42 só roda com os ADR-002 e ADR-004 aprovados.
3. **Peso dos containers no CI** (Oracle, Db2, Couchbase pesados; Cassandra demora a subir) e **emuladores instáveis** (Cosmos no Linux). Mitigação: workflow separado para os pesados.
4. **SingleStore exige chave de licença gratuita**, que no CI vira secret.
5. **FerretDB 2 liga a autenticação por padrão:** conferir se o conector MongoDB lida com usuário e senha.
6. **SDKs de nuvem aumentam bastante o pacote** de distribuição.
7. **Diferenças entre serviços gerenciados e o banco de origem** (permissões, DDL, extensões): cada manifesto declara o que muda e a documentação registra.

## Fora da fase

Escrita em qualquer NoSQL novo; Gremlin, Table, PostgreSQL e Cassandra do Cosmos (estas duas só como nota de compatibilidade); embutir o Cloud SQL Auth Proxy (o usuário roda o dele e aponta para `localhost`); APIs de plano de controle (criar instância, escalar, custos); Firebird embutido e o SDK nativo do Informix; Couchbase Analytics e Eventing; sincronização de esquema no DSQL; JDBC e ODBC (EFT §14.2); Spanner e outros candidatos da EFT; o que a EFT §2.2 exclui.

## Testes

- **Contrato (`Contracts.Connectors`):** todo conector novo herda `ConnectorContractTests`; `CapabilityMatrixTests` exige todas as chaves, com explicação no que não for `Complete`, e compara a matriz de `docs/connectors/README.md`.
- **CI, job Ubuntu atual:** containers leves (Firebird, CouchDB, Valkey, FerretDB, DynamoDB Local, Cassandra) por `MDA_TEST_<BANCO>`, no padrão de `TestServers`; `MDA_REQUIRE_TEST_SERVERS=true` no CI.
- **Workflow separado** (agendado, `workflow_dispatch` e filtro por caminho dos conectores) para Oracle (`gvenzl/oracle-free`), Couchbase, emulador do Cosmos e SingleStore; Db2 só se a Sprint 42 acontecer.
- **Nuvem sem conta paga:** testes unitários com um provedor de token falso e um teste de integração em que o token falso devolve a senha de um PostgreSQL ou MySQL local, provando a ligação com o gancho do driver. A nuvem real fica no aceite manual.
- **`tests/Architecture`:** tipos dos SDKs de nuvem só em `Infrastructure/Cloud.*` e nos conectores; projetos novos em `ProductionAssemblies.cs` e `LayerDependencyTests`.
- **Segurança:** `provider_options` recusa chave sensível; o token nunca aparece no log (passa pelo `SensitiveDataRedactor`).
- **`Integration.Desktop`:** dialeto explícito para todo conector novo.

## Regras

- **Pacotes:** nenhum pacote novo antes do ADR correspondente aprovado e do aviso ao responsável; versão em `Directory.Packages.props`, `PackageReference` sem versão e linha em `THIRD-PARTY-NOTICES.md`.
- Cada driver novo entra com ADR proposto no mesmo PR; Db2 e Informix não entram sem os ADR-002 e ADR-004.
- Um PR e um commit por sprint, CI verde (Windows e Ubuntu) antes da próxima.
- Textos em `Strings.resx` e `Strings.en.resx`; documentação de cada conector em `docs/connectors/`.

## Aceite da fase

- Todo conector do escopo herda `ConnectorContractTests` e passa no CI ou no workflow pesado.
- `CapabilityMatrixTests` cobre todos os IDs, com explicação nas capacidades que não são `Complete`; há um documento por conector em `docs/connectors/`.
- Autenticação IAM do RDS, Entra ID e Google IAM funcionando contra a nuvem real (aceite manual), sem segredo em disco nem em log.
- Cada driver tem ADR e linha em `THIRD-PARTY-NOTICES.md`.
- Testes de arquitetura dos projetos novos e do isolamento dos SDKs de nuvem.
- Aceite manual em `docs/plano/Fase-6-aceite.md`: nuvem real por provedor, leitor de tela nas telas novas, Linux (X11 e Wayland), conferência dos manifestos de capacidade com os serviços reais.

## Decisões que o responsável pelo produto precisa tomar

1. **Aprovar este plano** (ordem, escopo e o que fica fora).
2. **Um ID de conector por serviço gerenciado**, em vez de um tipo de serviço no perfil.
3. **Autenticação em nuvem** só pela cadeia padrão dos SDKs, sem guardar chave de nuvem e com cache de token só em memória.
4. **Db2 e Informix:** aceitar que ficam condicionados à aprovação dos ADR-002 e ADR-004 e que a fase pode fechar sem eles.
5. **Conectores NoSQL novos somente leitura**, e o Cosmos só na API NoSQL.
6. **Licenças Oracle e IBM:** aceitar que a revisão do ADR pode barrar o conector.
