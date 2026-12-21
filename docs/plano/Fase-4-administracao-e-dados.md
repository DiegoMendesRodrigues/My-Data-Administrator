# Fase 4 — Administração e dados (Sprints 16 a 21)

O plano desdobra o estágio 4 do roadmap da EFT (§25) em sprints, no formato dos planos das Fases 2 e 3: caminhos verticais pequenos, só os projetos que a sprint usa e nenhuma decisão irreversível sem ADR. Foi redigido a partir da consultoria do projeto e da leitura do código em 2026-12-20; os números de ADR e as chaves de capacidade são propostas.

**Condição de saída da fase (EFT §25):** explorador, grade de dados, operações CRUD e administração básica com proteções. Nenhuma fase conta como concluída só pela interface (EFT §25): exige implementação funcional, testes, documentação e evidência de aceite.

**Princípio da fase:** proteção antes de escrita. Nenhuma sprint que escreve dados começa sem o Security Engine (Sprint 16). Edição, importação e ações administrativas executam pelo mesmo caminho do `ExecuteQueryUseCase`, ou por um núcleo comum extraído dele, para que modo somente leitura, risco, confirmação, auditoria e histórico valham para tudo sem duplicação.

**Estado de partida (verificado no código):**
- Não existe Security Engine: `src/Engines` tem só `Connectivity` e `Sql`; a pendência está anotada no `ExecuteQueryUseCase`.
- `IStatementClassifier` devolve a intenção (`Read`, `Write`, `SchemaChange`, `Administrative`, `Unknown`), sem alvo nem risco; `QueryExecutionRequest` não tem campo de confirmação.
- `ConnectionProfile` já tem `ReadOnly` e `EnvironmentKind` (com `Production`); `CapabilityState` já distingue `Unsupported` de `Unavailable` (base do RF-MDA-015).
- `CapabilityKeys` tem 5 chaves (`query.execute`, `query.cancel`, `transactions`, `metadata.browse`, `metadata.create_script`); cada chave nova obriga a atualizar os 6 manifestos e a regenerar a matriz (`CapabilityMatrixTests` com `MDA_UPDATE_DOCS=true`).
- A grade de resultados é um controle simples de largura fixa, sem ADR de grade; o DADS §14.3 já traz o DDL de `audit_events`.

| Sprint | Entrega | Requisitos | Depende de |
|---|---|---|---|
| 16 | `Engines/Security`: avaliação de risco e confirmação no `ExecuteQueryUseCase`; auditoria local (`audit_events`, nunca derruba a operação, retenção). Em paralelo, PoC da grade | RF-MDA-014, RNF-MDA-010, RN-MDA-002, RN-MDA-003, CA-MDA-007 | ADR-015, ADR-016 |
| 17 | Grade somente leitura aberta a partir do explorador: paginação por dialeto, ordenação e filtro; substitui a grade de resultados atual | RF-MDA-030, RNF-MDA-007 | ADR-017 |
| 18 | Exportação por streaming de resultados e tabelas, com relatório de transferência | RF-MDA-032 a 035 | ADR-019; paralela à 17 |
| 19 | Edição de dados: alterações pendentes, DML parametrizado, transação, confirmação | RF-MDA-031, RF-MDA-014, RN-MDA-009, RN-MDA-010 | 16, 17, ADR-018 |
| 20 | Importação CSV/JSON: mapeamento de colunas, lotes, política de erro por linha e relatório | RF-MDA-032 a 035, RN-MDA-009 | 16, 18 |
| 21 | Administração básica: ações por capacidade, prévia do script, confirmação com alvo, mensagens que separam "não suportado" de "indisponível"; fecha com matriz de capacidades, `docs/connectors/` e aceite | RF-MDA-012 a 015, CA-MDA-007 | 16, ADR-020; pode correr junto com 19 e 20 |

**Dependências:** a dura é 16 → (19, 20, 21). A 17 e a 18 não dependem da 16 entre si e podem andar juntas; a PoC da grade (ADR-017) roda durante a 16.

## ADRs (a numeração segue a partir de 015: o 014 fica reservado à contingência do editor, prevista no plano da Fase 3)

Cada ADR nasce no mesmo PR da sprint que o usa. Os ADRs 015 a 020 foram aprovados pelo responsável pelo produto (o 019 com a biblioteca XLSX ainda por escolher e avisar antes de adicionar o pacote).

