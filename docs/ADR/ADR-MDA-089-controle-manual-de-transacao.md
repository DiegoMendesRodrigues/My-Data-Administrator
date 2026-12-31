# ADR-MDA-089 — Controle manual de transação

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026; Fase 13); implementado (Fase 13), aceite manual pendente |
| Data | 2026-12-27 |
| Requisitos | EFT §11 (indicação de transação aberta), RF-MDA-031, RNF-MDA-010, CA-MDA-006 e 007 |
| Substitui | — |

## Contexto

Não há auto-commit desligado nem botões de Commit e Rollback.

Há também um **defeito atual**: o `ConservativeStatementClassifier` classifica `BEGIN` digitado como leitura, e o `AdoNetSession` só conhece transações abertas pela API. Uma transação aberta pelo texto não impede a reconexão silenciosa (ADR-056, item 4): o servidor desfaz o pendente e as instruções seguintes rodam em auto-commit.

## Opções consideradas

1. Começar a transação em qualquer instrução: prende snapshot já na leitura.
2. **Começar de forma preguiçosa**, na primeira instrução que não seja leitura.
3. Incluir a grade, a importação e a transferência na mesma transação: mexe nos ADRs 018, 021 e 057.

## Decisão

Aprovada pelo responsável pelo produto em 27/12/2026:

- Opção 2. Botão "Auto-commit" por sessão, ligado por padrão; Commit e Rollback na barra; indicador com quantidade de instruções e tempo, e aviso após N minutos.
- Commit sempre por `SessionTransactions.CommitAsync` (`commit_unknown` nunca é repetido).
- O Security Engine avalia cada instrução como hoje; Commit e Rollback não pedem confirmação. Auditoria `transaction.commit|rollback|lost`, sem texto.
- Controle de transação digitado: recusado em modo manual; em auto-commit, a sessão é marcada como "transação possivelmente aberta", o que impede a reconexão silenciosa. Novo `StatementKind.TransactionControl`; no SQL Server, conferir `@@TRANCOUNT`.
- Perfil somente leitura: modo manual desabilitado.
- DDL com commit implícito: aviso antes de rodar.
- Grade, importação, transferência e ações administrativas recusam rodar com transação manual aberta.
- Fechar aba, sessão ou aplicativo: Confirmar, Desfazer ou Cancelar.
- Vale para os conectores com `transactions` Completa ou Parcial; os não relacionais ficam não suportados.

## Detalhamento

| Camada | Mudança |
|---|---|
| Engines/Sql | `StatementKind.TransactionControl` |
| Application | `ISessionTransactionUseCases`; `ExecuteQueryUseCase` começa a transação antes da primeira escrita |
| Connectors | estado "transação aberta" no `AdoNetSession`; Db2 pelo `RemoteDbTransaction` |
| Presentation | botões, indicador, nível de isolamento, aviso de tempo, diálogo de fechamento, `ShortcutRegistry` |

A correção do `BEGIN` digitado foi enviada em 27/12/2026 à sessão principal, como defeito e sem esperar este ADR. A Sprint 96 confere o teste e constrói sobre ela.

## Regras obrigatórias de implementação

1. **Menus:** pode criar menu ou item quando for necessário, sempre com o ícone adequado (`Icons.axaml`; botões com `ButtonIcon.Name`) e, se tiver atalho ou item de menu, registro no `ShortcutRegistry`.
2. **Telas:** as mesmas práticas das outras telas das áreas internas (`PageViewModel`, `IUseCaseRunner`, bindings compilados, textos em pt-BR e inglês).
3. **Progresso:** toda operação com o banco ou com dados pedida pelo usuário mostra barra de progresso (`OperationViewModel` e `OperationPanel`), com etapa e, quando seguro, cancelar. Tarefas de fundo sem ação do usuário (ping, autocomplete) ficam de fora.
4. **Confirmação e falha:** visíveis para o usuário final e com ícone (`ConfirmationBox` para pedir confirmação; mensagens de sucesso e de falha com `ErrorTexts`); nunca só no log.
5. **Sem duplicar:** antes de criar uma ação ou classe, procurar o que já existe; reaproveitar ou extrair o comum, sem código redundante.
6. **Código seguro:** segredos só no cofre; nada sensível em log, auditoria ou IA; SQL com parâmetros e identificadores citados; processos sem shell; Security Engine, somente leitura e confirmação respeitados; entrada externa tratada como não confiável.

## Consequências

Transação esquecida prende bloqueios no servidor; o indicador e o aviso reduzem o risco. A junção com a grade (o "smart commit") fica para depois.

## Validação

Unitários do classificador (`BEGIN TRAN`, `START TRANSACTION`, bloco T-SQL) e do estado da sessão; contrato por conector (início preguiçoso, confirmar, desfazer, queda forçada pelo servidor, DDL implícito); smoke do fechamento. **O defeito acima deve ganhar um teste que falhe antes da correção.**

## Decisões do responsável pelo produto

Em 27/12/2026 o responsável aprovou este ADR **com as recomendações** abaixo.

1. Início na primeira escrita ou em qualquer instrução: recomendação **primeira escrita**.
2. Aplicativo encerrado à força: **desfazer**, sem nova pergunta.
3. O defeito do `BEGIN` pode ser corrigido antes da fase: recomendação **sim**.
