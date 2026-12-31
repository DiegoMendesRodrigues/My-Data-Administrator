# Third-party notices

Componentes de terceiros distribuídos com o My Data Administrator e suas licenças.

Esta lista é atualizada sempre que um pacote entra em `Directory.Packages.props` ou um driver passa a ser redistribuído. Pacotes com licença incompatível com a Apache 2.0, ou cuja redistribuição não esteja confirmada, não entram sem ADR (EFT §4.2; EAS §7.4).

| Componente | Versão | Licença | Uso | Origem |
|---|---|---|---|---|
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.16 | MIT | Contratos de injeção de dependências | https://github.com/dotnet/dotnet |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | Contratos de logging | https://github.com/dotnet/dotnet |
| Microsoft.Extensions.Hosting | 10.0.16 | MIT | Host genérico, DI e configuração | https://github.com/dotnet/dotnet |
| Microsoft.EntityFrameworkCore.Sqlite.Core | 10.0.16 | MIT | Persistência local | https://github.com/dotnet/efcore |
| Microsoft.Data.Sqlite.Core | 10.0.16 | MIT | Provider ADO.NET do SQLite | https://github.com/dotnet/efcore |
| SQLite3MC.PCLRaw.bundle | 2.8.0 | MIT | SQLite3 Multiple Ciphers: biblioteca nativa do SQLite, com cifra do banco local (ADR-MDA-053) | https://github.com/utelle/SQLite3MultipleCiphers-NuGet |
| SQLite | transitivo | Domínio público | Motor do banco local | https://sqlite.org |
| Microsoft.Data.SqlClient | 7.1.2 | MIT | Driver do conector SQL Server (ADR-MDA-011) | https://github.com/dotnet/SqlClient |
| Microsoft.Data.SqlClient.SNI.runtime (biblioteca nativa, só no Windows) | 7.1.2 (transitivo) | Microsoft Software License Terms (não OSI): redistribuível em código objeto só como parte de um aplicativo, com termos ao usuário final que a protejam ao menos tanto quanto o contrato; texto em `licenses/` | Rede do driver do SQL Server no Windows | https://www.nuget.org/packages/Microsoft.Data.SqlClient.SNI.runtime |
| DuckDB.NET.Data.Full (inclui DuckDB.NET.Bindings.Full e o motor DuckDB nativo) | 2.0.1 | MIT (DuckDB.NET e DuckDB) | Conector DuckDB embutido (ADR-MDA-013) | https://github.com/Giorgi/DuckDB.NET · https://duckdb.org |
| MongoDB.Driver (com MongoDB.Bson) | 3.14.2 | Apache 2.0 | Driver do conector MongoDB (ADR-MDA-023) | https://github.com/mongodb/mongo-csharp-driver |
| SharpCompress | 0.50.12 | MIT | Dependência transitiva do MongoDB.Driver, fixada acima da versão com vulnerabilidade conhecida (GHSA-6c8g-7p36-r338) | https://github.com/adamhathcock/sharpcompress |
| Snappier | 1.3.3 | BSD 3-Clause | Dependência transitiva do MongoDB.Driver, fixada acima da versão com vulnerabilidade conhecida (GHSA-pggp-6c3x-2xmx) | https://github.com/brantburnett/Snappier |
| StackExchange.Redis | 3.6.0 | MIT | Driver do conector Redis (ADR-MDA-024) | https://github.com/StackExchange/StackExchange.Redis |
| AWSSDK.RDS (com AWSSDK.Core) | 4.1.100.1 | Apache 2.0 | Token IAM do RDS e do Aurora (ADR-MDA-031) | https://github.com/aws/aws-sdk-net |
| AWSSDK.DynamoDBv2 | 4.1.100.1 | Apache 2.0 | Conector DynamoDB, somente leitura (ADR-MDA-037) | https://github.com/aws/aws-sdk-net |
| Newtonsoft.Json | 13.0.4 | MIT | Exigido pelo Microsoft.Azure.Cosmos (referência explícita) | https://github.com/JamesNK/Newtonsoft.Json |
| Microsoft.Azure.Cosmos (inclui as bibliotecas nativas ServiceInterop e QueryPlanInterop e, no Windows, o runtime do Visual C++) | 3.65.0 | MIT (pacote); avisos de terceiros em `licenses/` | Conector Cosmos DB (API NoSQL), somente leitura, modo Gateway (ADR-MDA-038) | https://github.com/Azure/azure-cosmos-dotnet-v3 |
| AWSSDK.DSQL | 4.1.103 | Apache 2.0 | Token IAM do Aurora DSQL (ADR-MDA-031) | https://github.com/aws/aws-sdk-net |
| Azure.Identity | 1.21.0 | MIT | Token do Microsoft Entra ID para o Azure SQL (ADR-MDA-031) | https://github.com/Azure/azure-sdk-for-net |
| Google.Apis.Auth | 1.80.0 | Apache 2.0 | Token do Google Cloud IAM para o Cloud SQL e o AlloyDB (ADR-MDA-031) | https://github.com/googleapis/google-api-dotnet-client |
| MySqlConnector | 2.6.2 | MIT | Driver dos conectores MySQL e MariaDB (ADR-MDA-012) | https://github.com/mysql-net/MySqlConnector |
| Npgsql | 10.0.4 | PostgreSQL License | Driver do conector PostgreSQL (ADR-MDA-010) | https://github.com/npgsql/npgsql |
| CassandraCSharpDriver | 3.23.0 | Apache 2.0 | Driver do conector Cassandra (ADR-MDA-035) | https://github.com/datastax/csharp-driver |
| FirebirdSql.Data.FirebirdClient | 10.3.4 | Initial Developer's Public License v1.0 (IDPL, derivada da MPL). Usado sem modificação; o código-fonte está disponível sob a IDPL no endereço de origem | Driver do conector Firebird (ADR-MDA-033) | https://github.com/FirebirdSQL/NETProvider |
| Oracle.ManagedDataAccess.Core | 23.26.401 | Oracle Free Distribution, Hosting, and Use Terms and Conditions, versão 1.0 (não OSI; os ADRs 002 e 032 a citam como FUTC): redistribuível sem modificação, sem cobrança pelo componente e com cópia da licença, que vai em `licenses/` | Driver do conector Oracle (ADR-MDA-032) | https://www.nuget.org/packages/Oracle.ManagedDataAccess.Core |
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent | 12.2.2 | MIT | Interface multiplataforma | https://github.com/AvaloniaUI/Avalonia |
| SkiaSharp, HarfBuzzSharp (com os pacotes `NativeAssets`) | 3.119.4 / 8.3.1.3 (transitivos) | MIT; as bibliotecas nativas embutem Skia, HarfBuzz, FreeType (FreeType License), ICU, libpng, libjpeg-turbo, libwebp e outros, com os textos em `licenses/` | Renderização e texto (Avalonia) | https://github.com/mono/SkiaSharp |
| Avalonia.Fonts.Inter (fonte Inter) | 12.2.2 | MIT (pacote) / SIL OFL 1.1 (fonte) | Fonte padrão da interface | https://github.com/rsms/inter |
| Avalonia.AvaloniaEdit, AvaloniaEdit.TextMate | 12.0.0 | MIT | Editor SQL (ADR-MDA-001) | https://github.com/AvaloniaUI/AvaloniaEdit |
| Avalonia.Controls.DataGrid | 12.1.2 | MIT | Grade de dados e de resultados (ADR-MDA-017) | https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid |
| SpreadCheetah | 1.29.0 | MIT | Gravação de XLSX em fluxo na exportação (ADR-MDA-019) | https://github.com/sveinungf/spreadcheetah |
| System.Data.Odbc | 10.0.16 | MIT | Driver ODBC, só no host auxiliar (ADR-MDA-090) | https://github.com/dotnet/runtime |
| SSH.NET | 2026.0.1 | MIT | Túnel SSH (ADR-MDA-088) | https://github.com/sshnet/SSH.NET |
| Sylvan.Data.Excel | 0.5.8 | MIT | Leitura de XLSX em fluxo na importação (ADR-MDA-019) | https://github.com/MarkPflug/Sylvan.Data.Excel |
| Bogus | 35.6.5 | MIT (com partes BSD-3-Clause) | Geração de dados fictícios (ADR-MDA-077) | https://github.com/bchavez/Bogus |
| TextMateSharp, TextMateSharp.Grammars | 2.0.3 (transitivo) | MIT; gramáticas embutidas sob MIT, Apache 2.0, BSD e a TextMate Bundle License (permissiva), com os textos nos `cgmanifest.json` dentro do próprio assembly | Realce de sintaxe por gramáticas TextMate; o pacote embute gramáticas e temas do VS Code e de terceiros | https://github.com/danipen/TextMateSharp |
| Onigwrap | 1.0.10 (transitivo) | MIT | Biblioteca nativa do realce (empacota o Oniguruma) | https://github.com/aikawayataro/Onigwrap |
| Oniguruma | embutido no Onigwrap | BSD-2-Clause | Motor de expressões regulares do TextMate; texto da licença em `licenses/` | https://github.com/kkos/oniguruma |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | MVVM (ObservableObject, comandos) | https://github.com/CommunityToolkit/dotnet |
| Serilog, Serilog.Extensions.Hosting, Serilog.Sinks.File | 4.4.2 / 10.0.0 / 8.0.0 | Apache-2.0 | Logs locais estruturados | https://github.com/serilog |
| Material Design Icons (Google) | caminhos em `Assets/Icons.axaml` | Apache 2.0 | Ícones da interface | https://github.com/google/material-design-icons |
| Natural Earth, países 1:110m (`ne_110m_admin_0_countries.geojson`, versão 5.1.2, SHA-256 `6866c877d39cba9c357620878839b336d569f8c662d3cfab4cb1dbe2d39c977f`; reduzido aos anéis com 2 casas em `Assets/Map/countries-110m.txt`) | 5.1.2 | Domínio público | Contorno de países do mapa, embutido (RF-MDA-038, ADR-MDA-079) | https://github.com/nvkelso/natural-earth-vector |

