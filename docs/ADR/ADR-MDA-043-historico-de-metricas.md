# ADR-MDA-043 — Histórico local de métricas

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 45, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.8, RF-MDA-051, ADR-MDA-042 |

## Contexto

O DBA quer ver como o servidor se comporta ao longo do tempo (conexões, transações, cache, tamanho), sem instalar agente nem serviço. O aplicativo só vê o servidor enquanto há sessão aberta.

## Decisão

1. **Coleta**: `IMonitoringProvider.BuildMetricsCommand()` devolve linhas `metric`/`value`/`granularity` (conexões, sessões ativas, `transactions_total` acumulado, acerto de cache, tamanho dos bancos). Um laço em segundo plano (`MetricsCollectionLoop`, iniciado pelo Desktop) lê **a cada 30 s cada conexão com sessão aberta** cujo conector tenha a porta (uma vez por conexão, mesmo com várias sessões: as amostras são da conexão); falha ou tempo (20 s) de uma sessão é só registrado e não para as outras. A leitura usa a sessão do usuário, uma operação por vez; se ela está ocupada, a amostra daquele instante se perde.
2. **Armazenamento**: tabela `metric_samples` (migration `AddMetricSamples`): conexão, nome, valor, granularidade e hora UTC. **Sem texto de SQL, sem nomes de objeto**; removida junto com a conexão (`CASCADE`). Retenção de **7 dias e 250.000 amostras** (poda pelo laço, ao iniciar o aplicativo e a cada ~1 h). Não há agregação além do que o gráfico faz (decimação a 20.000 pontos); agregar por hora fica para quando a medição mostrar necessidade.
3. **Taxas**: contadores acumulados são guardados como lidos e mostrados como **taxa entre duas amostras** (`transactions_per_second`, granularidade `sampled`); passo negativo (reinício do servidor) é descartado. O acerto de cache é mostrado como "acumulado desde o início do servidor". Nada é apresentado como média quando é instantâneo, nem o contrário (ADR-042).
4. **Interface**: página "Monitoramento" com um gráfico de linha por métrica (desenho próprio, sem pacote), valor atual, variação na janela (15 min a 7 dias) e a granularidade; atualiza a cada 30 s enquanto está na tela. Sem sessão, sem a porta ou sem amostras, **a página diz o motivo**.
5. **Fora desta sprint**: alertas (Sprint 47), top consultas e planos (46), métricas por banco individual, métricas de SO/disco.

## Consequências

- Só há série enquanto o aplicativo está aberto com a conexão aberta; lacunas aparecem como linha reta entre pontos.
- O SQL Server LocalDB não expõe contadores de desempenho: transações e cache só aparecem em servidores completos (não verificado aqui). PostgreSQL e MySQL são exercitados nos testes de integração do CI; MariaDB (`information_schema.GLOBAL_STATUS`) não tem teste.
- Cresce o banco local (~100 mil linhas por conexão em 7 dias); a poda limita.
