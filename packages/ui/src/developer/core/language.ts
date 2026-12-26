/** 从文件名认语言，以及语言给人看的名字。 */
import { splitPath } from "./text.ts";

const BY_NAME: Record<string, string> = {
  dockerfile: "dockerfile", containerfile: "dockerfile", makefile: "make", ".gitignore": "shell", ".env": "shell",
  ".bashrc": "shell", ".zshrc": "shell", ".editorconfig": "ini", "go.mod": "go", gemfile: "ruby", rakefile: "ruby", jenkinsfile: "java",
  ".profile": "shell", ".gitattributes": "shell", ".dockerignore": "shell", ".npmrc": "ini", ".gitconfig": "ini",
};

const BY_EXTENSION: Record<string, string> = {
  js: "jsx", mjs: "javascript", cjs: "javascript", jsx: "jsx", ts: "typescript", mts: "typescript", cts: "typescript",
  tsx: "tsx", json: "json", jsonc: "json", json5: "json", webmanifest: "json", css: "css", scss: "css", less: "css",
  html: "html", htm: "html", xml: "xml", svg: "html", vue: "html", svelte: "html", xaml: "xml", axaml: "xml",
  csproj: "xml", props: "xml", targets: "xml", slnx: "xml", resx: "xml", plist: "xml", md: "markdown",
  markdown: "markdown", mdx: "markdown", yml: "yaml", yaml: "yaml", toml: "toml", ini: "ini", cfg: "ini", conf: "ini",
  lock: "yaml", diff: "diff", patch: "diff", cs: "csharp", csx: "csharp", java: "java", kt: "kotlin", kts: "kotlin",
  swift: "swift", go: "go", rs: "rust", c: "c", h: "c", cc: "cpp", cpp: "cpp", cxx: "cpp", hpp: "cpp", hh: "cpp",
  php: "php", py: "python", pyi: "python", pyw: "python", rb: "ruby", sh: "shell", bash: "shell", zsh: "shell",
  ps1: "powershell", psm1: "powershell", psd1: "powershell", sql: "sql", scala: "scala", sc: "scala", dart: "dart",
  proto: "proto", zig: "zig", pl: "perl", pm: "perl", r: "r", ex: "elixir", exs: "elixir", nim: "nim", lua: "lua",
  hs: "haskell", ada: "ada", adb: "ada", ads: "ada", log: "log",
  jsonl: "json", ndjson: "json", map: "json", sass: "css", pcss: "css", postcss: "css", mkd: "markdown", properties: "ini", env: "shell",
  fish: "shell", mk: "make", ps: "powershell", cshtml: "html", razor: "html", astro: "html", fsproj: "xml", vbproj: "xml", config: "xml",
  nuspec: "xml", xsd: "xml", xsl: "xml", rss: "xml", hxx: "cpp", ino: "cpp", hlsl: "cpp", glsl: "cpp", shader: "cpp", gradle: "kotlin",
  rake: "ruby", gemspec: "ruby",
};

const NAMES: Record<string, string> = {
  text: "Text", javascript: "JavaScript", jsx: "JavaScript", typescript: "TypeScript", tsx: "TypeScript JSX", json: "JSON",
  css: "CSS", html: "HTML", markdown: "Markdown", yaml: "YAML", toml: "TOML", diff: "Diff", csharp: "C#", java: "Java",
  kotlin: "Kotlin", swift: "Swift", go: "Go", rust: "Rust", c: "C", cpp: "C++", php: "PHP", python: "Python", ruby: "Ruby",
  shell: "Shell", dockerfile: "Dockerfile", powershell: "PowerShell", sql: "SQL", scala: "Scala", dart: "Dart",
  proto: "Protocol Buffers", zig: "Zig", perl: "Perl", r: "R", elixir: "Elixir", nim: "Nim", lua: "Lua", haskell: "Haskell",
  ada: "Ada", log: "Log", ini: "INI", make: "Makefile",
  // 与别的语言共用一套语法，名字仍各叫各的。
  xml: "XML", svg: "SVG", vue: "Vue", svelte: "Svelte", scss: "SCSS", less: "Less",
};

/** 代码块上常见、又不是扩展名的叫法。 */
const ALIASES: Record<string, string> = {
  "c#": "csharp", "c++": "cpp", console: "shell", makefile: "make", pwsh: "powershell", golang: "go",
  markup: "html", plaintext: "text", txt: "text", docker: "dockerfile", output: "log",
  node: "javascript", python3: "python", "shell-session": "shell", sqlite: "sql", postgres: "sql", postgresql: "sql", mysql: "sql", tsql: "sql", psql: "sql",
};

function own(map: Record<string, string>, key: string): string | undefined {
  return Object.hasOwn(map, key) ? map[key] : undefined;
}

/** 名字说不清时看开头：脚本的第一行、XML 声明、补丁和 JSON 都认得出。 */
function languageIn(text: string): string {
  const program = /^#!.*?\b(node|deno|bun|python|ruby|bash|sh|zsh|pwsh|php|lua|perl)/.exec(text)?.[1];
  if (program) return program === "node" ? "javascript" : program === "deno" || program === "bun" ? "typescript" : normalLanguage(program);
  if (/^\s*[[{]\s*(?:"|[[{\]}]|$)/.test(text.slice(0, 200)) && /[\]}]\s*$/.test(text.slice(-200))) return "json";
  if (/^<\?xml\b/.test(text)) return "xml";
  return /^(?:diff --git |@@ -\d|--- a\/|\*\*\* (?:Begin Patch|(?:Add|Update|Delete) File: ))/.test(text) ? "diff" : "text";
}

/** 先看文件名，再看全文的开头。都认不出来时返回 `text`。 */
export function languageOf(path: string | undefined, text = ""): string {
  const named = languageNamed(path);
  return named === "text" && text ? languageIn(text) : named;
}

function languageNamed(path: string | undefined): string {
  if (!path) return "text";
  const name = splitPath(path).name.toLowerCase();
  const exact = own(BY_NAME, name);
  if (exact) return exact;
  if (name.startsWith("dockerfile.") || name.startsWith(".env.")) return name[0] === "." ? "shell" : "dockerfile";
  const dot = name.lastIndexOf(".");
  return dot < 0 ? "text" : own(BY_EXTENSION, name.slice(dot + 1)) ?? "text";
}

/** 把代码块上写的名字（`ts`、`bash`、`C#`）归到语法的名字。 */
export function normalLanguage(name: string | undefined): string {
  if (!name) return "text";
  const lower = name.trim().toLowerCase();
  return own(ALIASES, lower) ?? own(BY_EXTENSION, lower) ?? lower;
}

/** 语法的名字或代码块上写的名字都行。 */
export function languageName(id: string): string {
  return own(NAMES, id.trim().toLowerCase()) ?? own(NAMES, normalLanguage(id)) ?? id;
}
