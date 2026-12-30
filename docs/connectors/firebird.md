# Firebird (`firebird`)

Conector relacional (Firebird 3 ou superior, modo de rede). Decisão: [ADR-MDA-033](../ADR/ADR-MDA-033-driver-firebird.md). Driver: `FirebirdSql.Data.FirebirdClient` 10.3 (IDPL, sem cliente nativo).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 3050). Nunca usuário ou senha. |
| Banco/catálogo | **Apelido ou caminho do banco no servidor** (obrigatório), por exemplo `employee` ou `/var/lib/firebird/data/app.fdb`. |
| Autenticação | Usuário e senha (senha no cofre do sistema). |
| TLS | O Firebird não usa TLS: quando o perfil exige conexão criptografada, a criptografia de canal do protocolo (`WireCrypt=Required`) é exigida. |

## Capacidades

Metadados (tabelas, views, sequências, procedimentos, funções, colunas, índices, restrições e gatilhos; não há esquemas), abrir dados, edição, importação, exportação, leitura de esquema, comparação, sincronização, transferência, excluir e esvaziar tabela, criar e excluir índice. A matriz completa está em [README.md](README.md).

## Editor SQL

Dialeto `firebird`: `SET TERM` troca o terminador (a instrução não vai ao servidor), e `EXECUTE BLOCK`, gatilhos, procedimentos, funções e pacotes são uma instrução só até o `END` que fecha o `BEGIN`. Parâmetros por nome (`@nome`).

## Somente leitura

Cada comando roda numa transação `READ ONLY` que é desfeita; o servidor recusa qualquer escrita. A autorização final é dos privilégios do usuário.

## Limitações

- Criação de banco pela pasta "Bancos de dados": caminho ou alias do servidor, feita pelo driver, sem sobrescrever; quem limita os caminhos é o `DatabaseAccess` do `firebird.conf` (ADR-MDA-092).
- Sem `TRUNCATE`: esvaziar usa `DELETE` e dispara gatilhos.
- Pacotes (Firebird 3 ou superior): pasta "Pacotes", lida ao abrir. O pacote não tem filhos, e as rotinas dele só aparecem no script (cabeçalho e corpo como o banco os guarda); pacotes de sistema ficam de fora.
- Pasta "Triggers" com os de todas as tabelas, lida ao abrir.
- Sem renomear tabela e sem criar tabela pelo explorador (não há nó de esquema); use comparar/sincronizar ou um script.
- Uma linha por `INSERT` em transferência e importação.
- O script de criação de gatilhos, procedimentos e funções é o corpo guardado, sem o cabeçalho.
- Índices sobre expressão são avisos na leitura de esquema.
- Não verificado em Firebird real localmente: a suíte de contrato roda no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

**Não verificado contra um Firebird real:** a busca, a compensação da transferência e o gerador. Uma linha por `INSERT`; as sequências não avançam depois de copiar valores de identidade. Sem mapa. Backup só com `gbak` (ADR-MDA-059).

## Tela de tabela

Cria e altera tabelas. Um tipo com texto depois dos parênteses (`VARCHAR(100) CHARACTER SET UTF8`) é recusado. Nomes com mais de 31 caracteres são recusados pelo Firebird 3.
