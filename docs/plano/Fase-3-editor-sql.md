# Fase 3 — Editor SQL profissional (Sprints 11 a 15)

O DADS §22 detalha só a Fase 1 e o plano da Fase 2 cobriu as Sprints 5 a 10. Este plano desdobra o estágio 3 do roadmap da EFT (§25) em sprints, mantendo as regras do DADS: caminhos verticais pequenos, só os projetos usados e nenhuma decisão irreversível sem ADR.

**Condição de saída da fase (EFT §25):** editor, dialetos prioritários, execução assíncrona, resultados, histórico e autocomplete inicial. Somam-se os critérios de aceite do ADR-MDA-001 (seção Validação), executados antes da release.

**Decisões já tomadas:** ADR-MDA-001 (editor **AvaloniaEdit 12 + TextMate**, EFT 1.2) e ADR-MDA-006 (histórico de SQL: `Full` por padrão, 90 dias e 10.000 entradas, instruções com credenciais sem texto). O ADR-001 foi aprovado **sem a PoC no Linux**, então a validação de acessibilidade, IME e X11/Wayland é critério de aceite desta fase.

**Dialetos prioritários:** `tsql`, `pgsql`, `mysql`, `mariadb`, `sqlite` e `duckdb`, um por conector da Fase 2. Conector sem dialeto mapeado usa `ansi`.

| Sprint | Entrega | Requisitos |
|---|---|---|
| 11 | (A) Protótipo do AutomationPeer do AvaloniaEdit, **o gate da fase**. (B) Histórico de SQL no backend, em paralelo | RNF-MDA-009; RF-MDA-025, RNF-MDA-003, RNF-MDA-004, RNF-MDA-013, CA-MDA-010 |
| 12 | Editor AvaloniaEdit no produto: realce por dialeto, atalhos, peer, adaptador `TextBox` e recuperação de falha | RF-MDA-020, RNF-MDA-001, RNF-MDA-005, RNF-MDA-006, RNF-MDA-009, RNF-MDA-014, RNF-MDA-015, CA-MDA-004 |
| 13 | `Engines/Sql`: dialetos, divisor de instruções, execução de seleção, instrução e script, autocomplete inicial | RF-MDA-021, RF-MDA-022, RF-MDA-023, RF-MDA-024, CA-MDA-004 a CA-MDA-006 |
| 14 | Múltiplas abas, abrir e salvar `.sql`, recuperação de sessões de edição e interface do histórico | RF-MDA-025, RNF-MDA-006, RNF-MDA-015 |
| 15 | Robustez e aceite: IME, documentos de 10 a 20 MB, matriz Linux X11/Wayland, documentação | ADR-MDA-001 (Validação), RNF-MDA-001, RNF-MDA-009 |

**Dependências:** a única dependência dura é gate (11A) → editor no produto (12) → aceite (15). O histórico (11B) e `Engines/Sql` (13) são .NET puro e não esperam o gate; a Sprint 13 pode começar junto com a 12. Na Sprint 14, rascunhos e arquivos andam em paralelo com a interface do histórico.

## Sprint 11 (A) — Protótipo de acessibilidade (gate)

O protótipo fica em `poc/POC-01-editor/host`, fora da solution e sem mexer no CPM: se reprovar, não há pacote a remover do produto.

**Situação:** passo 1 feito, com a hipótese confirmada na leitura do código da 12.2.2; ver [Fase-3-gate-acessibilidade.md](Fase-3-gate-acessibilidade.md). Os passos 2 a 4 (testes com leitor de tela) seguem pendentes. **Decisão do responsável pelo produto (2026-12-20):** seguir com o AvaloniaEdit nas Sprints 12 a 14 enquanto a contribuição ao Avalonia e o teste do CodeMirror 6 andam em paralelo; a decisão final fica para antes da Sprint 15.

**Hipótese a verificada primeiro.** A inspeção dos binários do Avalonia 12.2.2 (feita na consultoria desta fase, **ainda não confirmada em código-fonte**) indica que a API pública não tem `ITextProvider`: o `TextBoxAutomationPeer` só implementa `IValueProvider`, e as interfaces de texto aparecem apenas como interop interno (`Avalonia.Win32.Automation`, `AtSpiTextHandler`). Se for verdade, um peer próprio talvez não consiga informar linha, caractere e seleção ao leitor de tela, e o limite seria do Avalonia, não do AvaloniaEdit.

