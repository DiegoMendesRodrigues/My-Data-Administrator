# ODBC (genérico)

Conector `odbc` (ADR-MDA-090): para um banco com driver ODBC que não tem conector próprio. Faz menos que um conector próprio e não torna "suportado" nenhum banco que a EFT §2.2 exclui.

## O que instalar

- **Windows:** o driver ODBC do banco (o gerenciador já vem no sistema).
- **Linux:** `unixodbc` e o driver do banco (por exemplo, `odbc-postgresql`).

## Perfil

| Campo | Conteúdo |
|---|---|
| Fonte de dados | `DSN=nome` ou `DRIVER=nome`; a lista mostra o que está registrado no computador |
| Banco | opcional; vira o atributo `Database` |
| Usuário e senha | viram `UID` e `PWD`; a senha fica no cofre |
| `attributes` | `Chave=Valor` separados por `;`, por exemplo `Server=localhost;Port=5432` |
| Dialeto SQL | usado para dividir e classificar as instruções; o padrão é `ANSI SQL` |

Senhas são recusadas em `attributes`, assim como `DSN`, `DRIVER`, `UID`, `FILEDSN` e `SAVEFILE`. Uma senha que o próprio DSN guarde fica fora do cofre do aplicativo.

## Limites

- O driver roda no processo auxiliar; se ele cair, a sessão é perdida e o aplicativo continua.
- **Somente leitura** depende só do classificador de comandos: o ODBC não tem modo somente leitura.
- Sem parâmetros `:nome`, edição, importação, administração, esquema, comparação, transferência, monitoramento e backup.
- O explorador mostra esquemas, tabelas, views e colunas, como o driver os informar; sem chaves nem índices.
- "Abrir dados" lê e descarta no computador as linhas das páginas anteriores: páginas distantes de uma tabela grande são lentas.
- Não usa túnel SSH nem proxy.

## Testes

`MDA_TEST_ODBC` é uma string de conexão (`DRIVER={...};Server=...;Uid=...;Pwd=...`). Conferido no Windows com o ODBC Driver 17 for SQL Server contra o LocalDB e, no CI, com o psqlODBC no Ubuntu. Outros drivers não foram conferidos.
