# Interface v1 — proposta e primeira versão

Referências: telas e informações do DBeaver Community e do DataGrip. Público: administradores de banco de dados. A janela abre direto na área de trabalho (menu, barras, área central com abas), sem tela inicial separada: a página **Início** é só a primeira aba.

## 1. Avaliação do rascunho de menus

O rascunho serve como base, com ajustes:

- **Aplica sem mudança:** Arquivo (Novo, Salvar, Salvar como, Fechar, Atualizar, Importar, Exportar, Preferências, Sair), Editar (Desfazer… Selecionar tudo), Banco de Dados (Nova conexão, Conectar, Desconectar), Janela (aparência, conexões) e Ajuda.
- **Adaptado:** "Nova conexão com URL JDBC" não existe aqui (os drivers são .NET, sem JDBC); vira o formulário de conexão. "Renomear" e "Propriedades" dependem de objetos selecionados no explorador e entram com o explorador na árvore lateral. "Imprimir" fica fora da v1.
- **Fora de escopo declarado:** "Gerar UUID", "Copiar avançado", múltiplos cursores (limitação conhecida do editor) e "Somente leitura" no menu (já é opção do perfil de conexão; o Security Engine decide).
- **Acrescentado:** menu **Navegar → Ir para** (todas as páginas) e **Retroceder/Avançar** com histórico de páginas; menu **Editor SQL** com executar instrução, executar script, cancelar e trocar de aba.

## 2. Menu superior (v1)

A ordem é: **Arquivo, Banco de Dados, Editor SQL, Ferramentas, Editar, Navegar, Janela, Ajuda**.

| Menu | Item | O que faz | Estado |
|---|---|---|---|
| Arquivo | Nova conexão… | Abre a página Conexões com o formulário de nova conexão | Ativo |
| | Novo script SQL (Ctrl+T), Abrir script… (Ctrl+O), Salvar, Salvar como… | Agem sobre o editor da sessão atual | Ativo com sessão |
| | Fechar aba (Ctrl+W), Atualizar, Preferências, Sair | Aba central, página atual, preferências, janela | Ativo |
| | Importar / Exportar | Já existem na grade da tabela; atalho global vem depois | Versão futura |
| Banco de Dados | Nova conexão | Página Conexões com o formulário | Ativo |
| | Conectar… | Página **Conectar**: lista das conexões para conectar ou gerenciar | Ativo |
| | Sessões | Página Sessões (sessões do servidor) | Ativo |
| | Desconectar | Fecha a sessão atual | Ativo com sessão |
| Editor SQL | Executar (Ctrl+Enter), Executar script (F5), Cancelar, próxima/anterior aba | Executam pela sessão ativa | Ativo com sessão |
| Ferramentas | Alertas, Auditoria, Backup, Comparar, Consultas, Histórico, IA - Inteligência Artificial, Modelo, Monitoramento, Tarefas, Transferir | Abrem a página | Ativo |
| Editar | Desfazer, Refazer, Recortar, Copiar, Colar, Selecionar tudo | Agem sobre o editor SQL ou caixa de texto com foco | Ativo |
| Navegar | Retroceder / Avançar (Alt+←/→), Ir para | Histórico de páginas e qualquer página | Ativo |
| Janela | Painel de navegação, Barras de ferramentas, Barra de status, Tela cheia (F11) | Mostra/oculta; vale entre execuções | Ativo |
| Ajuda | Teclas de atalho | Janela com todos os atalhos (`ShortcutCatalog`) | Ativo |
| | Sobre | Janela Sobre: logotipo, versão, desenvolvedor e LinkedIn, licença, website no idioma da interface e GitHub | Ativo |
| | Manual do usuário, Verificar atualizações | Previstos | Versão futura |

Itens ainda sem função ficam desabilitados com dica "Disponível em uma versão futura". A janela abre maximizada.

## 3. Barras de ferramentas

**Principal (topo):** nova conexão, conexões; novo/abrir/salvar script; executar e cancelar; retroceder, avançar, atualizar; histórico, auditoria, modelo, comparar, transferir; preferências. Cada botão tem dica e nome acessível.

**De contexto (rodapé):** botão **Tarefas** (mostra "Executando…" ou "Nenhuma operação em andamento"), barra de progresso indeterminada enquanto a sessão executa, conexão/servidor da sessão ativa e a **etiqueta do ambiente** (verde em desenvolvimento, vermelha em produção).

## 4. Barras de status

**Da janela:** esquerda: estado ("Pronto"/"Sem editor ativo"), linha e coluna do cursor, tamanho da seleção; direita: conector (dialeto) e codificação com quebra de linha (UTF-8 · LF/CRLF).

**Do editor de dados (abaixo dos resultados):** já existente por resultado: linhas, tempo, mensagens e erros; o botão de detalhes com estatísticas e histórico recente entra na próxima versão.

### Como cada item é monitorado

| Item | Fonte | Atualização |
|---|---|---|
| Linha/coluna, seleção | `IEditorDocument` da aba ativa | Temporizador de 300 ms (o documento não publica evento de cursor) |
| Codificação, fim de linha | `SqlEditorTabViewModel.Encoding` | Junto com o anterior |
| Conector/dialeto | Perfil da sessão | Ao trocar de página |
| Execução em andamento | `SessionWorkspaceViewModel.IsBusy` | Evento `PropertyChanged` |
| Ambiente | Perfil da sessão | Ao trocar de página |
| Linhas, tempo, erro | Resultado da execução | Ao fim de cada execução |

## 5. Área central

Painel de navegação: Início, Conexões, Sessões e as sessões abertas. As demais páginas abrem pelos menus, como abas com botão de fechar. Importar e exportar vivem na grade da tabela. Páginas que não cabem na altura têm barra de rolagem vertical (`PageScrollViewer` nas que preenchem a janela).

## 6. Temas e preferências

Preferências guardadas só neste computador (tabela `preferences`): **Tema**, **Idioma** (sistema, pt-BR, en; vale ao reabrir), painel de navegação, barras de ferramentas, barra de status e **Pasta de dados** (ADR-MDA-055; vale ao reabrir). A página só aplica em **Salvar**; **Cancelar** descarta. Os itens do menu Janela valem e são gravados na hora. Sugeridas para as próximas versões: fonte e tamanho do editor, realce, limite de linhas por página, confirmação ao fechar, caminho de clientes nativos (Db2).
