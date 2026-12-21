# ADR-MDA-027 — Transferência de tabelas entre conexões

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 5, autorizada pelo responsável pelo produto em 2026-12-21) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-044, RN-MDA-009, RNF-MDA-003 |

## Contexto

A Sprint 31 copia as linhas de uma tabela de uma conexão aberta para uma tabela de outra, inclusive entre dialetos diferentes. Já existem a leitura em fluxo (`IStreamingQueryExecutor`, ADR-MDA-019), a conversão de texto por tipo (`EditValueParser`), o `INSERT` multilinha (ADR-MDA-022) e o padrão análise → token → transação da importação (ADR-MDA-019).

## Decisão

1. **Só tabela de destino existente.** Criar a tabela de destino é a comparação e a sincronização (ADR-MDA-026): comparar a estrutura da origem com a conexão de destino cria as tabelas que faltam, com a confirmação e o histórico daquele fluxo; a transferência vem depois. Isto substitui o "destino novo" do plano, para não ter dois caminhos que alterem o esquema.
2. **Análise sem escrever, confirmação sempre.** A primeira chamada de `ITransferTableUseCase` conta as linhas da origem (`SELECT COUNT(*)` pelo `QueryExecutor` de leitura), resolve o mapeamento (colunas de mesmo nome, sem diferenciar maiúsculas, ou o mapeamento pedido) e devolve o resumo (linhas, colunas copiadas, colunas do destino sem valor, produção, transação) com um token de uso único ligado à sessão de destino e ao SHA-256 do pedido (sessões, tabelas, mapeamento e limite de linhas; não a contagem, que muda sozinha). Origem e destino têm de ser sessões diferentes.
3. **Fluxo e memória.** A leitura usa `StreamingExecutor` (um só vetor de linha reaproveitado) e um `IRowSink` que converte cada valor, junta no máximo `min(BatchRows, MaxRowsPerInsert)` linhas e as grava num `INSERT` multilinha. A memória é a de um lote; cada gravação é esperada antes da próxima linha (contrapressão).
4. **Transação.** Com a capacidade `transactions` usável no destino, tudo roda numa transação: erro do banco, valor que não cabe, linha não inserida, falha no commit ou cancelamento desfazem tudo (`RowsInserted = 0`). Sem transação, a análise avisa e a falha para na primeira, com as linhas já gravadas contadas no relatório.
5. **Valores.** `TransferValues.Convert` mantém o tipo quando o destino o aceita (decimal com todos os dígitos, `DateTime`, `DateTimeOffset` com o deslocamento, bytes); o resto passa pelo texto invariante e por `EditValueParser` (nunca pela cultura). O valor que não converte aborta com `transfer.value_invalid` e o número da linha, sem repetir o valor. O Npgsql só grava `timestamptz` com deslocamento zero, então `AdoNetProvider.NormalizeParameter` (sobrescrito no PostgreSQL) converte o `DateTimeOffset` para o mesmo instante em UTC.
6. **Segurança.** O destino em modo somente leitura bloqueia e audita; o Security Engine avalia como escrita (em produção a análise avisa). A auditoria `data.transfer` guarda contagem, hash e resultado, nunca valores, nomes de coluna ou o texto de comando; nada vai ao histórico de SQL. A capacidade `data.transfer` é `Complete` nos seis relacionais e `Unsupported` no MongoDB e no Redis.
7. **Interface.** Página "Transferir": duas conexões abertas, tabelas de cada uma (`IListTablesUseCase` percorre a árvore de metadados até as tabelas, no máximo 3 níveis e 5.000 tabelas), análise, resumo, confirmação, progresso e cancelamento.

## Consequências

- Carga nativa (COPY, SqlBulkCopy) continua adiada até haver medição (ADR-MDA-022).
- Tipos sem conversão segura (por exemplo, binário para texto) viram erro explícito, não perda silenciosa.
