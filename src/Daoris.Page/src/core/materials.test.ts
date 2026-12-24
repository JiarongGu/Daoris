import { test } from "node:test";
import assert from "node:assert/strict";
import type { KeptFile, PressReply, PressRequest } from "../gen/views.ts";
import { unbase64 } from "@daoris/documents";
import { again, attach, detach, paste, retry } from "./materials.ts";
import { Actions } from "./press.ts";

const id = "session/7";
type Part = { upload: string; name: string; offset: number; total: number; data: string };

// The host's door for files: it keeps what has come once all of it is here, and says where. `asked` hears each part first.
function host(asked: (part: Part) => PressReply | undefined = () => undefined) {
  const parts: Part[] = [], held = new Map<string, Uint8Array>(), kept = new Map<string, Uint8Array>();
  const actions = new Actions(async ({ row, verb, payload }: PressRequest): Promise<PressReply> => {
    assert.deepEqual([row, verb], ["attachments", "keep"]);
    const part = payload as Part, { upload, name, offset, total, data } = part, refused = asked(part);
    parts.push(part);
    if (refused) return refused;
    const bytes = held.get(upload) ?? new Uint8Array(total), came = unbase64(data);
    bytes.set(came, offset);
    held.set(upload, bytes);
    if (offset + came.length < total) return { retryable: false };
    const file: KeptFile = { name, path: `attachments/${kept.size + 1}/${name}`, bytes: total, type: bytes[0] === 0x89 ? "image/png" : undefined };
    kept.set(file.path, bytes);
    return { retryable: false, kept: file };
  }, assert.fail);
  return { actions, parts, kept };
}

test("an original of any kind is kept byte for byte, in parts, and goes by where it is kept", async () => {
  const { actions, parts, kept } = host();
  const bytes = Uint8Array.from({ length: (6 << 20) + 5 }, (_, at) => at * 31 % 256);
  await attach(actions, id, [new File([bytes], "第三季度.xlsx")]);
  const file = { name: "第三季度.xlsx", path: "attachments/1/第三季度.xlsx", bytes: bytes.length, type: undefined };
  assert.deepEqual(actions.draft(id).materials, [{ name: "第三季度.xlsx", text: "", file }]);
  assert.deepEqual(parts.map(({ offset }) => offset), [0, 3 << 20, 6 << 20]);
  assert.equal(new Set(parts.map(({ upload }) => upload)).size, 1);
  assert.ok(Buffer.from(kept.get(file.path)!).equals(bytes));
  assert.deepEqual(again([file]), actions.draft(id).materials, "a message taken back takes its files along");
});

test("a short text goes as its words, and what is long, packed or no text at all goes as a file", async () => {
  const { actions } = host();
  const files = { "note.txt": "北侧\r\n", "empty.txt": "", "long.log": "line\n".repeat(20_000), "plan.pdf": "%PDF-1.7\n1 0 obj", "old.rtf": "{\\rtf1 x}", "a.dat": "a\0b" };
  await attach(actions, id, [...Object.entries(files).map(([name, text]) => new File([text], name)), new File([new Uint8Array([0xff, 0xfe, 0x41])], "wide.txt")]);
  assert.deepEqual(actions.draft(id).materials!.map(({ name, text, file }) => [name, file ? file.bytes : text]),
    [["note.txt", "北侧\r\n"], ["empty.txt", ""], ["long.log", 100_000], ["plan.pdf", 16], ["old.rtf", 9], ["a.dat", 3], ["wide.txt", 3]]);
  paste(actions, id, "row\n".repeat(20_000), () => "pasted-1.txt");
  while (actions.draft(id).reading) await new Promise(resolve => setImmediate(resolve));
  assert.equal(actions.draft(id).materials!.at(-1)!.file?.bytes, 80_000);
});

test("a file taken away while it is being added goes no further, and one the host refuses is named", async () => {
  const { actions, parts, kept } = host(({ name }) => {
    if (name === "gone.zip") detach(actions, id, name);
    return name === "full.zip" ? { retryable: false, refusal: { words: { key: "views.badFile" } } } : undefined;
  });
  const large = new Uint8Array(4 << 20).fill(0xff);
  await attach(actions, id, [new File([large], "gone.zip"), new File([large], "full.zip")]);
  assert.deepEqual([parts.length, kept.size], [2, 0]);
  assert.deepEqual([actions.draft(id).materials, [...actions.draft(id).unreadable!.keys()], actions.draft(id).reading], [[], ["full.zip"], undefined]);
});

