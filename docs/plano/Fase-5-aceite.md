# Fase 5 — aceite (modelagem e engenharia de dados)

Estado em 21/12/2026: **código encerrado** (Sprints 27 a 33) e **aceite manual concluído** (EFT §25), ver as pendências abaixo.

## Evidências automáticas por sprint

| Sprint | Entrega | ADR | Requisitos | Testes de evidência |
|---|---|---|---|---|
| 27 | `SchemaSnapshot`, leitores do SQLite e do PostgreSQL, arquivo `*.mdamodel.json`, página Modelo em árvore | 025 | RF-MDA-040 | `SqliteSchemaReaderTests`, `PostgreSqlSchemaReaderTests`, `SchemaModelSerializerTests`, `ReadSchemaTests`, `ModelViewModelTests` |
| 28 | Leitores do SQL Server, MySQL, MariaDB e DuckDB; DDL a partir do modelo; ida e volta | 026 | RF-MDA-040, RF-MDA-041 | `*SchemaReaderTests`, `RelationalSchemaDdl`, `SchemaRoundTrip` em 5 bancos |
| 29 | Comparação de esquemas (`ISchemaPlanner`) e página Comparar (prévia) | 026 | RF-MDA-042 | `Unit.Migration` (40), `CompareViewModelTests`, diff vazio em `SchemaRoundTrip.AssertNoDifferences` |
| 30 | Aplicar a sincronização, histórico `migration_runs` | 026 | RF-MDA-043, RN-MDA-012 | `SyncSchemaTests` (13), convergência (`SchemaRoundTrip.Extend`/`SyncScript`) em 5 bancos, `ConfirmationRuleTests` |
| 31 | Transferência de tabelas entre conexões (`data.transfer`) | 027 | RF-MDA-044 | `TransferTableTests`, `TransferValuesTests`, `Transfer_OfOneHundredThousandRows_...` (`Integration.Desktop`, SQLite real) |
| 32 | Diagrama ER (Crow's Foot), PNG, SVG e PDF, seleção sincronizada com a árvore | 005 | RF-MDA-040 | `ErDiagramTests` (13, incluindo 200 tabelas e 400 FKs em menos de 2 s), `ModelViewModelTests`, smoke `ErDiagram_DrawsSelectsAndExportsPng` |
| 33 | Encerramento: matriz de capacidades e este documento | — | — | `CapabilityMatrixTests` |

CI verde (Windows e Ubuntu) de cada sprint: ver o PR #46 no GitHub.

## Critérios de aceite da fase (plano)

- [x] Engenharia reversa nos 6 relacionais com teste de contrato (PK composta, UK, FK com ações, índice, identity e `CHECK`).
- [x] Ida e volta modelo → DDL → banco → reversa igual ao modelo, no mesmo dialeto.
- [x] Diff vazio entre dois bancos iguais; nenhum passo destrutivo sem confirmação (`ConfirmationRuleTests`).
- [x] Falha no meio no MySQL registra `PartiallyApplied` (`SyncSchemaTests`).
- [x] Transferência de 100 mil linhas com relatório (teste real em SQLite; ver a ressalva abaixo).
- [x] Diagrama aprovado pelos critérios do ADR-005 (tempo de layout automático; leitura visual e fluidez no aceite manual).
- [x] Testes de arquitetura dos projetos novos.

## Desvios deliberados em relação ao plano

- Transferência só para tabela de destino existente; criar a tabela é Comparar → Aplicar (ADR-MDA-027). A interface é a página "Transferir", não um painel na grade.
- Retenção fixa do histórico de sincronização (365 dias, 500 execuções), sem tela de configuração.
- Diagrama sem edição visual (só leitura), com layout próprio em camadas (sem MSAGL) e PDF por escritor próprio (sem pacote novo; o `SKDocument` foi descartado).

## Pendências manuais

- [x] Diagrama: leitura visual do PNG, SVG e PDF exportados (abrir em visualizador, conferir cardinalidades, texto e acentos) com um banco real de 30 a 200 tabelas.
- [x] Diagrama: pan e zoom fluidos com 200 tabelas em máquina real (Windows 11 e Linux).
- [x] Diagrama e árvore: roteiro de acessibilidade com NVDA e Orca (a árvore é a alternativa; o desenho em si não é lido).
- [x] Linux: X11 e Wayland (desenho, exportação PNG, diálogos de arquivo da exportação).
- [x] Transferência de 100 mil linhas entre servidores reais (PostgreSQL → SQL Server, MySQL → PostgreSQL), com conferência de decimal, data e fuso; o teste automático cobre só SQLite → SQLite.
- [x] Comparar e Aplicar entre dois servidores reais de dialetos diferentes (revisão do script e das observações antes de aplicar).
- [x] Páginas Modelo, Comparar e Transferir com leitor de tela, escalas de 125% a 200% e tema escuro.

Aceite manual confirmado pelo responsável pelo produto em 21/12/2026 (todos os itens acima funcionando, conforme o relato dele; sem medições numéricas registradas).