- **ADR-MDA-015, Security Engine** (bloqueia 16, 19, 20, 21). Porta de avaliação em `Application.Abstractions`, implementada em `Engines/Security`. Entradas: intenção, ambiente, `ReadOnly`, alvo e capacidade. Níveis: permitir, confirmar (um só diálogo, sem digitar o alvo; decisão 1) e bloquear. O caso de uso devolve a falha esperada `confirmation_required` com um token de uso único, ligado ao hash do texto, à sessão e a um prazo; a interface reenvia o pedido com o token, o que exige um campo novo em `QueryExecutionRequest`. Sem parser (ADR-008 pendente), o alvo e casos como `DELETE`/`UPDATE` sem `WHERE` saem de heurística sobre o `SqlLexer`; na dúvida, exige confirmação.
- **ADR-MDA-016, Auditoria local** (bloqueia 16). Fecha a parte de auditoria do item 5 da EFT §27, que o ADR-006 deixou de fora. Ligada por padrão; grava operações de escrita, de esquema e administrativas, as bloqueadas e as confirmadas; **nunca grava texto SQL nem valores**, só hash, intenção, alvo, resultado e correlação. Retenção decidida: 7 dias (decisão 2); teto de 1.500 eventos, em `preferences`.
- **ADR-MDA-017, Componente de grade** (bloqueia 17). Decidido (decisão 5): `Avalonia.Controls.DataGrid` (MIT; confirmar a licença na versão usada pelo Avalonia 12 antes de adicionar o pacote), virtualizado e alimentado por páginas, e já substitui a grade de resultados na Sprint 17. Critérios: licença compatível com Apache 2.0 (a licença do TreeDataGrid na versão 12 não foi confirmada e deve ser verificada), acessibilidade (RNF-MDA-009), 100 mil linhas virtualizadas e Windows e Linux. Grade própria fica descartada pelo custo de acessibilidade e de edição. Pacote só em `Presentation.Controls`.
- **ADR-MDA-018, Edição de dados e identificação de registros** (bloqueia 19). Edita só com chave primária ou chave única não nula; sem isso a grade é somente leitura. Sem `ctid` nem `rowid` implícito. DML parametrizado por dialeto; se as linhas afetadas forem diferentes de 1, falha e desfaz. As alterações são aplicadas por um "Salvar" explícito, numa transação quando `transactions` está declarado; sem transação, avisa que não há como desfazer (RN-MDA-010). Trata a interação com a transação de leitura do SQL Server (ADR-011).
- **ADR-MDA-019, Importação e exportação** (bloqueia 18 e 20). Formatos da fase: CSV/TSV, JSON/JSONL, exportação como `INSERT` e **XLSX na importação e na exportação** (decisão 4). CSV RFC 4180 próprio e `System.Text.Json`; o XLSX exige uma biblioteca nova (licença revisada, RNF-MDA-014, linha em `THIRD-PARTY-NOTICES.md`, pacote só em engine/infra) que leia e grave em fluxo, com limite de 1.048.576 linhas por planilha, política para várias abas, tipos de célula, datas e fórmulas lidas como valor, e aviso de conversões de tipo no relatório da transferência. Lotes parametrizados, com limites de lote e de memória configuráveis; paralelismo fixo em 1 (RF-MDA-035 é P1/P2). Proteção contra injeção de fórmula no CSV. APIs nativas de carga em massa (`SqlBulkCopy`, `COPY`) ficam como capacidade parcial futura.
- **ADR-MDA-020, Administração e prévia de DDL** (bloqueia 21). Conjunto fechado de ações: criar, renomear, esvaziar e excluir tabela; criar e excluir índice. O script é gerado pelo conector e sempre mostrado antes de executar; a execução passa pelo caminho comum, nunca por atalho. Fronteira nítida com a Fase 5 (DDL e modelagem).
- **Chaves novas em `CapabilityKeys`**, decididas nos ADRs 017 a 020: `data.browse`, `data.edit`, `data.export`, `data.import` e `admin.*`.

## Sprint 16: Security Engine e auditoria

