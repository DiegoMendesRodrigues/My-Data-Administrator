# Fase 14 — Criação, edição e usuários em todos os bancos

**Status:** ADRs 092 a 104 aprovados em 27/12/2026; executada depois da Fase 13 e **encerrada no código**, com o aceite manual pendente (`Fase-14-aceite.md`).

## O que significa "completa"

Entra o que o banco oferece pelo canal que o conector já usa (driver, SQL ou HTTP). O que ele não tem, ou só existe na API de controle da nuvem, fica `Unsupported` com o motivo. Cada operação precisa de: entrada na interface (código como texto no editor), prévia, confirmação ligada ao SHA-256, bloqueio em somente leitura no caso de uso e no conector, auditoria sem valores, capacidade declarada e teste.

## Como testar sem servidor próprio (Db2 e Cosmos)

| Camada | O que prova |
|---|---|
| 1. Unitário | SQL ou requisição gerada, comparada com arquivos de referência |
| 2. Contrato com falso | host com provedor falso (Db2), `HttpMessageHandler` falso (Cosmos) |
| 3. Servidor ou emulador no CI | Db2 Community em container; emulador Cosmos vNext |
| 4. Conta ou servidor real, manual | registrado no aceite com versão e data |

**Na matriz:** `Complete` só com a camada 3 (recurso funcional) ou a 4; `Partial` se só passou nas camadas 1 e 2 ou se o emulador ignora a operação; a explicação diz o que não foi verificado. `docs/connectors/` passa a trazer "verificado em".

- **Db2:** `db2.yml` próprio (manual, semanal e quando mudar o conector), no molde do `oracle.yml`; imagem `icr.io/db2_community/db2` com `--privileged`, de 5 a 10 minutos para subir. O cliente `Net.IBM.Data.Db2-lnx` é restaurado num projeto descartável em `$RUNNER_TEMP`: nada no repositório nem no pacote do aplicativo (ADR-040). Será a **primeira execução real** do conector, que pode revelar defeitos.
- **Cosmos:** emulador no job Ubuntu, imagem fixada por digest.

Sprints 110 em diante dependem do que a 109 mostrar. Toda sprint termina com build, format, testes, textos em pt-BR e en, matriz e documentação.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

As seis regras valem para **todas as sprints** abaixo; cada uma só está pronta se as cumprir.

## Sprints

### Sprint 109 — Db2 e Cosmos no CI

ADR: 093, 103. Depende de: termos da IBM revisados.

- Workflow `db2.yml`
- Emulador Cosmos no `ci.yml`, com certificado instalado
- Rodar os testes atuais nos dois e corrigir o que falhar

**Interface:** sem tela nova.

**Reaproveitar (conferir antes de criar):** `oracle.yml` como molde e os contratos existentes.

**Segurança:** segredos do CI fora do log; emulador sem desligar TLS no conector.

**Testes:** contratos existentes contra os dois.

**Pronto quando:** há resultado real dos dois conectores.

### Sprint 110 — Criação de bancos

ADR: 092. Depende de: —.

- Novo banco SQLite e DuckDB
- Novo banco Firebird e PDB Oracle
- Db2: comando para copiar

**Interface:** item "Novo banco" com ícone no menu Banco de Dados; progresso e resultado com ícone.

**Reaproveitar (conferir antes de criar):** `IFileDialogService`, `ICatalogProvider`, `AtomicFile`.

**Segurança:** nunca sobrescrever; caminho fora da auditoria.

**Testes:** arquivo existente, falha no meio, somente leitura, permissão negada.

**Pronto quando:** abrir continua sem criar.

### Sprint 111 — Objetos: primeira leva

ADR: 093. Depende de: —.

- PostgreSQL, SQL Server, MySQL, MariaDB, SQLite, DuckDB
- Excluir com prévia; `BuildObjectDefinitionForEdit`; menus das pastas

**Interface:** itens com ícone nos menus das pastas; prévia, progresso e resultado.

