# Monitoramento: sessões, consultas e alertas {#monitoramento}

Essas páginas funcionam com PostgreSQL, SQL Server, MySQL e MariaDB (e serviços baseados neles, com limitações de permissão). Os dados vêm do próprio servidor.

## Sessões e bloqueios {#sessoes}
<!-- covers: sessions -->

**Banco de Dados** › **Sessões** ({key:sessions}) mostra quem está conectado ao servidor e quem bloqueia quem.

- Clique em **Atualizar**, ou marque **Atualizar a cada 5 s**.
- A tabela **Sessões abertas** mostra usuário, banco, origem, estado, duração, espera e comando.
- **Esperas por bloqueio** mostra a árvore de bloqueios (**Mostrar como lista** muda a visão).
- **Encerrar sessão** pede confirmação (**Encerrar mesmo assim** ou **Manter**) e fica na auditoria. A sessão do próprio aplicativo aparece marcada e não pode ser encerrada.

Se o usuário não puder ler os bloqueios, a lista de sessões continua e a tela explica o motivo.

## Métricas {#metricas}
<!-- covers: pageMetrics -->

**Ferramentas** › **Monitoramento** mostra gráficos de conexões abertas, sessões ativas, transações por segundo, acerto de cache e tamanho dos bancos. Escolha a conexão e o **Período** (de 15 minutos a 7 dias). Passe o mouse para ver o valor de um horário.

A coleta ocorre a cada 30 segundos enquanto a conexão está aberta (ou use **Coletar agora**). Os dados ficam só neste computador, por 7 dias.

## Consultas, planos e índices {#consultas}
<!-- covers: pageQueries -->

**Ferramentas** › **Consultas** ajuda a descobrir o que deixa o banco lento.

![A página de consultas e planos](shot:queries-plan)

- **Mais custosas**: clique em **Carregar**. Os números são acumulados pelo servidor. No PostgreSQL é preciso a extensão `pg_stat_statements`; no MySQL e MariaDB, o `performance_schema`.
- **Plano**: escreva uma instrução e clique em **Mostrar plano**. A instrução não é executada.
- **Índices**: apontamentos de índices que podem faltar ou sobrar.

## Explicar o plano no editor {#explicar-plano}
<!-- covers: explainPlan -->

No editor, **Explicar plano** ({key:explainPlan}), disponível no menu **Editor SQL**, na barra lateral do editor e no menu de contexto, abre a aba **Plano** com as etapas em árvore, a etapa mais cara e o **Texto original**. Funciona em PostgreSQL, SQL Server, MySQL, MariaDB, SQLite e DuckDB.

```sql
SELECT * FROM pedidos WHERE cliente_id = 1;
```

Na aba do plano:

- **Gráfico**: mostra as etapas em caixas.
- **Copiar plano original**.
- **Guardar para comparar** e **Comparar com o guardado**: compare antes e depois de criar um índice.
- **Executar e medir** (leituras, exceto no SQLite): pergunta antes, executa de verdade e desfaz a transação. Efeitos fora dela não são desfeitos, e em produção o aviso é forte.

## Alertas {#alertas}
<!-- covers: pageAlerts -->

**Ferramentas** › **Alertas** avisa quando uma medida passa do limite.

1. Escolha a conexão, a **Métrica**, a **Condição** (**maior que** ou **menor que**), o **Limite** e a **Janela (minutos)**.
2. Clique em **Criar regra**.

Cada regra pode ser ligada, desligada, **Silenciar 1 h** ou excluída. Alertas disparados aparecem na barra de status, onde você pode dispensá-los. O **Histórico** mostra quando dispararam e voltaram ao normal. A avaliação só roda com o aplicativo aberto e a conexão ativa; nada é enviado por e-mail.
