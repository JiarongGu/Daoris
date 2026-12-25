/** 示例里的代码：一个虚构的读书应用「书架」。 */

export const progressBefore = `import { openStore, type Store } from "./store";
import { clamp } from "../shared/number";

export interface Progress {
  bookId: string;
  chapter: number;
  /** 本章读到的位置，0 到 1。 */
  ratio: number;
  updatedAt: number;
}

const SAVE_DELAY = 1000;

/**
 * 记住每本书读到哪里。
 * 翻页很频繁，所以先放在内存里，停下来再写。
 */
export class ProgressKeeper {
  private readonly store: Store<Progress>;
  private pending = new Map<string, Progress>();
  private timer: number | null = null;

  constructor(name = "progress") {
    this.store = openStore<Progress>(name);
  }

  async load(bookId: string): Promise<Progress | null> {
    const waiting = this.pending.get(bookId);
    if (waiting) return waiting;
    return await this.store.get(bookId);
  }

  move(bookId: string, chapter: number, ratio: number): void {
    this.pending.set(bookId, {
      bookId,
      chapter,
      ratio: clamp(ratio, 0, 1),
      updatedAt: Date.now(),
    });
    this.schedule();
  }

  private schedule(): void {
    if (this.timer !== null) return;
    this.timer = window.setTimeout(() => {
      this.timer = null;
      this.flush();
    }, SAVE_DELAY);
  }

  private async flush(): Promise<void> {
    const batch = [...this.pending.values()];
    this.pending.clear();
    for (const item of batch) {
      await this.store.put(item.bookId, item);
    }
  }
}

export function percent(progress: Progress, chapters: number): number {
  if (chapters <= 0) return 0;
  return Math.round(((progress.chapter + progress.ratio) / chapters) * 100);
}

export function describe(progress: Progress, chapters: number): string {
  const value = percent(progress, chapters);
  if (value === 0) return "还没开始";
  if (value === 100) return "读完了";
  return "已读 " + value + "%";
}
`;

export const progressAfter = `import { openStore, type Store } from "./store";
import { clamp } from "../shared/number";
import { report } from "../shared/report";

export interface Progress {
  bookId: string;
  chapter: number;
  /** 本章读到的位置，0 到 1。 */
  ratio: number;
  updatedAt: number;
}

const SAVE_DELAY = 400;
const RETRY_DELAYS = [1000, 5000, 20_000];

/**
 * 记住每本书读到哪里。
 * 翻页很频繁，所以先放在内存里，停下来再写。
 */
export class ProgressKeeper {
  private readonly store: Store<Progress>;
  private pending = new Map<string, Progress>();
  private timer: number | null = null;
  private failures = 0;

  constructor(name = "progress") {
    this.store = openStore<Progress>(name);
    // 切到后台时可能再也回不来，先写下。
    document.addEventListener("visibilitychange", () => {
      if (document.visibilityState === "hidden") void this.flush();
    });
  }

  async load(bookId: string): Promise<Progress | null> {
    return this.pending.get(bookId) ?? await this.store.get(bookId);
  }

  move(bookId: string, chapter: number, ratio: number): void {
    this.pending.set(bookId, {
      bookId,
      chapter,
      ratio: clamp(ratio, 0, 1),
      updatedAt: Date.now(),
    });
    this.schedule(SAVE_DELAY);
  }

  private schedule(delay: number): void {
    if (this.timer !== null) return;
    this.timer = window.setTimeout(() => {
      this.timer = null;
      void this.flush();
    }, delay);
  }

  private async flush(): Promise<void> {
    const batch = [...this.pending.values()];
    this.pending.clear();
    try {
      await this.store.putAll(batch.map((item) => [item.bookId, item]));
      this.failures = 0;
    } catch (error) {
      // 没写进去的放回来；期间又翻过页的，以新的为准。
      for (const item of batch) {
        if (!this.pending.has(item.bookId)) this.pending.set(item.bookId, item);
      }
      const delay = RETRY_DELAYS[Math.min(this.failures++, RETRY_DELAYS.length - 1)];
      report("阅读进度没有保存", error, { retryIn: delay });
      this.schedule(delay);
    }
  }
}

export function percent(progress: Progress, chapters: number): number {
  if (chapters <= 0) return 0;
  return Math.round(((progress.chapter + progress.ratio) / chapters) * 100);
}

export function describe(progress: Progress, chapters: number): string {
  const value = percent(progress, chapters);
  if (value <= 0) return "还没开始";
  if (value >= 100) return "读完了";
  return \`已读 \${value}%\`;
}
`;

