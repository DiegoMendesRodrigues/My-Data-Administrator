# ADR-MDA-083 — Busca em dados sem diferenciar maiúsculas de minúsculas

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026), depois do teste do responsável pelo produto. Implementado. |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-016 |
| Substitui | Em parte, o ADR-MDA-074: a regra "maiúsculas e acentos seguem o banco" passa a valer só para os acentos. |

## Contexto

No PostgreSQL, `LIKE` diferencia maiúsculas: "barros" não achava "Barros". Além disso, a aba Objetos, que só procura nomes, respondia "Nada encontrado" para um texto que estava nos registros, sem dizer onde procurá-lo.

## Opções consideradas

1. **`LOWER` nos dois lados do `LIKE`**, em todos os dialetos: a mesma regra em todo banco. Não muda o uso de índice, que um `LIKE '%...%'` já não usa.
2. **`ILIKE` no PostgreSQL** e o padrão nos demais: continua dependendo da colação em SQL Server, Oracle e outros.
3. **Opção na tela** para diferenciar maiúsculas: mais um controle, sem pedido para isso.

## Decisão

Opção 1. O termo continua em parâmetro, com os curingas escapados.

- SQL Server converte o texto para `nvarchar(max)` antes do `LOWER`, que recusa o tipo `text`.
- Firebird e Db2 dão tipo ao parâmetro dentro do `LOWER`.
- Cada achado leva o texto como a linha o escreve, e é ele que vai para o filtro ao abrir a tabela, pois o filtro da grade continua seguindo o banco. Linhas com o termo escrito de outra forma não aparecem nesse filtro, mas estão na lista de achados.
- A aba Objetos diz que procura só nomes e oferece "Procurar nos dados", que abre a aba Dados e lista as tabelas. A busca continua sendo iniciada pelo usuário.
- MongoDB já ignorava maiúsculas.

## Consequências

- No SQLite, `LOWER` só converte letras sem acento: "água" não acha "Água" (o `LIKE` anterior também não).
- A comparação custa um `LOWER` por linha e coluna pesquisada.
- Acentos continuam seguindo o banco.

## Validação

Testes do comando por dialeto e da busca em SQLite, DuckDB e SQL Server LocalDB. Firebird e Db2 não foram conferidos com servidor.
