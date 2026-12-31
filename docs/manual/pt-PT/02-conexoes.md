# Ligações {#conexoes}

Uma ligação guarda o que a aplicação precisa para chegar a uma base de dados: tipo, endereço, utilizador e opções. A palavra-passe fica no cofre do sistema operativo (Gestor de Credenciais no Windows; Secret Service no Linux), nunca na base de dados local da aplicação nem nos registos.

> No Linux, o cofre é utilizado através do programa `secret-tool`, do pacote `libsecret-tools`. Sem ele, não é possível guardar ligações com palavra-passe.

## Criar uma ligação {#nova-conexao}
<!-- covers: newConnection -->

1. Escolha **Base de Dados** › **Nova ligação…** ({key:newConnection}).
2. Em **Selecione o tipo de base de dados**, escolha a base de dados e clique em **Seguinte**.
3. Preencha os dados.
4. Clique em **Testar** para verificar. O teste não grava nada.
5. Clique em **Concluir** para guardar, ou em **Cancelar**.

![Escolha do tipo de base de dados](shot:connection-type)

Os tipos disponíveis incluem SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB e serviços geridos da Amazon, Google, Microsoft e SingleStore.

O botão **Anterior** regressa à escolha do tipo (apenas em ligações novas). O tipo de uma ligação guardada não pode ser alterado.

## Os campos da ligação {#campos-conexao}

![Dados da ligação](shot:connection-settings)

No separador **Principal**:

- **Nome**: como a ligação aparece no painel.
- **Autenticação**: **Sem autenticação**, **Utilizador e palavra-passe**, **Integrada** ou **Identidade externa**, consoante a base de dados.
- **Hostname (FQDN)** e **Porta**, para bases de dados em servidor. A porta em branco utiliza a predefinida, apresentada como dica.
- **Ficheiro**, para SQLite e DuckDB, com o botão **Procurar...**.
- **Base de dados (opcional)**: a base de dados inicial. No Redis e no Valkey é o **Número da base de dados (opcional)**, de 0 a 255.
- **Utilizador** e **Palavra-passe**. Ao editar, deixe a palavra-passe em branco para manter a guardada, ou marque **Remover a palavra-passe guardada**. Se mudar o servidor, o utilizador ou o caminho até ele (túnel, proxy ou opções do controlador), a palavra-passe guardada não é usada, nem para testar: escreva-a de novo.

