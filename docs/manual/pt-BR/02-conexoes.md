# Conexões {#conexoes}

Uma conexão guarda o que o aplicativo precisa para chegar a um banco: tipo, endereço, usuário e opções. A senha fica no cofre do sistema operacional (Gerenciador de Credenciais no Windows; Secret Service no Linux), nunca no banco local do aplicativo nem nos logs.

> No Linux o cofre é usado pelo programa `secret-tool`, do pacote `libsecret-tools`. Sem ele, conexões com senha não podem ser salvas.

## Criar uma conexão {#nova-conexao}
<!-- covers: newConnection -->

1. Escolha **Banco de Dados** › **Nova conexão…** ({key:newConnection}).
2. Em **Selecione o tipo de banco de dados**, escolha o banco e clique em **Avançar**.
3. Preencha os dados.
4. Clique em **Testar** para conferir. O teste não grava nada.
5. Clique em **Concluir** para salvar, ou **Cancelar**.

![Escolha do tipo de banco](shot:connection-type)

Os tipos disponíveis incluem SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB e serviços gerenciados de Amazon, Google, Microsoft e SingleStore.

O botão **Voltar** retorna à escolha do tipo (só em conexões novas). O tipo de uma conexão salva não pode ser trocado.

## Os campos da conexão {#campos-conexao}

![Dados da conexão](shot:connection-settings)

Na aba **Principal**:

- **Nome**: como a conexão aparece no painel.
- **Autenticação**: **Sem autenticação**, **Usuário e senha**, **Integrada** ou **Identidade externa**, conforme o banco.
- **Hostname (FQDN)** e **Porta**, para bancos em servidor. A porta em branco usa a padrão, mostrada como dica.
- **Arquivo**, para SQLite e DuckDB, com o botão **Procurar...**.
- **Banco de dados (opcional)**: o banco inicial. No Redis e no Valkey é o **Número do banco (opcional)**, de 0 a 255.
- **Usuário** e **Senha**. Ao editar, deixe a senha em branco para manter a salva, ou marque **Remover a senha salva**. Se você mudar o servidor, o usuário ou o caminho até ele (túnel, proxy ou opções do driver), a senha salva não é usada, nem para testar: digite-a de novo.

