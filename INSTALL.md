# Instalação

Como instalar o My Data Administrator **0.9.0** no Windows 11 e no Linux.

A release 0.9.0 ainda não foi publicada no GitHub e o aplicativo não está na Microsoft Store. Até lá, a instalação é feita a partir do código, como descrito aqui. Instaladores (EXE, DEB, RPM, AppImage) e assinatura de código estão decididos no [ADR-MDA-007](docs/ADR/ADR-MDA-007-empacotamento-assinatura-e-atualizacao.md), mas ainda não existem.

## Requisitos

| Item | Detalhe |
|---|---|
| Sistema | Windows 11 ou Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS ou Fedora, em x86-64 |
| Para compilar | [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (a versão está fixada em `global.json`) e Git |
| Para usar o aplicativo publicado | Nada de .NET: a publicação abaixo leva o runtime junto |

### Dependências no Linux

As senhas ficam no Secret Service (GNOME Keyring, KWallet ou KeePassXC), acessado pelo programa `secret-tool`. Sem ele, conexões com senha não podem ser salvas. A interface também precisa das bibliotecas gráficas do X11 e do `fontconfig`.

Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS e Zorin OS:

```bash
sudo apt install libsecret-tools libx11-6 libice6 libsm6 libfontconfig1
```

Fedora:

```bash
sudo dnf install libsecret libX11 libICE libSM fontconfig
```

A lista de pacotes ainda não foi conferida em uma máquina limpa de cada distribuição.

### Programas opcionais

| Para | É preciso |
|---|---|
| Git e projetos | Git 2.34 ou mais novo |
| IBM Db2 | IBM Data Server Driver, instalado por você (opção `client_path` da conexão) |
| ODBC | O driver ODBC do banco (no Linux, também o unixODBC) |
| Backup por programas do banco | `pg_dump`, `mysqldump`, `mariadb-dump`, `gbak`, `mongodump` ou `redis-cli`; no Windows o aplicativo oferece baixar o que faltar |
| IA (desligada por padrão) | Um servidor local, como o Ollama, ou uma conta no provedor escolhido |

## Obter o código

```bash
git clone https://github.com/DiegoMendesRodrigues/My-Data-Administrator.git
cd My-Data-Administrator
```

## Rodar sem instalar

```bash
dotnet restore MyDataAdministrator.sln
dotnet run --project src/Desktop/Desktop -c Release
```

## Publicar uma cópia para instalar

São três passos. O segundo publica o programa auxiliar usado pelo IBM Db2 e pelo ODBC, que o primeiro não inclui na pasta certa; o terceiro copia o arquivo de integridade que o aplicativo confere antes de iniciá-lo.

### Capturas do manual (opcional)

As imagens do manual não ficam no repositório. Para que apareçam no aplicativo publicado, gere-as antes (leva alguns minutos):

```powershell
.github/scripts/generate-manual-screenshots.ps1
```

No Linux:

```bash
bash .github/scripts/generate-manual-screenshots.sh
```

### Windows 11

No PowerShell, na pasta do repositório:

```powershell
$destino = "$env:LOCALAPPDATA\Programs\MyDataAdministrator"
dotnet publish src/Desktop/Desktop/Desktop.csproj -c Release -r win-x64 --self-contained true -o $destino
dotnet publish src/Hosts/ConnectorHost/ConnectorHost.csproj -c Release -r win-x64 --self-contained true -o "$destino\connector-host"
Copy-Item src/Hosts/ConnectorHost/bin/Release/net10.0/win-x64/host.sha256 "$destino\connector-host\"
```

Abra `MyDataAdministrator.exe` nessa pasta; crie um atalho se quiser. Sem assinatura de código, o Windows SmartScreen pode avisar na primeira execução.

### Linux

```bash
destino="$HOME/.local/opt/mydataadministrator"
dotnet publish src/Desktop/Desktop/Desktop.csproj -c Release -r linux-x64 --self-contained true -o "$destino"
dotnet publish src/Hosts/ConnectorHost/ConnectorHost.csproj -c Release -r linux-x64 --self-contained true -o "$destino/connector-host"
cp src/Hosts/ConnectorHost/bin/Release/net10.0/linux-x64/host.sha256 "$destino/connector-host/"
"$destino/MyDataAdministrator"
```

Para aparecer no menu de aplicativos, crie `~/.local/share/applications/mydataadministrator.desktop` trocando `SEU_USUARIO`:

```ini
[Desktop Entry]
Type=Application
Name=My Data Administrator
Exec=/home/SEU_USUARIO/.local/opt/mydataadministrator/MyDataAdministrator
Terminal=false
Categories=Development;Database;
```

A publicação foi testada no Windows (o aplicativo publicado abre). No Linux, estes comandos ainda não foram testados.

`dotnet publish` com `-r` regrava os arquivos `packages.lock.json`. Se for enviar alterações ao repositório, desfaça essas mudanças:

```bash
git checkout -- "*packages.lock.json"
```

## Dados locais

| Sistema | Pasta |
|---|---|
| Windows | `%LOCALAPPDATA%\MyDataAdministrator` |
| Linux | `~/.local/share/MyDataAdministrator` |

Ali ficam o banco local do aplicativo, os logs e os backups. A pasta pode ser trocada em **Arquivo** › **Preferências**, e a variável `MDA_DATA_DIR` vence a escolha. As senhas não ficam nela, e sim no cofre do sistema.

## Atualizar

Feche o aplicativo, atualize o código (`git pull`) e publique de novo em uma pasta vazia. Os dados são preservados. Antes de migrar o banco local, o aplicativo cria uma cópia `.bak`.

## Remover

1. No aplicativo, exclua as conexões se quiser apagar também as senhas do cofre do sistema.
2. Apague a pasta em que publicou e o atalho.
3. Se não quiser manter conexões, histórico e preferências, apague a pasta de dados.

## Problemas comuns

| Sintoma | O que verificar |
|---|---|
| Conexão com senha não salva no Linux | `secret-tool` instalado e cofre de senhas desbloqueado |
| Db2 ou ODBC: programa auxiliar não encontrado ou integridade recusada | A pasta `connector-host` e o arquivo `host.sha256` dentro dela (passos 2 e 3) |
| O aplicativo não abre | Os logs em `logs`, dentro da pasta de dados |

Falhas e dúvidas: [issues no GitHub](https://github.com/DiegoMendesRodrigues/My-Data-Administrator/issues). Vulnerabilidades: [SECURITY.md](SECURITY.md).
