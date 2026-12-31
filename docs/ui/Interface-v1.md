# Interface v1 — proposta e primeira versão

Referências: telas e informações do DBeaver Community e do DataGrip. Público: administradores de banco de dados. A janela abre direto na área de trabalho (menu, barras, área central com abas), sem tela inicial separada: a área central começa vazia.

## 1. Avaliação do rascunho de menus

O rascunho serve como base, com ajustes:

- **Aplica sem mudança:** Arquivo (Novo, Salvar, Salvar como, Fechar, Atualizar, Importar, Exportar, Preferências, Sair), Editar (Desfazer… Selecionar tudo), Banco de Dados (Nova conexão, Conectar, Desconectar), Janela (aparência, conexões) e Ajuda.
- **Adaptado:** "Nova conexão com URL JDBC" não existe aqui (os drivers são .NET, sem JDBC); vira o formulário de conexão. "Renomear" e "Propriedades" dependem de objetos selecionados no explorador e entram com o explorador na árvore lateral. "Imprimir" fica fora da v1.
- **Fora de escopo declarado:** "Copiar avançado" e "Somente leitura" no menu (já é opção do perfil de conexão; o Security Engine decide). "Gerar UUID" e os múltiplos cursores, fora na proposta, foram acrescentados depois.
- **Acrescentado:** menu **Navegar → Ir para** (todas as páginas) e **Retroceder/Avançar** com histórico de páginas; menu **Editor SQL** com executar instrução, executar script, cancelar e trocar de aba.

## 2. Menu superior (v1)

A ordem é: **Arquivo, Banco de Dados, Editor SQL, Ferramentas, Editar, Navegar, Janela, Ajuda**.

| Menu | Item | O que faz | Estado |
|---|---|---|---|
| Arquivo | Nova conexão… | Abre só o formulário de nova conexão | Ativo |
| | Novo script SQL (Ctrl+T), Abrir script… (Ctrl+O), Salvar, Salvar como… | Agem sobre o editor da sessão atual | Ativo com sessão |
| | Fechar aba (Ctrl+W), Atualizar, Preferências, Sair | Aba central, página atual, preferências, janela | Ativo |
| | Importar / Exportar | Já existem na grade da tabela; atalho global vem depois | Versão futura |
| Banco de Dados | Nova conexão | Abre só o formulário; salvar ou cancelar leva a Conectar | Ativo |
| | Conectar… | Página **Conectar**: lista das conexões para conectar ou gerenciar | Ativo |
| | Sessões | Página Sessões (sessões do servidor) | Ativo |
| | Desconectar | Fecha a sessão atual | Ativo com sessão |
| Editor SQL | Executar (Ctrl+Enter), Executar script (F5), Cancelar, próxima/anterior aba | Executam pela sessão ativa | Ativo com sessão |
| Ferramentas | Alertas, Auditoria, Backup, Comparar, Consultas, Histórico, IA - Inteligência Artificial, Modelo, Monitoramento, Buscar no banco…, Transferir | Abrem a página | Ativo |
| | Gerar dados fictícios… | Gera linhas para a tabela escolhida | Ativo quando há tabela e sessão que permita |
| | Gerar UUID (Ctrl+Shift+U) | Escreve no campo, editor ou célula | Ativo |
| Editar | Desfazer, Refazer, Recortar, Copiar, Colar, Selecionar tudo | Agem sobre o editor SQL ou caixa de texto com foco | Ativo |
| Navegar | Retroceder / Avançar (Alt+←/→), Ir para | Histórico de páginas e qualquer página | Ativo |
| Janela | Painel de navegação, Barras de ferramentas, Barra de status, Tela cheia (F11) | Mostra/oculta; vale entre execuções | Ativo |
| Ajuda | Teclas de atalho | Janela **Teclas de atalho**: escolher, remover e restaurar o atalho de cada função | Ativo |
| | Sobre | Janela Sobre: logotipo, versão, desenvolvedor e LinkedIn, licença, website no idioma da interface e GitHub | Ativo |
| | Manual do usuário (F1) | Janela do manual no idioma da interface | Ativo |
| | Verificar atualizações | Consulta `version.php` no website e responde nas janelas Atualizado ou Nova versão; nada é baixado (ADR-MDA-007) | Ativo |

Itens ainda sem função ficam desabilitados com dica "Disponível em uma versão futura". A janela abre maximizada.