**Passos:**
1. Ler o código do Avalonia 12.2.2: de onde os handlers de texto do Win32 e do AT-SPI tiram texto, caret e seleção.
2. Medir a referência: o `TextBox` do Avalonia lê linha, caractere e seleção no NVDA, no Narrador e no Orca?
3. Escrever o `SqlEditorAutomationPeer` (`OnCreateAutomationPeer` numa subclasse de `TextEditor` ou `TextArea`).
4. Rodar o mesmo roteiro com NVDA no Windows 11 e com Orca no Ubuntu 24.04 (X11 e Wayland/XWayland) e no Fedora (Wayland/XWayland).

**Gate no fim da sprint** (prazo de uma sprint, extensível uma vez):
- **Passa** (linha, caractere, seleção e eco de digitação no NVDA e no Orca): a Sprint 12 segue.
- **O peer chega ao nível do `TextBox`, mas o próprio `TextBox` é limitado** (limite do Avalonia): rodar o mesmo roteiro no candidato CodeMirror 6 da PoC-01 (o Orca no WebKitGTK/WPE também é incerto).
  - Se o CodeMirror 6 passar: **ADR-MDA-014** substitui o ADR-001 (contingência CodeMirror 6 em `Avalonia.Controls.WebView`) e a EFT §6.4 precisa de ajuste, decisão do responsável pelo produto.
  - Se nenhum passar: não decidir em silêncio. Registrar em ADR a limitação e a contribuição ao Avalonia (`ITextProvider` público), com decisão do responsável pelo produto, porque o RNF-MDA-009 é critério de aceite.
- **Falha só com `UseWayland()`** (experimental; o produto não o usa): não aciona a contingência; registrar o resultado e confirmar a leitura com o responsável pelo produto, já que o ADR-001 lista o `UseWayland()` entre os critérios.
- O gate trava só o controle em `Presentation.Controls`. View models, histórico e `Engines/Sql` não conhecem o componente (regra do ADR-001) e seguem.

## Sprint 11 (B) — Histórico de SQL (ADR-MDA-006)

**Situação:** implementada (backend; a interface é da Sprint 14). O detector de credenciais é mais conservador que o descrito abaixo: além dos tokens de gestão de contas (`CREATE`/`ALTER` com `LOGIN`, `USER` ou `ROLE`), qualquer comando cujo texto bruto contenha `PASSWORD`, `PASSWD`, `PWD`, `SECRET`, `CREDENTIAL` ou `IDENTIFIED` fica sem texto, inclusive dentro de literais e comentários (por exemplo um `ATTACH` do DuckDB com senha), e um comando que o tokenizador não consegue terminar também conta como sensível. O custo é perder o texto de comandos inofensivos (uma coluna `password_hash`, por exemplo), aceito pelo ADR-006 ("na dúvida, não grava").

- **Domain** (`Queries`): `QueryHistoryEntry` e os enums `QueryHistoryMode` (`Full`, `MetadataOnly`, `Off`) e `QueryOutcome` (`Succeeded`, `Failed`, `Cancelled`, `Blocked`).
- **Application.Abstractions:** `IQueryHistoryRepository`, `IPreferenceRepository` (chave-valor), `IQueryHistoryUseCases` (listar, excluir entrada, limpar por conexão, limpar tudo, ler e gravar configuração) e os DTOs.
- **Application:** `CredentialStatementDetector` (por tokens, sobre o `SqlTokenizer`; **não** reutiliza o `SensitiveDataRedactor`) e os casos de uso de histórico, com retenção (90 dias **e** 10.000 entradas) e truncamento em 256 KiB; o hash SHA-256 é do texto completo.
- **`ExecuteQueryUseCase`:** grava o histórico também no caminho `ReadOnlyViolation` (`Blocked`). Falha ao gravar vira log de aviso e não falha a consulta.
- **Persistence.Sqlite:** registros, repositórios e a migration `AddQueryHistoryAndPreferences`, com os desvios do DDL do DADS §14.3 definidos no ADR (`sql_text` NULL, `sql_hash`, `text_truncated`, `connector_id`, `statement_count`, `ON DELETE SET NULL`, índice em `executed_at_utc`).
- **Desktop:** limpeza depois das migrations, fora da thread de UI e sem atrasar a janela, e a cada N inserções.

## Sprint 12 — Editor no produto

