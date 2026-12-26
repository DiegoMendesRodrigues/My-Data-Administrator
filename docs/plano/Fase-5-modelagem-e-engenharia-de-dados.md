# Fase 5: Modelagem e engenharia de dados (Sprints 27 a 33)

**Atualização:** a fase está encerrada no código, os ADRs 005, 025, 026 e 027 foram aprovados e o [aceite manual](Fase-5-aceite.md) foi concluído em 21/12/2026. O texto abaixo é o do plano.

**Situação (21/12/2026): plano aprovado pelo responsável pelo produto**, com as cinco decisões do fim do documento (escopo e ordem, diagrama próprio com PoC, arquivo JSON do modelo, escopo inicial da sincronização e transferência de uma tabela para uma tabela). Os ADRs 005, 025, 026 e 027 continuam **propostos**: cada um nasce no PR da sprint que o usa e só vale depois da decisão do responsável. Nenhuma linha de código desta fase foi escrita ainda. O plano desdobra o estágio 5 do roadmap da EFT (§25) em sprints, no formato dos planos das Fases 2 a 4: caminhos verticais pequenos, só os projetos que a sprint usa e nenhuma decisão irreversível sem ADR. Foi redigido a partir da consultoria do projeto e da leitura do código em 2026-12-21; os números de ADR e as chaves de capacidade são propostas.

**Condição de saída da fase (EFT §25):** engenharia reversa, diagramas, DDL, comparação inicial e transferência. Nenhuma fase conta como concluída só pela interface (EFT §25): exige implementação funcional, testes, documentação e evidência de aceite.

**Requisitos:** RF-MDA-040 (engenharia reversa), 041 (modelo físico e DDL), 042 (comparar antes de sincronizar), 043 (histórico de migrações), 044 (sem sincronização destrutiva sem prévia e confirmação), RF-MDA-033 a 035 (transferência em lotes ou fluxo, relatório, limites), RN-MDA-009 (resumo de impacto), RN-MDA-010 (sem promessa de rollback) e RN-MDA-012 (sem promessa de compatibilidade uniforme entre tecnologias). EAS §10 (transferência) e §11 (Modeling e Migration Engines).

**Princípio da fase:** comparar e mostrar antes de escrever. Nada altera um banco sem prévia do plano, token ligado ao hash do plano, avaliação do Security Engine e auditoria, pelo mesmo caminho da administração (ADR-MDA-020). A fase não promete compatibilidade entre dialetos: o que não tem equivalente é uma incompatibilidade mostrada ao usuário, nunca uma conversão silenciosa.

## Estado de partida (verificado no código)

- `Engines/Modeling` e `Engines/Migration` não existem. `src/Engines` tem `Connectivity`, `Sql`, `Security` e `ImportExport`.
- Os conectores expõem metadados por `IMetadataProvider`: `DatabaseObject` com `Kind` (`Column`, `Index`, `Constraint`…) e `Properties` só de texto. O DDL de cada objeto vem como texto (`metadata.create_script`). **Não há modelo estruturado de chave estrangeira, índice ou restrição** (colunas, tabela referenciada, ações). A engenharia reversa precisa dele, e o ADR-MDA-008 (parser) está pendente: por isso a leitura é por **catálogo do banco**, nunca por parse do DDL em texto.
- `IAdminActionProvider` e `RelationalAdminBuilder` (`Connectors.Relational.Common`, ADR-020) já geram DDL de criar, renomear, esvaziar e excluir tabela e de criar e excluir índice, com tipos portáveis (`AdminColumnType`), e `PreviewAdminActionUseCase`/`ExecuteAdminActionUseCase` fazem prévia, token e execução com Security Engine e auditoria.
- A importação e a exportação (ADR-019 e 022) já têm leitura em fluxo (`IStreamingQueryExecutor`) e escrita em lote (`IDataEditProvider.BuildInsertBatch`).
- Há 8 manifestos de conector (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, DuckDB, MongoDB, Redis). Cada chave nova em `CapabilityKeys` obriga a atualizar os 8 e regenerar a matriz (`CapabilityMatrixTests` com `MDA_UPDATE_DOCS=true`).
- O ADR-MDA-005 (biblioteca de diagramas) está **Pendente** no índice dos ADRs obrigatórios. Não se cria ADR novo para diagramas: escreve-se o próprio 005.
- As Sprints 22 a 26 já foram usadas (auditoria, edição v2, importação em volume, MongoDB, Redis); a fase começa na 27.