export const storeBefore = `const VERSION = 1;

export interface Store<T> {
  get(key: string): Promise<T | null>;
  put(key: string, value: T): Promise<void>;
}

function open(name: string): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open("shelf", VERSION);
    request.onupgradeneeded = () => request.result.createObjectStore(name);
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export function openStore<T>(name: string): Store<T> {
  const ready = open(name);
  return {
    async get(key) {
      const table = (await ready).transaction(name).objectStore(name);
      return await wait<T>(table.get(key)) ?? null;
    },
    async put(key, value) {
      const table = (await ready).transaction(name, "readwrite").objectStore(name);
      await wait(table.put(value, key));
    },
  };
}

function wait<T>(request: IDBRequest): Promise<T> {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result as T);
    request.onerror = () => reject(request.error);
  });
}
`;

export const storeAfter = storeBefore
  .replace("  put(key: string, value: T): Promise<void>;\n", "  put(key: string, value: T): Promise<void>;\n  /** 一次写多条，要么都成，要么都不成。 */\n  putAll(entries: readonly (readonly [string, T])[]): Promise<void>;\n")
  .replace("      await wait(table.put(value, key));\n    },\n", `      await wait(table.put(value, key));
    },
    async putAll(entries) {
      if (!entries.length) return;
      const work = (await ready).transaction(name, "readwrite");
      const table = work.objectStore(name);
      for (const [key, value] of entries) table.put(value, key);
      await done(work);
    },
`) + `
function done(work: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    work.oncomplete = () => resolve();
    work.onabort = work.onerror = () => reject(work.error);
  });
}
`;

export const testAfter = `import { afterEach, expect, test, vi } from "vitest";
import { ProgressKeeper } from "./progress";

afterEach(() => vi.useRealTimers());

test("停下来才写", async () => {
  vi.useFakeTimers();
  const keeper = new ProgressKeeper("test");
  keeper.move("红楼梦", 3, 0.25);
  keeper.move("红楼梦", 3, 0.5);
  await vi.advanceTimersByTimeAsync(400);
  expect(await keeper.load("红楼梦")).toMatchObject({ chapter: 3, ratio: 0.5 });
});

test("写失败的会再试", async () => {
  // TODO: 让 store.putAll 第一次抛错
});
`;

export const syncAfter = `"""把阅读进度同步到各台设备。"""
from __future__ import annotations

import asyncio
import logging
from dataclasses import dataclass, field
from datetime import datetime, timezone

log = logging.getLogger(__name__)
BATCH = 200


@dataclass(slots=True)
class Progress:
    book_id: str
    chapter: int
    ratio: float = 0.0
    updated_at: datetime = field(default_factory=lambda: datetime.now(timezone.utc))

    @property
    def finished(self) -> bool:
        return self.ratio >= 1.0


def newest(left: Progress | None, right: Progress) -> Progress:
    """两台设备都读过时，以后读的为准。"""
    if left is None or right.updated_at > left.updated_at:
        return right
    return left


async def push(client, items: list[Progress]) -> int:
    sent = 0
    for start in range(0, len(items), BATCH):
        batch = items[start:start + BATCH]
        async with asyncio.timeout(10):
            reply = await client.post("/v1/progress", json=[vars(item) for item in batch])
        if reply.status_code != 200:
            log.warning("第 %d 批没有送到：%s", start // BATCH + 1, reply.text)
            raise RuntimeError(f"同步停在第 {sent} 条")
        sent += len(batch)
    return sent
`;

const card = `import { useId } from "react";
import { describe, percent, type Progress } from "../reader/progress";
import "./BookCard.css";

interface BookCardProps {
  title: string;
  author: string;
  cover?: string;
  chapters: number;
  progress: Progress | null;
  onOpen: () => void;
}

export function BookCard({ title, author, cover, chapters, progress, onOpen }: BookCardProps) {
  const id = useId();
  const value = progress ? percent(progress, chapters) : 0;
  return (
    <article className="book-card" aria-labelledby={id}>
      <button type="button" onClick={onOpen}>
        {cover ? <img src={cover} alt="" loading="lazy" /> : <span className="book-card-blank">{title.slice(0, 1)}</span>}
        <strong id={id}>{title}</strong>
        <small>{author}</small>
      </button>
      {/* 没读过的不画进度，免得满屏都是空条 */}
      {progress && value > 0 && (
        <progress value={value} max={100} aria-label={describe(progress, chapters)} />
      )}
    </article>
  );
}
`;