- Projeto `Engines/Security` (`dotnet sln add`, `ProductionAssemblies.cs` e `LayerDependencyTests`); registro por `AddMdaSecurity()` no Desktop.
- Tabela de decisão de risco: ambiente × intenção × `ReadOnly`; o modo somente leitura continua bloqueando antes de tudo.
- `ExecuteQueryUseCase` chama a avaliação antes de executar; `confirmation_required` com token de uso único; a interface mostra alvo, intenção, se é produção e a confirmação (diálogo único, sem digitar o alvo).
- Auditoria: migration `AddAuditEvents`, `IAuditRepository`, gravação por `try` que nunca muda o resultado da operação, retenção em segundo plano como a do histórico.
- A pendência anotada no `ExecuteQueryUseCase` e no `CLAUDE.md` sai.

## Sprint 17: grade somente leitura

**Situação:** implementada (ADR-MDA-017 aprovado). Falta o aceite manual de acessibilidade (NVDA/Orca com o `DataGrid`) e a medição com 100 mil linhas em máquina real.

- Pacote da grade (ADR-017) e nota em `THIRD-PARTY-NOTICES.md`; troca da grade de resultados do workspace.
- Abrir tabela ou view a partir do explorador: consulta paginada por dialeto, com ordenação determinística pela chave e, havendo chave primária, paginação por chave em vez de `OFFSET` (EAS §10.2); filtro e ordenação feitos no servidor.
- Chave `data.browse` nos 6 manifestos; matriz regenerada.

## Sprint 18: exportação

- Exportar resultado e tabela por streaming (CSV/TSV, JSON/JSONL, `INSERT`), com limites configuráveis, cancelamento e relatório (sucesso, falhas, ignorados, avisos de conversão).
- Memória limitada: nada é materializado por inteiro; teste de desempenho com 1 milhão de linhas.
- Chave `data.export`.

> **Situação (20/12/2026):** CSV/TSV, JSON/JSONL e `INSERT` e XLSX feitos (ADR-MDA-019, Aprovado), com leitura em fluxo nos 6 conectores, `ExportDataUseCase`, `Engines/ImportExport`, `ExportViewModel` na barra da grade e teste de 1 milhão de linhas (DuckDB, CSV e JSONL). **XLSX** também feito, com o SpreadCheetah 1.29.0 (MIT) escolhido pelo responsável; a biblioteca de leitura da Sprint 20 (recomendação: Sylvan.Data.Excel) ainda precisa de confirmação antes de o pacote entrar. O relatório traz linhas, bytes, duração, truncamento e avisos de conversão; falhas e ignorados por linha só fazem sentido na importação (Sprint 20).

## Sprint 19: edição de dados

- Alterações pendentes na grade; salvar numa transação; linhas afetadas diferentes de 1 desfazem; confirmação (Sprint 16) para alterações em produção; sem chave, grade somente leitura com a explicação.
- Precisão de decimal, data/hora e fuso preservada na ida e volta. Chave `data.edit`.

> **Situação (20/12/2026):** feita (ADR-MDA-018, Aprovado): `IDataEditProvider` nos 6 conectores, `ApplyDataChangesUseCase` (Security Engine, token ligado ao hash do conjunto, transação, exatamente 1 linha, auditoria `data.edit` sem valores), formulário da linha e lista de pendências em `TableBrowserViewModel`. **Desvio consciente:** só chave primária (chave única não nula fica como extensão). Edição de resultados do editor, colar várias células e editor binário adiados. Falta o aceite manual de acessibilidade do formulário.

## Sprint 20: importação

- CSV e JSON com mapeamento de colunas, prévia, lotes parametrizados, política de erro por linha (parar ou ignorar) e relatório; resumo de impacto antes de aplicar (RN-MDA-009).
- Chave `data.import`.

> **Situação (20/12/2026):** feita (ADR-MDA-019, seção "Importação"): leitores de CSV/TSV, JSON/JSONL e XLSX (Sylvan.Data.Excel 0.5.8) em `Engines/ImportExport`, `PreviewImportUseCase` e `ImportDataUseCase` (análise com resumo de impacto, token ligado ao hash do arquivo e do mapeamento, uma transação, `INSERT` por linha, `Skip` só para linhas que não convertem, auditoria `data.import`) e `ImportViewModel` na grade. Falta o aceite manual (arquivos reais, Excel) e a medição de 100 mil linhas; `INSERT` multilinha e carga nativa ficam para depois.

## Sprint 21: administração básica e aceite

> **Situação (20/12/2026):** feita no código (ADR-MDA-020, Aprovado): `IAdminActionProvider` e `RelationalAdminBuilder` nos 6 conectores, `PreviewAdminActionUseCase` e `ExecuteAdminActionUseCase` (token ligado ao hash do script, somente leitura bloqueia e audita `admin.*`), mapeamento de erros por categoria nos 5 providers e o `AdminActionViewModel` no explorador. Evidências e pendências manuais em `Fase-4-aceite.md`.

