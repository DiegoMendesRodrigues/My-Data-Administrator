# ADR-MDA-018 — Edição de dados e identificação de registros

| Campo | Valor |
|---|---|
| Status | Aprovado |
| Data | 2026-12-20 |
| Requisitos | RF-MDA-031, RF-MDA-014, RN-MDA-009, RN-MDA-010 |
| Substitui | — |

## Contexto

A Sprint 19 permite alterar, inserir e excluir linhas de uma tabela aberta na grade (ADR-MDA-017). Editar sem uma identidade estável da linha pode alterar a linha errada, e o que a interface mostra não é o que o banco guarda (cultura, fuso, precisão). A edição também é uma escrita: passa pelo Security Engine (ADR-MDA-015) e pela auditoria (ADR-MDA-016).

## Decisão

### Identificação

- Só se edita uma **tabela** (`Table`; views não) que tenha **chave primária**. A linha é identificada pelos valores originais da chave, lidos da página e já tipados, nunca pelo texto exibido. Sem `ctid`, `rowid` implícito ou "todas as colunas" no `WHERE`.
- **Chave única não nula** fica como extensão futura: exige distinguir `UNIQUE` de índice parcial/expressão em cinco dialetos. Sem chave primária a grade é somente leitura, com a explicação na tela.
- As colunas da chave não são editáveis numa alteração (exclua e insira); numa linha nova podem ser informadas.
- Também é somente leitura: perfil somente leitura, conector sem a capacidade `data.edit` (completa nos seis manifestos) e colunas binárias ou de tipo desconhecido (`Binary`, `Other`; sem editor binário nesta fase).

### Geração do DML

- `IDatabaseConnector.DataEditor` (`IDataEditProvider`: `BuildUpdate`, `BuildInsert`, `BuildDelete`) gera o comando no conector (`RelationalEditBuilder` + `BrowseDialect`, em `Connectors.Relational.Common`). **Todo valor é parâmetro**; só identificadores entram no texto, citados pelo dialeto e conferidos contra a lista de colunas lida do banco. `WHERE` por `AND` das colunas da chave.
- Valores: a interface envia o texto digitado (`CellEditDto`; `null` é NULL explícito, `""` é texto vazio). O caso de uso converte pelo tipo da coluna (`BrowseValueKind`, heurística de `BrowseTableDataUseCase`), **sempre em cultura invariante**: decimal com ponto e sem perda de dígitos, data e hora em ISO 8601; texto com deslocamento vira `DateTimeOffset` (o fuso sobrevive), sem deslocamento vira `DateTime`. Na interface a data é mostrada em ISO. Em linha nova, campo vazio fica fora do `INSERT` (a coluna assume o padrão: identidade, sequência).

### Execução

1. O Security Engine avalia `Write` (`Destructive` se houver exclusão): somente leitura bloqueia (e também confere `Context.ReadOnly`), exclusão sempre pede confirmação, produção pede confirmação. Um só diálogo.
2. A confirmação usa `IConfirmationTokens` (ADR-015), ligada ao SHA-256 de uma **serialização canônica** do conjunto (tabela, e por alteração tipo, chave e valores com prefixo de tamanho): mudar qualquer valor invalida o token.
3. Com a capacidade `transactions`: uma transação por "Salvar"; cada comando deve afetar **exatamente 1 linha** (`RowsAffected != 1` desfaz tudo com `data.row_not_matched` e o índice da alteração); um erro do servidor também desfaz tudo; só então `Commit`. **Sem `transactions`:** a confirmação é sempre exigida, com o aviso de que não há como desfazer (RN-MDA-010); para na primeira falha e informa quantas já foram aplicadas, que a interface retira da lista de pendências.
4. O caso de uso usa `TryBeginOperation` e o token `Closing` da sessão, como as demais operações.
5. Nada vai para o histórico de SQL. A auditoria grava um evento `data.edit` por "Salvar" (hash do conjunto, ambiente, tabela, número de alterações, confirmação e resultado), **nunca valores**; falha da auditoria não muda o resultado.

### Interface

Edição por **formulário da linha** (campo de texto e caixa NULL por coluna), não inline na célula: acessível por teclado e leitor de tela, sem editor por tipo de célula. As alterações ficam numa lista de **pendências** (nova linha, excluir, editar; uma nova edição da mesma linha substitui a anterior) e só vão ao banco no **Salvar** explícito. Com pendências, ordenação, filtro, paginação e recarregar ficam desabilitados ("salve ou descarte"), e fechar a sessão pergunta. Depois de salvar, a página é recarregada.

## Limitações conhecidas

- Uma transação aberta pelo usuário no editor (`BEGIN` digitado) na mesma sessão não é detectada: no SQL Server o `BEGIN` do salvamento aninha e no MySQL/MariaDB há commit implícito. Aceito e documentado.
- Sem controle de concorrência otimista além de "exatamente 1 linha": se a chave existe, o valor antigo das outras colunas não é conferido.
- Adiados: edição de resultados do editor SQL, colar várias células, editor binário/JSON, chave única não nula.
- `DateTime` como chave no SQL Server pode ter precisão diferente (`datetime` vs `datetime2`); chaves comuns (inteiro, texto, GUID) são cobertas pelos testes de contrato.

## Consequências

- Todo conector novo implementa `DataEditor` e declara `data.edit`; a suíte de contrato testa inserir, alterar e excluir (cada um afeta 1 linha, e 0 para chave inexistente) e o desfazer por transação.
- A matriz de capacidades (`docs/connectors/README.md`) ganha a linha `data.edit`.
