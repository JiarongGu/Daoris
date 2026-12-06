// The accounts list is filtered by what the owner sees of an account: the name it carries (their label, else who it is signed in as), its provider and its plan.
import { test } from "node:test";
import assert from "node:assert/strict";
import { accountKept, fillsSlot, glanceSlot, isNext } from "./accounts.ts";

const fact = (over: object) => ({ class: undefined, figures: undefined, ...over }) as never;

test("the Next mark is drawn on the account the unit marked and on no other, and a window fills its slot only where it holds a share", () => {
  assert.equal(isNext(fact({ figures: { used: 10, next: 1 } })), true);
  assert.equal(isNext(fact({ figures: { used: 10 } })), false);
  assert.equal(isNext(fact({})), false);
  assert.equal(fillsSlot(fact({ class: "glance", figures: { share: 30 } }), 1), true);
  assert.equal(fillsSlot(fact({ class: "glance-late", figures: { share: 30 } }), 1), false);
  assert.equal(fillsSlot(fact({ class: "glance" }), 1), false);   // a plan or an age is no window
});

const work = { name: "Work max", provider: "claude-code account", plan: "Plan: max" };
const team = { name: "codex-acp account", provider: "codex-acp account", plan: "Plan: team" };

test("a query keeps an account by its label, its provider or its plan, whatever the case, and an empty one keeps all", () => {
  assert.equal(accountKept(work, "WORK"), true);
  assert.equal(accountKept(work, "claude"), true);
  assert.equal(accountKept(work, " max "), true);
  assert.equal(accountKept(team, "max"), false);
  assert.equal(accountKept(team, "team"), true);
  assert.equal(accountKept(team, "zzz"), false);
  assert.equal(accountKept(team, ""), true);
});

test("each window kind has its own slot on the line, the first one's then the late one's (the weekly), and a class that is no glance has none", () => {
  assert.equal(glanceSlot("glance"), 1);
  assert.equal(glanceSlot("glance-late"), 2);
  assert.equal(glanceSlot("fold"), undefined);
  assert.equal(glanceSlot(undefined), undefined);
});
