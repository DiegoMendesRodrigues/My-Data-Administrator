# Instalação

Como instalar o My Data Administrator **0.9.0** no Windows 11 e no Linux.

Os instaladores ficam na [página de versões](https://github.com/DiegoMendesRodrigues/My-Data-Administrator/releases/latest). Eles não são assinados. A versão da [Microsoft Store](https://apps.microsoft.com/detail/9P3MJMSP6B92) depende da certificação da Microsoft; nela, desinstalar o aplicativo apaga também os dados locais. Também é possível compilar a partir do código.

## Instalar pelo pacote

| Sistema | Arquivo da release | Como instalar |
|---|---|---|
| Windows 11 | `-win-x64-setup.exe` | Execute. Instala para o usuário ou para a máquina. O SmartScreen avisa porque não há assinatura |
| Windows 11 (sem instalar) | `-win-x64-portable.zip` | Extraia e abra `MyDataAdministrator.exe` |
| Debian, Ubuntu e derivados | `-linux-x64.deb` | `sudo apt install ./arquivo.deb` |
| Fedora | `-linux-x64.rpm` | `sudo dnf install ./arquivo.rpm` |
| Outros Linux | `.AppImage` ou `.tar.gz` | `chmod +x` e execute o AppImage, ou extraia o tarball |

Confira o arquivo com `SHA256SUMS`, na mesma página. Com o GitHub CLI, `eng/release/verify.ps1 -File <arquivo>` confere também a atestação de origem. Os instaladores foram testados só no CI, não em máquinas de usuário.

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

## Publicar uma cópia a partir do código

Com o PowerShell 7 (Windows ou Linux), um comando publica o aplicativo autocontido, já com o programa auxiliar usado pelo IBM Db2 e pelo ODBC:

```powershell
./eng/release/publish.ps1 -Rid win-x64
```

No Linux use `-Rid linux-x64`. A saída fica em `artifacts/publish/<plataforma>`. Para conferir se a cópia está inteira:

```powershell
./artifacts/publish/win-x64/MyDataAdministrator.exe --check-installation
```

As imagens do manual não ficam no repositório. Para que apareçam no aplicativo, gere-as antes com `.github/scripts/generate-manual-screenshots.ps1` (ou `.sh` no Linux). Os instaladores são montados por `eng/packaging/windows/build.ps1` (precisa do Inno Setup 7) e `eng/packaging/linux/build.sh`.

## Dados locais

| Sistema | Pasta |
|---|---|
| Windows | `%LOCALAPPDATA%\MyDataAdministrator` |
| Linux | `~/.local/share/MyDataAdministrator` |

Ali ficam o banco local do aplicativo (cifrado; a chave fica no cofre do sistema), os logs e os backups. A pasta pode ser trocada em **Arquivo** › **Preferências**, e a variável `MDA_DATA_DIR` vence a escolha. As senhas não ficam nela, e sim no cofre do sistema.

## Atualizar

**Ajuda > Verificar atualizações** diz se há uma versão nova. Feche o aplicativo e instale a versão nova por cima (ou publique de novo). Ao atualizar de uma cópia compilada antes da 0.9.0, copie a pasta de dados: o banco local é convertido para cifrado na primeira abertura. Os dados são preservados. Antes de migrar o banco local, o aplicativo cria uma cópia `.bak`.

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