const css = `/* 书卡：封面、书名与进度 */
.book-card {
  --cover-ratio: 3 / 4;
  display: grid;
  gap: 8px;
  container-type: inline-size;

  & > button:focus-visible {
    outline: 2px solid var(--accent, #b4552d);
    outline-offset: 3px;
  }
}

.book-card img {
  aspect-ratio: var(--cover-ratio);
  width: 100%;
  object-fit: cover;
  border-radius: 6px 10px 10px 6px;
}

@media (prefers-reduced-motion: no-preference) {
  .book-card:hover img { transform: translateY(-2px) rotate(-0.4deg); }
}
`;

const settings = `{
  // 书架的默认设置
  "theme": "paper",
  "fontSize": 18,
  "lineHeight": 1.9,
  "columns": null,
  "sync": {
    "enabled": true,
    "intervalMinutes": 15,
    "endpoints": ["https://sync.example.com/v1", "https://backup.example.com/v1"]
  },
  "shortcuts": { "nextPage": ["Space", "ArrowRight"], "previousPage": ["ArrowLeft"] }
}
`;

const readme = `# 书架

一个安静的**读书应用**。书放在自己的电脑上，读到哪里各台设备都知道。

## 开始

1. 安装依赖：\`pnpm install\`
2. 打开开发页面：

\`\`\`shell
pnpm dev --port 5180
\`\`\`

## 数据放在哪里

| 内容 | 位置 |
| --- | --- |
| 书 | \`~/Books\` |
| 进度 | 浏览器的 IndexedDB |

> 清掉浏览器数据会丢掉还没同步的进度，见 [同步说明](docs/sync.md)。
`;

const sql = `-- 每个人最近三十天读了几本、读了多久
WITH recent AS (
  SELECT reader_id, book_id, SUM(minutes) AS minutes
  FROM reading_sessions
  WHERE started_at >= CURRENT_DATE - INTERVAL '30 days'
  GROUP BY reader_id, book_id
)
SELECT r.name,
       COUNT(DISTINCT recent.book_id) AS books,
       ROUND(SUM(recent.minutes) / 60.0, 1) AS hours
FROM readers AS r
LEFT JOIN recent ON recent.reader_id = r.id
WHERE r.deleted_at IS NULL
GROUP BY r.name
HAVING SUM(recent.minutes) > 0
ORDER BY hours DESC
LIMIT 20;
`;

const csharp = `using System.Text.Json;

namespace Shelf.Import;

/// <summary>读一本 EPUB 的目录。</summary>
public sealed record Chapter(string Title, string Href, int Depth);

public static class TableOfContents
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static async IAsyncEnumerable<Chapter> ReadAsync(Stream book, [EnumeratorCancellation] CancellationToken stop = default)
    {
        await using var archive = await Epub.OpenAsync(book, stop);
        foreach (var point in archive.Navigation ?? [])
        {
            stop.ThrowIfCancellationRequested();
            if (point is { Title.Length: > 0, Href: var href })
                yield return new Chapter(point.Title.Trim(), href, point.Depth);
        }
    }

    public static string Dump(IEnumerable<Chapter> chapters) => $"""
        共 {chapters.Count()} 章
        {JsonSerializer.Serialize(chapters, Options)}
        """;
}
`;

export const files: { path: string; value: string }[] = [
  { path: "src/reader/progress.ts", value: progressAfter },
  { path: "src/shelf/BookCard.tsx", value: card },
  { path: "src/shelf/BookCard.css", value: css },
  { path: "server/sync.py", value: syncAfter },
  { path: "import/TableOfContents.cs", value: csharp },
  { path: "server/reports/reading.sql", value: sql },
  { path: "settings.json", value: settings },
  { path: "README.md", value: readme },
];

