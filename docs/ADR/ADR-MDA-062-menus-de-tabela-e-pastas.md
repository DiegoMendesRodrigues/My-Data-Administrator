# ADR-MDA-062: Menus da tabela e das pastas do explorador

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: validado só contra SQLite.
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
3. **Editar** colunas, chaves, chaves estrangeiras, índices e `CHECK` usa a tela de tabela preenchida com o que existe. Só o
   que o usuário muda ou remove vira comando (`EditTableChange`, com `RenameColumnChange` para o novo nome de coluna), com a
   mesma prévia, token e confirmação. Auditoria `admin.table.alter`, sem texto. No MySQL e no MariaDB as mudanças vão num só
   `ALTER TABLE`, que vale por inteiro ou não vale.
   São recusados, porque algo se perderia: alterar coluna com comentário, ordenação de texto própria ou expressão gerada;
   alterar índice parcial; e remover chave usada por chave estrangeira de outra tabela. Triggers são abertos no editor SQL e
   referências são só de consulta.
4. **Copiar e colar** duplica a tabela na mesma sessão (`CopyTableChange`): `CREATE TABLE`, índices e, se pedido,
   `INSERT ... SELECT`. Chaves estrangeiras não são copiadas. A cópia não usa a área de transferência do sistema.
5. **Renomear, esvaziar e excluir** reutilizam as ações do ADR-MDA-020, numa janela própria. A janela
   de renomear também permite executar sem abrir o script (a prévia ainda decide se pode executar, e a auditoria é a mesma). O painel Propriedades foi
   removido; o DDL está em Gerar SQL.
6. As teclas F2, Delete, Ctrl+C e Ctrl+V valem só com o painel de conexões em foco.

7. **Grupos de conexões**: o menu do grupo cria, renomeia, gerencia, filtra e exclui (só vazio), e uma conexão é arrastada de um
   grupo para outro. O filtro escolhe quais grupos o painel mostra (`preferences`, `explorer.hidden_groups`); um grupo com
   conexão aberta continua visível, e o mesmo menu existe na área vazia do painel. O grupo da conexão continua sendo o texto `group_name` do perfil; a lista de grupos vai também para
   `preferences` (`explorer.groups`), só para que um grupo sem conexões não desapareça.

## Consequências

- No SQL Server, copiar com dados uma tabela com coluna de identidade é recusado (só a estrutura).
- O que um banco não permite (por exemplo, mudar chave ou tipo no SQLite) aparece como aviso na tela.
- Validado por testes apenas contra SQLite; os demais dialetos precisam do aceite contra servidor real.
