# ADR-MDA-072 — Nível "Bancos de dados": várias bases por conexão

| Campo | Valor |
|---|---|
| Status | Proposto (25/12/2026); implementado. O responsável pelo produto pediu a implementação em 25/12/2026 |
| Data | 2026-12-25 |
| Requisitos | RF-MDA-010, RF-MDA-011, RF-MDA-015, RF-MDA-025, RNF-MDA-005 |
| Substitui | — |

## Contexto

No PostgreSQL e no SQL Server (e nas suas famílias) o explorador mostra os esquemas de um só banco: o da conexão. Os demais aparecem na pasta "Bancos de dados" (ADR-MDA-071) só como nomes; para navegar em outro era preciso criar outra conexão. No PostgreSQL uma sessão não muda de banco. MySQL e MariaDB já listam todos os bancos na raiz e não precisam deste nível.

## Opções consideradas

1. **Uma sessão por banco, com workspace próprio** — vale para as duas famílias, não muda as portas de metadados, consulta, edição ou dados, e o banco em uso é o da aba. Custa mais conexões abertas.
2. **Trocar o banco da sessão atual** (`USE`) — não existe no PostgreSQL; um comando em andamento ou uma transação passaria a valer para outro banco.
3. **Parâmetro "banco" em todas as portas de metadados e consulta** — muda o contrato de todos os conectores e ainda exige uma conexão por banco no PostgreSQL.

## Decisão

Opção 1.

- O conector que abre outros bancos declara `ConnectorDescriptor.DefaultDatabase` (PostgreSQL: `postgres`; SQL Server: `master`), o banco usado quando a conexão não indica nenhum. As famílias herdam.
- `ISessionManager.OpenAsync(conexão, banco)` usa o perfil salvo apontado para o outro banco (`ConnectionProfile.ForDatabase`, nunca gravado), também na reconexão. Sem a declaração do conector, o pedido é recusado.
- **Credencial**: a do perfil, lida do cofre a cada abertura, como hoje. **Limite**: o da conexão (8 sessões), somando todos os bancos.
- **Árvore**: na pasta "Bancos de dados", cada banco diferente do da conexão é um nó; expandir abre a sessão e mostra esquemas e as pastas de catálogo do banco. "Informações do sistema" e "Administrar" continuam só na conexão. Fechar a sessão da conexão não fecha as dos outros bancos.
- **Banco ativo do editor**: cada banco tem o seu workspace, com o título "Conexão · banco". Não há troca de banco dentro de uma aba.
- **Confirmação**: o token continua preso à sessão, então não vale em outro banco. O ambiente e o modo somente leitura são os do perfil.
- **Auditoria**: o registro passa a guardar o banco (`database`) quando há um.
- **Rascunhos**: guardados por conexão e banco (migração `AddDraftDatabase`, coluna `database_name`, vazia para o banco da conexão).
- **Backup**: o programa externo usa o banco da sessão, não o do perfil salvo.
- **Comparação e sincronização**: um lado guarda o banco e o reabre; nunca reaproveita a sessão de outro banco.
- **Métricas**: continuam por conexão; a sessão do banco da conexão tem preferência.

## Consequências

- Navegar em outro banco não exige outra conexão salva.
- Cada banco expandido consome uma sessão no servidor.
- O histórico de consultas continua por conexão e não diz o banco; "adicionar ao editor" usa de preferência a aba do banco da conexão.
- A lista de bancos inclui os que o usuário não pode abrir; a falha aparece sob o nó.
- Um `USE` digitado no SQL Server muda o banco da sessão sem mudar o título da aba, como já acontecia.
- Apagar a conexão apaga os rascunhos de todos os bancos; apagar um banco no servidor deixa os rascunhos dele sem uso.

## Validação

Testes de unidade do gerenciador de sessões (banco pedido, limite, recusa), de persistência dos rascunhos por banco, de interface da árvore e de contrato nos servidores reais (PostgreSQL e SQL Server: a sessão no outro banco não vê a tabela do primeiro). A árvore não foi verificada na tela.