test("a document travels as one original with a readable copy, including when taken back", async () => {
  const { actions, kept } = host();
  const source = String.raw`{\rtf1\ansi {\b Heron} \u30333?\par}`;
  await attach(actions, id, [new File([source], "letter.rtf")]);
  const draft = actions.draft(id), file = draft.materials![0]!.file!;
  assert.equal(draft.materials!.length, 1);
  assert.equal(new TextDecoder().decode(kept.get(file.path)), source);
  assert.equal(new TextDecoder().decode(kept.get(file.reading!)), "**Heron** 白");
  assert.deepEqual(again([file]), draft.materials);
  detach(actions, id, "letter.rtf");
  assert.deepEqual(actions.draft(id).materials, []);
});

test("losing the reading copy does not lose the original", async () => {
  const { actions, kept } = host(({ name }) => name.endsWith(".md")
    ? { retryable: false, refusal: { words: { key: "views.badFile" } } } : undefined);
  await attach(actions, id, [new File(["{\\rtf1 Hello}"], "letter.rtf")]);
  const draft = actions.draft(id), file = draft.materials![0]!.file!;
  assert.equal(file.reading, undefined);
  assert.ok(kept.has(file.path));
  assert.equal(draft.unreadable, undefined);
});

test("a picture is kept as it was given, with a smaller one beside it for a model where it needs one", async t => {
  const { actions, kept } = host(), png = (size: number) => new Uint8Array(size).fill(1).with(0, 0x89);
  const drawn = Object.assign(globalThis, {
    createImageBitmap: async (file: File) => {
      if (file.name === "broken.png") throw new Error("not a picture");
      return { width: file.name === "roof.png" ? 6000 : 800, height: 600, close() {} };
    },
    OffscreenCanvas: class {
      width: number;
      constructor(width: number) { this.width = width; }
      getContext() { return { drawImage() {} }; }
      async convertToBlob() { return new Blob([png(this.width)], { type: "image/png" }); }
    },
  }) as Record<string, unknown>;
  t.after(() => { delete drawn.createImageBitmap; delete drawn.OffscreenCanvas; });
  await attach(actions, id, ["bed.png", "roof.png", "broken.png"].map(name => new File([png(9)], name, { type: "image/png" })));
  const files = actions.draft(id).materials!.map(({ file }) => file!);
  assert.deepEqual(files.map(({ name, type, bytes, shown }) => [name, type, bytes, shown && kept.get(shown)!.length]),
    [["bed.png", "image/png", 9, undefined], ["roof.png", "image/png", 9, 2000], ["broken.png", undefined, 9, undefined]]);
});

const heavy = (name: string, body: string | Uint8Array<ArrayBuffer> = name) => new File([new Uint8Array(2048).fill(0xff), body], name);
const later = () => new Promise(resolve => setImmediate(resolve));

test("hundreds of files are read a few at a time, each stays under a name of its own, and one picked meanwhile does not wait for them", async () => {
  let open = 0, most = 0, before = -1;
  const { actions, kept } = host(), query = actions.query.bind(actions);
  actions.query = async (...asked) => {
    most = Math.max(most, ++open);
    await later();
    return query(...asked).finally(() => { open--; });
  };
  // Forty folders, each with the same twelve names.
  const files = Array.from({ length: 480 }, (_, at) => heavy(`图版-${at % 12}.dat`, String(at)));
  const all = attach(actions, id, files);
  assert.equal(actions.draft(id).reading?.size, 480, "each has its place from the start");
  while (!kept.size) await later();
  detach(actions, id, "图版-3 (9).dat");
  const one = attach(actions, id, [heavy("急用.dat")]).then(() => { before = kept.size; });
  await Promise.all([all, one]);
  const { materials, reading, unreadable } = actions.draft(id);
  assert.deepEqual([reading, unreadable, materials!.length, new Set(materials!.map(({ name }) => name)).size], [undefined, undefined, 480, 480]);
  const said = materials!.flatMap(({ name, file }) => name === "急用.dat" ? [] : new TextDecoder().decode(kept.get(file!.path)!.slice(2048)));
  assert.deepEqual(said, files.map((_, at) => String(at)).filter(at => at !== String(8 * 12 + 3)), "every one is there, in the order it was given");
  assert.deepEqual(materials!.map(({ name }) => name).filter(name => name.startsWith("图版-0")).slice(0, 2), ["图版-0.dat", "图版-0 (2).dat"]);
  assert.ok(most <= 4, `${most} files were open at once`);
  assert.ok(before < 40, `the one file waited for ${before}`);
});

