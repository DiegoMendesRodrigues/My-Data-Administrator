# SQLite (`sqlite`)

Conector de referência da Fase 1 e banco embutido. Decisão do driver: [ADR-MDA-009](../ADR/ADR-MDA-009-driver-sqlite.md).

| Item | Comportamento |
|---|---|
| Driver | Microsoft.Data.Sqlite, na mesma versão do EF Core do banco local (uma só cópia nativa do SQLite no processo) |
| Endereço | Caminho de um arquivo existente. O conector **nunca cria arquivo**: um caminho errado dá `sqlite.file_not_found` |
| Autenticação | `None` |
| Somente leitura | Abre com `Mode=ReadOnly`; o motor recusa escrita |
| Cancelamento | Progress handler do SQLite, que interrompe o comando |
| Explorador | `main` (e bancos anexados) → tabelas, views → colunas, índices, triggers |
| DDL | Texto original do `sqlite_schema` |

## Limitações

- Bloqueios de arquivo seguem o SQLite: outro processo com transação de escrita aberta pode causar `SQLITE_BUSY`, reportado como erro.
- Tipos seguem a afinidade do SQLite; a grade mostra o tipo declarado da coluna.

## Administração (Sprint 21, ADR-MDA-020)

Criar, renomear, excluir tabela e criar/excluir índice geram DDL do dialeto. **Esvaziar** é `DELETE FROM` (Parcial): gatilhos disparam e contadores AUTOINCREMENT não reiniciam.

## Backup (Fase 7, ADR-MDA-046)

`VACUUM INTO 'arquivo'` gera uma cópia consistente e compactada; o destino não pode existir. Restaurar é a cópia de volta e é de risco alto (prévia, confirmação, auditoria). Sem monitoramento: o SQLite não tem sessões nem visões de desempenho.

## Vacuum

Vacuum do banco de dados: `VACUUM` (não há vacuum de uma tabela só). Passa pela mesma prévia, confirmação e auditoria das outras ações de administração.

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

A busca em definições cobre views e gatilhos. Mapa: GeoPackage em coluna declarada com tipo espacial; SpatiaLite não é lido.
