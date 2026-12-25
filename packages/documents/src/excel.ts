import { Archive, Unreadable } from "./bytes.ts";
import type { Cell, Missing, Paper, Sheet } from "./paper.ts";
import { deep, down, on, parse, relations, tags, words, type Tag } from "./xml.ts";

const known: Record<number, string> = { 1: "0", 2: "0.00", 3: "#,##0", 4: "#,##0.00", 9: "0%", 10: "0.00%", 11: "0.00E+00", 12: "# ?/?", 13: "# ??/??", 14: "yyyy-mm-dd", 15: "d-mmm-yy", 16: "d-mmm",
  17: "mmm-yy", 18: "h:mm AM/PM", 19: "h:mm:ss AM/PM", 20: "h:mm", 21: "h:mm:ss", 22: "yyyy-mm-dd h:mm", 37: "#,##0;(#,##0)", 38: "#,##0;(#,##0)", 39: "#,##0.00;(#,##0.00)", 40: "#,##0.00;(#,##0.00)",
  44: "#,##0.00", 45: "mm:ss", 46: "[h]:mm:ss", 47: "mm:ss.0", 48: "0.0E+0", 49: "@", 31: 'yyyy"年"m"月"d"日"', 32: 'h"时"mm"分"', 33: 'h"时"mm"分"ss"秒"', 57: 'yyyy"年"m"月"', 58: 'm"月"d"日"' };
const months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const days = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

const general = (value: number) => Math.abs(value) >= 1e15 || value !== 0 && Math.abs(value) < 1e-9 ? value.toExponential(5).replace(/\.?0+e/, "E").toUpperCase() : String(Number(value.toPrecision(12)));

/// A day counted from the start of 1900, as a spreadsheet keeps one, in the shape its cell asks for.
function dated(value: number, code: string, later: boolean): string {
  // The first spreadsheets took 1900 for a leap year, and every one since has kept the day that never was.
  const day = later ? value + 1462 : value < 60 ? value + 1 : value, at = new Date(Math.round((day - 25569) * 86400) * 1000);
  const half = /am\/pm|a\/p|上午\/下午/i.test(code), hour = at.getUTCHours(), pad = (n: number, wide: number) => String(n).padStart(wide, "0");
  const pieces = [...code.matchAll(/"([^"]*)"|\\(.)|\[(h+|m+|s+)\]|\[[^\]]*\]|(am\/pm|a\/p|上午\/下午)|(y+|m+|d+|h+|s+|a{3,4})|(\.0+)|([^])/gi)];
  return pieces.map((piece, i) => {
    const [, said, one, total, noon, mark, fraction, rest] = piece;
    if (said ?? one ?? rest) return said ?? one ?? rest;
    if (total) return pad(Math.floor(value * ({ h: 24, m: 1440, s: 86400 })[total[0]!.toLowerCase()]! + 1e-9), total.length);
    if (noon) return noon.startsWith("上") ? hour < 12 ? "上午" : "下午" : hour < 12 ? "AM" : "PM";
    if (fraction) return "." + pad(Math.floor((value * 86400 % 1) * 10 ** (fraction.length - 1)), fraction.length - 1);
    if (!mark) return "";
    const wide = mark.length, near = (from: number, step: number) => { for (let n = from + step; pieces[n]; n += step) if (pieces[n]![5] || pieces[n]![3]) return (pieces[n]![5] ?? pieces[n]![3])![0]!.toLowerCase(); };
    switch (mark[0]!.toLowerCase()) {
      case "y": return wide <= 2 ? pad(at.getUTCFullYear() % 100, 2) : String(at.getUTCFullYear());
      case "m": return near(i, -1) === "h" || near(i, 1) === "s" ? pad(at.getUTCMinutes(), wide) : wide >= 3 ? months[at.getUTCMonth()]! : pad(at.getUTCMonth() + 1, wide);
      case "d": return wide >= 4 ? days[at.getUTCDay()]! : wide === 3 ? days[at.getUTCDay()]!.slice(0, 3) : pad(at.getUTCDate(), wide);
      case "a": return (wide === 4 ? "星期" : "") + "日一二三四五六"[at.getUTCDay()];
      case "h": return pad(half ? hour % 12 || 12 : hour, wide);
      default: return pad(at.getUTCSeconds(), wide);
    }
  }).join("");
}

