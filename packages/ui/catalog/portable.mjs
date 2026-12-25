import { readFile, writeFile } from "node:fs/promises";

const root = new URL("../site/", import.meta.url);
const read = path => readFile(new URL(path, root), "utf8");
const entry = await read("index.html");
const script = entry.match(/<script\b[^>]* src="([^"]+)"[^>]*><\/script>/);
const sheet = entry.match(/<link\b[^>]*rel="stylesheet"[^>]* href="([^"]+)"[^>]*>/);
if (!script || !sheet) throw new Error("Missing catalog entry or stylesheet");
const [js, css] = await Promise.all([read(script[1]), read(sheet[1])]);
const single = entry
  .replace(sheet[0], () => "<style>" + css.replace(/<\/style/gi, "<\\/style") + "</style>")
  .replace(script[0], () => '<script type="module">' + js.replace(/<\/script/gi, "<\\/script") + "</script>");
await writeFile(new URL("gallery.html", root), single);
