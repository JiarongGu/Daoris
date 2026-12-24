// One reader serves whatever a program writes: how it reads, where the person is in it, what they look for and what they take from it.
import assert from "node:assert/strict";
import { test } from "node:test";
import { restyle } from "../Daoris.UI/src/developer/core/ansi.ts";
import { TerminalReading } from "../Daoris.UI/src/developer/core/terminal-reading.ts";
import { breaks } from "../Daoris.UI/src/developer/core/terminal-rows.ts";
import { stripAnsi, TerminalBuffer } from "../Daoris.UI/src/developer/core/terminal.ts";

const E = "\x1b", now = () => new TerminalBuffer({ interval: 0 });
const lines = (buffer: TerminalBuffer) => Array.from({ length: buffer.count }, (_, i) => buffer.line(buffer.first + i)!.text);
const room = { width: 800, height: 200, row: 20, column: 8, wide: 13, edge: 8 };
const reading = (text: string, follow = true) => { const made = new TerminalReading(now(), { follow }); made.feed(text); made.subscribe(() => {}); made.measure(room, 80); return made; };
const topLine = ({ rows, top }: TerminalReading) => rows.at(rows.top + Math.floor((top - 8) / 20))!.line;

test("output reads as a terminal shows it, wherever its reads were cut", () => {
  const whole = "start\r\n 10%\r 99%\r\x1b[2K\x1b[1;32mdone\x1b[0m in 2s\n\x1b]8;;https://a.test/x\x1b\\report\x1b]8;;\x1b\\\none\ntwo\x1b[1A\r\x1b[Know\n";
  for (let cut = 0; cut <= whole.length; cut++) {
    const log = now();
    log.write(whole.slice(0, cut));
    log.write(whole.slice(cut));
    assert.deepEqual(lines(log), ["start", "done in 2s", "report", "now", "two"], "cut at " + cut);
    assert.deepEqual(log.line(1)!.runs, [{ end: 4, style: { bold: true, fg: 2 } }, { end: 10, style: undefined }]);
    assert.equal(log.line(2)!.runs?.[0]?.style?.link, "https://a.test/x");
  }
});

test("the cursor goes where the program puts it, and a cleared screen can still be read above", () => {
  for (const [text, wanted] of [
    [`one\ntwo\n${E}[2J${E}[Hthree\n`, ["one", "two", "three"]],
    [`a\n${E}[2J${E}[H1111\n2222\n${E}[1;3HXX\n`, ["a", "11XX", "2222"]],
    [`abcdef${E}[4D${E}[2P\n`, ["abef"]],
    [`abcdef${E}[4D${E}[2X\n`, ["ab  ef"]],
    [`100${E}[s and more${E}[u%\n`, ["100%and more"]],
    [`one${E}[1B${E}[1Gtwo\n`, ["one", "two"]],
  ] as const) assert.equal(stripAnsi(text), wanted.join("\n"));
  const log = now();
  log.write(`${E}[31mred${E}[>4;2m still\n`);
  assert.equal(log.line(0)!.runs!.length, 1, "a setting of the terminal's own is no colour");
  assert.deepEqual(restyle(undefined, "38:2::10:20:30;4:3"), { fg: "#0a141e", underline: true });
});

test("two streams keep their own lines, colours and half sequences", () => {
  const log = now();
  log.write(`${E}[32mok ${E}[3`, { stream: "out" });
  log.write("bad\n", { stream: "error" });
  log.write("1mred\n", { stream: "out" });
  assert.deepEqual(lines(log), ["ok ", "bad", "red"]);
  assert.deepEqual([log.line(1)!.runs, log.line(2)!.runs?.[0]?.style], [undefined, { fg: 1 }]);
});

test("a source that lets go of its beginning goes on exactly, says where it lost some, and starts over when it says something else", () => {
  const log = now();
  log.feed("ok\nok\nok\n");
  log.feed("ok\nok\nok\n", 3);
  assert.deepEqual(lines(log), ["ok", "ok", "ok", "ok"]);
  log.feed("later\n", 40);
  assert.deepEqual(lines(log), ["ok", "ok", "ok", "ok", "", "later"]);
  assert.ok(log.line(4)!.gap);
  assert.equal(log.text(), "ok\nok\nok\nok\nlater");
  log.feed("another\n");
  assert.deepEqual(lines(log), ["another"]);
});

test("a line is set after a space, and Chinese never starts a row with its closing mark", () => {
  assert.deepEqual(breaks("one two three", 8), [0, 8]);
  assert.deepEqual(breaks("a".repeat(20), 8), [0, 8, 16]);
  assert.deepEqual(breaks("检查完成，继续", 8), [0, 3]);
});

