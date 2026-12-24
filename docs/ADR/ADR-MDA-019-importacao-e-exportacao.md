# ADR-MDA-019 — Importação e exportação de dados

| Campo | Valor |
|---|---|
| Status | Aprovado (gravação XLSX: SpreadCheetah; leitura XLSX: Sylvan.Data.Excel 0.5.8, confirmada em 2026-12-20) |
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

`data.export` (`CapabilityKeys.DataExport`), completa nos seis conectores. `data.import` entra com a Sprint 20 (ver "Importação").

## Importação (Sprint 20)

Decisão do responsável pelo produto (2026-12-20): **Sylvan.Data.Excel 0.5.8 (MIT)** para ler XLSX. Só entra em `Engines/ImportExport` (teste de arquitetura); como é 0.x, a versão é fixa.

### Fluxo

- `IPreviewImportUseCase` lê as primeiras linhas do arquivo e sugere o mapeamento por nome (sem diferenciar maiúsculas); nada é escrito.
- `IImportDataUseCase` tem dois tempos. **Sem token** ele só **analisa**: lê o arquivo inteiro, converte cada linha e devolve o resumo de impacto (RN-MDA-009: tabela, ambiente, linhas lidas, válidas e com erro, erros por coluna e código com as primeiras linhas, colunas que ficam com o padrão, se há transação) mais a confirmação, sem tocar no banco. **Com token** ele aplica.
- A confirmação é sempre exigida (a análise é o resumo de impacto) e o token (`IConfirmationTokens`, 2 min) é ligado ao SHA-256 de uma serialização canônica: tabela, opções do arquivo, mapeamento, política, limites, tamanho e **SHA-256 do arquivo**. Arquivo, mapeamento ou política diferentes pedem nova análise. O arquivo é aberto com `FileShare.Read` (no Linux o bloqueio é só consultivo: a janela entre o hash e a leitura é aceita).
- Somente leitura e o bloqueio do Security Engine recusam (`ReadOnlyViolation`) e são auditados. Auditoria `data.import`: hash, ambiente, tabela, número de linhas inseridas e resultado; nunca valores nem o caminho do arquivo. Fora do histórico de SQL.

### Execução

- **Importação parcial (decisão do responsável pelo produto, 2026-12-24; substitui o "tudo ou nada" de 2026-12-20).** A interface usa a política `Partial`: cada lote de `INSERT` multilinha (ADR-MDA-022) é uma transação própria; um lote recusado é desfeito e reenviado linha a linha, e cada linha que o banco ou a conversão não aceita entra na lista de falhas (linha, coluna quando conhecida, motivo), sem parar as demais. O que foi confirmado **permanece no banco**, e a confirmação avisa isso e que importar de novo pode duplicar linhas. Sem a capacidade `transactions` as linhas vão uma a uma. Param a importação: conexão ou sessão perdida, tempo esgotado e confirmação de resultado desconhecido (nunca repetida); o relatório traz o que já entrou. Cancelar também mantém o que entrou.
- **Relatório:** a tela mostra destino, arquivo, linhas lidas, inseridas e não inseridas e as falhas. O usuário pode salvá-lo em TXT, CSV ou XLSX (`IExportImportReportUseCase`), com todas as linhas do arquivo, a situação, o motivo e os valores; o arquivo é lido de novo e recusado se o SHA-256 mudou. A mensagem de erro do banco pode conter valores: aparece só na tela e no relatório pedido pelo usuário, nunca em log nem na auditoria.
- As políticas `Stop` (não aplica nada se houver linha que não converte) e `Skip` (ignora só essas; erro do banco desfaz tudo), numa única transação, continuam no caso de uso, mas a interface não as usa.
- Conversão como na edição (`EditValueParser`, cultura invariante); campo vazio vira NULL em coluna que não é texto, e em coluna de texto só se `EmptyTextIsNull`; colunas binárias e de tipo desconhecido não são mapeáveis (o parser não lê Base64). Colunas sem mapeamento ficam de fora do `INSERT` e assumem o padrão.
- `BatchSize` (1 a 10.000, padrão 500, RF-MDA-035) é a granularidade do progresso e do cancelamento, **não** a de commit. `MaxRows` padrão 1.000.000 (`Truncated` no resumo).

### Arquivo

Leitura sempre em fluxo, com limites (`ImportLimits`): arquivo até 2 GiB, 1.024 colunas, campo de 1 MiB, registro de 4 MiB.
- **CSV/TSV:** leitor próprio (RFC 4180, espelho do escritor); BOM descartado, UTF-8 estrito (`import.encoding_invalid` sugere Latin-1, sem substituição silenciosa); aspas sem fechar ou registro grande demais são fatais; número de campos errado é erro de linha.
- **JSON/JSONL:** array de objetos planos (`DeserializeAsyncEnumerable`, profundidade 3) ou um objeto por linha; as colunas são as chaves do primeiro objeto; número mantém o texto (sem perder dígitos); objeto aninhado, chave desconhecida ou repetida são erros de linha.
- **XLSX:** antes de abrir, o pacote é inspecionado (até 10.000 partes, 1 GiB descompactado, razão de compressão 100:1, `sharedStrings.xml` até 256 MiB); abre-se só como `ExcelXml` (nunca xls/xlsb), por assinatura e não por extensão; fórmulas valem pelo valor em cache; célula de erro é erro de linha; uma planilha por vez; datas em ISO 8601 e números em `"R"`.

### Capacidade

`data.import` (`CapabilityKeys.DataImport`), completa nos seis conectores.

### Fica para depois

`INSERT` multilinha e APIs nativas de carga (`COPY`, `SqlBulkCopy`, appender do DuckDB) se a medição pedir (um `INSERT` por linha é lento em servidor remoto: ordem de 2 mil linhas/s com 0,5 ms de ida e volta); nulabilidade e identity nos metadados para validar antes de aplicar; Base64 para colunas binárias.

## Consequências

- O teste de 1 milhão de linhas (`Integration.DuckDb`, CSV e JSONL) confere o arquivo e que a memória cresce menos de 96 MiB; o tempo vai para a saída do teste.
- APIs nativas de carga em massa (`SqlBulkCopy`, `COPY`) ficam como capacidade parcial futura, para a importação.
- A exportação mantém o resultado da sessão ocupado: a sessão roda uma operação por vez (Executar e a paginação esperam).
- O INSERT de um resultado usa o nome de tabela `result` (o usuário o ajusta no script); o de uma tabela usa o nome qualificado do objeto.