- Ações do ADR-020 habilitadas pelas capacidades e permissões efetivas; prévia do script; confirmação com o alvo; mensagem que distingue "não suportado" de "indisponível por permissão" (RF-MDA-015; conferir se o `AdoNetProvider` já separa o erro de permissão).
- Fecha a fase: matriz de capacidades e `docs/connectors/` atualizados, evidências em `docs/plano/Fase-4-aceite.md` e roteiro de aceite do CA-MDA-007.

## Testes

- **Domain e `Engines/Security`:** tabela de decisão de risco (ambiente × intenção × `ReadOnly`).
- **`Engines/Sql`:** corpus de alvo e de `DELETE`/`UPDATE` sem `WHERE` nos 6 dialetos, inclusive o T-SQL com `;` opcional.
- **`Unit.Application` (fakes):** token de confirmação (uso único, prazo, texto diferente); falha da auditoria não muda o resultado; linhas afetadas diferentes de 1 desfazem.
- **Contratos (`Contracts.Connectors`):** chaves novas nos manifestos; paginação determinística; edição e exportação de ida e volta sobre `contract_items`.
- **Integração:** migration e retenção de `audit_events`; desempenho de exportação com 1 milhão de linhas.
- **`UI.Tests` e `UI.Smoke`:** explorador → grade → editar → confirmar → auditar.
- **`tests/Architecture`:** projetos novos e pacote da grade só em `Presentation.Controls`.

## Regras

- **Pacotes:** nenhum pacote novo antes do ADR correspondente aprovado; versão em `Directory.Packages.props`, `PackageReference` sem versão e linha em `THIRD-PARTY-NOTICES.md`.
- **Segurança:** a auditoria nunca guarda texto SQL nem valores; a confirmação só previne acidente, a autorização final é do SGBD (CLAUDE.md).
- **Caminho único de escrita:** nenhuma operação de escrita ou administrativa chama o conector sem passar pela avaliação do Security Engine.
- **Ao criar projeto:** `dotnet sln add`, `ProductionAssemblies.cs` e as referências permitidas de `LayerDependencyTests`.

## Fora da fase

Transferência entre bancos diferentes (Fase 5); XLS, XML, Avro, ORC e importação de Parquet (o Parquet segue consultável pelo DuckDB); retomada e checkpoints; paralelismo maior que 1; visualizadores de JSON e binários; histórico de alterações por registro; operações em massa fora da grade; parser e AST (ADR-008); monitoramento e backup (Fase 8); pendências de acessibilidade e aceite manual da Fase 3.

## Riscos

1. Falso negativo de risco sem parser, sobretudo no T-SQL (mitigação: heurística conservadora e corpus por dialeto).
2. Paginação com `OFFSET` inconsistente (ordenação determinística e paginação por chave).
3. Perda de precisão de decimal, data/hora e fuso na edição e na transferência.
4. Acessibilidade e licença do componente de grade.
5. Memória na exportação (streaming obrigatório).
6. Erro de permissão aparecendo como "não suportado".
7. Edição em conexão de produção sem o Security Engine pronto (por isso a Sprint 16 vem primeiro).

## Decisões a confirmar com o responsável pelo produto

Decididas pelo responsável pelo produto (registradas em 20/12/2026 a partir de mensagens de outra sessão; ADRs 015 a 020 aprovados formalmente pelo responsável pelo produto; o 019 aguarda a escolha da biblioteca XLSX):

1. **Confirmação em produção:** só um diálogo, sem digitar o alvo (implementado na Sprint 16).
2. **Auditoria:** ligada por padrão, retenção de 7 dias ou 1.500 eventos.
3. **Edição sem chave:** não permitida; a grade fica somente leitura (ADR-018).
4. **Formatos:** CSV/TSV, JSON/JSONL, `INSERT` (só exportação) e XLSX na importação (Sprint 20) e na exportação (Sprint 18).
5. **Grade:** `Avalonia.Controls.DataGrid` (MIT), que já substitui a grade de resultados na Sprint 17.
6. **Edição:** "Salvar" explícito (ADR-018).
7. **Ações administrativas** da Sprint 21: criar, renomear, esvaziar (`TRUNCATE`) e excluir tabela; criar e excluir índice (ADR-020).