| Sprint | Entrega | Requisitos | Depende de |
|---|---|---|---|
| 27 | `ISchemaReader` e `SchemaSnapshot`; leitores do SQLite e do PostgreSQL; tela "Modelo" em árvore (entidades, colunas, chaves, FKs); salvar e abrir o arquivo do modelo. A PoC do ADR-005 começa aqui | RF-MDA-040 | ADR-025 |
| 28 | Leitores do SQL Server, MySQL, MariaDB e DuckDB; gerar DDL do modelo para um dialeto escolhido, só com prévia | RF-MDA-040, RF-MDA-041 | 27 |
| 29 | Comparação banco × banco e arquivo × banco: **só exibe** as diferenças e o plano de DDL, não aplica nada | RF-MDA-042 | 28, ADR-026 |
| 30 | Aplicar a sincronização: Security Engine, token, auditoria e histórico de migrações | RF-MDA-043, RF-MDA-044, CA-MDA-007 | 29 |
| 31 | Transferência de uma tabela entre duas sessões abertas (destino existente ou novo) | RF-MDA-033 a 035, RN-MDA-009 | 27, 28, ADR-027; pode correr junto com 29 e 30 |
| 32 | Diagrama ER (notação Crow's Foot) com exportação PNG, SVG e PDF, sincronizado com a árvore | RF-MDA-040 (diagramas, EFT §5.7) | ADR-005 aprovado |
| 33 | Encerramento: matriz de capacidades, `docs/connectors/`, `Fase-5-aceite.md` | CA-MDA-007 | todas |

**Dependências:** a dura é 27 → 28 → 29 → 30. A 31 só precisa dos leitores (27 e 28) e anda em paralelo com a 29 e a 30. A 32 depende da aprovação do ADR-005 (a PoC roda durante a 27) e não bloqueia as outras: se a PoC reprovar, a fase fecha com a árvore como visualização e a 32 vira a contingência por novo ADR.

## ADRs (a numeração segue o 024; o 005 é o reservado para diagramas)

Cada ADR nasce no mesmo PR da sprint que o usa e só é considerado aprovado depois da decisão do responsável pelo produto.

- **ADR-MDA-005, Diagramas e modelagem visual** (bloqueia 32). Recomendação: desenho próprio num `Control` do Avalonia (`Render`/`DrawingContext`), **sem pacote novo**; PNG por `RenderTargetBitmap`, SVG por escritor próprio (retângulos, linhas e texto) e **PDF** (decisão do responsável em 2026-12-21, reincluído no escopo): a PoC verifica se o Skia que o Avalonia já traz (`SKDocument`) gera o PDF a partir do mesmo desenho, sem pacote novo; se não gerar, o PDF só entra com ADR de licença e aviso ao responsável antes de qualquer pacote. A alternativa acessível é a árvore da Sprint 27, com teclado e leitor de tela. Para o layout automático, a PoC compara um layout em camadas próprio com o MSAGL (`AutomaticGraphLayout`, MIT); se o MSAGL entrar, ele é citado no ADR e em `THIRD-PARTY-NOTICES.md`, com aviso ao responsável antes de o pacote entrar. Bibliotecas de editor de nós (Nodify e similares) ficam descartadas: o porte para o Avalonia 12 é incerto e elas resolvem outro problema. Critérios da PoC: 200 tabelas e 400 FKs com layout em menos de 2 s; pan e zoom fluidos; PNG, SVG e PDF legíveis; Windows e Linux (X11 e Wayland); licença compatível com a Apache 2.0; diagrama e lista sincronizados (selecionar num seleciona no outro).
- **ADR-MDA-025, Modelo de esquema estruturado** (bloqueia 27). Define o `SchemaSnapshot`, os tipos e o formato do arquivo (abaixo).
- **ADR-MDA-026, Comparação, sincronização e histórico de migrações** (bloqueia 29 e 30).
- **ADR-MDA-027, Transferência entre bancos** (bloqueia 31).
- **Chaves novas em `CapabilityKeys`:** `schema.read`, `schema.sync`, `schema.transactional_ddl` e `data.transfer`, nos 8 manifestos. MongoDB e Redis ficam `Unsupported`, com explicação; o `schema.sync` do SQLite é Parcial (ver Sprint 29).

## Decisões de desenho propostas

### Porta de esquema (ADR-025)

- Nova interface `ISchemaReader`, exposta como `IDatabaseConnector.SchemaReader` (mesmo padrão de `DataBrowser` e `AdminActions`), que devolve um `SchemaSnapshot` **imutável**, em `Application.Abstractions` (namespace `Contracts.Schema`).
- O snapshot reúne tabelas, colunas, chave primária, chaves únicas, chaves estrangeiras (colunas, tabela referenciada, `ON DELETE`/`ON UPDATE`), índices, valor padrão, identity e `CHECK`, mais dialeto, versão do servidor e **avisos de completude** (permissão insuficiente no catálogo).
- `DatabaseObject` não serve: é a árvore preguiçosa do explorador, e `Properties` é só texto. O modelo não vai para o `Domain` por enquanto, pois ainda não há regra de negócio além do DTO.
- **Tipos:** cada coluna guarda `NativeType` (texto exato do banco, a fonte da verdade) e `PortableType?` (amplia o `AdminColumnType`; `null` significa "sem equivalente"), com tamanho, precisão e escala. Entre bancos do mesmo dialeto compara-se o tipo nativo normalizado; entre dialetos diferentes, o tipo portável, e a falta de equivalente vira **incompatibilidade** (RN-MDA-012). A tabela de mapeamento nasce no ADR-025 e tem teste por par de dialetos.
- Views, procedures, triggers e sequences não entram no snapshot desta fase.

### Arquivo do modelo

- JSON `*.mdamodel.json`, com `formatVersion` e serialização determinística (ordem estável, quebra de linha LF, indentado), para o diff no Git sair limpo (atende de antemão o RF-MDA-061).
- **Sem tabela SQLite para modelos:** guardá-los no banco local os tiraria do versionamento do projeto.
- O arquivo nunca contém credenciais nem o endereço da conexão (só dialeto, versão do servidor e nome do banco ou schema).

### Comparação e sincronização (ADR-026, `Engines/Migration`, projeto novo)

- Casamento por **schema + nome**, com a regra de maiúsculas do dialeto. **Sem detecção de renomeação:** renomear aparece como remover + criar, marcado como destrutivo.
- O diff compara tipo normalizado (aliases como `int4` = `integer`), nulidade, valor padrão normalizado, identity e PK, UK, FK e índice pela lista de colunas.
- **Classificação:** `Difference` (gera script); `Incompatibility` (sem equivalente, ou o SGBD não faz aquele `ALTER`; por exemplo, o SQLite que exigiria recriar a tabela fica `Incompatibility` nesta fase); `NotVerifiable` (o snapshot avisou falta de permissão).
- **Destrutivos:** remover tabela, coluna, índice ou restrição; estreitar tipo; adicionar `NOT NULL` sem valor padrão.
- **Ordem do plano:** remover FKs, remover índices, remover ou alterar colunas, remover tabelas (dependentes primeiro), criar tabelas (ordem topológica das FKs), adicionar colunas, criar índices, adicionar FKs. Ciclo de FKs: as FKs entram no fim.
- **Gerador de DDL compartilhado:** o `RelationalAdminBuilder` passa a ser o gerador comum em `Relational.Common` (criar tabela e índice já existem; faltam adicionar, remover e alterar coluna e FK). A administração e o plano de sincronização usam o mesmo gerador.
- **Execução no padrão do ADR-020:** a prévia mostra o plano e o hash dele emite o token; a execução regenera o plano, confere o hash e avalia como `Schema`/destrutivo no Security Engine (destrutivo sempre confirma; somente leitura bloqueia). Um comando por passo. Transação só quando o conector declara `schema.transactional_ddl` (PostgreSQL, SQL Server, SQLite, DuckDB). No MySQL e no MariaDB não há DDL transacional: para no primeiro erro e informa os passos já aplicados, sem prometer reversão (RN-MDA-010). Auditoria `schema.sync` sem o texto do script.
- **Limite:** o plano nunca sincroniza em silêncio; comparar não exige permissão de escrita, aplicar exige.

### Histórico de migrações (RF-MDA-043)

- Tabela local `migration_runs` (migration EF, retenção nos moldes da auditoria). Campos: id, `connection_id` (`SET NULL`), início e fim em UTC, status (`Succeeded`, `Failed`, `PartiallyApplied`, `Cancelled`), origem (arquivo ou conexão), dialeto e versão de origem e de destino (EAS §11), ambiente, SHA-256 do plano, total de passos, executados e destrutivos, se foi transacional, índice do passo que falhou e código do erro.
- **O texto do script não entra no banco** (mesma regra da auditoria). Para guardar o script, o usuário exporta um `.sql` para um arquivo que ele escolhe.

### Transferência (ADR-027)

- Primeira entrega: **uma tabela para uma tabela**, entre duas sessões abertas, com destino existente ou novo. No destino novo, o DDL sai do snapshot da origem mapeado pelo tipo portável; coluna sem equivalente bloqueia, ou o usuário a mapeia explicitamente para texto.
- Fluxo: `IStreamingQueryExecutor` → conversão → `BuildInsertBatch`, reaproveitando o pipeline da importação (ADR-019 e 022). **Não passa pelo `ExecuteQueryUseCase`.**
- Confirmação sempre, com a contagem estimada de linhas (RN-MDA-009). Erro do banco para tudo; erro de conversão segue a política `Skip` da importação. Transação única por padrão quando o destino suporta; "commit por lote" só como escolha explícita, com o relatório avisando que o resultado pode ficar parcial. Tamanho do lote configurável (RF-MDA-035). Relatório no padrão do RF-MDA-034. Auditoria `data.transfer` sem valores.
- O destino de uma transferência passa pelo Security Engine como escrita (destino somente leitura bloqueia).

## Sprint 27: esquema estruturado e primeira engenharia reversa

> **Situação (21/12/2026):** feita no código (ADR-MDA-025, Aprovado): `ISchemaReader`/`SchemaSnapshot`, leitores do SQLite e do PostgreSQL, `IReadSchemaUseCase`, `Engines/Modeling` (arquivo `*.mdamodel.json` determinístico) e a página "Modelo" em árvore; `schema.read` nos 8 manifestos (SQL Server, MySQL, MariaDB e DuckDB declaram `Unsupported` até a Sprint 28). **Desvio consciente:** a PoC do ADR-005 não rodou em paralelo; ela abre a Sprint 32, antes de o diagrama ser implementado. Evidências: `SqliteSchemaReaderTests` (7), `PostgreSqlSchemaReaderTests` (6, rodam com `MDA_TEST_POSTGRES`), `SchemaModelSerializerTests`, `ReadSchemaTests` e `ModelViewModelTests`.

- Projeto novo `Engines/Modeling` (`dotnet sln add`, `ProductionAssemblies.cs` e `LayerDependencyTests`; registro por `AddMdaModeling()` no Desktop), só se a sprint criar lógica própria; os contratos ficam em `Application.Abstractions`.
- `ISchemaReader` no `IDatabaseConnector`; leitores do SQLite e do PostgreSQL por catálogo; `SchemaSnapshot` com avisos de completude.
- Tela "Modelo": árvore de entidades, colunas, chaves e FKs, com teclado e leitor de tela; salvar e abrir `*.mdamodel.json` (`IScriptFileService` ou serviço equivalente de arquivo).
- **Teste de contrato:** `SchemaReaderContractTests` sobre uma tabela de referência com PK composta, UK, FK com ações, índice, identity e `CHECK`.
- PoC do ADR-005 em `poc/`, fora da solution, em paralelo.
- Chave `schema.read` (SQLite e PostgreSQL; os demais conectores declaram `Unsupported` até a Sprint 28).

## Sprint 28: demais leitores e DDL a partir do modelo

> **Situação (21/12/2026):** feita no código (ADR-MDA-026): leitores do SQL Server, MySQL, MariaDB e DuckDB (`schema.read` completa nos 6 relacionais), `ISchemaChange`/`SchemaScript`, `IAdminActionProvider.BuildSchemaScript` (`RelationalSchemaDdl`), `IGenerateSchemaScriptUseCase` (ordem por FK, ciclo, referência ausente) e a prévia na página "Modelo". Ida e volta testada nos 6 conectores (SQLite, DuckDB e SQL Server no LocalDB rodam localmente; PostgreSQL, MySQL e MariaDB no CI). Índices por expressão ficam fora do modelo (aviso).

- Leitores do SQL Server, MySQL, MariaDB e DuckDB.
- Gerar o DDL de um modelo para o dialeto escolhido, **só com prévia** (não executa); tipos sem equivalente aparecem como incompatibilidade na prévia.
- O `RelationalAdminBuilder` ganha criar tabela completa (PK, UK, FK, `CHECK`, identity) com os testes por dialeto.
- **Ida e volta:** modelo → DDL → banco descartável → engenharia reversa = modelo original, no mesmo dialeto.
- Chave `schema.read` completa nos 6 relacionais.

## Sprint 29: comparação (só exibe)

> **Situação (21/12/2026):** feita no código (ADR-MDA-026): `Engines/Migration` (`ISchemaPlanner`, `SchemaComparer`), `ICompareSchemaUseCase`, DDL das 13 mudanças de esquema em `RelationalSchemaDdl` (prévia; SQLite e outros registram o que não fazem como observação bloqueante), página "Comparar" e comparação vazia nos testes de ida e volta dos 6 relacionais. Evidências: `Unit.Migration` (40), `RelationalSchemaDdlTests`, `GenerateSchemaScriptTests`, `CompareViewModelTests`.

- `Engines/Migration` (projeto novo): diff de dois `SchemaSnapshot` (banco × banco, arquivo × banco), classificação e plano de DDL ordenado, **sem executar**.
- Tela de comparação: diferenças agrupadas, incompatibilidades, itens não verificáveis, passos destrutivos destacados, script proposto.
- Teste de arquitetura do novo projeto; corpus do diff (aliases de tipo, defaults formatados de jeitos diferentes, ciclo de FKs).
- **Critério:** diff vazio entre dois bancos iguais, em cada dialeto.

## Sprint 30: aplicar a sincronização e histórico

> **Situação (21/12/2026):** feita no código (ADR-MDA-026): `IPreviewSyncUseCase`/`IExecuteSyncUseCase` (token ligado ao hash do script, confirmação sempre, transação conforme `schema.transactional_ddl`, `PartiallyApplied` no MySQL/MariaDB, somente leitura bloqueia e audita `schema.sync`), `migration_runs` com `IMigrationHistoryRepository`, retenção em segundo plano, histórico e botão "Aplicar" na página Comparar, chaves `schema.sync` e `schema.transactional_ddl` nos 8 manifestos. **Desvio consciente:** a retenção do histórico é fixa (365 dias e 500 execuções), sem configuração. Evidências: `SyncSchemaTests` (13), `ConfirmationRuleTests`, `CompareViewModelTests` e os testes de convergência nos 6 relacionais.

- `PreviewSyncUseCase` e `ExecuteSyncUseCase` no padrão do ADR-020: token ligado ao hash do plano, regeneração e conferência, avaliação do Security Engine, um comando por passo, transação conforme `schema.transactional_ddl`, auditoria `schema.sync`.
- `migration_runs` (migration EF, `IMigrationHistoryRepository`, retenção em segundo plano) e a lista do histórico na interface.
- Chaves `schema.sync` e `schema.transactional_ddl` nos 8 manifestos.
- **Critérios:** nenhum passo destrutivo sem confirmação (teste do caso de uso e de arquitetura); falha no meio no MySQL registra `PartiallyApplied`; perfil somente leitura bloqueia e audita.

## Sprint 31: transferência

- `TransferTableUseCase` (`Application`; contrato em `Application.Abstractions`): origem e destino são sessões abertas; destino existente (mapeamento de colunas como na importação) ou novo (DDL do snapshot, com a prévia da Sprint 28).
- Análise sem escrever (contagem estimada e resumo de impacto) → confirmação → aplicação em lotes; progresso, cancelamento e relatório.
- Chave `data.transfer`. Interface: painel na tabela aberta ("Transferir para…").
- **Feita (ADR-MDA-027), com desvios deliberados:** só destino existente (criar a tabela é Comparar/Aplicar) e a interface é a página "Transferir" (duas conexões abertas e escolha das tabelas), não um painel na grade.
- **Critérios:** transferência de 100 mil linhas com relatório e memória limitada; precisão de decimal, data e fuso preservada na ida e volta entre dialetos que a suportam; erro do banco desfaz tudo.

## Sprint 32: diagrama ER

- Só depois da aprovação do ADR-005. `Control` próprio no `Presentation.Controls`, layout automático (opção escolhida pela PoC), pan e zoom, notação Crow's Foot, exportação PNG, SVG e PDF.
- Diagrama e árvore sincronizados; a árvore continua sendo a alternativa acessível.
- Pacote novo, se a PoC o escolher, só depois de aviso e confirmação do responsável, com linha em `THIRD-PARTY-NOTICES.md`.
- **Feita (ADR-MDA-005, Aprovado):** desenho próprio, sem pacote novo; layout em camadas em `Engines/Modeling`, `ErDiagramControl` e `ErPainter` em `Presentation.Controls`, PNG pelo mesmo desenhista, SVG e PDF por escritores próprios. Sem edição visual; a árvore segue como alternativa acessível.

## Sprint 33: encerramento

- Matriz de capacidades e `docs/connectors/` atualizados (`CapabilityMatrixTests` com `MDA_UPDATE_DOCS=true`).
- `docs/plano/Fase-5-aceite.md` com as evidências e o roteiro do aceite manual; `CLAUDE.md` atualizado.
- **Feita:** matriz regenerada (`data.transfer`, `schema.*`), `Fase-5-aceite.md` escrito e `CLAUDE.md` com a Fase 5 encerrada no código.

## Reservado para implantação futura

**Modelo conceitual e lógico** (decisão do responsável em 2026-12-21: fica registrado no projeto para implantação futura, fora da Fase 5). A fase cobre só o modelo físico. Esses dois níveis exigem uma camada de transformação (conceitual → lógico → físico) e uma ferramenta de edição visual do modelo. O plano só lê o banco e gera DDL, o que é bem menor. Sem a edição, não há como criar um modelo conceitual. O arquivo `*.mdamodel.json` da Sprint 27 já tem `formatVersion`, para o modelo físico poder servir de base a essa evolução (EFT §5.7).

## Fora da fase

Notação Chen; edição visual do modelo no diagrama; modelos para NoSQL (MongoDB e Redis ficam `Unsupported`); detecção de renomeação; comparação de dados; views, procedures, triggers e sequences no diff (aparecem como "não comparado"); rollback automático; integração com Liquibase ou Flyway; sincronização bidirecional; carga nativa na transferência (segue o ADR-022); versionamento Git do modelo (Fase futura, RF-MDA-061); parser e AST (ADR-008).

## Testes

- **`Unit.Application` (fakes):** token da sincronização (uso único, prazo, plano diferente); falha da auditoria não muda o resultado; destrutivo sempre confirma; somente leitura bloqueia; transferência desfaz tudo em erro do banco.
- **`Engines/Migration`:** diff e ordenação do plano (aliases de tipo, defaults, ciclo de FKs, tipos sem equivalente).
- **Contratos (`Contracts.Connectors`):** `SchemaReaderContractTests` nos 6 relacionais; chaves novas nos 8 manifestos; ida e volta modelo → DDL → banco → reversa.
- **Integração:** migration e retenção de `migration_runs`; sincronização com falha no meio no MySQL; transferência de 100 mil linhas.
- **`UI.Tests` e `UI.Smoke`:** abrir conexão → ler esquema → salvar modelo → comparar → sincronizar com confirmação.
- **`tests/Architecture`:** projetos novos; pacote de diagramas (se houver) só em `Presentation.Controls`.

## Regras

- **Pacotes:** nenhum pacote novo antes do ADR correspondente aprovado e do aviso ao responsável; versão em `Directory.Packages.props`, `PackageReference` sem versão e linha em `THIRD-PARTY-NOTICES.md`.
- **Segurança:** a auditoria e o histórico de migrações nunca guardam texto SQL nem valores; o arquivo do modelo nunca guarda credenciais nem endereço; a confirmação só previne acidente, a autorização final é do SGBD (CLAUDE.md).
- **Caminho único de escrita:** nenhuma sincronização ou transferência chama o conector sem passar pela avaliação do Security Engine.
- **Ao criar projeto:** `dotnet sln add`, `ProductionAssemblies.cs` e as referências permitidas de `LayerDependencyTests`.

## Riscos

1. **Mapeamento de tipos entre dialetos** (resposta: tabela de mapeamento no ADR-025, testes por par de dialetos e incompatibilidade explícita em vez de conversão silenciosa).
2. **Valores padrão formatados de modos diferentes pelo catálogo**, que geram falso positivo no diff (normalização por dialeto e corpus de testes).
3. **DDL não transacional no MySQL e no MariaDB:** resultado parcial possível (para no primeiro erro, registra `PartiallyApplied`, sem prometer reversão).
4. **Ordem das FKs e ciclos** (ordem topológica; FKs no fim).
5. **Permissão parcial nos catálogos:** snapshot incompleto parece "sem diferença" (avisos de completude e `NotVerifiable`).
6. **Desempenho da leitura de esquemas grandes** (leitura por catálogo em lote, cancelamento e progresso).
7. **Diagrama próprio:** custo de layout, desempenho e acessibilidade (PoC com critérios e a árvore como alternativa).
8. **Perda de precisão** de decimal, data e fuso na transferência entre dialetos.

## Aceite da fase

- Engenharia reversa nos 6 relacionais, com teste de contrato (PK composta, UK, FK com ações, índice, identity e `CHECK`).
- Ida e volta modelo → DDL → banco → reversa igual ao modelo, no mesmo dialeto.
- Diff vazio entre dois bancos iguais; nenhum passo destrutivo sem confirmação.
- Falha no meio no MySQL registra `PartiallyApplied`.
- Transferência de 100 mil linhas com relatório.
- Diagrama aprovado pelos critérios do ADR-005 (ou fase fechada sem diagrama, por decisão do responsável).
- Testes de arquitetura dos projetos novos.
- Aceite manual em `docs/plano/Fase-5-aceite.md`: acessibilidade do diagrama e da lista, Linux (X11 e Wayland) e medições em máquina real.

## Decisões que o responsável pelo produto precisa tomar

1. **Aprovar este plano** (ordem, escopo e o que fica fora da fase).
2. **Diagrama:** aceitar a recomendação de desenho próprio sem pacote novo, com PoC que decide também o layout (próprio ou MSAGL).
3. **Arquivo do modelo:** aceitar JSON versionado, fora do SQLite.
4. **Sincronização:** aceitar o escopo inicial (sem renomeação, sem views, procedures, triggers e sequences; SQLite `Parcial`).
5. **Transferência:** aceitar a primeira entrega como uma tabela para uma tabela.