**Situação:** Sprint 12 concluída (partes 1 e 2). Parte 1: (pacotes e notices, `IEditorDocument`, `SqlEditorHost` com realce TextMate pela gramática `sql` genérica, degradação em dois níveis, peer mínimo, Ctrl+Enter e F5 com seleção ou script, testes e regras de arquitetura). Parte 2: Ctrl+F com o `SearchPanel` do AvaloniaEdit, traduzido por `EditorLocalization` (troca o gerenciador de recursos interno do pacote pelas strings do produto; um teste falha se uma atualização do pacote mover o campo), e F6/Shift+F6 alternando explorador, editor e resultados (pula os resultados enquanto não há nenhum). Os demais atalhos acompanham suas funcionalidades: Ctrl+Espaço e a instrução atual do Ctrl+Enter, na Sprint 13 (junto das gramáticas por dialeto); Ctrl+T, Ctrl+W e Ctrl+Tab, na Sprint 14.

- **Pacotes:** `Avalonia.AvaloniaEdit` e `AvaloniaEdit.TextMate` 12.0.0 entram em `Directory.Packages.props`, referenciados só por `Presentation.Controls`. O TextMate traz biblioteca nativa (`Onigwrap`/Oniguruma): linhas no `THIRD-PARTY-NOTICES.md` para AvaloniaEdit, AvaloniaEdit.TextMate, TextMateSharp, TextMateSharp.Grammars, Onigwrap e Oniguruma (licenças conferidas no pacote), e smoke test de carga em `linux-x64` no job Ubuntu.
- **Realce por dialeto (RF-MDA-020):** o `TextMateSharp.Grammars` só traz uma gramática `sql` genérica; gramáticas por dialeto ficam como recurso embutido, com as palavras-chave vindas da mesma lista do `Engines/Sql` e teste de consistência. Medir o peso do pacote e avaliar um `IRegistryOptions` próprio só com gramáticas SQL.
- **Contrato sem o componente:** `IEditorDocument` em `Presentation.ViewModels` (texto, trecho, tamanho, caret, seleção, versão, evento de mudança, substituição). O adaptador em `Presentation.Controls/Editor` envolve o `TextDocument`, que é o espelho em .NET exigido pelo ADR-001. **Sem binding de `string` a cada tecla** (com 20 MB geraria lixo e travamento); instantâneos para autosave são feitos fora da UI.
- **Controle:** `SqlEditor` (`TextEditor` + `SqlEditorAutomationPeer` + TextMate). O adaptador `TextBox` é a degradação: falha do editor troca o controle sem perder o documento (RNF-MDA-005).
- **Atalhos:** Ctrl+Enter executa a seleção ou a instrução atual; F5, a seleção ou o script; Ctrl+Espaço, o autocomplete; Ctrl+F, a busca; Ctrl+T, Ctrl+W e Ctrl+Tab para abas; F6 alterna explorador, editor e resultados (saída de teclado, já que Tab insere tabulação). Atalhos nas dicas, com strings pt-BR e en.

## Sprint 13 — `Engines/Sql` e execução

**Projeto novo** `src/Engines/Sql` (`MyDataAdministrator.Engines.Sql`), sem Avalonia, com referências só a Primitives, Domain, Application.Abstractions e DI Abstractions. Portas novas em `Application.Abstractions/Sql`, registro por `AddMdaSql()` no Desktop:
- `ISqlDialectRegistry`: ID do conector → dialeto, com fallback `ansi`, sem tocar nos conectores.
- `IStatementSplitter`: `GO` no T-SQL; dollar quoting e comentários aninhados no PostgreSQL; `DELIMITER` no MySQL e MariaDB; `BEGIN…END` de trigger no SQLite; strings e comentários em todos.
- `ISqlCompletionService`: função pura (dialeto, texto, caret, identificadores conhecidos) → sugestões.

**Execução:**
- **Seleção:** o texto selecionado, dividido pelo dialeto. **Instrução:** a que contém o caret. **Script:** sequência de lotes (no T-SQL, o bloco entre `GO`; nos demais, cada instrução); para no primeiro erro.
- A classificação somente leitura cobre **todos** os lotes antes de o primeiro executar, sem execução parcial.
- Hoje o script inteiro vai como um só comando e o `Mode` da requisição é ignorado. O contrato muda: `QueryExecutionSummaryDto` passa a trazer os resultados por lote; o histórico grava uma entrada por execução, com `statement_count`.
- `MaxSqlLength` (1.000.000 de caracteres) continua valendo: um arquivo de 20 MB abre e edita, mas não executa inteiro. Documentar.