/** 生成的长文件，每段都是能折叠的完整函数。 */
export function longFile(functions: number): string {
  const parts: string[] = ["/* 由工具生成的词条索引，不要手改。 */", ""];
  for (let index = 0; index < functions; index++) {
    parts.push(
      `/** 第 ${index + 1} 组词条。 */`,
      `export function group${index}(text: string): string[] {`,
      `  const found: string[] = [];`,
      `  for (const word of text.split(/\\s+/)) {`,
      `    if (word.length > ${(index % 7) + 2}) {`,
      `      found.push(word.toLowerCase()); // ${index * 31}`,
      `    }`,
      `  }`,
      `  return found.slice(0, ${(index * 13) % 90 + 10});`,
      `}`,
      "",
    );
  }
  return parts.join("\n");
}

/** 压成一行的脚本，外加几行正常的。 */
export function wideFile(): string {
  const bits = Array.from({ length: 1600 }, (_, index) => `t${index}=(e,n)=>e+n*${index}`);
  return `// 压缩过的脚本常常一行就有几万个字符\n!function(){var ${bits.join(",")};window.app=t0}();\n//# sourceMappingURL=app.min.js.map\n`;
}

// 示例在运行时拼出冲突标记，源码本身可以用 Git 检查未解开的冲突。
const ours = "<<<<<<< 当前分支", base = "||||||| 共同的起点", split = "=======", theirs = ">>>>>>> 夜间模式";
export const mergeText = `import { openStore } from "./store";
import { clamp } from "../shared/number";

export interface Settings {
  fontSize: number;
  lineHeight: number;
  theme: "paper" | "night";
}

${ours}
const DEFAULTS: Settings = { fontSize: 18, lineHeight: 1.9, theme: "paper" };
${base}
const DEFAULTS: Settings = { fontSize: 16, lineHeight: 1.8, theme: "paper" };
${split}
const DEFAULTS: Settings = {
  fontSize: 17,
  lineHeight: 1.8,
  theme: matchMedia("(prefers-color-scheme: dark)").matches ? "night" : "paper",
};
${theirs}

const store = openStore<Settings>("settings");

export async function loadSettings(): Promise<Settings> {
  const saved = await store.get("settings");
  return { ...DEFAULTS, ...saved };
}

export function resize(settings: Settings, step: number): Settings {
${ours}
  return { ...settings, fontSize: clamp(settings.fontSize + step, 12, 32) };
${split}
  const fontSize = clamp(settings.fontSize + step, 14, 28);
  const lineHeight = fontSize > 22 ? 1.7 : settings.lineHeight;
  return { ...settings, fontSize, lineHeight };
${theirs}
}

export function toggleTheme(settings: Settings): Settings {
  return { ...settings, theme: settings.theme === "paper" ? "night" : "paper" };
}

${ours}
export function resetSettings(): Promise<void> {
  return store.put("settings", DEFAULTS);
}
${split}
${theirs}
`;

export const stacks = {
  JavaScript: `TypeError: Cannot read properties of null (reading 'chapter')
    at percent (/work/shelf/src/reader/progress.ts:84:32)
    at BookCard (/work/shelf/src/shelf/BookCard.tsx:16:28)
    at renderWithHooks (/work/shelf/node_modules/react-dom/cjs/react-dom-client.development.js:5529:26)
    at updateFunctionComponent (/work/shelf/node_modules/react-dom/cjs/react-dom-client.development.js:8897:19)
    at beginWork (/work/shelf/node_modules/react-dom/cjs/react-dom-client.development.js:10522:18)
    at Shelf (/work/shelf/src/shelf/Shelf.tsx:41:9)
Caused by: AbortError: The transaction was aborted
    at done (/work/shelf/src/reader/store.ts:52:41)
    at async ProgressKeeper.flush (/work/shelf/src/reader/progress.ts:62:7)`,
  Python: `Traceback (most recent call last):
  File "/work/shelf/server/main.py", line 28, in run
    await push(client, items)
  File "/work/shelf/server/sync.py", line 37, in push
    raise RuntimeError(f"同步停在第 {sent} 条")
RuntimeError: 同步停在第 400 条`,
  "C#": `System.IO.InvalidDataException: 目录文件不完整
   at Shelf.Import.Epub.OpenAsync(Stream book, CancellationToken stop) in /work/shelf/import/Epub.cs:line 73
   at Shelf.Import.TableOfContents.ReadAsync(Stream book, CancellationToken stop) in /work/shelf/import/TableOfContents.cs:line 14
   at System.Runtime.CompilerServices.TaskAwaiter.ThrowForNonSuccess(Task task)
   at Shelf.Import.Program.Main(String[] args) in /work/shelf/import/Program.cs:line 9`,
};
