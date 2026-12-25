# ADR-MDA-061: Download das ferramentas de backup

- Status: Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: o pacote do MySQL é conferido só por MD5 e nenhum pacote real foi baixado.
- Data: 23/12/2026
- Altera em parte: ADR-MDA-059 (item "sem programa embutido nem download")
- Requisitos: RF-MDA-054, RNF-MDA-004, RNF-MDA-014

## Contexto

O responsável pelo produto pediu que o aplicativo consiga baixar as ferramentas necessárias ao backup. O ADR-MDA-059 não previa download.

## Decisão

1. O download só acontece por ação do usuário na página Backup, depois de ver produto, versão, origem, tamanho e licença.
2. O catálogo é fixo no código, com URL HTTPS, tamanho e hash. Não há manifesto remoto: versão nova chega com versão nova do aplicativo.
3. O hash é SHA-256, conferido com o publicado pelo fabricante. A Oracle só publica MD5 (e assinatura GPG): o pacote do MySQL usa MD5, com endereço e tamanho fixos. Trocar por SHA-256 quando alguém o calcular a partir de um arquivo conferido por GPG.
4. Só redirecionamentos HTTPS (até cinco). Arquivo diferente do esperado é apagado.
5. Do ZIP saem apenas os programas, as DLLs ao lado deles e os plugins do cliente, em `<dados>/tools/<produto>/<versão>`; nada é instalado no sistema. `tool.sha256` guarda o hash dos arquivos, e uma pasta que mudou deixa de ser usada.
6. Ordem de busca: pasta indicada pelo usuário, ferramentas baixadas, `PATH`, `Program Files`.
7. Auditoria `tools.download`, sem texto.
8. Somente Windows x64. No Linux os programas vêm do gerenciador de pacotes da distribuição. Redis e Valkey não têm programa oficial para Windows.

## Consequências

- O aplicativo não redistribui os programas: o usuário os obtém do fabricante, sob a licença dele.
- O `tool.sha256` detecta troca acidental, não um programa malicioso com os mesmos direitos do usuário.
- A lista de arquivos de cada ZIP real **não foi verificada**: nenhum pacote foi baixado no desenvolvimento. O primeiro download de cada um é item de aceite manual (dependências como o Visual C++ Redistributable inclusive).
