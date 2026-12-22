# Interface v1 — proposta e primeira versão

Referências: telas e informações do DBeaver Community e do DataGrip. Público: administradores de banco de dados. A janela abre direto na área de trabalho (menu, barras, área central com abas), sem tela inicial separada: a página **Início** é só a primeira aba.

## 1. Avaliação do rascunho de menus

O rascunho serve como base, com ajustes:

- **Aplica sem mudança:** Arquivo (Novo, Salvar, Salvar como, Fechar, Atualizar, Importar, Exportar, Preferências, Sair), Editar (Desfazer… Selecionar tudo), Banco de Dados (Nova conexão, Conectar, Desconectar), Janela (aparência, conexões) e Ajuda.
- **Adaptado:** "Nova conexão com URL JDBC" não existe aqui (os drivers são .NET, sem JDBC); vira o formulário de conexão. "Renomear" e "Propriedades" dependem de objetos selecionados no explorador e entram com o explorador na árvore lateral. "Imprimir" fica fora da v1.
- **Fora de escopo declarado:** "Gerar UUID", "Copiar avançado", múltiplos cursores (limitação conhecida do editor) e "Somente leitura" no menu (já é opção do perfil de conexão; o Security Engine decide).
- **Acrescentado:** menu **Navegar → Ir para** (todas as páginas) e **Retroceder/Avançar** com histórico de páginas; menu **Editor SQL** com executar instrução, executar script, cancelar e trocar de aba.

## 2. Menu superior (v1)

| Menu | Item | O que faz | Estado |
|---|---|---|---|
| Arquivo | Nova conexão… | Abre o formulário de nova conexão | Ativo |
| | Novo script SQL (Ctrl+T) | Nova aba de editor na sessão atual | Ativo com sessão |
| | Abrir script… (Ctrl+O) | Abre um `.sql` numa aba | Ativo com sessão |
| | Salvar / Salvar como… | Grava o script da aba | Ativo com sessão |
| | Fechar aba (Ctrl+W) | Fecha a aba da área central (sessão pergunta antes de perder alterações) | Ativo |
| | Atualizar | Recarrega a página atual | Ativo |
| | Importar / Exportar | Já existem na grade da tabela; atalho global vem depois | Versão futura |
| | Preferências | Abre a página de preferências | Ativo |
| | Sair | Fecha a janela | Ativo |
| Editar | Desfazer, Refazer, Recortar, Copiar, Colar, Selecionar tudo | Agem sobre o editor SQL ou caixa de texto com foco | Ativo |
| Navegar | Retroceder / Avançar (Alt+←/→) | Histórico das páginas visitadas | Ativo |
| | Ir para | Qualquer página (Início, Conexões, Histórico, Auditoria, Modelo, Comparar, Transferir, Preferências, Sobre) | Ativo |
| Editor SQL | Executar (Ctrl+Enter), Executar script (F5), Cancelar | Executam pela sessão ativa | Ativo com sessão |
| | Próxima / Anterior aba | Troca de aba do editor | Ativo com sessão |
| Banco de Dados | Nova conexão, Conectar…, Desconectar | Formulário, lista de conexões, fecha a sessão atual | Ativo |
| Janela | Painel de navegação, Barras de ferramentas, Barra de status | Mostra/oculta; vale entre execuções | Ativo |
| | Tela cheia (F11) | Alterna tela cheia | Ativo |
| Ajuda | Manual do usuário, Teclas de atalho, Verificar atualizações | Previstos | Versão futura |
| | Sobre | Página Sobre | Ativo |

Itens ainda sem função ficam desabilitados com dica "Disponível em uma versão futura".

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

Abas: Início, Conexões, uma aba por sessão aberta (editor SQL com várias abas internas, grade de resultados, explorador de objetos), Histórico, Auditoria, Modelo (diagrama ER), Comparar/Sincronizar, Transferir, Preferências e Sobre. Importar e exportar vivem na grade da tabela. Cada aba tem botão de fechar; o painel lateral de navegação pode ser ocultado.

## 6. Temas e preferências

Preferências guardadas só neste computador (tabela `preferences`): **Tema** (seguir o sistema, claro, escuro; aplicado na hora), painel de navegação, barras de ferramentas e barra de status visíveis. Sugeridas para as próximas versões: fonte e tamanho do editor, realce e idioma, limite de linhas por página, confirmação ao fechar, caminho de clientes nativos (Db2), retenção do histórico e da auditoria (já há telas próprias).