## Dependências transitivas

Pacotes que chegam pelos componentes acima. A lista cobre todo pacote dos `packages.lock.json` do Desktop e do host auxiliar (verificado por `ThirdPartyNoticesTests`).

| Pacotes | Licença | Vêm de |
|---|---|---|
| Apache.Arrow, Apache.Arrow.Scalars | Apache 2.0 | DuckDB.NET.Data.Full |
| AWSSDK.Core, AWSSDK.Extensions.Numerics | Apache 2.0 | AWSSDK.* |
| Avalonia.Angle.Windows.Natives (ANGLE) | BSD-3-Clause | Avalonia |
| Avalonia.BuildServices, Avalonia.FreeDesktop, Avalonia.FreeDesktop.AtSpi, Avalonia.HarfBuzz, Avalonia.Native, Avalonia.Remote.Protocol, Avalonia.Skia, Avalonia.Win32, Avalonia.X11 | MIT | Avalonia |
| Azure.Core, System.ClientModel | MIT | Azure.Identity |
| DnsClient | Apache 2.0 | MongoDB.Driver |
| DuckDB.NET.Bindings.Full | MIT | DuckDB.NET.Data.Full |
| Google.Apis, Google.Apis.Core | Apache 2.0 | Google.Apis.Auth |
| HarfBuzzSharp.NativeAssets.Linux, HarfBuzzSharp.NativeAssets.macOS, HarfBuzzSharp.NativeAssets.WebAssembly, HarfBuzzSharp.NativeAssets.Win32, SkiaSharp.NativeAssets.Linux, SkiaSharp.NativeAssets.macOS, SkiaSharp.NativeAssets.WebAssembly, SkiaSharp.NativeAssets.Win32 | MIT (com avisos de terceiros) | Avalonia |
| K4os.Compression.LZ4 | MIT | CassandraCSharpDriver |
| MicroCom.Runtime, Tmds.DBus.Protocol | MIT | Avalonia |
| Microsoft.Bcl.AsyncInterfaces, Microsoft.Bcl.Cryptography, Microsoft.Bcl.HashCode | MIT | drivers e SDKs da Microsoft |
| Microsoft.Data.SqlClient.Extensions.Abstractions, Microsoft.Data.SqlClient.Internal.Logging, Microsoft.SqlServer.Server | MIT | Microsoft.Data.SqlClient |
| Microsoft.EntityFrameworkCore, Microsoft.EntityFrameworkCore.Abstractions, Microsoft.EntityFrameworkCore.Analyzers, Microsoft.EntityFrameworkCore.Relational | MIT | Microsoft.EntityFrameworkCore.Sqlite.Core |
| Microsoft.Extensions.Caching.Abstractions, Microsoft.Extensions.Caching.Memory, Microsoft.Extensions.Configuration, Microsoft.Extensions.Configuration.Abstractions, Microsoft.Extensions.Configuration.Binder, Microsoft.Extensions.Configuration.CommandLine, Microsoft.Extensions.Configuration.EnvironmentVariables, Microsoft.Extensions.Configuration.FileExtensions, Microsoft.Extensions.Configuration.Json, Microsoft.Extensions.Configuration.UserSecrets, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.DependencyModel, Microsoft.Extensions.Diagnostics, Microsoft.Extensions.Diagnostics.Abstractions, Microsoft.Extensions.FileProviders.Abstractions, Microsoft.Extensions.FileProviders.Physical, Microsoft.Extensions.FileSystemGlobbing, Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging, Microsoft.Extensions.Logging.Configuration, Microsoft.Extensions.Logging.Console, Microsoft.Extensions.Logging.Debug, Microsoft.Extensions.Logging.EventLog, Microsoft.Extensions.Logging.EventSource, Microsoft.Extensions.Options, Microsoft.Extensions.Options.ConfigurationExtensions, Microsoft.Extensions.Primitives | MIT | Microsoft.Extensions.Hosting e EF Core |
| Microsoft.Identity.Client, Microsoft.Identity.Client.Extensions.Msal | MIT | Azure.Identity |
| Microsoft.IdentityModel.Abstractions, Microsoft.IdentityModel.JsonWebTokens, Microsoft.IdentityModel.Logging, Microsoft.IdentityModel.Protocols, Microsoft.IdentityModel.Protocols.OpenIdConnect, Microsoft.IdentityModel.Tokens, System.IdentityModel.Tokens.Jwt | MIT | Microsoft.Data.SqlClient |
| BouncyCastle.Cryptography | MIT (inclui um bzip2 modificado sob Apache 2.0) | SSH.NET |
| MongoDB.Bson | Apache 2.0 | MongoDB.Driver |
| RESPite | MIT | StackExchange.Redis |
| Serilog.Extensions.Logging | Apache 2.0 | Serilog.Extensions.Hosting |
| SQLitePCLRaw.core | Apache 2.0 | Microsoft.Data.Sqlite.Core |
| SQLite3MC.PCLRaw.lib, SQLite3MC.PCLRaw.provider | MIT | SQLite3MC.PCLRaw.bundle |
| System.CodeDom, System.Configuration.ConfigurationManager, System.Diagnostics.EventLog, System.Diagnostics.PerformanceCounter, System.DirectoryServices.Protocols, System.IO.Hashing, System.Management, System.Memory.Data, System.Security.Cryptography.Pkcs, System.Security.Cryptography.ProtectedData, System.Threading.RateLimiting | MIT | drivers e SDKs acima |
| ZstdSharp.Port | MIT | MongoDB.Driver |