**Autocomplete inicial (RF-MDA-021):** palavras-chave do dialeto e os objetos já carregados pelo explorador (cache por sessão no `SessionWorkspaceViewModel`); depois de `tabela.`, as colunas carregadas sob demanda por `IListMetadataUseCase`. Sem aliases, JOIN nem diagnósticos (ADR-MDA-008 pendente). Meta: menos de 300 ms (EFT §19.1).

## Sprint 14 — Abas, arquivos, recuperação e histórico na interface

- **Abas:** `SqlEditorTabViewModel` (documento, caminho, alterado, resultados, status, executar e cancelar) dentro do `SessionWorkspaceViewModel`. As abas da mesma sessão compartilham a sessão, que roda uma operação por vez (Executar desabilitado nas outras enquanto uma executa). Fechar aba alterada pede confirmação.
- **Arquivos:** `IScriptFileService` (abrir, salvar, salvar como) no lugar do `IFileDialogService`, implementado em `Presentation.Controls/Services` com o `StorageProvider`. UTF-8 por padrão, preservando BOM e quebras de linha; UTF-8 inválido avisa e oferece Latin-1; leitura e escrita assíncronas.
- **Recuperação de sessões de edição:** tabela própria `editor_drafts` (migration `AddEditorDrafts`): id, `connection_id` (`ON DELETE SET NULL`), `connector_id`, título, `file_path`, `sql_text`, caret, ordem, `updated_at_utc`; porta `IEditorDraftRepository`. **Desvio consciente do DADS** (`workspaces`/`workspace_items` com `payload_json`), porque o JSON esconde o vínculo com a conexão e não limpa nada ao excluí-la; o ADR-006 delega a mecânica a este plano. Autosave com debounce de cerca de 2 s e ao fechar; texto acima de 1 MiB não é guardado, e aba ligada a arquivo guarda só o caminho. Ao abrir sessão de uma conexão com rascunhos, as abas são reabertas.
- **Interface do histórico:** `QueryHistoryViewModel`/`QueryHistoryView` em `NavigationItems`: filtro por conexão, abrir entrada em aba (sem executar), excluir entrada, limpar por conexão ou tudo, modo e limites com o texto explicativo exigido pelo ADR-006.

## Sprint 15 — Robustez e aceite

**Situação:** documentos grandes feitos (realce desligado acima de 2 Mi caracteres, com a medição e seus limites em [Fase-3-aceite-editor.md](Fase-3-aceite-editor.md)); IME, roteiro manual, decisão de acessibilidade, matriz Linux e multicursor seguem pendentes (atualização: a decisão de manter o AvaloniaEdit é de 21/12/2026 e os múltiplos cursores entraram em 24/12/2026; o restante continua pendente) e dependem de máquinas, leitores de tela e do responsável pelo produto; a documentação (EAS §9.3, DADS e README) foi atualizada, faltando só o fechamento das evidências.