## 3. Barras de ferramentas

**Principal (topo):** nova conexão, conexões; novo/abrir/salvar script; executar e cancelar; retroceder, avançar, atualizar; histórico, auditoria, modelo, comparar, transferir; preferências. Cada botão tem dica e nome acessível.

**De contexto (rodapé):** barra de progresso indeterminada enquanto a sessão executa, conexão/servidor da sessão ativa e a **etiqueta do ambiente** (verde em desenvolvimento, vermelha em produção).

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

## 5. Área central e painel Conexões

Não há tela inicial. À esquerda fica o painel **Conexões** (filtro por nome e árvore); a área central começa vazia, com os atalhos principais. As demais páginas abrem pelos menus, como abas. Uma aba em que o usuário não clicou nem digitou fecha quando outra abre (o Retroceder leva de volta); sessões nunca fecham sozinhas. **Banco de Dados → Conectar** abre a lista das conexões com o filtro.

**Árvore.** Grupos, conexões (ponto verde quando conectada) e, abaixo de cada conexão aberta, os objetos em pastas: Tabelas, Views, Views materializadas, Coleções, Índices, Funções, Procedimentos, Sequências, Triggers; por tabela, Colunas (ícone por tipo), Chaves estrangeiras, Chaves, Índices e Triggers. Expandir uma conexão fechada conecta. PostgreSQL, SQL Server, Oracle, Db2, DuckDB e os gerenciados deles põem os esquemas numa pasta **Esquemas** (um único esquema abre junto com a conexão); nos demais, um banco com um só esquema mostra as pastas direto. No esquema ou banco, a pasta que o conector declara ler aparece mesmo vazia; as demais só com objetos. Cada contêiner mostra até 10.000 objetos e avisa quando há mais (ADR-MDA-070). A pasta **Índices** do esquema (ou do banco) lista os índices de todas as tabelas como "índice (tabela)" e só lê quando é aberta; o mesmo vale para **Tipos de dados** e **Funções agregadas**; o filtro encontra o que já foi lido. A pasta **Tabelas estrangeiras** reúne tabelas externas, que não se renomeiam, esvaziam, excluem, editam nem recebem importação ou colagem. **Ficaram para depois:** Referências e a pasta de triggers do esquema.

**Editor e resultados.** Botões verticais à esquerda (executar, cancelar, abrir, salvar, salvar como, propriedades, assistente, fechar sessão), editor em cima e resultados embaixo com divisor ajustável. Na grade: ícone do tipo por coluna, número da linha, visões **Grade, Texto e Registro** (somente leitura), painel **Valor** (sempre visível) e barra inferior (recarregar, edição, paginação, exportação). Propriedades, DDL e ações de tabela ficam num painel lateral.

**Conexão.** Nova conexão e edição abrem uma janela própria: passo 1 escolhe o tipo de banco; passo 2 tem as abas Principal, Avançado e Propriedades do driver (só as opções que o conector declara) e os botões **Testar** (não grava nada), Voltar, Concluir e Cancelar. Os conectores usam os logotipos oficiais dos fabricantes (ver [Logotipos-dos-bancos.md](Logotipos-dos-bancos.md)); túnel SSH não existe.

**Barra de status.** À direita: fuso horário, idioma, gravável ou somente leitura, conector e codificação.

### 5.1 Teclas de atalho

As funções ficam no `ShortcutRegistry`; as escolhas do usuário, na tabela `preferences` (`shortcuts.overrides`), e só as teclas diferentes do padrão. Aceitam-se F1 a F24 (sozinhas ou com Shift) e Ctrl ou Alt com letra, número ou tecla nomeada; recusam-se as que o editor usa e Ctrl+Alt com tecla imprimível (AltGr). Teclas já usadas pedem confirmação. São **fixas**: Alt+F4, Desfazer/Refazer/Recortar/Copiar/Colar/Selecionar tudo, localizar (Ctrl+F, F3, Shift+F3) e as do diagrama ER. A `MainWindow` trata todos os atalhos antes do controle com foco; executar e sugerir só valem com o foco no editor SQL.

