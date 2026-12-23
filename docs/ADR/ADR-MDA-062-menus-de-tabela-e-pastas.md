# ADR-MDA-062: Menus da tabela e das pastas do explorador

- Status: Proposto
- Data: 23/12/2026
- Altera em parte: ADR-MDA-060 (item "alterar tabela existente" fora da entrega)
- Requisitos: RF-MDA-012 a RF-MDA-015, CA-MDA-007

## Contexto

O responsável pelo produto pediu, no menu de uma tabela, gerar SQL, copiar, colar, renomear e excluir; e, no menu das pastas
Colunas, Chaves, Índices, Chaves estrangeiras, Triggers e Views, criar, ver, filtrar e abrir os dados.

## Decisão

1. **Gerar SQL** escreve o comando numa aba nova do editor, sem executar. O texto vem do conector
   (`IAdminActionProvider.BuildStatementTemplate`), com marcadores no lugar dos valores. O DDL é o do próprio banco.
2. **MERGE** usa o comando de cada banco (`MERGE`, `ON CONFLICT` ou `ON DUPLICATE KEY UPDATE`) e exige chave primária.
3. **Acrescentar** coluna, chave, chave estrangeira, índice ou `CHECK` usa a tela de nova tabela em modo de acréscimo
   (`AddToTableChange`): só adições, com as mesmas validações, prévia, token e confirmação. Alterar ou remover partes continua fora.
   Auditoria `admin.table.alter`, sem texto.
4. **Copiar e colar** duplica a tabela na mesma sessão (`CopyTableChange`): `CREATE TABLE`, índices e, se pedido,
   `INSERT ... SELECT`. Chaves estrangeiras não são copiadas. A cópia não usa a área de transferência do sistema.
5. **Renomear e excluir** reutilizam as ações do ADR-MDA-020.
6. As teclas F2, Delete, Ctrl+C e Ctrl+V valem só com o painel de conexões em foco.

## Consequências

- No SQL Server, copiar com dados uma tabela com coluna de identidade é recusado (só a estrutura).
- O que um banco não permite acrescentar (por exemplo, chave em tabela existente no SQLite) aparece como aviso na tela.
- Validado por testes apenas contra SQLite; os demais dialetos precisam do aceite contra servidor real.
