// Which text the Cut atom cuts by width: a folder, never a sentence.
import { test } from "node:test";
import assert from "node:assert/strict";
import { cuttable } from "./cuttable.ts";

test("an unbroken run is cut by width, and text that can break (spaces, Chinese) is never cut", () => {
  assert.equal(cuttable("D:/work/some/long/folder/name"), true);
  assert.equal(cuttable("deleting data in a copy"), false);
  assert.equal(cuttable("这条线的构建者把下面的话告诉了它的主管"), false);
});
