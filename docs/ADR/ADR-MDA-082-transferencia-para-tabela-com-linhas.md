# ADR-MDA-082 — Transferência para uma tabela que já tem linhas

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026), depois do teste do responsável pelo produto. Implementado. |
| Data | 2026-12-26 |
| Requisitos | RF-MDA-033, RF-MDA-034, RF-MDA-044, CA-MDA-007, RNF-MDA-015 |
| Substitui | — (complementa o [ADR-MDA-027](ADR-MDA-027-transferencia-de-tabelas.md), modo "Uma tabela") |

## Contexto

A transferência de uma tabela só acrescentava linhas. Com chaves repetidas no destino, o banco recusava o lote e o usuário via apenas a mensagem do driver ("Duplicate entry").

## Opções consideradas

1. **`ON CONFLICT`, `INSERT IGNORE`, `MERGE`** — um SQL por dialeto; o `INSERT IGNORE` do MySQL também engole erros de conversão e de chave estrangeira.
2. **Ler as chaves do destino e filtrar no aplicativo** — nenhum SQL novo por dialeto; reusa o normalizador do [ADR-MDA-076](ADR-MDA-076-comparacao-e-sincronizacao-de-dados.md).

## Decisão

Opção 2.

- A análise conta as linhas do destino. Com o destino vazio nada muda.
- Com linhas, o usuário escolhe: **ignorar as chaves que já existem** (padrão); **esvaziar antes**; ou, só quando não há chave verificável, **copiar todas**. Cancelar continua disponível.
- **Chave:** a chave de linha do destino (ADR-MDA-021), com todas as colunas copiadas e comparáveis. Outras restrições únicas não filtram; se recusarem, a cópia é desfeita.
- As chaves são guardadas como hash de 128 bits, até 5 milhões de linhas no destino. Sem as linhas do destino em memória.
- **Esvaziar** é `DELETE FROM` dentro da transação da cópia (não `TRUNCATE`, que no MySQL confirma sozinho). Exige transação, leitura do esquema e que nenhuma outra tabela aponte para o destino. É confirmado como destrutivo; o token inclui a escolha e o número de linhas a apagar.
- Auditoria: `data.transfer` ou `data.transfer.replace`, só com contagens.
- "Várias tabelas" (ADR-MDA-073) e a cópia de banco não mudam.

## Consequências

- Com collation que não diferencia maiúsculas, "Abc" e "abc" são a mesma chave para o banco e não para o hash: o banco recusa e tudo é desfeito.
- Tabela MySQL sem transação (MyISAM) não desfaz o `DELETE`; o aplicativo não detecta o tipo da tabela e avisa no resumo.
- Uma escrita concorrente entre a leitura das chaves e a cópia cai na recusa do banco.
- O limite "máximo de linhas" continua contando as linhas lidas da origem.
