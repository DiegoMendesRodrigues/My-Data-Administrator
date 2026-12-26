# ADR-MDA-073 — Transferência em lote com criação das tabelas

| Campo | Valor |
|---|---|
| Status | **Aprovado** pelo responsável pelo produto em 25/12/2026. Implementado nas Sprints 71 e 72; o que não foi verificado está em [Fase-11-aceite.md](../plano/Fase-11-aceite.md). |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-044, RF-MDA-040, RF-MDA-033, RF-MDA-034, RF-MDA-043, RNF-MDA-007, RN-MDA-009, RN-MDA-010 |
| Substitui | A decisão 1 do [ADR-MDA-027](ADR-MDA-027-transferencia-de-tabelas.md) (só tabela de destino existente); o resto dele continua valendo. Não altera o [ADR-MDA-064](ADR-MDA-064-copia-de-banco.md) |

## Contexto

A página Transferir copia uma tabela por vez, para um destino que já existe. Comparar com um destino vazio cria as tabelas e copia tudo (`CopyDatabaseUseCase`, ADR-064), mas numa transação única e sem escolher tabelas, renomear ou trocar tipos. O pedido é um fluxo só: escolher as tabelas, criar e copiar.

O responsável pelo produto decidiu em 25/12/2026 que as tabelas já concluídas são mantidas se houver falha, e que **nenhuma tabela pode ficar sem índices ou chaves à espera de "Continuar"**. Também aprovou apagar as tabelas recém-criadas na unidade que falhou (MySQL, MariaDB, Oracle e Firebird) e recusou que uma FK ou um índice impossível de criar trave a tabela até ele resolver.

## Opções consideradas

1. **Unidades completas:** cada tabela, com dados, chaves, índices e FKs, termina inteira ou é desfeita — atende às duas decisões. Onde o DDL confirma sozinho, desfazer exige apagar o que foi criado.
2. **Criar e copiar tudo, com índices e FKs no fim do lote** — mais simples e rápido, mas uma falha deixa tabelas incompletas. Era a proposta anterior, recusada.
3. **Uma transação para o lote inteiro** — nada fica pela metade, mas uma falha perde as tabelas concluídas, e não existe no MySQL, MariaDB e Oracle.

## Decisão

Opção 1, num `BatchTransferUseCase` novo, com um **plano de soluções** que chega pronto à confirmação.

**Unidade.** É uma tabela, ou o conjunto de tabelas ligadas entre si por um ciclo de FKs. As unidades seguem a ordem das dependências: a tabela referenciada vem antes. Uma unidade só é "concluída" com os dados e com todas as chaves, índices, `CHECK` e FKs do plano confirmado.

**Falha.** A unidade que falhou é desfeita. As que dependem dela, direta ou indiretamente, não são transferidas e aparecem como "não iniciada: depende de X". As independentes continuam. Queda de conexão para o lote.

**Como cada banco desfaz**

| Bancos | Passos da unidade | Ao falhar |
|---|---|---|
| PostgreSQL, SQL Server | uma transação: criar, copiar, índices, FKs, `Commit` | o banco desfaz tudo |
| SQLite, DuckDB | igual, com a FK no `CREATE TABLE`, pois não aceitam incluí-la depois | o banco desfaz tudo |
| MySQL, MariaDB, Oracle, Firebird | estrutura completa primeiro (tabela, chaves, índices, FKs) e os dados por último, numa transação | os dados são desfeitos e a tabela criada é apagada (compensação) |

- O Firebird tem DDL transacional, mas não é seguro gravar numa tabela criada na mesma transação; por isso segue o terceiro grupo. Confirmar na PoC.
- **Ciclo e autorreferência.** No primeiro grupo, as FKs entram depois dos dados, na mesma transação. No SQLite, a conferência é adiada até o `Commit` (`PRAGMA defer_foreign_keys`). No terceiro grupo, só essas FKs entram depois dos dados. No DuckDB, a FK que fecha o ciclo fica sem equivalente e segue as regras abaixo.

**Compensação** (aprovada em 25/12/2026). Vale só para o terceiro grupo e só para a unidade que falhou.

- Apaga apenas tabelas cujo `CREATE TABLE`, sem `IF NOT EXISTS`, teve sucesso confirmado nesta execução. Tabela que já existia nunca é apagada; nela, só a transação dos dados é desfeita.
- Antes de apagar, confere que a estrutura é a criada e que não há linhas além das copiadas. Se houver diferença, não apaga e informa. O `DROP` nunca usa `CASCADE`.
- Se o próprio `DROP` falhar, a tabela aparece como "incompleta: verificar", com o motivo.