**Reaproveitar (conferir antes de criar):** `IAdminActionProvider`, `AdminActionViewModel`, `RelationalAdminBuilder`, menus do explorador.

**Segurança:** identificadores validados e citados; sem `CASCADE`.

**Testes:** ida e volta: criar pelo editor, listar, excluir.

**Pronto quando:** matriz do ADR-093 confirmada nesses seis.

### Sprint 112 — Objetos: segunda leva e sequências

ADR: 093. Depende de: 111, 109.

- Oracle, Firebird, Db2
- Formulário de sequência em todos

**Interface:** os mesmos menus; formulário de sequência no padrão do `AdminActionViewModel`.

**Reaproveitar (conferir antes de criar):** o que a 111 criou.

**Segurança:** o mesmo da 111.

**Testes:** `oracle.yml`, Firebird no CI, `db2.yml`.

**Pronto quando:** matriz do ADR-093 completa.

### Sprint 113 — Concorrência, chave e LOB

ADR: 094. Depende de: —.

- `edit.conflict` pela comparação de valores originais
- Edição de coluna de chave
- LOB sob demanda até 16 MiB

**Interface:** conflito mostrado com ícone, na grade; progresso ao gravar e ao ler LOB.

**Reaproveitar (conferir antes de criar):** `ApplyDataChangesUseCase`, `RelationalEditBuilder`, painel Valor.

**Segurança:** só parâmetros; limite de tamanho no LOB.

**Testes:** alteração concorrente por conector.

**Pronto quando:** nada é sobrescrito em silêncio.

### Sprint 114 — Tela de tabela e limites

ADR: 093, 094. Depende de: 113, 109.

- Perfil de desenho para Firebird e Db2
- Aurora DSQL Parcial em `data.edit`

**Interface:** tela de nova tabela existente.

**Reaproveitar (conferir antes de criar):** `TableDesignerView`, perfis de desenho, `RelationalSchemaDdl`.

**Segurança:** prévia e confirmação.

**Testes:** criar e alterar tabela nos dois.

**Pronto quando:** matriz atualizada.

### Sprint 115 — Usuários relacionais

ADR: 095. Depende de: 109.

- Oracle, Firebird, Azure SQL Database, SingleStore

**Interface:** tela de usuários existente.

**Reaproveitar (conferir antes de criar):** `IAccessControlProvider` e a página de usuários.

**Segurança:** senha mascarada e fora da auditoria.

**Testes:** Oracle e Firebird no CI.

**Pronto quando:** o que não tem teste fica Parcial.

### Sprint 116 — Contrato não relacional e MongoDB/FerretDB

ADR: 096, 097. Depende de: —.

- `IContainerAdminProvider`, versão e partição no editor de itens, regra de arquitetura
- Aninhados, índices, bancos, renomear, views e validadores

**Interface:** itens com ícone na árvore; formulários no padrão do editor de documentos; progresso em cada gravação.

**Reaproveitar (conferir antes de criar):** `IDocumentEditProvider`, ações do ADR-084, `Application/ItemEditing`; uma só classe base para a confirmação.

**Segurança:** gravação nunca repetida; regra de arquitetura.

**Testes:** `MDA_TEST_MONGODB` e `MDA_TEST_FERRETDB`.

**Pronto quando:** escrita nunca repetida.

### Sprint 117 — Redis e Valkey

ADR: 098. Depende de: 116.

- Streams, binário, `RENAME`, `FLUSHDB`

**Interface:** a tela de chaves existente.

**Reaproveitar (conferir antes de criar):** `KeyValueEditor` e `RedisWriteRuleTests`.

**Segurança:** nome de chave fora da auditoria.

**Testes:** `MDA_TEST_REDIS` e `MDA_TEST_VALKEY`.

**Pronto quando:** Valkey declara o que passou.

### Sprint 118 — CouchDB

ADR: 099. Depende de: 116.

