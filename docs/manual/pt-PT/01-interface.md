# A janela da aplicação {#interface}

![A janela principal](shot:main-window)

A janela tem, de cima para baixo: a barra de menus, a barra de ferramentas principal, o painel de navegação à esquerda, a área central com separadores, a barra de contexto e a barra de estado.

## Menus {#menus}

Os menus são:

- **Ficheiro**: ligações e scripts, guardar, fechar separador, atualizar, preferências e sair.
- **Projeto**: projetos, favoritos, marcadores, Git e GitHub.
- **Base de Dados**: criar, editar, ligar, ver sessões e desligar.
- **Editor SQL**: modelos de código, executar, explicar plano, transações e separadores do editor.
- **Ferramentas**: alertas, auditoria, cópia de segurança, comparar, consultas, histórico, IA, modelo, monitorização, pesquisa, transferência, geração de dados e UUID.
- **Editar**: anular, refazer, cortar, copiar, colar e selecionar tudo.
- **Navegar**: retroceder, avançar e **Ir para** qualquer página.
- **Janela**: mostrar ou ocultar partes da janela e ecrã inteiro.
- **Ajuda**: manual, teclas de atalho, procura de atualizações e acerca de.

> Em **Ficheiro**, os itens **Importar dados…** e **Exportar dados…** ainda estão desativados, tal como **Ajuda** › **Procurar atualizações**. Para importar e exportar, utilize os menus da árvore e a grelha de resultados (consulte [Importar e exportar](#importar-exportar)).

## Barra de ferramentas e barras de estado {#barras}

A barra de ferramentas principal tem botões com dica para as ações mais utilizadas: **Nova ligação…**, **Ligar…**, **Novo Editor SQL**, **Abrir script…**, **Guardar**, **Executar**, **Cancelar execução**, **Retroceder**, **Avançar**, **Atualizar**, atalhos para algumas páginas e **Preferências**.

A barra de contexto mostra a sessão ativa e uma etiqueta colorida com o ambiente da ligação (por exemplo, verde em desenvolvimento e vermelha em produção). Enquanto um comando é executado, mostra uma barra de progresso.

A barra de estado mostra o estado (**Pronto** ou **Sem editor ativo**), a linha e a coluna do cursor, o tamanho da seleção, se a ligação é **Permite escrita** ou **Só de leitura**, o tipo de base de dados e a codificação do ficheiro. Quando há alertas disparados, também avisa (consulte [Alertas](#alertas)).

## Painel de navegação {#painel-navegacao}

O painel à esquerda tem os separadores **Ligações** e **Projeto**. Arraste a divisória para mudar a largura. O botão de seta no painel oculta-o (**Ocultar o painel de ligações**) e a seta na margem volta a mostrá-lo (**Mostrar o painel de ligações**).

## Separadores e navegação {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Cada página (um editor de sessão, o histórico, a cópia de segurança, etc.) abre como um separador na área central. Um separador em que não clicou nem escreveu fecha-se sozinho quando outro é aberto. As sessões nunca se fecham sozinhas.

- **Navegar** › **Retroceder** ({key:back}) e **Avançar** ({key:forward}) percorrem o histórico de páginas.
- **Navegar** › **Ir para** lista todas as páginas.
- **Ficheiro** › **Fechar separador** fecha o separador atual. O × no título do separador faz o mesmo.
- **Ficheiro** › **Atualizar** volta a ler o conteúdo da página atual.

## Janela {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

No menu **Janela** marca ou desmarca **Painel de navegação**, **Barras de ferramentas** e **Barra de estado**, e ativa o **Ecrã inteiro** ({key:fullScreen}). A escolha é gravada e vale na abertura seguinte.

Para encerrar a aplicação, utilize **Ficheiro** › **Sair** ({key:exit}).

## Editar {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

Os itens do menu **Editar** atuam sobre o editor SQL ou a caixa de texto em utilização:

- **Anular** ({key:undo}) e **Refazer** ({key:redo}).
- **Cortar** ({key:cut}), **Copiar** ({key:copy}) e **Colar** ({key:paste}).
- **Selecionar tudo** ({key:selectAll}).

Estas teclas são fixas e não podem ser alteradas.

## Mensagens e progresso {#mensagens}

O resultado de uma ação (guardado, eliminado, exportado, falha) aparece numa janela com um ícone. As validações de formulário, a contagem de linhas e o progresso ficam na própria página. As operações demoradas mostram uma barra de progresso, muitas vezes com um botão para cancelar.

## Acerca da aplicação {#sobre}
<!-- covers: about -->

**Ajuda** › **Acerca de** mostra a versão, o programador, a licença (**Ler a licença**) e hiperligações para o site e o GitHub.
