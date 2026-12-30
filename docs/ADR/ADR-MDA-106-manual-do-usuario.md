# ADR-MDA-106: manual do usuário dentro do aplicativo

- **Status:** Proposto (30/12/2026)
- **Requisitos:** EFT §29 (manual de usuário), RNF-MDA-015 (localização), RNF-MDA-011

## Contexto

O responsável pelo produto pediu um manual aberto pelo menu **Ajuda › Manual do usuário**, em janela própria, com sumário, todas as funcionalidades, capturas de tela e busca, nos seis idiomas da interface, com capturas e exemplos também no idioma.

## Decisão

1. O texto fica em `docs/manual/<idioma>/*.md`, um arquivo por capítulo, com os mesmos nomes e identificadores nos seis idiomas, e vai embutido em `Presentation.Resources`.
2. O formato é um subconjunto de Markdown lido por `ManualParser`, sem pacote novo. Não há HTML nem endereço externo: o que está fora do subconjunto é erro.
3. A janela (`UserManualWindow`) não é modal. A busca ignora maiúsculas e acentos pelas regras do idioma. F1 abre o manual; na janela, Ctrl+F, F3, Shift+F3 e Esc.
4. As capturas são geradas pelo próprio aplicativo sem tela (`ManualScreenshots`, um processo por idioma) sobre um banco SQLite de exemplo por idioma (`demo.sql`). Elas **não são versionadas**: o script grava em `artifacts/manual-img`, e o Desktop as copia para `manual/img` quando a pasta existe.
5. Um teste exige os seis idiomas com a mesma estrutura e que toda função do `ShortcutRegistry` esteja coberta por uma seção.

## Consequências

- O repositório não cresce com binários, mas quem compila sem rodar o script vê, no lugar de cada captura, o aviso de que ela não foi incluída. A publicação precisa rodar o script antes de empacotar.
- Telas que dependem de um servidor (sessões, monitoramento, depurador) ficam explicadas só em texto.
- Função nova na interface exige texto nos seis idiomas.
- As traduções foram feitas por IA e precisam de revisão de um falante.

## Alternativas descartadas

Pacote de Markdown (compatibilidade com o Avalonia 12 não comprovada), HTML em WebView ou no navegador (motor web e superfície de segurança para um texto simples) e capturas no Git (dezenas de megabytes reescritos a cada mudança de tela).
