# Oracle Database (`oracle`)

Conector relacional completo. Decisão: [ADR-MDA-032](../ADR/ADR-MDA-032-driver-oracle.md). Driver: `Oracle.ManagedDataAccess.Core` 23.26 (ODP.NET gerenciado, sem cliente nativo; licença *Oracle Free Distribution, Hosting, and Use Terms and Conditions* 1.0, não OSI, ver o ADR).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 1521). Nunca usuário ou senha. |
| Banco/catálogo | **Nome do serviço** (obrigatório), por exemplo `FREEPDB1` ou `XEPDB1`. |
| Autenticação | Usuário e senha (senha no cofre do sistema). Sem SYSDBA, wallet ou autenticação do sistema operacional. |
| TLS | Quando exigido, a conexão usa `tcps://` com validação do certificado. |

## Capacidades

Metadados (esquemas, tabelas, views, views materializadas, sequências, funções, procedimentos, colunas, índices, restrições e gatilhos), abrir dados, edição, importação, exportação, administração (criar, renomear, esvaziar e excluir tabela; criar e excluir índice), leitura de esquema, comparação, sincronização e transferência. A matriz completa está em [README.md](README.md).

## Editor SQL

Dialeto `oracle`: aspas alternativas `q'[...]'`, blocos PL/SQL terminados por `/` em linha própria, `;` removido do fim de instruções comuns. Parâmetros por nome (`:nome`). `BEGIN` e `DECLARE` contam como instruções administrativas, nunca como leitura.

## Somente leitura

Cada comando roda em `SET TRANSACTION READ ONLY` e é desfeito; escrita falha com ORA-01456. DDL confirma sozinho e sai da transação, então o classificador de instruções é a guarda para ele. A autorização final é dos privilégios do usuário.

## Limitações

- Pasta "Bancos de dados" (só na raiz de um banco contêiner): cria PDB (a conta precisa de `CREATE PLUGGABLE DATABASE`; a senha não pode ter aspas duplas). Abrir, fechar e excluir exigem `AS SYSDBA`, que o conector não oferece: o aplicativo mostra o comando para copiar (ADR-MDA-092).
- Uma linha por `INSERT` em transferência e importação (sem `VALUES` de várias linhas antes do 23ai).
- DDL não é transacional: a sincronização de esquemas para na primeira falha, com os passos anteriores já aplicados.
- Todo identificador sai entre aspas, então os nomes diferenciam maiúsculas de minúsculas (o catálogo guarda `EMP`, não `emp`).
- O script de criação vem de `DBMS_METADATA` e exige acesso ao objeto.
- Pastas "Sinônimos" (os públicos não aparecem) e "Triggers" do esquema, lidas ao abrir.
- Pacotes: pasta "Pacotes" do esquema, lida ao abrir. O pacote não tem filhos; o script traz a especificação e, quando visível ao usuário, o corpo, cada um terminado por `/`.
- Índices baseados em função e bitmap são avisos na leitura de esquema, não entram no modelo.
- Não verificado em Oracle real nesta fase: a suíte de contrato roda no workflow `oracle.yml` (Oracle Free em container).

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

**Não verificado contra um Oracle real:** a busca, a compensação da transferência e o gerador. Uma linha por `INSERT`; as sequências não avançam depois de copiar valores de identidade. Sem mapa.
