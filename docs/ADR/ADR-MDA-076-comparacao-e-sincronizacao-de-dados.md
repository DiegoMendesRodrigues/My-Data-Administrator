# ADR-MDA-076 — Comparação e sincronização de dados

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado nas Sprints 78 e 79 (25/12/2026); o que foi conferido está em "Resultado da implementação". |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-045, RF-MDA-014, RF-MDA-044, RN-MDA-009, RNF-MDA-007 |
| Substitui | — (complementa o [ADR-MDA-026](ADR-MDA-026-ddl-comparacao-e-sincronizacao.md) e o [ADR-MDA-027](ADR-MDA-027-transferencia-de-tabelas.md)) |

## Contexto

A página Comparar só vê estrutura. É preciso comparar as linhas de duas tabelas, inclusive de bancos diferentes, e levar as diferenças ao destino. Cada servidor ordena texto e GUID de um jeito, os tipos equivalentes não são iguais (fuso, escala, `CHAR`, texto vazio no Oracle) e as tabelas podem ter milhões de linhas.

O responsável decidiu em 25/12/2026 permitir exclusões, desmarcadas por padrão.

## Opções consideradas

1. **Hash por linha, em passagens** — não depende da ordem do servidor e a memória é previsível; lê as tabelas inteiras e relê a origem para recuperar chaves.
2. **Intercalar duas leituras ordenadas pela chave** — memória mínima, mas colações diferentes produzem falsas diferenças.
3. **Hash calculado no servidor** — pouco tráfego, mas cada banco formata os valores de um jeito; só serviria no mesmo dialeto.
4. **Carregar tudo na memória** — simples e inviável em volume.

## Decisão

Opção 1.

- **Uso.** Aba "Dados" na página Comparar. O usuário escolhe tabelas, colunas e chave. Sem chave primária ou única não nula (`IsRowKey`) nos dois lados, não compara.
- **Passagens.** (1) Lê a origem e guarda, por linha, o hash da chave e o dos valores (SHA-256 cortado em 128 bits). (2) Lê o destino e classifica em iguais, diferentes e só no destino. (3) Se restarem hashes sem par, relê a origem para recuperar as chaves. A leitura é uma após a outra, então uma sessão basta para duas tabelas do mesmo banco.
- **Memória.** São 32 bytes por linha antes da estrutura: 160 MB com 5 milhões de linhas, o limite inicial.
- **Normalizador único** antes do hash: decimal sem zeros finais, booleano, data em UTC com a precisão comum, `CHAR` sem espaços finais, texto vazio igual a nulo no Oracle. Opções do usuário: ignorar colunas, precisão de data, espaços finais e vazio igual a nulo.
- **Tolerância numérica.** Não funciona com hash. Na v1 é arredondamento a N casas; dois valores próximos em lados opostos do corte aparecem como diferentes, e a tela explica.
- **Sem equivalência segura** é "não comparável", nunca "igual". Vale para espaciais e para valores que chegam como `<tipo>`.
- **Exibição.** Até 10.000 diferenças, com as células buscadas por chave conforme a página. As contagens são sempre totais.
- **Sincronizar.** Um só sentido, com inserir, alterar e excluir (desmarcado). `SyncTableDataUseCase` usa `IDataEditProvider` e não o `ApplyDataChangesUseCase`, limitado a 1.000 alterações. Limite inicial de 100.000 alterações; acima, recusa e indica a transferência.
- **Projetos.** `IRowComparer` em `Engines/Migration`, `CompareTableDataUseCase` e `SyncTableDataUseCase` em `Application`.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Ferramentas > Comparar já existe (`pageCompare`, ícone `Sync`). Novo "Comparar dados com..." no menu da tabela, com o mesmo ícone, que abre a página na aba Dados.
- **Tela.** Aba nova na `CompareView`, com os mesmos seletores de origem e destino (`CompareSource`) e a reabertura de sessões já existente.
- **Progresso.** Determinada, com a etapa: lendo a origem, lendo o destino, relendo chaves; linhas lidas de M. Na sincronização, alterações aplicadas de N. Cancelar a comparação descarta o resultado; cancelar a sincronização desfaz tudo.
- **Resultado.** Quatro contagens com ícone e texto, não só cor. Sincronização concluída, conflito e `transaction.commit_unknown` têm mensagens distintas; a última nunca diz "desfeito".
- **Reaproveitar.** `ResolveMapping`, `TransferValues`, `BuildReadAllCommand`, `IDataEditProvider` e o relatório do C4. A `CompareView` troca as suas barras e molduras de confirmação pelos C1 e C2 nesta sprint.

