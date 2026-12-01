// The overlay: closing returns the focus to where it was when the first overlay opened, and an overlay opened over another keeps that first place.
import { test } from "node:test";
import assert from "node:assert/strict";

class Element { focused = 0; focus() { this.focused++; } }
Object.assign(globalThis, { HTMLElement: Element });
const field = new Element(), other = new Element();
const page = { activeElement: field as unknown };
Object.assign(globalThis, { document: page });
const { close, closeAside, overlay, show, toggle } = await import("./overlay.ts");

test("closing the palette returns the focus to where it was, even when the sheet was opened over it", () => {
  show({ kind: "palette", side: false });
  page.activeElement = other;   // the palette's own field took the focus
  show({ kind: "keys" });
  assert.equal(overlay()?.kind, "keys");
  close();
  assert.equal(overlay(), null);
  assert.deepEqual([field.focused, other.focused], [1, 0]);
  close();   // nothing open: nothing moves
  assert.deepEqual([field.focused, other.focused], [1, 0]);
});

test("the drawer and the sheet are overlays: one open puts the other away, a second press closes it, and the focus goes back to where it was", () => {
  page.activeElement = field;
  field.focused = 0;
  toggle({ kind: "drawer" });
  assert.equal(overlay()?.kind, "drawer");
  toggle({ kind: "sheet" });   // the rail's sheet takes the place of the drawer
  assert.equal(overlay()?.kind, "sheet");
  closeAside();
  assert.equal(overlay(), null);
  assert.equal(field.focused, 1);
  show({ kind: "palette", side: false });
  closeAside();   // a palette is not an aside: it stays
  assert.equal(overlay()?.kind, "palette");
  close();
});