**Análise, antes de gravar**

- Por tabela: criar, usar a existente vazia ou ignorar, com nome editável. Se já houver uma com linhas, a proposta é criar com um nome livre. A estrutura de uma tabela existente não é alterada; diferenças de chaves e índices são mostradas.
- As notas bloqueantes de hoje (`SchemaScriptNote.Blocking`) deixam de parar o fluxo: cada uma vira uma proposta do plano de soluções. O `ddl.*` continua bloqueante nos outros usos, como Comparar.

## Plano de soluções

A análise resolve cada chave, FK, índice, `CHECK` e tipo, e a tela já abre com tudo preenchido. O usuário confirma uma vez e só mexe no que quiser. Cada item recebe um estado, nesta ordem de preferência:

1. **Igual.** Recriado como na origem.
2. **Adaptado.** Escrito de outra forma. Vem aplicado, e a tela diz se a garantia é a mesma, mais rígida ou mais fraca.
3. **Sem equivalente.** A tabela vai completa em dados, sem aquela regra. Aparece em laranja, entra na confirmação ("2 regras não serão recriadas") e no relatório, com a definição original.
4. **Coluna que não pode ser copiada.** A tabela vem desmarcada, com a solução "transferir sem a coluna" a um clique. As demais tabelas seguem.

Três regras não mudam: **nenhuma linha é alterada, descartada ou inventada para uma regra caber**; nenhuma regra some sem aparecer na confirmação; uma dúvida numa tabela nunca para as independentes.

| Situação | Solução pronta |
|---|---|
| FK para tabela fora da seleção | Se existe no destino com a chave referenciada, é usada. Se não existe, é incluída no lote, com as que ela referencia, e a tela diz por quê. Se o usuário a retirar, a FK passa a "sem equivalente" |
| Ação de FK não aceita (`ON UPDATE` no Oracle, `SET DEFAULT` no MySQL, vários caminhos de cascata no SQL Server) | Mesma FK com `NO ACTION`: a integridade fica, e a exclusão ou alteração em cascata passa a ser recusada |
| FK com linhas órfãs | PostgreSQL `NOT VALID`, SQL Server `WITH NOCHECK`, Oracle `ENABLE NOVALIDATE`: a FK vale para gravações novas e as órfãs ficam como na origem. Nos demais, "sem equivalente" |
| Nome longo ou repetido | Nome encurtado com sufixo derivado do original, mostrado na tela |
| Índice igual ao da PK ou da UK | Não é repetido: a chave já o cria |
| Índice único com vários nulos no SQL Server, ou com um só nulo no PostgreSQL 15 ou posterior | Índice filtrado `WHERE coluna IS NOT NULL` no SQL Server (não serve se uma FK aponta para ele: "sem equivalente"); `NULLS NOT DISTINCT` no PostgreSQL |
| Texto sem limite ou longo em chave ou índice (`text` do PostgreSQL no MySQL) | A análise mede o maior valor e propõe um `VARCHAR` que caiba nos dados e no limite do índice; a tela avisa que valores maiores serão recusados depois |
| Índice comum acima do limite de tamanho | Prefixo no MySQL e MariaDB; nos demais, "sem equivalente" (afeta desempenho, não integridade) |
| Índice único que repete valores pela colação do destino (`abc` e `ABC`) | Coluna criada com colação que diferencia maiúsculas e acentos |
| Índice único que na origem ignora maiúsculas e no destino não | Criado, com aviso de que a regra fica mais fraca: o destino passa a aceitar `abc` e `ABC` |
| `CHECK` de outro banco | Tradução só de comparações, `IN`, `BETWEEN`, `IS NULL`, `AND`, `OR` e literais, pelos tokens do SQL Engine. Qualquer função ou operador fora da lista vira "sem equivalente" |
| Tipo sem equivalente, com valor que chega completo como texto (JSON, UUID, intervalo) | Coluna de texto com o mesmo valor |
| Coluna espacial ou que só chega como `<tipo>` | Estado 4 |

Índice com expressão ou parcial, hoje só citado em `SchemaWarning`, é "sem equivalente" na v1. MySQL anterior ao 8.0.16 aceita `CHECK` e o ignora: conta como não recriado.