**Pastas do servidor (ADR-MDA-071).** Abaixo da conexão aberta: **Bancos de dados**, os demais objetos do banco, **Informações do sistema** e **Administrar** (Tarefas, Gerenciador de sessões, Gerenciador de bloqueios e jobs do servidor). Duplo clique num objeto, ou "Propriedades", abre a janela com propriedades, definição e ações; "Novo..." no menu da pasta cria. A ação mostra o script e só roda depois de "Executar". Tarefas salvas guardam um script ou um caminho de backup e nunca rodam sozinhas.

## 6. Temas e preferências

Preferências guardadas só neste computador (tabela `preferences`): **Tema**, **Idioma** (sistema, pt-BR, en; vale ao reabrir), painel de navegação, barras de ferramentas, barra de status e **Pasta de dados** (ADR-MDA-055; vale ao reabrir). A página só aplica em **Salvar**; **Cancelar** descarta. Os itens do menu Janela valem e são gravados na hora. Sugeridas para as próximas versões: fonte e tamanho do editor, realce, limite de linhas por página, confirmação ao fechar, caminho de clientes nativos (Db2).

## Ajustes de 22/12/2026

- Painel Conexões e área central são dois quadros separados, com divisor arrastável.
- Abas centrais compactas, com ícone de conexão ou ferramenta; as páginas não repetem o nome como título.
- Toda aba e painel aberto tem **×**; sem abas a área central fica vazia, e sem resultados o editor ocupa a altura toda.
- Preferências abre em janela própria.
- Se os dados de uma tabela não carregam, a área mostra só o motivo e **Tentar de novo**.
- A aba de propriedades do driver só aparece quando o conector tem opções.
- A sessão é mantida viva e reaberta quando cai (ADR-MDA-056).

## Botões e largura das telas (22/12/2026)

- **Backup**: escolhe-se a conexão e clica-se em "Fazer backup..." ou "Restaurar de um arquivo..."; o seletor de arquivo ou pasta abre em seguida e a confirmação mostra o comando sob "Ver o comando que será executado". Só o caminho do servidor (SQL Server) é digitado. Quando o backup usa um programa do banco, ele é procurado no `PATH` e nas pastas de instalação em "Program Files"; se não for achado, a tela pede a pasta. Conexão sem backup mostra o motivo.
- **Tabelas**: o clique direito na pasta Tabelas traz Editor SQL, Criar nova tabela (Alt+Insert), Ver todas as tabelas, Filtro (vale enquanto a sessão estiver aberta) e Atualizar (F5 com o foco no painel).
- **Nova tabela** (ADR-MDA-060): cabeçalho, abas Colunas, Chaves, Chaves estrangeiras, Índices, Referências, Triggers, DDL e Virtual, e rodapé. Tipos, colunas e tabela de destino são escolhidos em listas; nomes, comprimentos e a chave são sugeridos; o DDL se atualiza sozinho e o que falta preencher aparece abaixo. Salvar mostra o DDL e pede confirmação. Os itens virtuais ainda não são guardados.
- **Filtro aplicado**: a pasta Tabelas e o painel Conexões mostram um ícone e a contagem, por exemplo (3 de 5).
- **Ferramentas de backup** (ADR-MDA-061): quando o programa falta, a página Backup oferece baixá-lo do fabricante, depois de confirmar.
- **Menus**: todo item tem ícone. O clique direito numa conexão traz Editor SQL (Ctrl+E), Nova conexão, Editar conexão (F4), Filtro (escolhe as conexões exibidas no painel; a escolha é gravada e conexões abertas continuam visíveis), Conectar (Ctrl+Shift+C), Desconectar, Testar, Duplicar e Excluir. Com uma conexão selecionada no painel, Ctrl+E e Ctrl+Shift+C agem sobre ela.
- Todo botão das telas Nova conexão, Conectar, Sessões, Preferências, Alertas, Auditoria, Backup, Comparar, Consultas, Histórico, IA, Modelo, Monitoramento, Transferir, Teclas de atalho e Sobre tem o retângulo cinza do tema (a ação principal em azul) e um ícone, posto por `services:ButtonIcon.Name="..."` (ícone de `Assets/Icons.axaml`; o texto continua sendo o conteúdo do botão). Exceção: o botão do LinkedIn, que já é o próprio logotipo.
- Campos e listas ocupam a largura da tela: linhas de rótulo e campo são grades com colunas proporcionais, sem largura máxima nas páginas.

## Área de resultados (22/12/2026, ADR-MDA-057)

