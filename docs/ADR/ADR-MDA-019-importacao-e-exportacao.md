# ADR-MDA-019 — Importação e exportação de dados

| Campo | Valor |
|---|---|
| Status | Aprovado (gravação XLSX: SpreadCheetah; biblioteca de leitura da importação ainda por confirmar) |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-031, RF-MDA-032, RF-MDA-035, RNF-MDA-007, RNF-MDA-014, RN-MDA-009 |
| Substitui | — |

## Contexto

A Fase 4 exporta tabelas e resultados (Sprint 18) e importa CSV e JSON (Sprint 20). Os conectores só expunham resultados em memória (até 10.001 linhas por result set, ADR-MDA-009), o que não serve para um milhão de linhas. É preciso um caminho de leitura em fluxo, escritores de formato isolados do driver e regras claras de segurança do arquivo.

## Decisão

Formatos da fase: **CSV/TSV, JSON/JSONL, `INSERT` (só exportação) e XLSX** (importação e exportação). Esta decisão cobre a exportação da Sprint 18; a importação (Sprint 20) acrescenta o que ela precisar neste documento.

### Leitura em fluxo

- `IDatabaseConnector.StreamingExecutor` (`IStreamingQueryExecutor.StreamAsync`) lê o primeiro result set e entrega cada linha a um `IRowSink`, sem guardar nada. O mesmo `object?[]` é reaproveitado a cada linha: o destino não pode guardar a referência. Cada conector implementa pelo seu executor (o `AdoNetQueryExecutor` cobre PostgreSQL, MySQL, MariaDB e DuckDB; SQLite e SQL Server têm o seu). O SQL Server em sessão somente leitura roda a leitura numa transação (ou savepoint) que é sempre desfeita; o comando é um `SELECT` gerado e já classificado como leitura, então a checagem de bloqueios do ADR-MDA-011 não se repete.
- A exportação de **tabela** usa `IDataBrowseProvider.BuildReadAllCommand`: o mesmo filtro e a mesma ordenação da grade (ADR-MDA-017), sem paginação, ordenada pela chave quando há. Exporta o que o usuário vê, mas a tabela inteira.
- A exportação de **resultado** reexecuta o texto da última execução da aba. Só aceita uma instrução que o classificador veja como leitura (`export.requires_single_read` nos outros casos) e roda com intenção somente leitura. O comando gerado ou recebido sempre passa pelo classificador.
- Fica fora do histórico de SQL e da auditoria: a execução original já está no histórico, e a auditoria (ADR-MDA-016) só registra escrita. O caso de uso confere a capacidade `data.export`, o ciclo de vida da sessão (`TryBeginOperation`, token `Closing`) e **não aplica o tempo limite padrão** (usa o máximo configurável do comando, 3600 s): só o cancelamento do usuário ou o fechamento da sessão interrompem uma exportação longa.

### Arquivo

- Grava em `.<nome>.<guid>.tmp` na pasta de destino e, ao fim, renomeia (`File.Move`): falha ou cancelamento apagam o temporário e nunca deixam arquivo parcial nem destroem o arquivo antigo. Arquivo existente sem `Overwrite` dá `export.file_exists`; a confirmação de sobrescrita é do diálogo nativo de salvar.
- Limites: número máximo de linhas opcional (`Truncated` no relatório). O progresso sai a cada 10.000 linhas.
- Relatório (`ExportReportDto`): linhas gravadas, truncamento, bytes, duração e avisos de conversão **agregados por coluna e tipo, sem valores**.

### Escritores (`Engines/ImportExport`)

- **CSV** próprio (RFC 4180: CRLF, aspas duplicadas, campos com separador, aspas ou quebra de linha entre aspas) e **TSV** com a mesma regra. UTF-8 com BOM por padrão (o Excel precisa dele), desligável. **Proteção contra injeção de fórmula:** texto que começa com `=`, `+`, `-`, `@`, tabulação ou retorno de carro ganha um apóstrofo à frente, ligada por padrão, desligável, e contada como aviso. Números nunca são alterados.
- **JSON** (um array) e **JSONL** (um objeto por linha) com `Utf8JsonWriter` direto no arquivo, descarregado a cada 64 KiB. Números continuam números; `NaN` e infinito viram texto com aviso.
- **INSERT**: uma instrução por linha, terminada em `;`, com nome e literais do dialeto do conector (`ISqlLiteralFormatter`, em `Connectors.Relational.Common`, parametrizado pelo `BrowseDialect`): aspas duplicadas; o backslash dobrado no MySQL/MariaDB; `N'...'` no SQL Server; booleano 1/0 no SQLite e no SQL Server; bytes como `X'..'`, `0x..`, `'\x..'::bytea` ou `'\x..'::BLOB`; o MySQL descarta o deslocamento de fuso (UTC) com aviso. Um teste de contrato lê de volta os literais de texto em cada servidor.
- **Serialização sem perda:** sempre cultura invariante (decimal e `double` em `"R"`), datas e horas em ISO 8601, bytes em Base64 nos formatos de texto, `Guid` em `D`. Tipos desconhecidos saem por `ToString()` com aviso `unsupported_type`.
- Paralelismo fixo em 1 (RF-MDA-035 é P1/P2).

### XLSX

Candidatos conferidos na NuGet em 2026-12-20: **SpreadCheetah 1.29.0** (MIT, alvo `net10.0`, sem dependências, só escrita, em fluxo e assíncrona), **Sylvan.Data.Excel 0.5.8** (MIT, leitura em fluxo como `DbDataReader`), MiniExcel 2.0.1 (Apache-2.0, lê e grava, mas é uma reescrita de três semanas), DocumentFormat.OpenXml 3.5.1 (MIT, baixo nível), ClosedXML (DOM, sem fluxo) e EPPlus (Polyform, incompatível).

Decisão do responsável pelo produto (2026-12-20): **SpreadCheetah 1.29.0 (MIT, licença conferida no nuspec) para gravar**, já em uso na Sprint 18 (`XlsxExportWriter`, atrás de `IExportWriter`, só no `Engines/ImportExport`, com teste de arquitetura). Para **ler** (Sprint 20) a recomendação é o Sylvan.Data.Excel, ainda **a confirmar** antes de o pacote entrar. Limite de 1.048.576 linhas por planilha (o cabeçalho conta; `IExportWriter.RowCapacity`): ao atingi-lo a exportação para com `Truncated` e o aviso `format_row_limit`; uma aba só; datas como data com formato de célula; decimal acima de 15 dígitos significativos vira número com aviso; fórmulas são lidas como valor. Texto é sempre célula de texto (nunca fórmula), então o XLSX dispensa a proteção de fórmulas; datas anteriores a 1900 e `DateTimeOffset` saem como texto ISO; células de texto acima de 32.767 caracteres são cortadas com o aviso `text_truncated`. A licença está em `THIRD-PARTY-NOTICES.md`.

### Capacidade

`data.export` (`CapabilityKeys.DataExport`), completa nos seis conectores. `data.import` entra com a Sprint 20.

## Consequências

- O teste de 1 milhão de linhas (`Integration.DuckDb`, CSV e JSONL) confere o arquivo e que a memória cresce menos de 96 MiB; o tempo vai para a saída do teste.
- APIs nativas de carga em massa (`SqlBulkCopy`, `COPY`) ficam como capacidade parcial futura, para a importação.
- A exportação mantém o resultado da sessão ocupado: a sessão roda uma operação por vez (Executar e a paginação esperam).
- O INSERT de um resultado usa o nome de tabela `result` (o usuário o ajusta no script); o de uma tabela usa o nome qualificado do objeto.
