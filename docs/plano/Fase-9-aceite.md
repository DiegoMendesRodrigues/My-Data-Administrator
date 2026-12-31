# Fase 9: aceite

**Estado:** automatizado no CI; o aceite manual **não foi feito**.

## Coberto por testes ou pelo CI

| Item | Onde |
|---|---|
| Banco local cifrado: criação, migração, interrupção, sem cofre, chave perdida | `LocalDatabaseProtectionTests` |
| Publicação autocontida, manifesto do host, bibliotecas nativas | `--check-installation` no workflow `release.yml` |
| Instalar, atualizar e desinstalar no Windows, preservando os dados | `release.yml`, job Windows |
| Instalar DEB e RPM; abrir AppImage e tarball com a checagem | `release.yml`, contêineres |
| Aviso de versão nova: desligado por padrão, anônimo | `UpdateCheckUseCasesTests`, `ReleaseFeedClientTests` |
| Botões só com ícone têm nome para leitor de tela | `AccessibilityNameTests` |

## Depende de uma pessoa

- [ ] Instalar, atualizar e desinstalar em uma máquina Windows 11 limpa.
- [ ] Ajuda > Verificar atualizações no aplicativo instalado: janelas Atualizado e Nova versão, botão de download e falha sem rede.
- [ ] Instalar e abrir a interface em cada distribuição Linux da EFT, em X11 e Wayland, com o cofre do sistema.
- [ ] Conferir a conversão do banco local já usado (com cópia prévia da pasta de dados).
- [ ] Aceites manuais das Fases 3, 4, 6, 7, 8, 10, 11, 12, 13, 14 e 15.
- [ ] Db2 além do contrato, SingleStore, serviços gerenciados, GitHub e provedores de IA reais.
- [ ] Revisar a licença FUTC da Oracle (dono: responsável pelo produto).
- [ ] Permissão para usar os nomes e logotipos dos bancos.
- [ ] Certificado de assinatura (SignPath ou outro) e chave GPG dos pacotes Linux.
- [x] Enviar o material à Microsoft Store (31/12/2026, como MSIX, produto 9P3MJMSP6B92; complemento do ADR-MDA-007).
- [ ] Confirmar a certificação e instalar a versão da Store em uma máquina (o MSIX não foi instalado antes do envio).
