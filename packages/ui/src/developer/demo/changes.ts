/** 示例里的一次改动：文件、评论与几种特别的变更。 */
import { diffText, type FileChange } from "../core/diff.ts";
import { formatPatch, parsePatch } from "../core/patch.ts";
import type { ReviewAuthor, ReviewThread } from "../core/review.ts";
import { longFile, progressAfter, progressBefore, storeAfter, storeBefore, syncAfter, testAfter } from "./samples.ts";

export const me: ReviewAuthor = { id: "me", name: "我" };
export const lin: ReviewAuthor = { id: "lin", name: "林晚" };
export const man: ReviewAuthor = { id: "man", name: "小满", agent: true };

const patch = `diff --git a/src/reader/legacy.ts b/src/reader/legacy.ts
deleted file mode 100644
index 5f1c0aa..0000000
--- a/src/reader/legacy.ts
+++ /dev/null
@@ -1,6 +0,0 @@
-/** 旧版把进度放在 localStorage，只为搬一次家留着。 */
-export function readLegacy(bookId: string): number | null {
-  const saved = localStorage.getItem("progress:" + bookId);
-  return saved === null ? null : Number(saved);
-}
-export const LEGACY_PREFIX = "progress:";
\\ No newline at end of file
diff --git a/public/cover-blank.png b/public/cover-blank.png
index 8be1c1f..44a0b7e 100644
Binary files a/public/cover-blank.png and b/public/cover-blank.png differ
diff --git a/docs/sync.md b/docs/guide/sync.md
similarity index 100%
rename from docs/sync.md
rename to docs/guide/sync.md
diff --git a/scripts/release.sh b/scripts/release.sh
old mode 100644
new mode 100755
`;

const fromPatch = parsePatch(patch);

const syncBefore = syncAfter
  .replace("BATCH = 200", "BATCH = 50")
  .replace(`        async with asyncio.timeout(10):
            reply = await`, "        reply = await")
  .replace(/            log\.warning\(.*\n.*\n/, `            raise RuntimeError("sync failed")\n`);

/** 有全文的一份；只有补丁时，中间没显示的行要另外载入。 */
export const syncChange = diffText(syncBefore, syncAfter, { path: "server/sync.py" });
const syncPatch = parsePatch(formatPatch(syncChange));

export const progressChange = diffText(progressBefore, progressAfter, { path: "src/reader/progress.ts" });

export const reviewFiles: FileChange[] = [
  progressChange,
  diffText(storeBefore, storeAfter, { path: "src/reader/store.ts" }),
  diffText(null, testAfter, { path: "src/reader/progress.test.ts" }),
  ...syncPatch,
  ...fromPatch,
];

const minute = 60_000;

/** 评论落在哪一行由代码内容决定，改了示例代码也不会错位。 */
function lineOf(text: string, piece: string): number {
  return Math.max(1, text.split("\n").findIndex((line) => line.includes(piece)) + 1);
}

export function reviewThreads(now: number): ReviewThread[] {
  const retry = lineOf(progressAfter, "const delay = RETRY_DELAYS");
  const listen = lineOf(progressAfter, "document.addEventListener");
  const value = lineOf(progressAfter, "if (value <= 0)");
  const fails = lineOf(testAfter, "TODO");
  return [
    {
      id: "t-listen", file: progressChange.id, anchor: { side: "new", line: listen + 2, startLine: listen },
      comments: [
        {
          id: "c1", author: lin, time: now - 52 * minute,
          body: "这个监听没有地方取消。测试里每个用例都会新建一个 `ProgressKeeper`，监听会越积越多。\n\n可以：\n- 收一个 `AbortSignal`\n- 或者加 `dispose()`，由外面叫",
        },
        { id: "c2", author: man, time: now - 40 * minute, body: "同意，我倾向 **AbortSignal**，和 `fetch` 的习惯一致。下一版补上，用例里也一起收掉。" },
      ],
    },
    {
      id: "t-retry", file: progressChange.id, anchor: { side: "new", line: retry },
      comments: [{
        id: "c3", author: lin, time: now - 47 * minute, edited: true,
        body: "`failures++` 藏在下标里不好读，拆成两行吧。\n\n```suggestion\n      const delay = RETRY_DELAYS[Math.min(this.failures, RETRY_DELAYS.length - 1)];\n      this.failures += 1;\n```",
      }],
    },
    {
      id: "t-value", file: progressChange.id, anchor: { side: "new", line: value }, resolved: true, resolvedBy: "林晚",
      comments: [
        { id: "c4", author: lin, time: now - 46 * minute, body: "什么时候会小于 0？" },
        { id: "c5", author: man, time: now - 44 * minute, body: "旧数据里有过 `chapter: -1`，封面页也算一章时留下的。" },
      ],
    },
    {
      id: "t-delay", file: progressChange.id, outdated: true, anchor: { side: "new", line: lineOf(progressAfter, "const SAVE_DELAY") },
      comments: [{ id: "c6", author: lin, time: now - 26 * 60 * minute, body: "200 毫秒会不会写得太勤？快速翻页时一秒能写好几次。" }],
    },
    {
      id: "t-test", file: reviewFiles[2].id, anchor: { side: "new", line: fails },
      comments: [{ id: "c7", author: me, own: true, state: "draft", time: now - 3 * minute, body: "这条用例补上再合并，重试正是这次改动的重点。" }],
    },
    {
      id: "t-send", file: reviewFiles[1].id, anchor: { side: "new", line: lineOf(storeAfter, "for (const [key, value] of entries)") },
      comments: [{ id: "c8", author: me, own: true, state: "failed", problem: "网络断开", time: now - 2 * minute, body: "条数很多时会不会卡住界面？" }],
    },
  ];
}

/** 上百份文件的改动。 */
export function manyFiles(count: number): FileChange[] {
  const areas = ["src/reader", "src/shelf", "src/shared/format", "src/settings", "server/api", "server/jobs/daily", "docs/guide", "tests/reader"];
  return Array.from({ length: count }, (_, index) => {
    const before = longFile(3 + index % 5);
    const after = before.replaceAll(`.slice(0, ${(index % 3) * 13 + 10})`, ".slice(0, LIMIT)").replace("found.push(word.toLowerCase());", "found.push(normalize(word));");
    return diffText(before, after, { path: `${areas[index % areas.length]}/${["index", "table", "words", "query", "layout"][index % 5]}-${index + 1}.ts` });
  });
}

export function hugeChange(): FileChange {
  const before = longFile(600);
  return diffText(before, before.replaceAll("const found: string[] = [];", "const found = new Set<string>();").replaceAll("found.push(", "found.add(").replaceAll("return found.slice(0,", "return [...found].slice(0,"), { path: "src/shared/words.generated.ts" });
}

export const special = {
  deleted: fromPatch[0], binary: fromPatch[1], moved: fromPatch[2], mode: fromPatch[3], patch: syncPatch[0],
  created: reviewFiles[2],
};