## Segurança

- Comparar é leitura e passa pelo classificador.
- Sincronizar sempre confirma, com o número de linhas por operação; com exclusão, o risco é `Destructive`. Somente leitura bloqueia e é auditado.
- O token é ligado ao SHA-256 das tabelas, do mapeamento, das opções, das operações e do conjunto de chaves e hashes.
- Tudo numa transação, na ordem excluir, alterar, inserir. Antes de alterar ou excluir, a linha é relida e o hash conferido; se mudou, tudo é desfeito com a mensagem de conflito. Cada comando afeta exatamente 1 linha. O `Commit` usa `SessionTransactions.CommitAsync`.
- Destino sem a capacidade `transactions` pode ser comparado, mas não sincronizado.
- Auditoria `data.sync` só com contagens e hash. Valores e chaves nunca vão para log, histórico ou IA.

## Consequências

- Sem fotografia (fora de PostgreSQL, MySQL e MariaDB), dados alterados durante a leitura podem aparecer como diferença; a tela avisa.
- Comparação de chaves é exata. Num destino que ignora maiúsculas, `abc` e `ABC` aparecem como duas linhas, e a inserção seria recusada pelo banco, desfazendo tudo.
- Excluir pode disparar `ON DELETE CASCADE` e gatilhos; a confirmação cita as FKs que apontam para a tabela.

## Fora do escopo

Sincronização nos dois sentidos, várias tabelas de uma vez, NoSQL, exportar o script e agendamento.

## Validação

- **PoC:** memória e tempo com 1 e 5 milhões de linhas; normalização entre os 6 relacionais prioritários.
- **Pronto quando** tipos equivalentes não geram falsa diferença, chave de texto com colações distintas funciona, alteração concorrente é detectada e, após sincronizar com as três operações, a nova comparação dá zero.

## Resultado da implementação

- Por padrão a chave é a chave de linha do destino (primária ou única não nula), que precisa corresponder à da origem pelo mapeamento. A tela deixa escolher outra entre as restrições primárias e únicas com colunas `NOT NULL` declaradas no destino e únicas também na origem (lidas pelo `ISchemaReader`); índice único sem restrição fica de fora, pois um índice parcial não se distingue. Chave não oferecida é recusada (`compare.key_invalid`), e a chave escolhida entra no token de confirmação.
- Numa transação de sincronização, um `NULL` é escrito como `NULL` literal no SQL Server, que recusa um parâmetro sem tipo em coluna binária; isso vale também para a edição na grade e a transferência.
- Conferido entre SQLite e SQLite, DuckDB e SQL Server LocalDB. PostgreSQL, MySQL e MariaDB têm teste que só roda no CI. Aceite manual de acessibilidade não feito.
- Medições: ver abaixo.

PoC (25/12/2026, Windows 11, uma máquina, build Release, linhas estreitas de 5 colunas com chave inteira, 1% alteradas, 0,1% só em cada lado; memória amostrada a cada 50 ms, acréscimo sobre o início):

| Cenário | Comparar | Heap gerenciado | Sincronizar (alterações) |
|---|---|---|---|
| 1 milhão, SQLite → SQLite | 7,8 s | +77 MB | 2,1 s (12.000) |
| 1 milhão, SQLite → SQL Server LocalDB | 9,4 s | +78 MB | 2,5 s (12.000) |
| 5 milhões, SQLite → SQLite | 52,2 s | +333 MB | 6,1 s (60.000) |

Não medidos: tabelas largas, servidores em rede e PostgreSQL, MySQL e MariaDB.
