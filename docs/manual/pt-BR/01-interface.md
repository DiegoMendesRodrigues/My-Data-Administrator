# A janela do aplicativo {#interface}

![A janela principal](shot:main-window)

A janela tem, de cima para baixo: a barra de menus, a barra de ferramentas principal, o painel de navegação à esquerda, a área central com abas, a barra de contexto e a barra de status.

## Menus {#menus}

Os menus são:

- **Arquivo**: conexões e scripts, salvar, fechar aba, atualizar, preferências e sair.
- **Projeto**: projetos, favoritos, marcadores, Git e GitHub.
- **Banco de Dados**: criar, editar, conectar, ver sessões e desconectar.
- **Editor SQL**: modelos de código, executar, explicar plano, transações e abas do editor.
- **Ferramentas**: alertas, auditoria, backup, comparar, consultas, histórico, IA, modelo, monitoramento, busca, transferência, geração de dados e UUID.
- **Editar**: desfazer, refazer, recortar, copiar, colar e selecionar tudo.
- **Navegar**: retroceder, avançar e **Ir para** qualquer página.
- **Janela**: mostrar ou esconder partes da janela e tela cheia.
- **Ajuda**: manual, teclas de atalho, verificação de atualizações e sobre.

> Em **Arquivo**, os itens **Importar dados…** e **Exportar dados…** ainda estão desabilitados, assim como **Ajuda** › **Verificar atualizações**. Para importar e exportar, use os menus da árvore e a grade de resultados (veja [Importar e exportar](#importar-exportar)).

## Barra de ferramentas e barras de status {#barras}

A barra de ferramentas principal tem botões com dica para as ações mais usadas: **Nova conexão…**, **Conectar…**, **Novo Editor SQL**, **Abrir script…**, **Salvar**, **Executar**, **Cancelar execução**, **Retroceder**, **Avançar**, **Atualizar**, atalhos para algumas páginas e **Preferências**.

A barra de contexto mostra a sessão ativa e uma etiqueta colorida com o ambiente da conexão (por exemplo, verde em desenvolvimento e vermelha em produção). Enquanto um comando roda, ela mostra uma barra de progresso.

A barra de status mostra o estado (**Pronto** ou **Sem editor ativo**), a linha e a coluna do cursor, o tamanho da seleção, se a conexão é **Gravável** ou **Somente leitura**, o tipo de banco e a codificação do arquivo. Quando há alertas disparados, ela também avisa (veja [Alertas](#alertas)).

## Painel de navegação {#painel-navegacao}

O painel à esquerda tem as abas **Conexões** e **Projeto**. Arraste a divisória para mudar a largura. O botão de seta no painel o oculta (**Ocultar o painel de conexões**) e a seta na borda o traz de volta (**Mostrar o painel de conexões**).

## Abas e navegação {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Cada página (um editor de sessão, o histórico, o backup e assim por diante) abre como uma aba na área central. Uma aba em que você não clicou nem digitou fecha sozinha quando outra é aberta. Sessões nunca fecham sozinhas.

- **Navegar** › **Retroceder** ({key:back}) e **Avançar** ({key:forward}) percorrem o histórico de páginas.
- **Navegar** › **Ir para** lista todas as páginas.
- **Arquivo** › **Fechar aba** fecha a aba atual. O × no título da aba faz o mesmo.
- **Arquivo** › **Atualizar** lê de novo o conteúdo da página atual.

## Janela {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

No menu **Janela** você marca ou desmarca **Painel de navegação**, **Barras de ferramentas** e **Barra de status**, e liga a **Tela cheia** ({key:fullScreen}). A escolha é gravada e vale na próxima abertura.

Para encerrar o aplicativo, use **Arquivo** › **Sair** ({key:exit}).

## Editar {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

Os itens do menu **Editar** agem sobre o editor SQL ou a caixa de texto em uso:

- **Desfazer** ({key:undo}) e **Refazer** ({key:redo}).
- **Recortar** ({key:cut}), **Copiar** ({key:copy}) e **Colar** ({key:paste}).
- **Selecionar tudo** ({key:selectAll}).

Essas teclas são fixas e não podem ser trocadas.

## Mensagens e progresso {#mensagens}

O resultado de uma ação (salvo, excluído, exportado, falha) aparece numa janela com um ícone. Validações de formulário, contagem de linhas e progresso ficam na própria página. Operações longas mostram uma barra de progresso, muitas vezes com um botão para cancelar.

## Sobre o aplicativo {#sobre}
<!-- covers: about -->

**Ajuda** › **Sobre** mostra a versão, o desenvolvedor, a licença (**Ler a licença**) e links para o website e o GitHub.
