# Pesquisar na base de dados e gerar dados {#busca-gerador}

Duas ferramentas para as bases de dados relacionais (a pesquisa também para o MongoDB).

## Pesquisar na base de dados {#buscar}
<!-- covers: searchDatabase -->

**Ferramentas** › **Pesquisar na base de dados...** (ou o menu da ligação ou da base de dados) procura em toda a base de dados. A pesquisa utiliza uma sessão própria, apenas lê e não grava o termo nem os excertos.

![A pesquisa na base de dados](shot:search)

Separador **Objetos**: escreva o **Texto a procurar** e clique em **Pesquisar**. Procura nomes de tabelas, colunas, views, rotinas, índices e triggers; marque **Procurar também no texto das definições** para ver o conteúdo. Um duplo clique, ou Enter, localiza o objeto no explorador.

Separador **Dados**: procura o texto nas linhas. Escolha o **Esquema**, marque se quiser incluir números, datas e UUID, clique em **Ver o que será lido** e depois em **Iniciar pesquisa**. Um duplo clique abre a tabela filtrada pela coluna encontrada.

Exemplo: procurar `Vento` no separador Dados da base de dados de demonstração encontra o cliente Livraria Vento Sul.

A pesquisa não distingue maiúsculas de minúsculas. Há limites (por tabela, no total e de tempo); o que ficou de fora aparece em **Não pesquisados**. Em produção, a pesquisa lê tabelas inteiras e pode sobrecarregar o servidor. No MongoDB, só são pesquisados os campos de uma amostra.

## Gerar dados fictícios {#gerador}
<!-- covers: generateData -->

**Gerar dados fictícios...** (menu **Ferramentas** ou da tabela) insere linhas inventadas, úteis para testes. Apenas insere, nunca altera nem apaga.

![O gerador de dados fictícios](shot:data-generator)

1. **Tabelas e quantidade**: defina as **Linhas** e a **Semente** (a mesma semente gera os mesmos dados). As tabelas referenciadas são incluídas automaticamente.
2. **Geradores**: para cada coluna escolha nome, e-mail, cidade, código postal, número, data, lista de valores, **Não preencher** e outros; defina a percentagem de **Nulos (%)**.
3. **Pré-visualização**: nada é gravado.
4. **Confirmação**: clique em **Gravar as linhas** ou em **Não gravar**.
5. **Relatório**: pode ser guardado.

Utilize **Seguinte**, **Anterior** e **Fechar**. Os CPF e CNPJ gerados são inválidos de propósito; os telefones podem existir de verdade. As restrições `CHECK` não são interpretadas e a base de dados pode recusar linhas. As ligações só de leitura não gravam, e em produção o aviso é reforçado. Não há forma de anular depois.
