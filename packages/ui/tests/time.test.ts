// How long something took is worded one way in every group.
import assert from "node:assert/strict";
import { test } from "vitest";
import { conversationWords } from "../src/conversation/index.ts";
import { formatDuration } from "../src/data/core/format.ts";
import { spokenDuration } from "../src/foundation/Time.tsx";
import { operationsWords } from "../src/operations/index.ts";

const lengths = [24_000, 200_000, 300_000, 7_500_000, 273_600_000];

test("a length of time takes its two largest units", () => {
  assert.deepEqual(lengths.map(ms => spokenDuration(ms)), ["24 秒", "3 分 20 秒", "5 分钟", "2 小时 5 分", "3 天 4 小时"]);
  assert.deepEqual(lengths.map(ms => spokenDuration(ms, "en")), ["24s", "3m 20s", "5m", "2h 5m", "3d 4h"]);
});

test("every group words it so", () => {
  for (const ms of lengths) assert.deepEqual([conversationWords.zh.duration(ms), operationsWords.zh.span(ms), formatDuration(ms)], Array(3).fill(spokenDuration(ms)));
});
