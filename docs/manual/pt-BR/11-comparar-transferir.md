# Comparar, sincronizar e transferir {#comparar-transferir}

Essas telas levam estrutura e dados de um banco para outro. Valem para os relacionais, e cada uma mostra o que vai fazer antes de agir.

## Comparar estruturas {#comparar-estrutura}
<!-- covers: pageCompare -->

**Ferramentas** › **Comparar**, aba **Estrutura** (ou **Comparar/Migrar** no menu da conexão).

![A comparação de esquemas](shot:compare-schema)

1. Em **Estrutura desejada**, escolha uma conexão aberta ou **Abrir modelo…**.
2. Em **Estrutura atual**, escolha a conexão que será atualizada.
3. Se quiser, marque **Manter as tabelas que só existem na Estrutura atual**.
4. Clique em **Comparar**.

O resultado separa **Diferenças**, **Incompatibilidades** e **Não verificável**, marca o que é **Destrutivo** e mostra o **Script proposto (prévia)**. Você pode usar **Exportar…**.

Para aplicar, clique em **Aplicar à conexão atual…**, confira o resumo e use **Confirmar e executar**. Se o banco mudou desde a comparação, é preciso comparar de novo. Onde há transação para estrutura, uma falha desfaz tudo; no MySQL, MariaDB e outros, os passos anteriores ficam aplicados, e o aplicativo avisa. Conexões somente leitura são bloqueadas. O **Histórico de sincronizações** lista as aplicações. O Db2 e o Aurora DSQL não aplicam scripts de sincronização.

**Copiar dados** leva as linhas para tabelas vazias do destino; marcar **Substituir os dados do destino** apaga os dados existentes, depois de mostrar o que será apagado e pedir confirmação.

## Comparar dados {#comparar-dados}

Use a aba **Dados** da página **Comparar**, ou **Comparar dados com...** no menu da tabela.

1. Escolha origem, destino e as tabelas.
2. Escolha a **Chave** e, se quiser, ignore colunas ou marque **Ignorar espaços no fim dos textos**, **Texto vazio é igual a nulo**, **Precisão de data** e **Casas decimais**.
3. Clique em **Comparar dados**. O resultado mostra **Iguais**, **Diferentes**, **Só na origem** e **Só no destino**, e pode ser salvo como relatório.

Para alinhar o destino, em **Sincronizar destino** marque **Inserir o que só existe na origem**, **Alterar os diferentes** e/ou **Excluir o que só existe no destino** (desmarcado de início) e clique em **Sincronizar**. Tudo roda numa transação. A tabela precisa de chave primária ou única não nula, e há limites de tamanho (milhões de linhas e 100.000 alterações).

## Transferir uma tabela {#transferir}
<!-- covers: pageTransfer -->

**Ferramentas** › **Transferir** copia as linhas de uma tabela para outra, em outro banco.

![A transferência de tabelas](shot:transfer)

1. Abra as duas conexões.
2. No modo **Uma tabela**, escolha **Origem**, **Destino**, **Tabela de origem** e **Tabela de destino**. A tabela de destino precisa existir.
3. Clique em **Analisar** e confira linhas e colunas.
4. Se o destino já tem linhas, escolha entre ignorar as que já existem, esvaziar o destino antes ou copiar todas.
5. Clique em **Confirmar e copiar**.

Onde há transação, uma falha desfaz tudo. Sem ela, o aplicativo avisa que as linhas já gravadas ficam.

## Transferir várias tabelas {#transferir-lote}

No modo **Várias tabelas** (ou **Transferir tabelas...** no menu da tabela ou da pasta), marque as **Tabelas da origem**, escolha a ação de cada uma (**Automático**, **Criar**, **Usar existente vazia** ou **Ignorar**) e analise. O aplicativo mostra o plano de soluções (o que será adaptado ou não recriado) e os **Comandos que serão executados**. Confirme uma vez. Ao fim, salve o relatório (**Salvar relatório TXT**, **Salvar CSV** ou **Salvar XLSX**).

Se uma transferência for interrompida, a página lista as tabelas que podem ter ficado para trás; nada é apagado sozinho. Colunas espaciais não são copiadas.