Pacotes usados só no desenvolvimento ou nos testes (dotnet-ef, Microsoft.EntityFrameworkCore.Design, xunit.v3, NetArchTest.Rules, Avalonia.Headless, Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.TimeProvider.Testing) não são distribuídos com o aplicativo.

## Textos das licenças

O build do Desktop copia este arquivo, `LICENSE` e `NOTICE` para a pasta do aplicativo e grava em `licenses/<pacote>/` os arquivos de licença e de avisos que cada pacote traz. Para os que não trazem o arquivo, valem os textos abaixo. A Apache License 2.0 está em `LICENSE`.

### MIT

- Avalonia, Avalonia.Controls.DataGrid: Copyright 2013-2026 © The AvaloniaUI Project
- Avalonia.AvaloniaEdit, AvaloniaEdit.TextMate: Copyright (c) 2017 Eli Arbel; Copyright 2017-2026 © The AvaloniaUI Project
- .NET, EF Core, Microsoft.Data.SqlClient, SDK do Azure, MSAL, IdentityModel, Cosmos, SkiaSharp e HarfBuzzSharp: © Microsoft Corporation; Copyright (c) .NET Foundation and Contributors
- CommunityToolkit.Mvvm: (c) .NET Foundation and Contributors
- Bogus: Copyright (c) 2015 Brian Chavez; faker.js: Copyright (c) 2014-2015 Matthew Bergman & Marak Squires; partes sob BSD-3-Clause: Copyright (c) 2013-2017 Sascha Droste
- DuckDB.NET: Copyright © 2020-2026 Giorgi Dalakishvili; DuckDB: Copyright 2018-2022 Stichting DuckDB Foundation
- K4os.Compression.LZ4: Copyright (c) 2017 Milosz Krajewski
- MicroCom.Runtime: Copyright 2021 © Nikita Tsukanov
- MySqlConnector: Copyright 2016-2026 Bradley Grainger
- Newtonsoft.Json: Copyright (c) 2007 James Newton-King
- Onigwrap: Copyright (c) 2024 Aikawa Yataro
- SharpCompress: Copyright (c) 2025 Adam Hathcock
- SpreadCheetah: Copyright (c) 2020-present Sveinung
- SSH.NET: Copyright (c) Renci e colaboradores
- BouncyCastle.Cryptography: Copyright (c) 2000-2026 The Legion of the Bouncy Castle Inc.
- StackExchange.Redis, RESPite: Copyright (c) 2014-2026 Stack Exchange, Inc.; 2025-2026 Marc Gravell
- Sylvan.Data.Excel: Copyright (c) 2026 Mark Pflug
- TextMateSharp: Copyright (c) 2021 Daniel Peñalba
- Tmds.DBus.Protocol: Copyright Tom Deseyn
- ZstdSharp.Port: Copyright Oleg Stepanischev 2023

