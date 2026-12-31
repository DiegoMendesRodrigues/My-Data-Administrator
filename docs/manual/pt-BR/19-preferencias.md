# Preferências, atalhos e pasta de dados {#preferencias}

## Preferências {#janela-preferencias}
<!-- covers: preferences -->

**Arquivo** › **Preferências** abre uma janela própria.

![A janela de preferências](shot:preferences)

- **Tema**: **Seguir o sistema**, **Claro** ou **Escuro**.
- **Idioma**: **Seguir o sistema**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** ou **Français**. Vale ao reabrir.
- **Elementos visíveis**: painel, barras de ferramentas e barra de status.
- **Pasta de dados** (veja abaixo).
- **Modelos de código...** abre a janela de modelos.
- **Chaves de servidores SSH confiadas**: lista as chaves; **Remover chave** permite confiar em uma nova.

Tema, idioma e pasta só valem depois de **Salvar**. **Cancelar** descarta.

## Pasta de dados {#pasta-dados}

É onde ficam o banco local do aplicativo, os logs e os backups. O padrão é `%LOCALAPPDATA%\MyDataAdministrator` no Windows e `~/.local/share/MyDataAdministrator` no Linux.

Ao escolher outra pasta, o banco local é copiado para ela na próxima abertura; a antiga não é apagada. A pasta nova não pode ficar dentro da atual. Se ela já tiver um banco do aplicativo, ele será usado (suas conexões atuais não aparecerão nele). Se a pasta não for encontrada na abertura, o aplicativo não cria nada e oferece **Usar a pasta padrão**. A variável de ambiente `MDA_DATA_DIR` vence a escolha.

Senhas não ficam nessa pasta: estão no cofre do sistema. Os logs não registram senhas.

## Criptografia do banco local {#banco-cifrado}

O banco local do aplicativo (conexões, histórico, rascunhos e auditoria) é criptografado. A chave fica só no cofre de senhas do sistema. Na primeira abertura desta versão, o banco existente é convertido. **Faça antes uma cópia da pasta de dados** se não quiser depender só da conversão. Sem cofre disponível, o banco fica sem criptografia e a barra de status avisa. Se a chave se perder, o aplicativo não apaga nada e oferece começar um banco novo, guardando o antigo.

## Versões novas {#atualizacoes}
<!-- covers: checkUpdates -->

**Ajuda** › **Verificar atualizações** consulta a versão atual publicada no website do My Data Administrator e responde em uma janela: **Atualizado**, quando você já usa a versão atual, ou **Nova versão**, com o botão **Download da nova versão**, que abre o website. Nada é baixado nem instalado pelo aplicativo. Se a consulta falhar, o aviso aparece na barra de status. A consulta automática, uma vez por dia, vem desligada e é ligada em **Preferências**; ela só avisa na barra de status.

## Atalhos de teclado {#atalhos}
<!-- covers: shortcuts -->

**Ajuda** › **Teclas de atalho** lista todas as funções, por área.

![A janela de teclas de atalho](shot:shortcuts)

- **Alterar**: pressione a nova combinação (Esc cancela).
- **Remover**: tira o atalho.
- **Restaurar padrões**: volta ao original.

São aceitas as teclas F1 a F24 (sozinhas ou com Shift) e Ctrl ou Alt com outra tecla que o editor não use. Se a combinação já existe, o aplicativo pergunta se deve substituir. Atalhos marcados como **Fixo** pertencem ao editor, ao diagrama ou ao sistema. Várias funções não têm tecla padrão; você pode escolher uma. No Linux, o método de entrada (IBus) pode capturar algumas teclas, como a de gerar UUID.

## Limitações conhecidas {#limitacoes-conhecidas}

A acessibilidade do editor SQL com leitores de tela é limitada (não informa linha, caractere e seleção). Várias funções não foram verificadas em todos os bancos e sistemas; teste em um banco descartável antes de usar em produção.