**Verificação prévia.** Antes da confirmação, consultas só de leitura na origem contam órfãs e duplicadas (também sem diferenciar maiúsculas) e medem os textos das chaves. Se a FK aponta para uma tabela já existente no destino, as órfãs só aparecem na execução.

**Falha só na execução** (valor único repetido, FK órfã, limite de tamanho):

1. A unidade é desfeita, como em qualquer falha. Onde houver ponto de salvamento, desfaz só o índice ou a FK, sem copiar de novo (PoC).
2. Uma consulta de leitura conta os casos e escolhe a próxima solução da tabela acima.
3. Se ela **mantém a regra** e estava no plano confirmado como "plano B", a unidade é refeita com ela, uma única vez, sem perguntar.
4. Se **perde a regra**, nada é refeito sozinho. A unidade fica "solução pronta", o lote segue com as independentes, e no fim um botão, "Aplicar soluções e continuar", abre uma nova análise e uma confirmação para todas de uma vez.

**O que não tem solução automática**

- **Regra que os dados descumprem.** PK ou índice único com repetição real, em qualquer colação ou após conversão de tipo: a única oferta é ir sem a unicidade, com índice comum quando couber. Corrigir as linhas é decisão do usuário.
- **Valor único maior que o limite do índice.** Um prefixo único recusaria valores diferentes, então não é usado.
- **`CHECK` com função, índice por expressão, restrição de exclusão do PostgreSQL:** exigem reescrita. O relatório traz o texto original, que pode ser aberto no editor, sem executar.
- **FK órfã** em MySQL, MariaDB, SQLite, DuckDB e Firebird: não há FK "só para novas linhas" que o banco registre como tal.
- **Ciclo entre tabelas que já existem no destino,** no terceiro grupo: sem mexer na estrutura delas, só se a FK aceitar nulo ou adiamento. Ficam desmarcadas.
- **Falta de permissão, espaço ou conexão:** o motivo é mostrado e "Continuar" refaz a unidade.

**Demais pontos**

- **Reaproveitamento.** O DDL vem de `BuildSchemaScript` (`CreateTableChange`, `CreateIndexChange`, `AddForeignKeyChange`); a cópia (`TransferSink`, identidade, datas zero) sai do `CopyDatabaseUseCase` para uma classe comum.
- **Mesma conexão, outro banco.** Compara conexão **e** banco (ADR-072). A mesma tabela nos dois lados é recusada.
- **"Continuar"** passa a tratar só unidades desfeitas ou não iniciadas, após nova análise e confirmação. Não há tabela para "completar": as regras "sem equivalente" foram excluídas na confirmação, não ficaram pendentes.
- **Fotografia.** Com `SnapshotIsolationLevel`, a origem é lida numa só transação; nos demais, a tela avisa.
- **Conectores.** Relacionais com `schema.read` e `data.transfer`. No Db2, só tabelas existentes. NoSQL fora.

## O que não dá para garantir

- **Terceiro grupo, conexão perdida:** a compensação tenta reconectar uma vez. Se não conseguir, a tabela criada fica no destino, em geral completa e **vazia**, porque o servidor desfaz os dados não confirmados. Num ciclo, pode faltar uma FK.
- **Processo encerrado ou máquina desligada:** não há quem compense. Antes de cada unidade, o aplicativo grava no banco local o que vai criar (`transfer_units`: conexão, tabelas e estado, sem valores). Na próxima abertura avisa quais tabelas verificar; não apaga nada sozinho.
- **Resposta perdida no `CREATE TABLE` ou no `Commit`:** o resultado é desconhecido. Nada é repetido nem apagado; a unidade fica "a verificar", com uma conferência só de leitura.
- Outra pessoa pode mexer na tabela nova entre a conferência e o `DROP`. A janela é curta, mas existe.
- Tabelas MySQL ou MariaDB já existentes, em motor sem transações, não têm como desfazer os dados: a proposta é criar outra em InnoDB, com nome livre.

## Interface e reaproveitamento

