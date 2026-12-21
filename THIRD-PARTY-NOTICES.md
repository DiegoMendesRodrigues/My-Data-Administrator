# Third-party notices

Componentes de terceiros distribuídos com o My Data Administrator e suas licenças.

Esta lista é atualizada sempre que um pacote entra em `Directory.Packages.props` ou um driver passa a ser redistribuído. Pacotes com licença incompatível com a Apache 2.0, ou cuja redistribuição não esteja confirmada, não entram sem ADR (EFT §4.2; EAS §7.4).

| Componente | Versão | Licença | Uso | Origem |
|---|---|---|---|---|
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | Contratos de injeção de dependências | https://github.com/dotnet/dotnet |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | Contratos de logging | https://github.com/dotnet/dotnet |
| Microsoft.Extensions.Hosting | 10.0.16 | MIT | Host genérico, DI e configuração | https://github.com/dotnet/dotnet |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.16 | MIT | Persistência local | https://github.com/dotnet/efcore |
| Microsoft.Data.Sqlite | 10.0.16 | MIT | Provider ADO.NET do SQLite | https://github.com/dotnet/efcore |
| SQLitePCLRaw (bundle_e_sqlite3) | transitivo | Apache-2.0 | Biblioteca nativa do SQLite | https://github.com/ericsink/SQLitePCL.raw |
| SQLite | transitivo | Domínio público | Motor do banco local | https://sqlite.org |
| Microsoft.Data.SqlClient (com SNI nativo no Windows) | 7.1.2 | MIT | Driver do conector SQL Server (ADR-MDA-011) | https://github.com/dotnet/SqlClient |
| DuckDB.NET.Data.Full (inclui DuckDB.NET.Bindings.Full e o motor DuckDB nativo) | 2.0.1 | MIT (DuckDB.NET e DuckDB) | Conector DuckDB embutido (ADR-MDA-013) | https://github.com/Giorgi/DuckDB.NET · https://duckdb.org |
| MongoDB.Driver (com MongoDB.Bson) | 3.5.0 | Apache 2.0 | Driver do conector MongoDB (ADR-MDA-023) | https://github.com/mongodb/mongo-csharp-driver |
| SharpCompress | 0.48.0 | MIT | Dependência transitiva do MongoDB.Driver, fixada acima da versão com vulnerabilidade conhecida (GHSA-6c8g-7p36-r338) | https://github.com/adamhathcock/sharpcompress |
| Snappier | 1.3.1 | BSD 3-Clause | Dependência transitiva do MongoDB.Driver, fixada acima da versão com vulnerabilidade conhecida (GHSA-pggp-6c3x-2xmx) | https://github.com/brantburnett/Snappier |
| StackExchange.Redis | 3.6.0 | MIT | Driver do conector Redis (ADR-MDA-024) | https://github.com/StackExchange/StackExchange.Redis |
| AWSSDK.RDS (com AWSSDK.Core) | 4.1.100.1 | Apache 2.0 | Token IAM do RDS e do Aurora (ADR-MDA-031) | https://github.com/aws/aws-sdk-net |
| AWSSDK.DynamoDBv2 | 4.1.100.1 | Apache 2.0 | Conector DynamoDB, somente leitura (ADR-MDA-037) | https://github.com/aws/aws-sdk-net |
| Newtonsoft.Json | 13.0.4 | MIT | Exigido pelo Microsoft.Azure.Cosmos (referência explícita) | https://github.com/JamesNK/Newtonsoft.Json |
| Microsoft.Azure.Cosmos | 3.65.0 | MIT | Conector Cosmos DB (API NoSQL), somente leitura, modo Gateway (ADR-MDA-038) | https://github.com/Azure/azure-cosmos-dotnet-v3 |
| AWSSDK.DSQL | 4.1.101.1 | Apache 2.0 | Token IAM do Aurora DSQL (ADR-MDA-031) | https://github.com/aws/aws-sdk-net |
| Azure.Identity | 1.21.0 | MIT | Token do Microsoft Entra ID para o Azure SQL (ADR-MDA-031) | https://github.com/Azure/azure-sdk-for-net |
| Google.Apis.Auth | 1.80.0 | Apache 2.0 | Token do Google Cloud IAM para o Cloud SQL e o AlloyDB (ADR-MDA-031) | https://github.com/googleapis/google-api-dotnet-client |
| MySqlConnector | 2.6.2 | MIT | Driver dos conectores MySQL e MariaDB (ADR-MDA-012) | https://github.com/mysql-net/MySqlConnector |
| Npgsql | 10.0.4 | PostgreSQL License | Driver do conector PostgreSQL (ADR-MDA-010) | https://github.com/npgsql/npgsql |
| CassandraCSharpDriver | 3.23.0 | Apache 2.0 | Driver do conector Cassandra (ADR-MDA-035) | https://github.com/datastax/csharp-driver |
| FirebirdSql.Data.FirebirdClient | 10.3.4 | Initial Developer's Public License v1.0 (IDPL, derivada da MPL) | Driver do conector Firebird (ADR-MDA-033) | https://github.com/FirebirdSQL/NETProvider |
| Oracle.ManagedDataAccess.Core | 23.26.401 | Oracle Free Use Terms and Conditions (FUTC; não OSI) | Driver do conector Oracle (ADR-MDA-032); termos de uso e redistribuição em https://www.oracle.com/downloads/licenses/oracle-free-license.html | https://www.nuget.org/packages/Oracle.ManagedDataAccess.Core |
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent | 12.2.2 | MIT | Interface multiplataforma | https://github.com/AvaloniaUI/Avalonia |
| SkiaSharp, HarfBuzzSharp | transitivo | MIT | Renderização e texto (Avalonia) | https://github.com/mono/SkiaSharp |
| Avalonia.Fonts.Inter (fonte Inter) | 12.2.2 | MIT (pacote) / SIL OFL 1.1 (fonte) | Fonte padrão da interface | https://github.com/rsms/inter |
| Avalonia.AvaloniaEdit, AvaloniaEdit.TextMate | 12.0.0 | MIT | Editor SQL (ADR-MDA-001) | https://github.com/AvaloniaUI/AvaloniaEdit |
| Avalonia.Controls.DataGrid | 12.1.2 | MIT | Grade de dados e de resultados (ADR-MDA-017) | https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid |
| SpreadCheetah | 1.29.0 | MIT | Gravação de XLSX em fluxo na exportação (ADR-MDA-019) | https://github.com/sveinungf/spreadcheetah |
| Sylvan.Data.Excel | 0.5.8 | MIT | Leitura de XLSX em fluxo na importação (ADR-MDA-019) | https://github.com/MarkPflug/Sylvan.Data.Excel |
| TextMateSharp, TextMateSharp.Grammars | 2.0.3 (transitivo) | MIT | Realce de sintaxe por gramáticas TextMate; o pacote embute gramáticas e temas do VS Code (MIT) e de terceiros | https://github.com/danipen/TextMateSharp |
| Onigwrap | 1.0.10 (transitivo) | MIT | Biblioteca nativa do realce (empacota o Oniguruma) | https://github.com/danipen/Onigwrap |
| Oniguruma | embutido no Onigwrap | BSD-2-Clause | Motor de expressões regulares do TextMate; texto da licença no `THIRD-PARTY-NOTICES.TXT` do pacote Onigwrap | https://github.com/kkos/oniguruma |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM (ObservableObject, comandos) | https://github.com/CommunityToolkit/dotnet |
| Serilog, Serilog.Extensions.Hosting, Serilog.Sinks.File | 4.4.2 / 10.0.0 / 8.0.0 | Apache-2.0 | Logs locais estruturados | https://github.com/serilog |

Pacotes usados só no desenvolvimento ou nos testes (dotnet-ef, Microsoft.EntityFrameworkCore.Design, xunit.v3, NetArchTest.Rules, Avalonia.Headless, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.TimeProvider.Testing) não são distribuídos com o aplicativo.
