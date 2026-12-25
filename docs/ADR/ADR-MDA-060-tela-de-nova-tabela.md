# ADR-MDA-060: tela de nova tabela

- **Status:** Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: o DDL só foi executado contra SQLite.
- **Data:** 23/12/2026
- **Requisitos:** RF-MDA-012 a 015
- **Estende:** ADR-MDA-020 (ações administrativas) e ADR-MDA-026 (DDL e execução de scripts)

## Decisão

1. A tela desenha uma tabela nova (`DesignTableChange`); o DDL é gerado pelo `RelationalSchemaDdl`, no dialeto da conexão.
2. Salvar segue as regras da sincronização: o pedido não leva o script, a confirmação é sempre pedida e ligada ao SHA-256 do
   script, somente leitura bloqueia e audita (`admin.table.create`, sem texto).
3. Tipo, valor padrão e `CHECK` são texto do usuário: o tipo passa por uma expressão regular e as expressões não podem ter `;`,
   comentário, barra invertida, nem parênteses ou aspas sem fechar. O literal com `;` também é recusado.
4. O que o banco não oferece fica desabilitado (`TableDesignerProfile`). Descrições: PostgreSQL, DuckDB, Oracle, MySQL e MariaDB.
5. Triggers: a tela só abre um modelo no editor SQL.

## Fora desta entrega

Alterar tabela existente; descrições no SQL Server; guardar os itens virtuais (eles só terão uso junto da edição de tabela);
Db2 e bancos não relacionais. O DDL só foi executado contra SQLite.