Na aba **Avançado** ficam o **Ambiente**, o **Grupo (opcional)**, a opção **Somente leitura** e **Exigir TLS**. O ambiente pode ser **Local**, **Desenvolvimento**, **Teste**, **Homologação**, **Produção**, **Nuvem** ou **Outro**. Em **Produção**, o aplicativo pede mais confirmações (veja [Segurança](#seguranca)).

A aba **Propriedades do driver** só aparece quando o banco tem opções próprias. Exemplos: `aws_profile` e `region` (identidade AWS), `tenant` (Microsoft Entra ID), `client_path` (pasta do cliente IBM para o Db2) e `query_port` (Couchbase). Senhas nunca vão nessas opções.

> O SQLite e o DuckDB nunca criam um arquivo ao conectar: um caminho errado dá erro. Para criar um banco novo, veja abaixo.

## Criar um banco SQLite ou DuckDB {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Use **Banco de Dados** › **Novo banco SQLite…** ou **Novo banco DuckDB…**. Escolha o arquivo; o aplicativo cria o banco e você salva a conexão para usá-lo. Um arquivo que já existe nunca é sobrescrito.

No DuckDB, o endereço `:memory:` abre um banco só na memória, útil para consultar arquivos CSV, Parquet e JSON:

```sql
SELECT * FROM 'vendas.csv';
```

## Certificados (SSL) {#ssl}

A aba **SSL**, quando existe, tem o **Modo SSL** e, conforme o banco, **Certificado CA**, **Certificado do servidor**, **Certificado de cliente** e **Chave privada de cliente**. Os arquivos são PEM, opcionais, e a chave não pode ter senha. O aplicativo guarda só o caminho. Se você escolher um modo que não valida o servidor por completo, aparece um aviso. No DuckDB em servidor, a conexão com outro computador sempre usa TLS; **Exigir TLS** também confere o certificado.

## Túnel SSH e proxy {#tunel-ssh}

A aba **SSH/Proxy** permite chegar ao banco por um caminho intermediário. Em **Conexão** escolha **Direta**, **Túnel SSH** ou **Proxy SOCKS5**.

No túnel SSH informe **Servidor SSH**, **Porta**, **Usuário** e a **Autenticação SSH** (**Senha** ou **Chave privada**, com **Arquivo da chave** e **Frase-senha da chave**). Também é possível passar por um proxy até o SSH (**Proxy até o SSH**). O proxy HTTP recebe usuário e senha sem criptografia, e a tela avisa.

Na primeira conexão, o aplicativo mostra a impressão digital da chave do servidor SSH. Confira-a com o administrador antes de clicar em **Confiar na chave**. Se a chave mudar depois, a conexão é recusada; se a troca for legítima, remova a chave antiga em [Preferências](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB e ODBC não aceitam túnel nem proxy. Bancos de documentos, CouchDB, Cosmos DB e DynamoDB usam o proxy SOCKS5 (direto ou sobre o túnel). Enquanto a conexão está aberta, outros programas do computador podem usar a porta local do túnel.

## Identidade da nuvem {#identidade-nuvem}

Alguns serviços aceitam **Identidade externa**: AWS IAM, Microsoft Entra ID ou Google IAM. O aplicativo pede um token curto a cada abertura, usando as credenciais que o computador já tem (por exemplo, `aws sso login` ou `az login`). Nenhum token é gravado. Ligue **Exigir TLS**. No Entra ID e no Google, o token só é enviado aos endereços oficiais do serviço: use o nome DNS que o provedor dá ao servidor, e não um IP ou um nome próprio.

## ODBC e Db2 {#odbc-db2}

No **ODBC**, escolha a **Fonte de dados** como `DSN=nome` ou `DRIVER=nome` (a tela lista as **Fontes e drivers encontrados**) e o **Dialeto SQL do servidor**. Atributos extras vão na opção `attributes`, sem senhas. O ODBC oferece consulta, navegação e exportação, sem edição.

No **Db2**, o driver da IBM não vem no aplicativo. Instale o IBM Data Server Driver e, se preciso, informe a pasta em `client_path`.

## A página Conectar {#pagina-conectar}
<!-- covers: connect -->

**Banco de Dados** › **Conectar…** ({key:connect}) abre a lista de conexões. Filtre por nome, grupo, conector ou endereço. Para cada conexão você pode **Abrir sessão**, **Nova sessão**, **Testar**, **Editar**, **Duplicar** ou **Excluir**.

- **Abrir sessão** mostra a sessão existente, se já houver. Use **Nova sessão** para abrir outra.
- **Duplicar** copia a conexão (e a senha) com o nome acrescido de "(cópia)".
- **Excluir** pede confirmação e apaga a conexão e a senha salva. Não é possível desfazer, e uma conexão com sessão aberta não pode ser excluída.

## Editar e desconectar {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Selecione a conexão no painel e use **Banco de Dados** › **Editar conexão...** ({key:editConnection}). Pelo menu de clique direito você também tem **Renomear**.

**Banco de Dados** › **Desconectar** fecha a sessão atual. Se houver scripts não salvos ou transação aberta, o aplicativo pergunta antes.

## Sessões que caem {#reconexao}

Sessões abertas em servidores são mantidas vivas e reabertas quando a conexão cai. O aplicativo avisa: variáveis, o banco escolhido com `USE` e tabelas temporárias voltam ao padrão. Um comando nunca é repetido sozinho. Se a queda acontecer com uma transação aberta, o servidor a desfaz e você precisa executá-la de novo. Db2 e DuckDB não têm essa reconexão.