- **IME preedit** (AvaloniaEdit #524), por correção no projeto ou contribuição ao AvaloniaEdit.
- **Documentos de 10 a 20 MB** (#547): desligar realce e folding acima de um limite e medir abertura, digitação, rolagem e memória com 1 e 10 abas.
- **Roteiro manual do ADR-001:** Orca e NVDA; ibus e fcitx; teclas mortas e `! @ # $ %` em US e ABNT2; 125% e 150% de escala; temas; sobreposição de menus e diálogos.
- **Decisão de acessibilidade pendente:** registrar a escolha entre manter o AvaloniaEdit, substituir o ADR-001 (contingência em WebView) ou aceitar a limitação, com os dados da contribuição ao Avalonia e do teste do CodeMirror 6 ([gate](Fase-3-gate-acessibilidade.md)). A fase não encerra sem ela.
- **Matriz Linux:** uma distro por família (Debian 12/13, Ubuntu 24.04, Fedora) em X11 e Wayland; Mint, Pop!_OS, Zorin e MX por herança do Ubuntu e do Debian.
- **Evidências** em `docs/plano/Fase-3-aceite-editor.md`, com só um link na seção Validação do ADR-001.
- **Multicursor:** investigação com prazo fixo; não bloqueia a saída (não está no §25 nem nos RF-MDA-020 a 026). Se não couber, fica como limitação conhecida.
- **Documentação:** EAS §9.3, linhas do DADS sobre Monaco e CodeMirror, `CLAUDE.md` e `README.md`.

## Testes

- **`tests/Unit/Unit.Sql` (novo):** corpus do divisor por dialeto (`GO`, `$$`/`$tag$`, `DELIMITER`, triggers, `;` em strings e comentários, comentários aninhados); mapeamento de todos os conectores registrados (falha se um conector novo não tiver dialeto nem `ansi` explícito); ordenação e latência do autocomplete com 10 mil identificadores.
- **`Unit.Application`:** histórico por desfecho (inclusive `Blocked`), modos, truncamento, hash e retenção por idade e por quantidade; detector de credenciais (caixa, comentários, vários comandos); falha do repositório não falha a consulta; script bloqueado sem execução parcial. Fakes novos em `Fakes/`.
- **`Integration.Persistence`:** migrations sobre banco com perfis existentes (backup `.bak`); 100 mil linhas medindo inserção e limpeza; `SET NULL` ao excluir conexão.
- **`tests/Architecture`:** `Engines.Sql` em `ProductionAssemblies.cs` e nas referências permitidas; teste novo de que só `Presentation.Controls` e o Desktop referenciam `AvaloniaEdit*` e `TextMateSharp*`.
- **`UI.Tests`:** abas, alterado, confirmação ao fechar, restauração de rascunhos, ações do histórico e modos de execução, com `IEditorDocument` falso.
- **`UI.Smoke`:** AvaloniaEdit no headless (o ADR marca como incerto; confirmar na Sprint 12), digitar e Ctrl+Enter contra SQLite, popup de autocomplete, `ControlAutomationPeer.CreatePeerForElement` devolvendo nome e valor esperados, injeção de falha que aciona o adaptador `TextBox`, screenshots.
- **Strings:** o teste de paridade pt-BR/en já cobre as chaves novas.

## Regras

- **Pacotes:** nenhum pacote do editor antes da Sprint 12; versão em `Directory.Packages.props`, `PackageReference` sem versão e linha em `THIRD-PARTY-NOTICES.md`.
- **Desenho:** view models e `Engines/Sql` não conhecem o componente do editor; a troca por contingência afeta só `Presentation.Controls`.
- **Fora de `Engines/Sql`:** o divisor deve concordar com o `ConservativeStatementClassifier`; um corpus de testes comum aos dois evita divergência.
- **Ao criar projeto:** `dotnet sln add`, `ProductionAssemblies.cs` e as referências permitidas de `LayerDependencyTests`.

## Fora da fase

- **Confirmação de comandos de alto risco e auditoria local** (RF-MDA-014, CA-MDA-007, RN-MDA-002): são do Security Engine e dependem da retenção de auditoria (EFT §27 item 5, excluída do ADR-006). Recomenda-se a primeira sprint da Fase 4. **Risco registrado:** com abas e scripts, o uso em conexões de produção sem confirmação aumenta; a pendência continua anotada no `ExecuteQueryUseCase`.
- **Parser, AST, diagnósticos, inspeções, formatação, refatoração e navegação semântica** (RF-MDA-026): bloqueados pelo ADR-MDA-008. A EFT §13 inclui parser, AST, inspeções, refatoração e planos no estágio 3, mas o §25 não; este plano segue o §25 e adia o restante.
- Planos de execução, interface de parâmetros, snippets e templates, comparação de scripts e minimap.
- Grade de dados e exportação de resultados (Fase 4); diagramas (ADR-005), isolamento (ADR-004), drivers e distribuição (ADR-002); `UseWayland()` (ADR próprio, só se for adotado); IA e Git.

## Riscos

1. Peer de acessibilidade limitado pela API do Avalonia (hipótese acima, a confirmar na Sprint 11).
2. Desempenho com documentos grandes e cópias de texto (mitigado por `IEditorDocument`).
3. Biblioteca nativa do Oniguruma no Linux (ausência ou falha de carga): smoke test no job Ubuntu.
4. Divisor de instruções divergindo do classificador somente leitura.
5. Escopo do estágio 3 na EFT §13 maior que o §25 (adiamento registrado acima).
6. Validação manual em várias VMs, sem automação no CI.

## Decisões a confirmar com o responsável pelo produto

- **Rascunhos no modo `MetadataOnly`:** o plano lê o "segue os mesmos modos" do ADR-006 como "não guarda texto" também em `MetadataOnly`.
- **Matriz de distros** da Sprint 15 (uma por família, com Mint, Pop!_OS, Zorin e MX por herança).
- **`UseWayland()` como critério:** falha só nele não aciona a contingência.
- **Confirmação de alto risco e auditoria** na primeira sprint da Fase 4, e não na Fase 3.
