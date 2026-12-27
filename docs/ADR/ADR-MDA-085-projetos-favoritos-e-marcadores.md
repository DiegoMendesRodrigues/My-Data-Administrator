# ADR-MDA-085 — Projetos, favoritos e marcadores

| Campo | Valor |
|---|---|
| Status | **Aprovado** (27/12/2026) |
| Data | 2026-12-27 |
| Requisitos | RF-MDA-061; EFT §5.1, §5.2 e §22; RNF-MDA-003; propostos: RF-MDA-008, 017 e 027, CA-MDA-017 |
| Substitui | As tabelas `workspaces` e `workspace_items` do DADS §14.3, nunca criadas |

## Contexto

Hoje os scripts são arquivos soltos, os rascunhos e as tarefas salvas pertencem a uma conexão, e as conexões ficam no banco local com servidor e usuário. A EFT pede organização por projetos e favoritos e o versionamento dos artefatos do projeto. O projeto será publicado em repositórios, então o que está na pasta deve ser considerado público.

## Opções consideradas

1. **Tudo no SQLite.** Simples, mas não versiona (contraria o RF-MDA-061).
2. **Tudo na pasta, inclusive conexões**, como o DBeaver (`.dbeaver/data-sources.json`). Portátil, mas publica servidores e usuários, e cria uma segunda origem para os perfis e para as chaves do cofre.
3. **Pasta com artefatos e apelidos; o que é da máquina fica no SQLite.**

## Decisão

Opção 3.

- **Projeto é uma pasta do usuário** com `mda-project.json` (`formatVersion` 1), `Scripts/`, `Modelos/` e `Documentos/`. O arquivo tem o nome, os apelidos de conexão com o id do conector e o vínculo entre script e apelido. JSON determinístico, com caminhos relativos.
- **Nunca vão para a pasta:** servidor, usuário, banco, nome do perfil (salvo se digitado como apelido), ambiente, caminho absoluto, GUID local, favoritos e marcadores.
- **As conexões continuam globais.** `project_connections` liga o apelido ao `ConnectionId` nesta máquina, sempre por escolha do usuário.
- **Favorito** é um atalho para objeto do banco, pertence à conexão (`favorite_objects`) e aparece em todo projeto ligado a ela. **Marcador** é uma linha de script do projeto (`script_bookmarks`), com número e hash da linha, sem o texto.
- **Um projeto ativo por vez**, no painel esquerdo, em aba ao lado de Conexões. Sem projeto criado automaticamente: o aplicativo continua útil sem nenhum.
- **Script sem conexão** abre numa página de texto com o mesmo editor. Com conexão, usa as abas do workspace.
- A pasta de dados do aplicativo não pode ser projeto nem estar dentro de um.
- O acesso aos arquivos passa por uma só porta, `IProjectFileStore` (`Infrastructure/Projects`), com as regras do ADR-MDA-087.

## Consequências

- O projeto pode ser publicado sem revelar a infraestrutura, mas os scripts em si podem ter nomes, dados e segredos: ver o ADR-MDA-087.
- Quem clona precisa ligar cada apelido a uma conexão própria.
- Favoritos e marcadores não são compartilhados na v1. Renomear um objeto no banco quebra o favorito, que é avisado ao abrir.
- Mudança do arquivo fora do aplicativo pode deslocar marcadores: o hash reposiciona até 200 linhas; além disso, a posição é aproximada.
- Mais uma migration e um novo projeto de infraestrutura. Nenhum pacote.

## Validação

Ida e volta do JSON, limites e versão futura; teste que cria um projeto a partir de um perfil com servidor, usuário e senha conhecidos e procura esses textos na pasta; reposicionamento de marcadores; favorito aberto no banco certo com várias bases (ADR-MDA-072). PoC do editor em página sem sessão e da margem de marcadores com leitor de tela.
