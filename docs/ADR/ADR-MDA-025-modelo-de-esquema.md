# ADR-MDA-025 — Modelo de esquema estruturado e arquivo do modelo

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 5, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-040, RF-MDA-041, RN-MDA-012, RNF-MDA-014 |

## Contexto

Os conectores expõem índice e restrição só por nome e por DDL em texto (`metadata.create_script`), sem a estrutura de uma chave estrangeira (colunas, tabela referenciada, ações). A engenharia reversa, a geração de DDL e a comparação (Fase 5) precisam dessa estrutura, e o parser (ADR-MDA-008) está pendente: a leitura tem de vir dos catálogos do banco, nunca do texto do DDL.

## Decisão

1. **Porta nova `ISchemaReader`**, exposta como `IDatabaseConnector.SchemaReader` (mesmo padrão de `DataBrowser` e `AdminActions`). `ReadAsync(session, schema, ct)` lê as tabelas do banco da sessão (um schema ou todos os de usuário) e devolve um `SchemaSnapshot`. Somente leitura, por catálogo (`pg_catalog`, `pragma`s do SQLite, e os catálogos de cada servidor nas Sprints seguintes). Capacidade `schema.read`; o caso de uso `IReadSchemaUseCase` confere a capacidade e o ciclo de vida da sessão e não aplica o tempo limite padrão (um catálogo grande pode demorar; vale o cancelamento do usuário).
2. **`SchemaSnapshot` é imutável**, em `Application.Abstractions` (`Contracts.Schema`; fora do `Domain`, pois ainda não há regra de negócio além do DTO): dialeto, versão do servidor, nome do banco (nunca endereço nem credencial), tabelas (schema, nome, colunas, chave primária, chaves únicas, chaves estrangeiras com colunas, tabela e colunas referenciadas e ações `ON DELETE`/`ON UPDATE`, índices que não sustentam uma chave, `CHECK`) e **avisos de completude** (`schema.checks_not_read`, `schema.index_expression`, `schema.partial_index`, `schema.virtual_table`, permissão insuficiente). Um snapshot incompleto nunca pode ser lido como "sem diferença". Views, procedures, triggers e sequences não entram nesta fase.
3. **Tipos (RN-MDA-012).** Cada coluna guarda `NativeType` (o texto exato do banco, a fonte da verdade) e `PortableType?` (o `AdminColumnType`, que ganha `Double`), com tamanho, precisão e escala; `null` quer dizer "sem equivalente". `SchemaTypes.Map` (em `Connectors.Relational.Common`) faz a ponte e a mesma tabela serve a todos os leitores. Entre bancos do mesmo dialeto compara-se o tipo nativo normalizado; entre dialetos diferentes, o portável, e a falta de equivalente é incompatibilidade, nunca conversão silenciosa.
4. **Identidade.** `IsIdentity` vale para identity, serial, auto-incremento e, no SQLite, o alias do `rowid` (`INTEGER PRIMARY KEY` sem `WITHOUT ROWID`); o valor padrão de uma coluna serial (`nextval(...)`) não é guardado, para não gerar diferença falsa.
5. **Arquivo do modelo:** `*.mdamodel.json`, JSON com `formatVersion` (1) e `kind` (`mda-physical-model`), serialização **determinística** (tabelas ordenadas por schema e nome, colunas em ordem ordinal, propriedades em ordem de declaração, `null` omitido, indentado, LF), para o diff no Git sair limpo. Sem tabela SQLite para modelos (tiraria o modelo do versionamento do projeto). O arquivo nunca guarda credencial nem endereço de conexão. `ISchemaModelSerializer` (em `Application.Abstractions/Schema`) é implementado em `Engines/Modeling` (`AddMdaModeling()`); versão de formato diferente é falha de validação (`model.format_unsupported`). A leitura e a escrita do arquivo passam por `IModelFileService` (limite de 64 MiB, UTF-8 sem BOM, gravação por arquivo temporário).
6. **Interface:** a página "Modelo" mostra o snapshot como uma árvore (a alternativa acessível ao diagrama) e salva ou abre arquivos de modelo. Nada altera o banco.

## Consequências

- Cada conector novo implementa `SchemaReader`; os que ainda não leem declaram `schema.read` como `Unsupported` e usam `UnsupportedSchemaReader`. MongoDB e Redis ficam `Unsupported` de forma definitiva (não há estrutura relacional).
- O SQLite não expõe `CHECK` como estrutura: o reader o declara em aviso em vez de analisar o texto do DDL.
- Um teste de contrato por conector (tabela com chave primária composta, única, estrangeira com ações, índice, identity e `CHECK`) protege o formato; o arquivo do modelo tem versão para evoluir (o modelo conceitual e lógico, reservado para o futuro, usará esta base).