const isDate = (code: string) => /[ymdhs]|a{3}/i.test(code.replace(/"[^"]*"|\\.|\[(?!h+\]|m+\]|s+\])[^\]]*\]|general/gi, ""));

/// A number as its cell shows it.
export function shown(value: number, code: string, later = false): string {
  if (!code || /^general$/i.test(code) || code === "@") return general(value);
  const parts = code.split(/;(?=(?:[^"]*"[^"]*")*[^"]*$)/), part = value < 0 && parts[1] !== undefined ? parts[1] : value === 0 && parts[2] !== undefined ? parts[2] : parts[0]!;
  if (isDate(part)) return dated(value, part, later);
  const size = value < 0 && parts[1] !== undefined ? -value : value;
  const clean = part.replace(/\[\$([^\]-]*)[^\]]*\]/g, '"$1"').replace(/\[[^\]]*\]/g, "").replace(/_./g, "").replace(/\*./g, "");
  // The digits are one run of marks with words on either side of it.
  const digits = /[#0?](?:[#0?,. ]*[#0?])?(?:,+(?![#0?]))?(?:E[+-]0+)?/i.exec(clean.replace(/"[^"]*"|\\./g, words => " ".repeat(words.length)));
  const plain = (text: string) => text.replace(/"([^"]*)"|\\(.)/g, "$1$2");
  if (!digits) return plain(clean).replace(/general/i, general(size));
  const [mark] = digits, before = plain(clean.slice(0, digits.index)), after = plain(clean.slice(digits.index + mark.length));
  const scaled = size * 100 ** (clean.replace(/"[^"]*"/g, "").split("%").length - 1) / 1000 ** (/,+$/.exec(mark)?.[0].length ?? 0);
  const [whole = "", fraction = ""] = mark.replace(/,+$/, "").split(".");
  if (/E/i.test(mark)) return before + scaled.toExponential(/\.(0+)/.exec(mark)?.[1]!.length ?? 0).replace(/e([+-])(\d)$/, "E$10$2").toUpperCase() + after;
  if (/\?\/\?|#\/#/.test(clean)) return general(size);
  const least = (fraction.match(/0/g) ?? []).length, most = fraction.replace(/[^#0?]/g, "").length;
  const text = new Intl.NumberFormat("en-US", { minimumFractionDigits: least, maximumFractionDigits: Math.max(least, most), useGrouping: whole.includes(","), minimumIntegerDigits: Math.max(1, (whole.match(/0/g) ?? []).length) }).format(scaled);
  return (text.startsWith("-") ? "-" + before + text.slice(1) : before + text) + after;
}

/// A cell's place from its name: `C7` is the third column of the seventh row.
export function place(name: string): [number, number] {
  const [, letters = "", digits = "1"] = /^\$?([A-Z]+)\$?(\d+)/i.exec(name) ?? [];
  return [[...letters.toUpperCase()].reduce((sum, letter) => sum * 26 + letter.charCodeAt(0) - 64, 0) - 1, Number(digits) - 1];
}

const most = 50_000;

/// A workbook: every sheet with its values as they are shown, their formulas behind them and merged cells in one piece.
export function excel(data: Uint8Array): Paper {
  const archive = new Archive(data), main = [...relations(archive, "").values()].find(({ kind }) => kind === "officeDocument")?.to ?? "xl/workbook.xml";
  const source = archive.text(main), missing = new Set<Missing>();
  if (source === undefined || /\.bin$/i.test(main)) throw new Unreadable("damaged");
  const book = tags(parse(source))[0], links = relations(archive, main), later = on(down(book, "workbookPr")) && /^(1|true)$/.test(down(book, "workbookPr")?.attrs.date1904 ?? "");
  const part = (kind: string) => {
    const path = [...links.values()].find(link => link.kind === kind)?.to, text = path && archive.text(path);
    return text ? tags(parse(text))[0] : undefined;
  };
  // A phonetic guide stands beside the words it reads out and is not one of them.
  const said = (tag: Tag) => tags(tag).map(kid => kid.name === "t" ? words(kid) : kid.name === "r" ? words(down(kid, "t")) : "").join("");
  const shared = tags(part("sharedStrings"), "si").map(said), styles = part("styles");
  const codes = new Map(tags(down(styles, "numFmts"), "numFmt").map(({ attrs }) => [Number(attrs.numFmtId), attrs.formatCode ?? ""]));
  const strong = tags(down(styles, "fonts"), "font").map(font => !!down(font, "b") && on(down(font, "b")));
  const looks = tags(down(styles, "cellXfs"), "xf").map(xf => {
    const id = Number(xf.attrs.numFmtId ?? 0), side = down(xf, "alignment")?.attrs.horizontal;
    return { code: codes.get(id) ?? known[id] ?? "", strong: strong[Number(xf.attrs.fontId ?? 0)], side: side === "right" || side === "center" ? side as "right" | "center" : undefined, left: side === "left" };
  });

  const sheets = tags(down(book, "sheets"), "sheet").flatMap(({ attrs }): Sheet[] => {
    const link = links.get(attrs["r:id"] ?? ""), text = link && archive.text(link.to);
    if (!link || text === undefined) return [];
    if (link.kind === "chartsheet") { missing.add("chart"); return []; }
    const sheet = tags(parse(text))[0], rows: Cell[][] = [], lines = tags(down(sheet, "sheetData"), "row"), formulas = new Map<string, string>();
    if (lines.length > most) missing.add("rows");
    if ([...relations(archive, link.to).values()].some(({ kind, to }) => kind === "drawing" && [...relations(archive, to).values()].some(({ kind }) => kind === "chart"))) missing.add("chart");
    let next = 0;
    for (const line of lines.slice(0, most)) {
      const at = line.attrs.r ? Number(line.attrs.r) - 1 : next, cells: Cell[] = [];
      next = at + 1;
      if (at > most * 4) { missing.add("rows"); break; }
      let to = 0;
      for (const cell of tags(line, "c")) {
        const [x] = cell.attrs.r ? place(cell.attrs.r) : [to], look = looks[Number(cell.attrs.s ?? 0)], raw = words(down(cell, "v")), kind = cell.attrs.t ?? "n", f = down(cell, "f");
        to = x + 1;
        const value = kind === "n" && raw !== "" ? Number(raw) : undefined;
        const shows = kind === "s" ? shared[Number(raw)] ?? "" : kind === "inlineStr" ? said(down(cell, "is") ?? cell) : kind === "b" ? raw === "1" ? "TRUE" : "FALSE" : value === undefined || Number.isNaN(value) ? raw : shown(value, look?.code ?? "", later);
        // A formula written once for many cells is kept in the first of them. The others name it.
        const group = f?.attrs.t === "shared" ? f.attrs.si : undefined, own = words(f);
        if (group !== undefined && own) formulas.set(group, own);
        const formula = f && "=" + (own || formulas.get(group ?? "") || "");
        if (x > 16384) continue;
        while (cells.length < x) cells.push({ text: "" });
        // A program that writes formulas without working them out leaves no value. The formula is then all there is to read.
        cells[x] = { text: shows || kind !== "n" ? shows : formula ?? "", value, strong: look?.strong || undefined, side: look?.side ?? (value !== undefined && !look?.left ? "right" : undefined), formula };
      }
      while (rows.length < at) rows.push([]);
      rows[at] = cells;
    }
    for (const { attrs: { ref = "" } } of tags(down(sheet, "mergeCells"), "mergeCell")) {
      const [from, end = from] = ref.split(":"), [x, y] = place(from!), [right, bottom] = place(end!);
      if (!rows[y]) continue;
      for (let row = y; row <= Math.min(bottom, rows.length - 1); row++) for (let at = x; at <= right; at++) {
        while (rows[row]!.length <= at) rows[row]!.push({ text: "" });
        if (row !== y || at !== x) rows[row]![at] = { text: "", covered: true };
      }
      rows[y]![x] = { ...rows[y]![x]!, wide: right - x + 1, tall: Math.min(bottom, rows.length - 1) - y + 1 };
    }
    return [{ name: attrs.name ?? "", rows, hidden: attrs.state === "hidden" || attrs.state === "veryHidden" || undefined }];
  });
  if (!sheets.length && !deep(book, "sheet").length) throw new Unreadable("damaged");
  return { sheets, missing: [...missing] };
}
