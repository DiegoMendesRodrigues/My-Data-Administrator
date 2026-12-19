import { EditorView, basicSetup } from "codemirror";
import { EditorState, Compartment } from "@codemirror/state";
import { keymap } from "@codemirror/view";
import { sql } from "@codemirror/lang-sql";
import { autocompletion } from "@codemirror/autocomplete";

// Ponte JSON tipada: JS -> .NET via window.chrome.webview.postMessage (WebView2) ou equivalente.
function post(msg) {
  const s = JSON.stringify(msg);
  if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(s);
  else if (window.webkit && window.webkit.messageHandlers && window.webkit.messageHandlers.avalonia)
    window.webkit.messageHandlers.avalonia.postMessage(s);
  else if (window.invokeCSharpAction) window.invokeCSharpAction(s);
}

let completions = [];
const readOnly = new Compartment();
const runKeys = keymap.of([
  { key: "Ctrl-Enter", run: () => { post({ v: 1, type: "executeRequested" }); return true; } },
  { key: "F5", run: () => { post({ v: 1, type: "executeRequested" }); return true; } },
]);
const view = new EditorView({
  parent: document.body,
  state: EditorState.create({
    doc: "",
    extensions: [
      runKeys, basicSetup, sql(), readOnly.of(EditorState.readOnly.of(false)),
      autocompletion({ override: [ctx => {
        const w = ctx.matchBefore(/\w*/);
        if (!w || (w.from === w.to && !ctx.explicit)) return null;
        return { from: w.from, options: completions };
      }] }),
      EditorView.updateListener.of(u => { if (u.docChanged) post({ v: 1, type: "textChanged", length: u.state.doc.length }); }),
    ],
  }),
});

window.mda = {
  setText: t => view.dispatch({ changes: { from: 0, to: view.state.doc.length, insert: t } }),
  getText: () => view.state.doc.toString(),
  setCompletions: j => { completions = JSON.parse(j); },
  setReadOnly: b => view.dispatch({ effects: readOnly.reconfigure(EditorState.readOnly.of(b)) }),
  ping: () => "pong",
};
post({ v: 1, type: "ready" });
