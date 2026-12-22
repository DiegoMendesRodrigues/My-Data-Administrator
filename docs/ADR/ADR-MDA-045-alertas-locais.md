# ADR-MDA-045 — Alertas locais

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 47, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.8, RF-MDA-053, ADR-MDA-043 |

## Decisão

1. **Regra**: conexão, métrica (conexões, sessões ativas, transações/s, acerto de cache, tamanho), comparador (`gt`/`lt`), limite finito e janela (0 a 24 h). No máximo 50 regras por conexão. Tabelas `alert_rules` e `alert_events` (migration `AddAlerts`), apagadas junto com a conexão.
2. **Avaliação**: ao fim de cada coleta bem-sucedida (ADR-043, a cada 30 s por conexão com sessão aberta), sobre o histórico local já gravado. A regra **dispara** quando todos os pontos da janela quebram o limite, os pontos cobrem a janela e o último é recente (até 2 intervalos); **resolve** quando isso deixa de valer. Um pico isolado não dispara regra com janela. Sem pontos, nada muda. Só há avaliação com a conexão aberta e o aplicativo em execução.
3. **Estado**: ligada/desligada, disparada, silenciada até uma hora (silêncio impede novo disparo, não resolve). Desligar uma regra disparada a resolve. Cada mudança de estado grava um evento (valor numérico e hora, **sem texto de SQL nem nomes de objetos**), com retenção de 30 dias e 2.000 eventos.
4. **Aviso**: contador em memória (`AlertSignal`) lido pela barra de status (sem consultar o banco a cada 300 ms); o aviso leva à página "Alertas", que lista regras (ligar/desligar, silenciar, excluir) e o histórico.
5. **Sem e-mail nem webhook** nesta fase: nada sai do computador e não há segredo novo a guardar. Notificação do sistema operacional fica para depois.

## Consequências

- Alerta não substitui monitoramento de servidor: não dispara com o aplicativo fechado.
- A página cria regras só para conexões com sessão aberta (a avaliação também só roda nelas).
