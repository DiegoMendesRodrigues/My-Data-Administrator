# POC-01 — Editor SQL (ADR-MDA-001)

PoC isolada da solution (próprios `Directory.Build.props` e `Directory.Packages.props`, sem lock files). Não faz parte do build nem do CI do produto.

Compara dois candidatos no mesmo host Avalonia 12:
- **AvaloniaEdit 12 + TextMate** (nativo);
- **CodeMirror 6 em `NativeWebView`** (WebView2 no Windows; WPE/WebKitGTK no Linux), com ponte JSON tipada (`ready`, `textChanged`, `executeRequested`; mensagens desconhecidas rejeitadas), CSP restrita, navegação externa bloqueada e `ProcessTerminated` registrado.

## Como rodar

```powershell
cd poc/POC-01-editor/web
npm install
npm run build            # gera web/dist/editor.html (único arquivo, sem rede)
cd ../host
dotnet run -c Release    # janela de controle: escolher editor, abrir, carregar 1/10/20 MiB, completions, memória
dotnet run -c Release -- --bench   # mede abertura e carga de 10 MiB e grava bench-result.json
```

No Linux instale antes `libgtk-3-0 libwebkit2gtk-4.1-0 libsoup-3.0-0` (Debian/Ubuntu) ou `gtk3 webkit2gtk4.1 libsoup3` (Fedora); para o motor WPE, `libwpewebkit-2.0-1`. Registre `XDG_SESSION_TYPE` e o `AdapterInfo` que a janela imprime no log.

## Resultado automatizado (Windows 11, WebView2 159, 10 MiB / ~100 mil linhas)

| | Abrir editor | Carregar 10 MiB | Working set do processo (antes → depois) |
|---|---|---|---|
| AvaloniaEdit | 168 ms | 1,8 s (até renderizar) | 111 → 258 MiB |
| CodeMirror 6 / WebView2 | 394 ms | 1,9 s | 258 → 357 MiB (**não inclui** os processos `msedgewebview2`) |

Ressalvas: uma única execução, sem repetição; o segundo candidato parte de um working set maior (o primeiro não foi liberado); a memória do WebView2 fica em processos filhos e precisa ser somada à parte. Latência de digitação e rolagem não foram medidas.

## Ainda manual (não automatizável)

Orca/NVDA, IME (ibus/fcitx), teclas mortas e símbolos `! @ # $ %` em US e ABNT2, atalhos com foco no editor, sobreposição (botão "Menu/Flyout"), DPI 125%/150%, Linux em X11 e Wayland nas distros-alvo, recuperação ao matar o processo do WebView, AutomationPeer do AvaloniaEdit. Resultados vão para a seção Validação do ADR-MDA-001.
