/** 示例里的终端输出。带颜色与光标控制，和真的一样从任意处断开。 */
import type { TerminalBuffer } from "../core/terminal.ts";

const E = "\u001b[";
const dim = (text: string) => `${E}2m${text}${E}0m`;
const green = (text: string) => `${E}32m${text}${E}0m`;
const red = (text: string) => `${E}31m${text}${E}0m`;
const yellow = (text: string) => `${E}33m${text}${E}0m`;
const cyan = (text: string) => `${E}36m${text}${E}0m`;
const bold = (text: string) => `${E}1m${text}${E}0m`;

const suites = ["reader/progress", "reader/store", "reader/paging", "shelf/search", "shelf/sort", "shared/number", "shared/date", "settings/theme", "import/epub", "import/cover"];

export const testLog = [
  `${bold(cyan(" RUN "))} v3.2.4 ${dim("/work/shelf")}`,
  "",
  ...suites.slice(0, 3).map((name, index) => ` ${green("✓")} src/${name}.test.ts ${dim(`(${index * 4 + 3} tests)`)} ${yellow(`${index * 61 + 18}ms`)}`),
  ` ${red("❯")} src/shelf/search.test.ts ${dim("(6 tests | ")}${red("1 failed")}${dim(")")} 212ms`,
  `   ${red("×")} 拼音也能搜到 ${dim("48ms")}`,
  `     ${red("→ expected [] to deeply equal [ '红楼梦' ]")}`,
  ...suites.slice(4).map((name, index) => ` ${green("✓")} src/${name}.test.ts ${dim(`(${index * 3 + 2} tests)`)} ${dim(`${index * 17 + 9}ms`)}`),
  "",
  `${red("⎯⎯⎯⎯⎯⎯⎯")} ${E}41;97m Failed Tests 1 ${E}0m ${red("⎯⎯⎯⎯⎯⎯⎯")}`,
  "",
  `${E}41;97m FAIL ${E}0m src/shelf/search.test.ts > 拼音也能搜到`,
  `${red(bold("AssertionError"))}${red(": expected [] to deeply equal [ '红楼梦' ]")}`,
  "",
  `${green("- Expected")}`,
  `${red("+ Received")}`,
  "",
  `${green("- [")}`,
  `${green("-   \"红楼梦\",")}`,
  `${green("- ]")}`,
  `${red("+ []")}`,
  "",
  ` ${cyan("❯")} src/shelf/search.test.ts:${E}2m31:28${E}0m`,
  `    ${dim("29|")}   const shelf = createShelf(books);`,
  `    ${dim("30|")}`,
  `    ${dim("31|")}   expect(shelf.search("hongloumeng")).toEqual(["红楼梦"]);`,
  `      ${dim("|")}                                       ${red("^")}`,
  "",
  ` ${bold("Test Files")}  ${red("1 failed")} ${dim("|")} ${green("9 passed")} ${dim("(10)")}`,
  `      ${bold("Tests")}  ${red("1 failed")} ${dim("|")} ${green("73 passed")} ${dim("(74)")}`,
  `   ${bold("Duration")}  3.41s ${dim("(transform 420ms, setup 1.2s, collect 2.9s)")}`,
].join("\n");

export const buildLog = [
  `${cyan("vite v7.3.6")} ${green("building client environment for production...")}`,
  `${green("✓")} 1284 modules transformed.`,
  `${dim("dist/")}${cyan("index.html                 ")}${dim("  0.61 kB │ gzip:  0.38 kB")}`,
  `${dim("dist/assets/")}${cyan("index-Bq3k9a.css    ")}${dim(" 48.20 kB │ gzip:  9.71 kB")}`,
  `${dim("dist/assets/")}${cyan("reader-D81xQe.js    ")}${dim("212.94 kB │ gzip: 66.05 kB")}`,
  `${yellow("(!) Some chunks are larger than 500 kB after minification.")}`,
  `${dim("    说明见 https://vite.dev/guide/build.html#chunking-strategy")}`,
  `${green("✓ built in 4.82s")}`,
].join("\n");

