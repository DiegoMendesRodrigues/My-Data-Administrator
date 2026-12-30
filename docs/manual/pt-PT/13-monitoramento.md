# Monitorização: sessões, consultas e alertas {#monitoramento}

Estas páginas funcionam com PostgreSQL, SQL Server, MySQL e MariaDB (e serviços baseados neles, com limitações de permissão). Os dados vêm do próprio servidor.

## Sessões e bloqueios {#sessoes}
<!-- covers: sessions -->

**Base de Dados** › **Sessões** ({key:sessions}) mostra quem está ligado ao servidor e quem bloqueia quem.

- Clique em **Atualizar**, ou marque **Atualizar a cada 5 s**.
- A tabela **Sessões abertas** mostra o utilizador, a base de dados, a origem, o estado, a duração, a espera e o comando.
- **Esperas por bloqueio** mostra a árvore de bloqueios (**Mostrar como lista** muda a vista).
- **Terminar sessão** pede confirmação (**Terminar mesmo assim** ou **Manter**) e fica na auditoria. A sessão da própria aplicação aparece assinalada e não pode ser terminada.

Se o utilizador não puder ler os bloqueios, a lista de sessões mantém-se e o ecrã explica o motivo.

## Métricas {#metricas}
<!-- covers: pageMetrics -->

**Ferramentas** › **Monitorização** mostra gráficos de ligações abertas, sessões ativas, transações por segundo, taxa de acerto da cache e tamanho das bases de dados. Escolha a ligação e o **Período** (de 15 minutos a 7 dias). Passe o rato para ver o valor de um momento.

A recolha ocorre a cada 30 segundos enquanto a ligação está aberta (ou utilize **Recolher agora**). Os dados ficam apenas neste computador, durante 7 dias.

## Consultas, planos e índices {#consultas}
<!-- covers: pageQueries -->

**Ferramentas** › **Consultas** ajuda a descobrir o que torna a base de dados lenta.

![A página de consultas e planos](shot:queries-plan)

- **Mais pesadas**: clique em **Carregar**. Os números são acumulados pelo servidor. No PostgreSQL é necessária a extensão `pg_stat_statements`; no MySQL e MariaDB, o `performance_schema`.
- **Plano**: escreva uma instrução e clique em **Mostrar plano**. A instrução não é executada.
- **Índices**: indicações de índices que podem estar em falta ou a mais.

## Explicar o plano no editor {#explicar-plano}
<!-- covers: explainPlan -->

No editor, **Explicar plano** ({key:explainPlan}), disponível no menu **Editor SQL**, na barra lateral do editor e no menu de contexto, abre o separador **Plano** com as etapas em árvore, a etapa mais dispendiosa e o **Texto original**. Funciona no PostgreSQL, SQL Server, MySQL, MariaDB, SQLite e DuckDB.

```sql
SELECT * FROM encomendas WHERE cliente_id = 1;
```

No separador do plano:

- **Gráfico**: mostra as etapas em caixas.
- **Copiar plano original**.
- **Guardar para comparar** e **Comparar com o guardado**: compare antes e depois de criar um índice.
- **Executar e medir** (leituras, exceto no SQLite): pergunta antes, executa de facto e anula a transação. Os efeitos fora dela não são anulados, e em produção o aviso é reforçado.

## Alertas {#alertas}
<!-- covers: pageAlerts -->

**Ferramentas** › **Alertas** avisa quando uma medida ultrapassa o limite.

1. Escolha a ligação, a **Métrica**, a **Condição** (**maior que** ou **menor que**), o **Limite** e a **Janela (minutos)**.
2. Clique em **Criar regra**.

Cada regra pode ser ativada, desativada, silenciada com **Silenciar 1 h** ou eliminada. Os alertas disparados aparecem na barra de estado, onde os pode dispensar. O **Histórico** mostra quando dispararam e quando voltaram ao normal. A avaliação só decorre com a aplicação aberta e a ligação ativa; nada é enviado por e-mail.