No separador **Avançado** ficam o **Ambiente**, o **Grupo (opcional)**, a opção **Só de leitura** e **Exigir TLS**. O ambiente pode ser **Local**, **Desenvolvimento**, **Teste**, **Pré-produção**, **Produção**, **Nuvem** ou **Outro**. Em **Produção**, a aplicação pede mais confirmações (consulte [Segurança](#seguranca)).

O separador **Propriedades do controlador** só aparece quando a base de dados tem opções próprias. Exemplos: `aws_profile` e `region` (identidade AWS), `tenant` (Microsoft Entra ID), `client_path` (pasta do cliente IBM para o Db2) e `query_port` (Couchbase). As palavras-passe nunca vão nestas opções.

> O SQLite e o DuckDB nunca criam um ficheiro ao ligar: um caminho errado dá erro. Para criar uma base de dados nova, veja abaixo.

## Criar uma base de dados SQLite ou DuckDB {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Utilize **Base de Dados** › **Nova base de dados SQLite…** ou **Nova base de dados DuckDB…**. Escolha o ficheiro; a aplicação cria a base de dados e guarda a ligação para a utilizar. Um ficheiro que já existe nunca é substituído.

No DuckDB, o endereço `:memory:` abre uma base de dados apenas em memória, útil para consultar ficheiros CSV, Parquet e JSON:

```sql
SELECT * FROM 'vendas.csv';
```

## Certificados (SSL) {#ssl}

O separador **SSL**, quando existe, tem o **Modo SSL** e, consoante a base de dados, **Certificado CA**, **Certificado do servidor**, **Certificado de cliente** e **Chave privada de cliente**. Os ficheiros são PEM, opcionais, e a chave não pode ter palavra-passe. A aplicação guarda apenas o caminho. Se escolher um modo que não valide o servidor por completo, aparece um aviso. No DuckDB em servidor, a ligação a outro computador usa sempre TLS; **Exigir TLS** também confere o certificado.

## Túnel SSH e proxy {#tunel-ssh}

O separador **SSH/Proxy** permite chegar à base de dados por um caminho intermédio. Em **Ligação** escolha **Direta**, **Túnel SSH** ou **Proxy SOCKS5**.

No túnel SSH, indique **Servidor SSH**, **Porta**, **Utilizador** e a **Autenticação SSH** (**Palavra-passe** ou **Chave privada**, com **Ficheiro da chave** e **Frase de acesso da chave**). Também é possível passar por um proxy até ao SSH (**Proxy até ao SSH**). O proxy HTTP recebe utilizador e palavra-passe sem encriptação, e o ecrã avisa.

Na primeira ligação, a aplicação mostra a impressão digital da chave do servidor SSH. Verifique-a junto do administrador antes de clicar em **Confiar na chave**. Se a chave mudar depois, a ligação é recusada; se a alteração for legítima, remova a chave antiga em [Preferências](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB e ODBC não aceitam túnel nem proxy. As bases de dados de documentos, CouchDB, Cosmos DB e DynamoDB utilizam o proxy SOCKS5 (direto ou sobre o túnel). Enquanto a ligação está aberta, outros programas do computador podem utilizar a porta local do túnel.

## Identidade da nuvem {#identidade-nuvem}

Alguns serviços aceitam **Identidade externa**: AWS IAM, Microsoft Entra ID ou Google IAM. A aplicação pede um token de curta duração a cada abertura, utilizando as credenciais que o computador já tem (por exemplo, `aws sso login` ou `az login`). Nenhum token é gravado. Ative **Exigir TLS**. No Entra ID e no Google, o token só é enviado para os endereços oficiais do serviço: use o nome DNS que o fornecedor dá ao servidor, e não um IP ou um nome próprio.

## ODBC e Db2 {#odbc-db2}

No **ODBC**, escolha a **Fonte de dados** como `DSN=nome` ou `DRIVER=nome` (o ecrã lista as **Fontes e controladores encontrados**) e o **Dialeto SQL do servidor**. Os atributos adicionais vão na opção `attributes`, sem palavras-passe. O ODBC oferece consulta, navegação e exportação, sem edição.

No **Db2**, o controlador da IBM não é fornecido com a aplicação. Instale o IBM Data Server Driver e, se necessário, indique a pasta em `client_path`.

## A página Ligar {#pagina-conectar}
<!-- covers: connect -->

**Base de Dados** › **Ligar…** ({key:connect}) abre a lista de ligações. Filtre por nome, grupo, conector ou endereço. Em cada ligação pode **Abrir sessão**, **Nova sessão**, **Testar**, **Editar**, **Duplicar** ou **Eliminar**.

- **Abrir sessão** mostra a sessão existente, se já houver. Utilize **Nova sessão** para abrir outra.
- **Duplicar** copia a ligação (e a palavra-passe) com o nome acrescido de "(cópia)".
- **Eliminar** pede confirmação e apaga a ligação e a palavra-passe guardada. Não é possível anular, e uma ligação com sessão aberta não pode ser eliminada.

## Editar e desligar {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Selecione a ligação no painel e utilize **Base de Dados** › **Editar ligação...** ({key:editConnection}). No menu do botão direito também tem **Mudar o nome**.

**Base de Dados** › **Desligar** fecha a sessão atual. Se houver scripts por guardar ou uma transação aberta, a aplicação pergunta antes.

## Sessões que caem {#reconexao}

As sessões abertas em servidores são mantidas ativas e reabertas quando a ligação cai. A aplicação avisa: as variáveis, a base de dados escolhida com `USE` e as tabelas temporárias voltam ao estado predefinido. Um comando nunca é repetido sozinho. Se a queda ocorrer com uma transação aberta, o servidor anula-a e tem de a executar novamente. O Db2 e o DuckDB não têm esta religação.
