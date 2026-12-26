import assert from "node:assert/strict";
import { test } from "vitest";
import { continueList } from "../src/prompt/editor/marks.ts";

const press = (text: string) => {
  const at = text.indexOf("|"), whole = text.replace("|", ""), next = continueList(whole, at);
  return next && whole.slice(0, next.from) + next.insert + whole.slice(at);
};

test("a new line in a list begins the next item, and an empty item ends the list", () => {
  assert.equal(press("- 先量尺寸|"), "- 先量尺寸\n- ");
  assert.equal(press("说一下\n  9. 收尾|"), "说一下\n  9. 收尾\n  10. ");
  assert.equal(press("- [x] 买纸|再买笔"), "- [x] 买纸\n- [ ] 再买笔");
  assert.equal(press("- 先量尺寸\n- |"), "- 先量尺寸\n");
  assert.equal(press("只是一句话|"), undefined);
});