test("a file that failed waits to be read again under its name, whatever is picked after it", async () => {
  let closed = true;
  const { actions } = host(({ name }) => closed && name === "b.dat" ? { retryable: false, refusal: { words: { key: "views.badFile" } } } : undefined);
  const names = () => actions.draft(id).materials?.map(({ name }) => name), failed = () => [...actions.draft(id).unreadable?.keys() ?? []];
  assert.deepEqual(await attach(actions, id, ["a.dat", "b.dat", "c.dat"].map(name => heavy(name))), ["a.dat", "c.dat"]);
  await attach(actions, id, [heavy("d.dat")]);
  assert.deepEqual([names(), failed()], [["a.dat", "c.dat", "d.dat"], ["b.dat"]]);
  await retry(actions, id, ["b.dat"]);
  assert.deepEqual(failed(), ["b.dat"], "it can fail again");
  closed = false;
  assert.deepEqual(await retry(actions, id, failed()), ["b.dat"]);
  assert.deepEqual([names(), failed(), actions.draft(id).reading], [["a.dat", "c.dat", "d.dat", "b.dat"], [], undefined]);
});

test("only the file that failed takes the place of its card, whatever else comes under that name", async () => {
  let closed = true;
  const dated = (day: number, text: string) => new File([new Uint8Array(2048).fill(255), text], "x.dat", { lastModified: day });
  const { actions, kept } = host(() => closed ? { retryable: false, refusal: { words: { key: "views.badFile" } } } : undefined);
  const said = () => Object.fromEntries((actions.draft(id).materials ?? []).map(({ name, file, text }) => [name, file ? new TextDecoder().decode(kept.get(file.path)!.slice(2048)) : text]));
  const failed = () => [...actions.draft(id).unreadable?.keys() ?? []];
  const [first, second] = [dated(1, "first"), dated(2, "second")];
  await attach(actions, id, [first, second]);
  assert.deepEqual(failed(), ["x.dat", "x (2).dat"]);
  closed = false;
  await attach(actions, id, [second]);
  assert.deepEqual([said(), failed()], [{ "x (2).dat": "second" }, ["x.dat"]], "picked again, it is the same file");
  await attach(actions, id, [dated(3, "first, saved")]);
  assert.deepEqual([said(), failed()], [{ "x (2).dat": "second", "x.dat": "first, saved" }, []], "one saved since is known by its name");
  closed = true;
  await attach(actions, id, [dated(4, "fourth")]);
  closed = false;
  await attach(actions, id, [dated(5, "fifth")]);
  assert.deepEqual([failed(), said()["x (4).dat"]], [["x (3).dat"], "fifth"], "another file under that name leaves the failed one in sight");
  paste(actions, id, "words", number => `x (${number + 2}).dat`);
  actions.restore(id, { text: "", materials: [{ name: "x (3).dat", text: "back" }] });
  assert.deepEqual([failed(), said()["x (3).dat"], said()["x (5).dat"], said()["x (3) (2).dat"]], [["x (3).dat"], undefined, "words", "back"]);
  await retry(actions, id, failed());
  assert.deepEqual([failed(), said()["x (3).dat"], actions.draft(id).materials!.length], [[], "fourth", 6]);
});

test("a few short texts go as their words, and a batch of them as files for the agent to open", async () => {
  const { actions } = host(), page = (name: string) => new File(["潮".repeat(1000)], name), words = () => actions.draft(id).materials!.map(({ file }) => !file);
  await attach(actions, id, Array.from({ length: 12 }, (_, at) => page(`${at}.md`)));
  assert.ok(words().every(Boolean));
  await attach(actions, id, Array.from({ length: 48 }, (_, at) => page(`more-${at}.md`)));
  assert.deepEqual([words().slice(12).some(Boolean), actions.draft(id).materials!.length], [false, 60], "all of a batch goes the same way");
  await attach(actions, id, [page("one.md")]);
  paste(actions, id, "row\n".repeat(10_000), () => "pasted.txt");
  while (actions.draft(id).reading) await later();
  assert.deepEqual(words().slice(60), [true, false], "one more short text still fits, and a long paste no longer does");
});

test("files brought back into a box stand beside another of the same name and never twice", () => {
  const { actions } = host(), old = { name: "价目.xlsx", text: "", file: { name: "价目.xlsx", path: "attachments/1/价目.xlsx", bytes: 9 } };
  const now = { ...old, file: { ...old.file, path: "attachments/2/价目.xlsx" } }, same = { name: "note.txt", text: "moon" };
  actions.edit(id, { materials: [now, same] });
  actions.restore(id, { text: "", materials: [old, { ...same }] });
  assert.deepEqual(actions.draft(id).materials, [{ ...old, name: "价目 (2).xlsx" }, now, same]);
});