- Painel Conexões: 250 px de largura inicial; a seta no canto superior direito oculta, e a seta na borda reexibe.
- Cabeçalho: o comando que gerou as linhas e os botões "Remover todos os filtros" e "Personalizar filtros"
  (janela com nome, posição, visível, fixada, ordem, critério e valor; "Aplicar" e "Cancelar").
- Esquerda: abas verticais Grade, Texto e Registro. Direita: painel Valor, sempre visível, com aba, botão Salvar e divisória ajustável.
- Grade compacta (fonte 12, linhas alternadas, número da linha e ícone do tipo da coluna).
- Rodapé: Atualizar, Salvar, Cancelar, Editar célula, Adicionar, Duplicar e Excluir linha, Colar células,
  Primeira, Anterior, Próxima e Última linha, Exportar dados e tamanho do conjunto de resultados (200).
  Numa tabela aberta, "Próxima linha" no fim da página lê a página seguinte.
- Duplo clique numa célula leva o valor ao painel Valor; Enter aplica, Esc desfaz; "Salvar" grava no banco.
- O formulário da linha tem "Salvar alterações", que grava na hora (em produção ainda pede confirmação). Excluir pergunta numa
  janela e, confirmado, apaga só aquela linha, sem segunda pergunta. Há barra de progresso ao salvar e ao excluir.
- Caixa de aviso com borda azul e ícone na cor do menu; títulos de seção com linha azul; "Sessão ativa:" no rodapé.
- Atalhos: Conectar Ctrl+Shift+C, Sessões Ctrl+Shift+E, Cancelar execução Esc (fixo).
- Traços azuis de 2 px nas caixas de aviso e sob todos os títulos de seção; o formulário da linha tem rolagem vertical.
- Sessões: a sessão do próprio aplicativo aparece marcada (não pode ser encerrada); sem permissão para ler bloqueios, a lista
  de sessões continua e a área de bloqueios explica o motivo.
- Alertas: o histórico é uma tabela (data e hora, métrica, o que aconteceu, valor medido).
- Auditoria e Histórico mostram 50 registros por página, com Anterior e Próxima.
- A grade de uma tabela aberta não repete o nome que já está na aba.
  O botão "Editar a tabela de origem" deixou de existir.

## Mensagens, avisos e apoio ao usuário (22/12/2026)

- Resultado de uma ação (salvo, excluído, aplicado, exportado, transferido, falha) abre uma janela (`UserNotices` e
  `MessageWindow`). Validação de formulário, progresso, contagem de linhas e o texto de cada área continuam na própria tela.
- Cada área central abre com uma caixa de aviso (`NoticeBox`): ícone da área num círculo e uma frase por linha.
  As áreas centrais usam fonte 12 e mais 10 px de margem à esquerda; os botões têm ícone.
- Barra de progresso em "Abrir dados", na exportação e na transferência.
- Monitoramento: cada gráfico explica a métrica, mostra mínimo, média e máximo, valores e horários nos eixos, a linha
  da média e o valor do ponto sob o mouse.
- O agendamento de tarefas e o botão "Tarefas" do rodapé foram removidos (ADR-MDA-047).
- Ferramentas, "Gerar UUID" (Ctrl+Shift+U; no Linux com IBus a tecla pode ser capturada pelo método de entrada):
  escreve no campo, no editor ou na célula onde o usuário estava; sem lugar, copia para a área de transferência.
- Novo editor SQL: Ctrl+E (antes Ctrl+T); sem conexão aberta, leva à lista de conexões.
- Datas digitadas na edição seguem o formato AAAA-MM-DD; a notação dia/mês é recusada em vez de adivinhada.

## Menus da tabela e das pastas (23/12/2026, ADR-MDA-062)

A tabela oferece Gerar SQL, Copiar (Ctrl+C), Colar (Ctrl+V), Renomear (F2) e Excluir tabela (Delete). As pastas oferecem Editor
SQL, criar, visualizar, filtros, limpar filtros, abrir dados e atualizar. "Limpar Filtros" também está na conexão e em Tabelas.
O painel Propriedades foi removido. A tabela também oferece Editar Colunas, Chaves, Chaves Estrangeiras, Referências, Índices
e Triggers, e Esvaziar tabela.

## Menus, vacuum e modelos de código (24/12/2026)