test("what is being read holds still while more is written, older lines go and earlier ones are loaded", () => {
  const read = reading("line\n".repeat(100));
  assert.equal(read.top, read.foot);
  read.scrolled(400);
  read.buffer.write("line\nother\n");
  assert.deepEqual([read.following, read.top, read.unread], [false, 400, 2]);
  read.follow(true);
  assert.deepEqual([read.top, read.unread], [read.foot, 0]);

  const wide = reading("one two three four five six\n".repeat(100));
  wide.scrolled(20 * 30 + 13);
  for (const [columns, row] of [[12, 20], [80, 20], [40, 26], [9, 18]] as const) {
    wide.measure({ ...room, row }, columns);
    assert.equal(wide.rows.at(wide.rows.top + Math.floor((wide.top - 8) / row))!.line, 30, `${columns} columns, rows of ${row}`);
  }

  const small = new TerminalReading(new TerminalBuffer({ limit: 100, interval: 0 }));
  small.subscribe(() => {});
  small.buffer.write(Array.from({ length: 100 }, (_, i) => `n${i}\n`).join(""));
  small.measure(room, 80);
  small.scrolled(20 * 50 + 8);
  assert.equal(topLine(small), 50 + small.buffer.first);
  const seen = topLine(small);
  small.buffer.write("more\n".repeat(20));
  assert.ok(small.buffer.first > 0);
  assert.equal(topLine(small), seen, "the same line is still at the top");

  const later = reading(Array.from({ length: 60 }, (_, i) => `n${i + 40}\n`).join(""));
  later.scrolled(20 * 10 + 8);
  const words = later.buffer.line(topLine(later))!.text;
  later.feed(Array.from({ length: 100 }, (_, i) => `n${i}\n`).join(""));
  assert.equal(later.buffer.line(topLine(later))!.text, words);
});

test("a search keeps up with new lines, starts from what is being read and can leave only what it found", () => {
  const read = reading("line\n".repeat(50) + "Other\n" + "line\n".repeat(50));
  read.find(true, "OTHER");
  assert.deepEqual([read.finder.matches.length, read.position, read.following], [1, 0, false], "nothing after the end, so the nearest before it");
  assert.ok(read.top < 20 * 50 && read.top + 200 > 20 * 50);
  read.buffer.write("another\n");
  assert.deepEqual(read.finder.matches, [{ line: 50, from: 0, to: 5 }, { line: 101, from: 2, to: 7 }]);
  read.showMatches(true);
  assert.deepEqual(Array.from({ length: read.rows.count }, (_, i) => read.rows.at(i)!).map(({ line, hidden }) => hidden ? -hidden : line), [-48, 48, 49, 50, 51, 52, -46, 99, 100, 101]);
  read.open(0);
  assert.equal(read.rows.count, 57);
  read.ask({ text: "(", regex: true });
  assert.ok(read.finder.problem);
  read.find(false);
  assert.equal(read.rows.count, 102);
});

test("errors are walked in turn and a closed group opens for the one inside it", () => {
  const read = reading(["##[group]Prepare", "ok", "error: no key", "##[endgroup]", ...Array(40).fill("fine, 0 errors"), "fatal: gone"].join("\n"), false);
  assert.deepEqual([read.problems, read.groups], [[2, 44], [{ line: 0, title: "Prepare", end: 4 }]]);
  assert.equal(read.rows.count, 44, "the line that ends a group takes no room");
  read.turn(0);
  assert.equal(read.rows.count, 42);
  assert.deepEqual([read.stepProblem(1), read.aimed, read.isClosed(0)], [1, 2, false]);
  assert.deepEqual([read.stepProblem(1), read.aimed], [2, 44]);
  assert.deepEqual([read.stepProblem(1), read.stepProblem(-1)], [1, 2], "it goes round");
  read.show("problems");
  assert.deepEqual([read.rows.at(0)!.line, read.rows.at(read.rows.end - 1)!.line], [0, 44]);
});

test("words are taken from the whole text, drawn or not, and a line that was wrapped stays one line", () => {
  const long = "a word ".repeat(40).trim(), read = reading(`first\n${long}\n${"line\n".repeat(500)}last`);
  read.selectAll();
  assert.equal(read.text(read.span), `first\n${long}\n${"line\n".repeat(500)}last`);
  assert.ok(read.rows.count > 503);
  const word = read.wordSpan({ line: 1, at: 3 });
  assert.equal(read.text(word), "word");
  read.select(word.to, word.from);
  read.buffer.write("\nmore");
  assert.equal(read.text(read.span), "word", "a selection stands while more is written");
  assert.ok(read.visible[1] - read.visible[0] < 80, "only the rows near the view are drawn");
});

test("a buffer held elsewhere is followed only while someone reads it", () => {
  const buffer = now(), read = new TerminalReading(buffer);
  buffer.write("one\n");
  assert.equal(read.rows.count, 0);
  const leave = read.subscribe(() => {});
  assert.equal(read.rows.count, 1);
  leave();
  buffer.write("two\n");
  assert.equal(read.rows.count, 1);
  read.subscribe(() => {});
  assert.equal(read.rows.count, 2);
});