Valem as [regras de interface e código](../plano/Fase-11-ferramentas-de-dados.md#regras-de-interface-e-código) da Fase 11. Aqui:

- **Menu.** Já existe: Ferramentas > Transferir (`MenuTransferPage`, `pageTransfer`, ícone `Forward`). Novos: "Transferir tabelas..." no menu da pasta Tabelas e no da tabela, que abrem a página com a origem preenchida, com o mesmo ícone.
- **Tela.** A própria `TransferView`, com um seletor "Uma tabela" e "Várias tabelas". As propostas ficam numa grade por tabela, com ícone e texto do estado.
- **Progresso.** Análise: tabelas analisadas de N. Cópia: linhas de M, com o nome da tabela e a posição no lote; se a contagem falhar, indeterminada. Criação de índices e FKs: indeterminada. Cancelar vale em todas as etapas e desfaz só a unidade atual.
- **Defeitos a corrigir aqui.** A página atual mostra barra indeterminada mesmo recebendo o total, e a análise roda com `CancellationToken.None`, então Cancelar não funciona nela.
- **Resultado.** Resumo por estado na `StatusLine` e na `MessageWindow`; a lista por unidade fica na página, com "Salvar relatório" (TXT, CSV, XLSX) pelo `IExportWriterFactory`.
- **Reaproveitar.** `PreviewCopy`, `TransferSink`, `ISchemaPlanner`, `BuildSchemaScript` e `CreateMissing` do `CopyDatabaseUseCase`. "Colar tabela" (ADR-062) copia no mesmo banco e continua à parte. O classificador de erro de restrição (único, FK, tamanho) não existe e entra em `AdoNetProvider`, por dialeto.
- **Este ADR cria os componentes comuns C1 a C4 do plano**, na Sprint 71.

## Segurança

- Confirmação sempre. O token é ligado ao SHA-256 do script, das tabelas, dos mapeamentos, das contagens, das soluções e planos B **e dos `DROP` de compensação**. O caso de uso regenera o script e nunca o recebe pronto.
- No terceiro grupo o Security Engine avalia o pedido como `Destructive`, em qualquer ambiente, e a confirmação lista: "se houver falha, estas tabelas, criadas agora, serão apagadas".
- A tradução de `CHECK` monta o texto a partir de tokens aceitos, nunca copia o trecho da origem, e cada passo precisa ser uma só instrução (regra do ADR-026). Nomes passam pela citação do dialeto.
- Valores repetidos ou órfãos não são mostrados nem gravados: só contagem, tabela e colunas.
- Destino somente leitura bloqueia e é auditado. Auditoria `data.transfer` por unidade e `data.transfer.undo` por compensação, sem valores. O DDL entra em `migration_runs` com hash e contagem.
- `BatchTransferUseCase` e `CopyDatabaseUseCase` entram em `ConfirmationRuleTests` (o segundo falta hoje).

## Consequências

- Copiar com os índices já criados é mais lento no terceiro grupo; em troca, uma queda não deixa tabela com dados e sem chaves.
- Uma transação por unidade pode ser longa e encher o log do servidor; ciclos grandes pesam mais.
- Uma falha numa tabela muito referenciada impede boa parte do lote.
- A análise faz consultas a mais na origem, que podem pesar em tabelas grandes; elas têm tempo limite e, se não terminarem, a tela diz "não verificado".
- `VARCHAR` medido pelos dados atuais e colação diferente mudam a estrutura em relação à origem; ficam marcados como adaptados.
- Tabela nova no banco local, com migration.
- Comparar (tudo ou nada) e Transferir (por unidade) passam a ser dois caminhos; a tela explica a diferença.

## Fora do escopo

Views, rotinas, gatilhos, usuários, paralelismo, carga nativa, substituir dados, alterar tabela existente e NoSQL.

## Validação

- **Antes do código:** executar o ADR-064 contra MariaDB e PostgreSQL reais, o que ainda não foi feito.
- **PoC:** cada solução da tabela nas versões usadas no CI, com os limites de índice de cada banco; ponto de salvamento após índice recusado; criar, copiar e indexar na mesma transação no DuckDB; Firebird; `defer_foreign_keys`; leitura longa da origem sob `REPEATABLE READ`.
- **Testes de falha** em cada passo da unidade (criar, copiar, índice, FK, `Commit`), com queda de conexão e fim do processo.
- **Pronto quando** 20 tabelas com FKs, ciclo e identidade passam entre PostgreSQL, SQL Server e MySQL no CI; e, com falha injetada em qualquer passo sem perda de conexão, o destino só tem unidades completas e nenhuma tabela preexistente mudou.
- **Soluções:** um teste por linha da tabela, mais órfã, duplicada e chave longa que só aparecem na execução. Em todos, as linhas do destino são iguais às da origem, e toda regra ausente está na confirmação e no relatório.
