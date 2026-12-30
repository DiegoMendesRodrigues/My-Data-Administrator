# Comparar, sincronizar e transferir {#comparar-transferir}

Estes ecrãs levam estrutura e dados de uma base de dados para outra. Aplicam-se às relacionais, e cada um mostra o que vai fazer antes de agir.

## Comparar estruturas {#comparar-estrutura}
<!-- covers: pageCompare -->

**Ferramentas** › **Comparar**, separador **Estrutura** (ou **Comparar/Migrar** no menu da ligação).

![A comparação de esquemas](shot:compare-schema)

1. Em **Estrutura pretendida**, escolha uma ligação aberta ou **Abrir modelo…**.
2. Em **Estrutura atual**, escolha a ligação que será atualizada.
3. Se quiser, marque **Manter as tabelas que só existem na Estrutura atual**.
4. Clique em **Comparar**.

O resultado separa **Diferenças**, **Incompatibilidades** e **Não verificável**, assinala o que é **Destrutivo** e mostra o **Script proposto (pré-visualização)**. Pode utilizar **Exportar…**.

Para aplicar, clique em **Aplicar à ligação atual…**, verifique o resumo e utilize **Confirmar e executar**. Se a base de dados mudou desde a comparação, é preciso comparar novamente. Onde há transação para a estrutura, uma falha anula tudo; no MySQL, MariaDB e outros, os passos anteriores ficam aplicados, e a aplicação avisa. As ligações só de leitura são bloqueadas. O **Histórico de sincronizações** lista as aplicações. O Db2 e o Aurora DSQL não aplicam scripts de sincronização.

**Copiar dados** leva as linhas para tabelas vazias do destino; marcar **Substituir os dados do destino** apaga os dados existentes, depois de mostrar o que será apagado e pedir confirmação.

## Comparar dados {#comparar-dados}

Utilize o separador **Dados** da página **Comparar**, ou **Comparar dados com...** no menu da tabela.

1. Escolha a origem, o destino e as tabelas.
2. Escolha a **Chave** e, se quiser, ignore colunas ou marque **Ignorar espaços no fim dos textos**, **Texto vazio é igual a nulo**, **Precisão da data** e **Casas decimais**.
3. Clique em **Comparar dados**. O resultado mostra **Iguais**, **Diferentes**, **Só na origem** e **Só no destino**, e pode ser guardado como relatório.

Para alinhar o destino, em **Sincronizar destino** marque **Inserir o que só existe na origem**, **Alterar as linhas diferentes** e/ou **Eliminar o que só existe no destino** (desmarcado de início) e clique em **Sincronizar**. Tudo é executado numa transação. A tabela precisa de chave primária ou única não nula, e há limites de tamanho (milhões de linhas e 100.000 alterações).

## Transferir uma tabela {#transferir}
<!-- covers: pageTransfer -->

**Ferramentas** › **Transferir** copia as linhas de uma tabela para outra, noutra base de dados.

![A transferência de tabelas](shot:transfer)

1. Abra as duas ligações.
2. No modo **Uma tabela**, escolha **Origem**, **Destino**, **Tabela de origem** e **Tabela de destino**. A tabela de destino tem de existir.
3. Clique em **Analisar** e verifique as linhas e as colunas.
4. Se o destino já tiver linhas, escolha entre ignorar as que já existem, esvaziar primeiro o destino ou copiar todas.
5. Clique em **Confirmar e copiar**.

Onde há transação, uma falha anula tudo. Sem ela, a aplicação avisa que as linhas já gravadas ficam.

## Transferir várias tabelas {#transferir-lote}

No modo **Várias tabelas** (ou **Transferir tabelas...** no menu da tabela ou da pasta), marque as **Tabelas da origem**, escolha a ação de cada uma (**Automático**, **Criar**, **Utilizar existente vazia** ou **Ignorar**) e analise. A aplicação mostra o plano de soluções (o que será adaptado ou não recriado) e os **Comandos que serão executados**. Confirme uma vez. No fim, guarde o relatório (**Guardar relatório TXT**, **Guardar CSV** ou **Guardar XLSX**).

Se uma transferência for interrompida, a página lista as tabelas que podem ter ficado para trás; nada é apagado sozinho. As colunas espaciais não são copiadas.