```text
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### PostgreSQL License (Npgsql)

```text
Copyright (c) 2002-2026, Npgsql

Permission to use, copy, modify, and distribute this software and its
documentation for any purpose, without fee, and without a written agreement
is hereby granted, provided that the above copyright notice and this
paragraph and the following two paragraphs appear in all copies.

IN NO EVENT SHALL NPGSQL BE LIABLE TO ANY PARTY FOR DIRECT, INDIRECT,
SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES, INCLUDING LOST PROFITS,
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN IF
Npgsql HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

NPGSQL SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING, BUT NOT LIMITED
TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE. THE SOFTWARE PROVIDED HEREUNDER IS ON AN "AS IS" BASIS, AND Npgsql
HAS NO OBLIGATIONS TO PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS,
OR MODIFICATIONS.
```

### BSD-3-Clause (Snappier)

```text
Copyright 2011-2024, Google, Inc. and Snappier Authors.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

    * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
    * Neither the name of Google, Inc., any Snappier authors, nor the
names of its contributors may be used to endorse or promote products
derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### SIL Open Font License 1.1 (fonte Inter)

```text
Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL

-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION AND CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## Logotipos dos bancos de dados

Os arquivos em `src/Presentation/Presentation.Controls/Assets/Vendors` são marcas dos respectivos donos e **não são cobertos pela licença Apache 2.0** deste projeto. São usados só para identificar o tipo de banco de uma conexão, sem sugerir endosso. Várias políticas restringem esse uso ou exigem permissão (`docs/ui/Logotipos-dos-bancos.md`); o responsável pelo produto decidiu usá-los em 22/12/2026. Um dono que pedir a retirada será atendido. Os originais foram reduzidos para PNG quadrado; nos logotipos horizontais foi mantido só o símbolo.

| Arquivo | Origem |
|---|---|
| sqlite | https://www.sqlite.org/images/sqlite370_banner.svg |
| duckdb | https://duckdb.org/images/favicon/apple-touch-icon.png |
| postgresql | https://www.postgresql.org/media/img/about/press/elephant.png |
| mariadb | https://mariadb.org/wp-content/uploads/2019/10/mariadb_logo.svg |
| mongodb | página https://www.mongodb.com/brand-resources |
| redis | https://redis.io/apple-icon.png |
| valkey | https://valkey.io/img/valkey-horizontal.svg |
| firebird | https://firebirdsql.org/img/site/logo-firebird-black.png |
| cassandra | https://cassandra.apache.org/assets/img/feather-small.png |
| couchdb | https://couchdb.apache.org/image/couch@2x.png |
| singlestore | pacote da página https://www.singlestore.com/brand/ |
| alloydb, cloudsql | https://services.google.com/fh/files/misc/core-products-icons.zip |
| sqlserver, azuresql, azuresqlmi, cosmosdb | https://arch-center.azureedge.net/icons/Azure_Public_Service_Icons_V25.zip |
| aurora, dynamodb | pacote de ícones de https://aws.amazon.com/architecture/icons/ (07312026) |
| mysql, oracle, couchbase, ferretdb | avatar da organização oficial no GitHub (https://github.com/mysql.png e equivalentes) |
| db2 | ícone `ibm--db2` do IBM Carbon (Apache 2.0), https://github.com/carbon-design-system/carbon |

Em 23/12/2026, a pedido do responsável pelo produto, parte dos arquivos da tabela acima foi substituída pelos ícones do DBeaver (https://github.com/dbeaver/dbeaver, ramo `devel`, Apache License 2.0, Copyright DBeaver Corp), convertidos para PNG: `postgresql`, `mysql`, `mariadb`, `sqlite`, `sqlserver`, `azuresql`, `azuresqlmi`, `cloudsql`, `oracle`, `firebird`, `db2` e `duckdb`. Os logotipos continuam sendo marcas dos respectivos donos.