- Bancos, documentos, índices, design docs

**Interface:** os componentes da 116.

**Reaproveitar (conferir antes de criar):** `IContainerAdminProvider`, `Connectors.Common`.

**Segurança:** aviso de código no servidor.

**Testes:** conflito de `_rev`.

**Pronto quando:** capacidades com teste.

### Sprint 119 — Couchbase

ADR: 100. Depende de: 116.

- Validar `META().cas`
- Bucket, scope, collection, documentos, índices

**Interface:** os componentes da 116.

**Reaproveitar (conferir antes de criar):** `IContainerAdminProvider`, HTTP do conector.

**Segurança:** identificadores validados; CAS obrigatório.

**Testes:** `MDA_TEST_COUCHBASE`.

**Pronto quando:** conflito de CAS detectado.

### Sprint 120 — Cassandra

ADR: 101. Depende de: 116.

- Keyspace, tabela, índices, linhas com LWT

**Interface:** os componentes da 116.

**Reaproveitar (conferir antes de criar):** `IContainerAdminProvider`, `CqlGuard` intacto no editor.

**Segurança:** valores por parâmetros; LWT.

**Testes:** `MDA_TEST_CASSANDRA`.

**Pronto quando:** sem gravação sem condição.

### Sprint 121 — DynamoDB

ADR: 102. Depende de: 116.

- Tabela, índice global, TTL, itens
- Aviso de custo e acompanhamento até `ACTIVE`

**Interface:** os componentes da 116, com aviso de custo com ícone.

**Reaproveitar (conferir antes de criar):** `IContainerAdminProvider`, progresso até `ACTIVE`.

**Segurança:** credenciais da identidade da nuvem, nunca no perfil em claro.

**Testes:** DynamoDB Local.

**Pronto quando:** sem repetição de escrita.

### Sprint 122 — Cosmos DB

ADR: 103. Depende de: 116, 109.

- Banco, container, índices, itens com ETag

**Interface:** os componentes da 116, com aviso de custo com ícone.

**Reaproveitar (conferir antes de criar):** `IContainerAdminProvider`, HTTP em Gateway.

**Segurança:** TLS sempre validado.

**Testes:** emulador; o restante no roteiro manual.

**Pronto quando:** Parciais explicados.

### Sprint 123 — Usuários não relacionais I

ADR: 104. Depende de: 116.

- MongoDB, Redis/Valkey, CouchDB

**Interface:** a página de usuários existente, com progresso e resultado.

**Reaproveitar (conferir antes de criar):** `IAccessControlProvider` e a tela da 115.

**Segurança:** senha só no cofre ou na memória.

**Testes:** criar, conceder, entrar com o usuário e excluir.

**Pronto quando:** senha nunca aparece.

### Sprint 124 — Usuários não relacionais II

ADR: 104. Depende de: 123.

- Couchbase, Cassandra, FerretDB
- DynamoDB e Cosmos declarados `Unsupported`

**Interface:** a mesma página.

**Reaproveitar (conferir antes de criar):** o que a 123 criou.

**Segurança:** o mesmo da 123.

**Testes:** containers com autenticação ligada.

**Pronto quando:** matriz completa.

### Sprint 125 — Aceite da fase

ADR: 092 a 104. Depende de: 109 a 124.

- Matriz sem lacuna no escopo
- Revisão de segurança
- `Fase-14-aceite.md`, com o roteiro de conta real (Cosmos, gerenciados)

**Interface:** conferir ícones, progresso e mensagens de todas as telas da fase.

**Reaproveitar (conferir antes de criar):** testes de menus, capacidades e arquitetura.

**Segurança:** revisão de segurança e busca de código duplicado.

**Testes:** suíte completa e `db2.yml`, `oracle.yml`.

**Pronto quando:** aceite escrito.

## Fora do escopo

Importação e exportação em massa nos não relacionais; integração com IAM e APIs de controle das nuvens; construtor visual; editar tabela relacional sem chave.

