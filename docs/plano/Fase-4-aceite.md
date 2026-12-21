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
- [ ] 100 mil linhas na grade e na importação, em máquina real.
- [ ] Importação de XLSX reais do Excel.
- [ ] Matriz Linux (X11 e Wayland).
- [ ] Ida e volta exportar/importar em todos os conectores.
- [ ] Medição do tempo de importação.

## Roteiro manual do CA-MDA-007

1. Excluir tabela, esvaziar tabela e excluir índice: a prévia mostra o script, o alvo, o aviso de destrutivo e o ambiente; Cancelar não altera nada.
2. `DROP` no editor pede a confirmação do ADR-015; excluir linha na grade pede a do ADR-018.
3. Perfil somente leitura: as ações ficam desabilitadas e um `DROP` no editor é bloqueado.
4. A confirmação expira em 120 s (a prévia pede de novo).
5. Auditoria: eventos `admin.*` e `Blocked` aparecem sem texto SQL.
6. Erros distintos: sem permissão, com dependência, objeto já existente, e a nota do SQLite no esvaziar.
7. Registrar data, versão, sistema e capturas (`MDA_SMOKE_SCREENSHOTS`).
