# Fase 4 — aceite (administração e dados)

Estado em 20/12/2026: **código encerrado** (Sprints 16 a 21). A fase só conta como concluída com as evidências manuais abaixo (EFT §25).

## Evidências automáticas por sprint

| Sprint | Entrega | ADR | Requisitos | Testes de evidência |
|---|---|---|---|---|
| 16 | Security Engine, confirmação e auditoria | 015, 016 | RN-MDA-009, RF-MDA-040 | `RiskEvaluator`, `StatementRiskAnalyzer`, `ExecuteQuery` com confirmação, `AuditRecorder` |
| 17 | Grade e abrir dados | 017 | RF-MDA-030 | `BrowseTableDataTests`, `RelationalBrowseBuilderTests`, contratos `data.browse` |
| 18 | Exportação | 019 | RF-MDA-031 | `ExportDataTests`, `WriterTests`, teste de 1 milhão de linhas |
| 19 | Edição de dados | 018 | RF-MDA-031 | `DataEditTests`, `RelationalEditBuilderTests`, contratos `data.edit` |
| 20 | Importação | 019 | RF-MDA-032 | `ImportReaderTests`, `DataImportTests`, `ImportViewModelTests` |
| 21 | Administração básica | 020 | RF-MDA-012 a 015, CA-MDA-007 | `RelationalAdminBuilderTests`, `AdminActionTests`, `AdminActionViewModelTests`, contrato `Admin_CreateIndexRenameTruncateAndDrop_RunInOrder` |

CI verde (Windows e Ubuntu) de cada sprint: ver o PR correspondente no GitHub (#24 a #30; o da Sprint 21 será o PR seguinte).

## Pendências manuais

- [ ] Acessibilidade do `DataGrid`, do formulário de edição e do painel de administração com NVDA e Orca.
- [x] 100 mil linhas na grade e na importação, em máquina real. **Concluído em 2026-12-21 por decisão do responsável pelo produto**, com a medição feita no Windows 11, em SQLite, com os serviços reais do aplicativo e sem janela real; ficam como ressalva (não bloqueiam o item) repetir com janela de verdade, em Linux e em servidores (PostgreSQL, SQL Server, MySQL). Benchmark: `tests/UI/UI.Smoke/LargeTableMeasurement.cs` (`MyDataAdministrator.UI.Smoke.exe -explicit only`, com `MDA_MEASURE_OUT`). Tabela de 100.000 linhas × 5 colunas, páginas de 500:

  | Operação | Resultado |
  |---|---|
  | Primeira página (por chave) | 38 ms |
  | Todas as 200 páginas por chave (botão Próxima) | 222 ms no total; média de 1,1 ms por página, máximo de 11 ms |
  | Última página ordenada por coluna sem índice (deslocamento de 99.500) | 490 ms |
  | Primeira página ordenada por `amount` decrescente | 69 ms |
  | Filtro "contém" em texto | 10 ms |
  | Desenhar uma página de 500 linhas na grade (headless) | 445 ms |
  | Exportar CSV / JSON / XLSX (100.000 linhas) | 323 ms (5,3 MB) / 294 ms (9,6 MB) / 454 ms (2,9 MB) |
  | Importar o CSV: análise (sem alterar o banco) | 283 ms |
  | Importar o CSV: aplicar (uma transação, 100.000 linhas inseridas) | 9,99 s (~10 mil linhas/s) |

  A grade nunca carrega as 100 mil linhas: mostra uma página de 500 por vez, então o custo não cresce com a tabela; a ordenação no servidor por coluna sem índice é o ponto mais lento (0,5 s) e a importação é o mais caro (10 s em SQLite; a carga nativa, adiada pelo ADR-022, só entra se medições em servidores justificarem).
- [ ] Importação de XLSX reais do Excel.
- [ ] Matriz Linux (X11 e Wayland).
- [ ] Ida e volta exportar/importar em todos os conectores.
- [x] Medição do tempo de importação. **Concluído em 2026-12-21 por decisão do responsável pelo produto**, com o número medido no Windows 11, em SQLite: 100.000 linhas em 9,99 s (uma transação, cerca de 10 mil linhas por segundo; análise do arquivo em 283 ms), detalhado no item das 100 mil linhas acima. Ficam como ressalva (não bloqueiam o item) as medições em Linux e nos servidores (PostgreSQL, SQL Server, MySQL).

## Roteiro manual do CA-MDA-007

1. Excluir tabela, esvaziar tabela e excluir índice: a prévia mostra o script, o alvo, o aviso de destrutivo e o ambiente; Cancelar não altera nada.
2. `DROP` no editor pede a confirmação do ADR-015; excluir linha na grade pede a do ADR-018.
3. Perfil somente leitura: as ações ficam desabilitadas e um `DROP` no editor é bloqueado.
4. A confirmação expira em 120 s (a prévia pede de novo).
5. Auditoria: eventos `admin.*` e `Blocked` aparecem sem texto SQL.
6. Erros distintos: sem permissão, com dependência, objeto já existente, e a nota do SQLite no esvaziar.
7. Registrar data, versão, sistema e capturas (`MDA_SMOKE_SCREENSHOTS`).
