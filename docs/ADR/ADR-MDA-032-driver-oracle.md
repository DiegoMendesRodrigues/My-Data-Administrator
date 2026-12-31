# ADR-MDA-032 — Driver do conector Oracle (ODP.NET)

| Campo | Valor |
|---|---|
| Status | Aprovado (decidido na execução da Fase 6, autorizada pelo responsável pelo produto em 2026-12-21); licença do driver aprovada pelo responsável em 2026-12-22 (ADR-MDA-002) |
| Data | 2026-12-21 |
| Requisitos | EFT §3.2 (Oracle P2), RF-MDA-001 a 015, RF-MDA-021, RF-MDA-030 a 032, RF-MDA-040 a 044, RNF-MDA-014 |

## Contexto

O Oracle Database é o primeiro conector relacional novo da Fase 6 com driver próprio, dialeto próprio (PL/SQL, aspas alternativas `q'[...]'`, blocos terminados por `/`) e catálogo próprio (`ALL_*`). Precisa do mesmo nível dos outros relacionais: metadados, abrir dados, edição, administração, leitura de esquema e transferência.

## Decisão

1. **Driver: `Oracle.ManagedDataAccess.Core` 23.26.401** (ODP.NET gerenciado, sem cliente nativo, Windows e Linux). É o driver oficial da Oracle; as alternativas (cliente nativo, ODBC) exigem instalação separada e quebram o requisito de um aplicativo que roda sem dependências nativas.
2. **Licença: Oracle Free Use Terms and Conditions (FUTC), não OSI.** (Correção de 22/12/2026: o `LICENSE.txt` do pacote 23.26.401 é o *Oracle Free Distribution, Hosting, and Use Terms and Conditions* 1.0, que permite redistribuir o driver sem modificação, com cópia da licença e sem cobrança pelo componente.) O pacote é redistribuível sob esses termos, mas **não é uma licença de código aberto**: o projeto é Apache 2.0 e o driver entra como dependência de binário, listada em `THIRD-PARTY-NOTICES.md`. O responsável pelo produto aprovou esses termos em 22/12/2026 (ADR-MDA-002); se eles mudarem e não servirem mais, a saída é remover o projeto `Connectors/Relational/Oracle` (nada mais depende dele) ou trocar o driver por ADR novo.
3. **Endereço e serviço.** O endereço do perfil é `host[:porta]` (padrão 1521), o campo banco/catálogo é o **nome do serviço** (obrigatório, por exemplo `FREEPDB1`) e a fonte de dados é montada como Easy Connect (`host:porta/serviço`; `tcps://` quando o perfil exige TLS, com validação do certificado pelo repositório do sistema). Só usuário e senha; SYSDBA, wallet e autenticação do sistema operacional ficam fora desta versão.
4. **Somente leitura.** O Oracle não tem sessão somente leitura, só transação somente leitura. Cada comando de uma sessão somente leitura (fora de transação do usuário) roda numa transação que começa com `SET TRANSACTION READ ONLY` e é sempre desfeita; escrita falha com ORA-01456. DDL confirma sozinho e sai dessa transação, então o classificador de instruções continua sendo a guarda. O perfil de somente leitura previne acidentes; a autorização final é dos privilégios do usuário.
5. **SQL Engine.** Dialeto `oracle`: aspas alternativas (`q'[...]'`, `nq'...'`), comentários não aninhados, blocos PL/SQL (`BEGIN`, `DECLARE`, `CREATE [OR REPLACE] PROCEDURE|FUNCTION|PACKAGE|TRIGGER|TYPE`) que só terminam em uma linha com `/`, e `/` sozinho na linha também separa instruções comuns. `BEGIN` é sempre Administrative (o lexer não enxerga dentro de procedimentos). O texto enviado ao driver não leva `;` final, exceto em blocos.
6. **Metadados e esquema** pelas visões `ALL_*` (`ALL_USERS` com `ORACLE_MAINTAINED = 'N'`, `ALL_TABLES`, `ALL_TAB_COLUMNS`, `ALL_CONSTRAINTS`, `ALL_CONS_COLUMNS`, `ALL_INDEXES`, `ALL_IND_COLUMNS`), sem DBA_*. DDL de objeto por `DBMS_METADATA.GET_DDL` (capacidade Partial: exige acesso ao objeto). Índices baseados em função e bitmap voltam como aviso na leitura de esquema.
7. **Tipos.** Parâmetros ligados por nome (`BindByName`); booleano vai como `NUMBER(1)`, GUID como `RAW(16)`, texto acima de 4.000 caracteres como CLOB, binário acima de 2.000 bytes como BLOB, `DateTime` como `TIMESTAMP`. CLOB, BLOB e NUMBER acima de decimal são lidos como valores comuns (CLOB cortado em 1 Mi caracteres).
8. **Limitações conhecidas.** Sem `INSERT` de várias linhas antes do 23ai: transferência e importação gravam uma linha por `INSERT` (capacidades Parcial). DDL não é transacional (`schema.transactional_ddl` não suportado): a sincronização para na primeira falha. Nomes são sensíveis a maiúsculas porque todo identificador sai entre aspas.
9. **Testes.** A suíte de contrato roda contra o Oracle Free (`gvenzl/oracle-free`) num workflow próprio (`oracle.yml`, por `pull_request` nos caminhos do conector e por `workflow_dispatch`), pois a imagem é pesada demais para o job regular; localmente, `MDA_TEST_ORACLE` com a connection string de um administrador. Sem a variável os testes são pulados (nunca falham por falta do servidor).

## Consequências

- A matriz de capacidades ganha o conector `oracle`; Db2 e Informix seguem reservados (ADR-MDA-002 e 004).
- O `Common` ganhou os pontos de extensão que o Oracle usa: `AdoNetProvider.ConfigureCommand/ConfigureParameter/PrepareCommandText`, `BrowseDialect.Oracle` (ordenação sem chave, literais de data tipados) e `AdminFlavor.Oracle`.
