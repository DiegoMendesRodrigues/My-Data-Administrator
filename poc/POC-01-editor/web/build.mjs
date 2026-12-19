import { build } from "esbuild";
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
const r = await build({ entryPoints: ["editor.js"], bundle: true, minify: true, format: "iife", write: false });
const js = r.outputFiles[0].text.replace(/<\/script/g, "<\\/script");
const html = `<!doctype html><html><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'">
<style>html,body{height:100%;margin:0}.cm-editor{height:100%}</style></head><body><script>${js}</script></body></html>`;
mkdirSync("dist", { recursive: true });
writeFileSync("dist/editor.html", html);
console.log("editor.html", (html.length / 1024).toFixed(0), "KiB");