## Riscos

- Imagem do Db2 lenta ou instável no runner; termos do pacote da IBM em CI.
- Emulador Cosmos em preview mudar de comportamento.
- Criação de arquivo sobrescrever algo (coberta por teste).
- Custo real em DynamoDB, Cosmos e Couchbase ao criar recursos.

## Andamento em 30/12/2026

| Sprint | Situação |
|---|---|
| 109 | Workflow `db2.yml` (só roda com a variável `MDA_DB2_LICENSE_ACCEPTED=true`, aceite das licenças da IBM pelo responsável) e emulador Cosmos no CI. |
| 110 | Feita: novo banco SQLite, DuckDB e Firebird, PDB do Oracle e comando do Db2 para copiar. Firebird e PDB só no CI. |
| 111 | Feita em PostgreSQL, SQL Server, MySQL, MariaDB, SQLite e DuckDB: excluir rotinas, triggers, sequências, tipos e sinônimos, atualizar view materializada e editar definição. Servidores só no CI. |
| 112 | Feita: excluir, atualizar e editar em Oracle, Firebird e Db2 (no Db2 só a view é editada, pois o divisor corta corpos SQL PL), módulos e aliases do Db2, criar e alterar sequências e modelos de rotina por banco. Os modelos das pastas Views e Triggers seguem genéricos. Db2 nunca executado. |
| 113 | Feita: alteração concorrente, edição de coluna de chave, LOB de texto e binário até 16 MiB, Aurora DSQL Parcial em `data.edit`. A chave alterada e a concorrência têm teste de contrato (servidores só no CI); o LOB não foi testado em servidor. |
| 114 | Feita: tela de tabela no Firebird (também sem esquemas) e no Db2. No Db2, mudanças que exigiriam REORG ficam bloqueadas e o conector segue Parcial (nunca executado). Firebird só no CI. O Aurora DSQL Parcial entrou na 113. |
| 115 | Feita: usuários e papéis no Oracle e no Firebird (ida e volta só no CI), usuários contidos no Azure SQL Database e usuários no SingleStore (os dois Parciais, nunca executados; no SingleStore as visões de privilégios não foram confirmadas na documentação e não há papéis). |
| 116 | Feita: porta `IContainerAdminProvider`, capacidades `data.container_admin` e `data.index_admin`, MongoDB (bancos, coleções, índices, views, validadores) e FerretDB (bancos, coleções e índices). Valores aninhados são editados dentro do campo de topo. Servidores só no CI. |
| 117 | Feita: streams (entradas, corte e grupos), binário em hexadecimal, renomear sem sobrescrever, `FLUSHDB` e edição no Valkey. Servidores só no CI. |
| 118 | Feita: CouchDB (documentos com `_rev`, bancos, índices Mango e design documents). Servidor só no CI. |
| 119 | Feita: Couchbase (documentos com CAS, buckets, escopos, coleções e índices). Servidor só no CI. |
| 120 | Feita: Cassandra (linhas com LWT, keyspaces, tabelas e índices). Servidor só no CI. |
| 121 | Feita: DynamoDB (itens com condição, tabelas, índices globais, TTL e proteção contra exclusão). Só contra o DynamoDB Local no CI. |
| 122 | Feita: Cosmos DB (itens com ETag, bancos, containers, throughput e política de índices). Emulador no CI; throughput e política não testados. |
| 123 e 124 | Feitas: usuários em MongoDB, FerretDB (parcial), Redis, Valkey, CouchDB, Couchbase e Cassandra, na página de usuários existente; DynamoDB e Cosmos DB não suportados. Serviços geridos recusam pelo próprio servidor e não foram testados. |
| 125 | Feita: matriz, revisão de segurança dos escritores (somente leitura, sem log de dados, sem TLS ignorado) e [Fase-14-aceite.md](Fase-14-aceite.md). O aceite manual está pendente; `db2.yml` depende do aceite das licenças. |