export const typeLog = [
  `${cyan("src/shelf/BookCard.tsx")}:${yellow("16")}:${yellow("29")} - ${red("error")} ${dim("TS2345:")} Argument of type 'Progress | null' is not assignable to parameter of type 'Progress'.`,
  "",
  `${E}7m16${E}0m   const value = percent(progress, chapters);`,
  `${E}7m  ${E}0m                         ${red("~~~~~~~~")}`,
  "",
  `Found 1 error in ${cyan("src/shelf/BookCard.tsx:16")}`,
].join("\n");

/** 一直有的服务日志；第 `index` 行总是同一句，方便说清它。 */
export function serverLine(index: number): string {
  const time = dim(new Date(1_790_000_000_000 + index * 137).toISOString().slice(11, 23));
  const book = ["红楼梦", "西游记", "边城", "城南旧事", "呼兰河传"][index % 5];
  if (index % 397 === 211) return `${time} ${red("ERROR")} 写入进度失败：连接被重置 ${dim("server/store.py:88")}`;
  if (index % 131 === 60) return `${time} ${yellow("WARN ")} 第 ${index % 9 + 1} 批响应慢 ${bold(`${900 + index % 700}ms`)} ${dim("server/sync.py:41:12")}`;
  if (index % 17 === 0) return `${time} ${cyan("DEBUG")} 缓存命中 ${dim(`{"book":"${book}","chapter":${index % 120},"hit":true,"age":${index % 600}}`)}`;
  return `${time} ${green("INFO ")} ${index % 3 ? "GET " : "PUT "} /v1/progress/${encodeURIComponent(book).slice(0, 18)} ${green("200")} ${dim(`${index % 90 + 4}ms`)}`;
}

export function fill(buffer: TerminalBuffer, from: number, count: number): void {
  const lines: string[] = [];
  for (let index = from; index < from + count; index++) lines.push(serverLine(index));
  buffer.write(`${lines.join("\n")}\n`);
}

export interface Step { wait: number; text: string; stream?: "out" | "error" }

const bar = (done: number) => `${"█".repeat(Math.round(done * 24))}${dim("░".repeat(24 - Math.round(done * 24)))} ${String(Math.round(done * 100)).padStart(3)}%`;

/** 安装依赖：进度条在同一行里改写。 */
export function installSteps(): Step[] {
  const steps: Step[] = [{ wait: 200, text: `${dim("Lockfile is up to date, resolution step is skipped")}\n` }];
  for (let at = 0; at <= 20; at++) steps.push({ wait: 90, text: `\r${E}K${cyan("下载")} ${bar(at / 20)}` });
  steps.push(
    { wait: 200, text: `\n${yellow(" WARN ")} deprecated glob@7.2.3: 旧版本不再维护\n`, stream: "error" },
    { wait: 300, text: `${green("+")} vitest 3.2.4\n${green("+")} react 19.1.0\n\nDone in 2.6s\n` },
  );
  return steps;
}

export function testSteps(): Step[] {
  return testLog.split("\n").map((line, index) => ({ wait: index < 3 ? 260 : index < 14 ? 120 : 24, text: `${line}\n` }));
}

export function lineSteps(text: string, wait = 120): Step[] {
  return text.split("\n").map((line) => ({ wait, text: `${line}\n` }));
}

/** CI 日志：带分组，组能收起。 */
export const groupedLog = [
  "##[group]准备环境", "Runner: ubuntu-24.04", "Node: v24.2.0", "pnpm: 10.12.1", "##[endgroup]",
  "##[group]安装依赖", ...Array.from({ length: 40 }, (_, index) => dim(`+ package-${index + 1} ${index % 9}.${index % 7}.${index % 5}`)), "##[endgroup]",
  "##[group]检查类型", ...typeLog.split("\n"), "##[endgroup]",
  `${red("##[error]")}Process completed with exit code 2.`,
].join("\n");
