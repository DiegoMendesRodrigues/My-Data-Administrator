# Buscar no banco e gerar dados {#busca-gerador}

Duas ferramentas para os bancos relacionais (a busca também no MongoDB).

## Buscar no banco {#buscar}
<!-- covers: searchDatabase -->

**Ferramentas** › **Buscar no banco...** (ou o menu da conexão ou do banco) procura no banco inteiro. A busca usa uma sessão própria, só lê e não grava o termo nem os trechos.

![A busca no banco](shot:search)

Aba **Objetos**: escreva o **Texto procurado** e clique em **Buscar**. Ela procura nomes de tabelas, colunas, views, rotinas, índices e gatilhos; marque **Procurar também no texto das definições** para olhar o conteúdo. Duplo clique, ou Enter, localiza o objeto no explorador.

Aba **Dados**: procura o texto nas linhas. Escolha o **Esquema**, marque se quiser incluir números, datas e UUID, clique em **Ver o que será lido** e depois em **Iniciar busca**. Duplo clique abre a tabela filtrada pela coluna achada.

Exemplo: procurar `Vento` na aba Dados do banco de demonstração encontra o cliente Livraria Vento Sul.

A busca não diferencia maiúsculas de minúsculas. Há limites (por tabela, no total e de tempo); o que ficou de fora aparece em **Não pesquisados**. Em produção, a busca lê tabelas inteiras e pode pesar no servidor. No MongoDB, só os campos de uma amostra são pesquisados.

## Gerar dados fictícios {#gerador}
<!-- covers: generateData -->

**Gerar dados fictícios...** (menu **Ferramentas** ou da tabela) insere linhas inventadas, úteis para testes. Só insere, nunca altera nem apaga.

![O gerador de dados fictícios](shot:data-generator)

1. **Tabelas e quantidade**: defina as **Linhas** e a **Semente** (a mesma semente gera os mesmos dados). Tabelas referenciadas são incluídas automaticamente.
2. **Geradores**: para cada coluna escolha nome, e-mail, cidade, CEP, número, data, lista de valores, **Não preencher** e outros; defina o percentual de **Nulos (%)**.
3. **Prévia**: nada é gravado.
4. **Confirmação**: clique em **Gravar as linhas** ou **Não gravar**.
5. **Relatório**: pode ser salvo.

Use **Avançar**, **Voltar** e **Fechar**. Os CPF e CNPJ gerados são inválidos de propósito; telefones podem existir de verdade. Restrições `CHECK` não são interpretadas e o banco pode recusar linhas. Conexões somente leitura não gravam, e em produção o aviso é forte. Não há como desfazer depois.