- Menu de contexto da célula do resultado: inclui "Limpar Filtros" e "Exportar dados...".
- Preferências: o idioma mostra a bandeira (ou o globo, para "do sistema"); o botão "Modelos de código..." abre a janela dos modelos.
- Painel Conexões: 10 px de folga depois do último item; "Vacuum de tabela" no menu da tabela e "Vacuum do banco de dados" no da conexão.
- Editor SQL: as abas dos scripts e o botão "+" têm 30 px de altura. Abreviação + Tab, ou Ctrl+Espaço, escreve um modelo; Tab passa de um campo ao outro.
- Menu Editor SQL, "Modelos de código...": lista os seus modelos e os prontos, com Novo, Duplicar, Salvar, Excluir, Importar e Exportar. Os prontos só podem ser desativados ou copiados.
- Página Consultas: avisa quando o plano é cortado nas primeiras 5.000 linhas.
- Plano em árvore (ADR-MDA-066): "Explicar plano" (menu Editor SQL, menu do editor e Ctrl+Shift+P) abre a aba "Plano" com a árvore das etapas, os detalhes da selecionada e o texto original; a página Consultas usa a mesma visão. A instrução nunca é executada.
- Vários cursores no editor: Ctrl+Shift+D (próxima ocorrência), Ctrl+Shift+L (todas), Ctrl+Alt+clique (acrescentar), Esc (voltar a um) e Alt+Shift+setas ou Alt+arrastar (coluna).
- Script com :nome ou ${nome}: ao executar, a janela "Valores do script" pede cada campo e mostra o SQL resultante das variáveis (ADR-MDA-067).
- Na aba do plano: "Gráfico" (caixas), "Guardar para comparar" e "Comparar com o guardado".
- Na aba do plano de uma leitura (menos no SQLite): "Executar e medir" pergunta antes (aviso forte em produção), pode ser cancelado e mostra linhas e tempo reais.
- A barra lateral do editor também tem o botão "Explicar plano".
- Página Consultas: sem permissão para as estatísticas do servidor, explica na própria página, sem janela de erro.
- Pasta "Segurança" em cada conexão aberta de PostgreSQL, SQL Server, MySQL e MariaDB (ADR-MDA-069): Usuários e Papéis; o duplo clique abre a aba com atributos, papéis e privilégios. O menu da pasta cria usuário ou papel. Cada campo tem título e explicação, e só aparece o que vale para o banco e o tipo de conta (PUBLIC é somente leitura). "Salvar" mostra o SQL (senhas mascaradas) e "Aplicar" grava; "Cancelar" descarta.

## Ferramentas de dados (26/12/2026, Fase 11)

- **Buscar no banco** (menu Ferramentas e menu da conexão ou do banco): abas Objetos e Dados; a busca usa sessão própria e o duplo clique abre o objeto ou a tabela filtrada.
- **Transferir:** modos "Uma tabela" e "Várias tabelas"; "Transferir tabelas..." no menu da tabela e das pastas de tabelas. Mostra o plano de soluções e o DDL, pede uma confirmação e salva o relatório em TXT, CSV ou XLSX.
- **Comparar:** abas de estrutura e de dados; "Comparar dados com..." no menu da tabela. "Sincronizar destino" vai num só sentido, com excluir desmarcado.
- **Gerar dados fictícios:** menu da tabela e menu Ferramentas; janela em etapas, com prévia, confirmação e relatório.
- **Grade:** "Agrupar e calcular..." e "Gráfico..." no rodapé e no menu da célula; o menu da célula traz também "Salvar valor como..." e "Mapa".
- **Painel Valor:** texto, JSON e XML formatados, hexadecimal, imagem (ajustar e zoom) e "Salvar como".
- **Mapa:** visão do resultado com coluna espacial (ou latitude e longitude), com pan e zoom e seleção ligada à grade.
- **MongoDB e Redis:** "Novo documento..." na coleção e "Nova chave..." no banco lógico; no menu da célula, editar, duplicar e excluir documento, editar chave, definir expiração e excluir chave. Aparecem só onde a edição é permitida, sempre com confirmação.
- **Barra de progresso e mensagens:** operações longas mostram o painel de progresso com Cancelar; o resultado abre janela com ícone de sucesso, falha ou aviso.
- **Atalhos:** "Buscar no banco", "Gerar dados fictícios", "Agrupar e calcular o resultado", "Gráfico do resultado", "Salvar valor como" e "Ver no mapa" estão na janela Teclas de atalho, sem tecla padrão.
