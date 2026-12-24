import { Archive, Unreadable } from "./bytes.ts";
import type { Item, Leaf, Line, Missing, Paper } from "./paper.ts";
import { deep, down, parse, relations, tags, words, type Tag } from "./xml.ts";

type Box = { x: number; y: number; width: number; height: number; turn?: number };
type Frame = { move: (box: Box) => Box };
const point = 12700;

/// A presentation: each slide as it is laid out, with its speaker notes.
export function slides(data: Uint8Array): Paper {
  const archive = new Archive(data), main = [...relations(archive, "").values()].find(({ kind }) => kind === "officeDocument")?.to ?? "ppt/presentation.xml", source = archive.text(main);
  if (source === undefined) throw new Unreadable("damaged");
  const deck = tags(parse(source))[0], links = relations(archive, main), missing = new Set<Missing>(), size = down(deck, "sldSz")?.attrs, read = (path?: string) => { const text = path && archive.text(path); return text ? tags(parse(text))[0] : undefined; };
  const width = Number(size?.cx ?? 12192000) / point, height = Number(size?.cy ?? 6858000) / point;

  function slide(path: string): Leaf {
    const own = relations(archive, path), of = (links: typeof own, kind: string) => [...links.values()].find(link => link.kind === kind)?.to;
    const layoutPath = of(own, "slideLayout"), layoutLinks = layoutPath ? relations(archive, layoutPath) : new Map(), masterPath = of(layoutLinks, "slideMaster"), masterLinks = masterPath ? relations(archive, masterPath) : new Map();
    const page = read(path), layout = read(layoutPath), master = read(masterPath), theme = new Map(tags(deep(read(of(masterLinks, "theme")), "clrScheme")[0]).map(tag => [tag.name, tags(tag)[0]?.attrs.lastClr ?? tags(tag)[0]?.attrs.val ?? "000000"]));
    const swap = { bg1: "lt1", tx1: "dk1", bg2: "lt2", tx2: "dk2", ...down(master, "clrMap")?.attrs } as Record<string, string>;
    const color = (fill?: Tag): string | undefined => {
      const tag = tags(fill)[0];
      if (!tag) return;
      const value = tag.name === "srgbClr" ? tag.attrs.val : tag.name === "sysClr" ? tag.attrs.lastClr : tag.name === "schemeClr" ? theme.get(swap[tag.attrs.val!] ?? tag.attrs.val!) : undefined;
      if (!value) return;
      const part = (name: string) => Number(down(tag, name)?.attrs.val ?? NaN) / 100000, more = part("lumOff") || 0, times = Number.isNaN(part("lumMod")) ? 1 : part("lumMod"), tint = part("tint");
      return "#" + [0, 2, 4].map(at => { const base = parseInt(value.slice(at, at + 2), 16) / 255 * times + more; return Math.round(Math.min(1, Number.isNaN(tint) ? base : base * tint + 1 - tint) * 255).toString(16).padStart(2, "0"); }).join("");
    };
    const filled = (tag?: Tag) => color(down(tag, "solidFill")) ?? color(tags(down(tag, "gradFill", "gsLst"), "gs")[0]);
    const spot = (tag?: Tag): Box | undefined => {
      const at = down(tag, "off")?.attrs, size = down(tag, "ext")?.attrs;
      return at && size ? { x: Number(at.x) / point, y: Number(at.y) / point, width: Number(size.cx) / point, height: Number(size.cy) / point, turn: Number(tag!.attrs.rot ?? 0) / 60000 || undefined } : undefined;
    };
    const kindOf = (shape: Tag) => deep(shape, "ph")[0]?.attrs;
    // A shape that says nothing of its place stands where the layout, or the master behind it, put the one of its kind.
    const behind = (shape: Tag): Tag[] => {
      const ask = kindOf(shape);
      if (!ask) return [];
      const kind = ask.type ?? "body", alike = (other?: string) => (other ?? "body") === kind || /title/i.test(kind) && /title/i.test(other ?? "");
      return [layout, master].flatMap(from => { const all = deep(from, "sp").filter(kindOf); return all.find(shape => ask.idx && kindOf(shape)!.idx === ask.idx) ?? all.find(shape => alike(kindOf(shape)!.type)) ?? []; });
    };
    const said: string[] = [], items: Item[] = [];
    function lines(body: Tag, shape?: Tag): Line[] {
      const above = shape ? behind(shape) : [], kind = shape && kindOf(shape)?.type, title = /title/i.test(kind ?? ""), styles = down(master, "txStyles", title ? "titleStyle" : kind || shape && kindOf(shape) ? "bodyStyle" : "otherStyle");
      const shrink = Number(down(body, "bodyPr", "normAutofit")?.attrs.fontScale ?? 100000) / 100000, counts: number[] = [];
      return tags(body, "p").map(paragraph => {
        const own = down(paragraph, "pPr"), depth = Number(own?.attrs.lvl ?? 0), level = `lvl${depth + 1}pPr`;
        const from = [down(body, "lstStyle", level), ...above.map(tag => down(tag, "txBody", "lstStyle", level)), down(styles, level)], first = <T,>(pick: (tag?: Tag) => T | undefined) => { for (const tag of [own, ...from]) { const found = pick(tag); if (found !== undefined) return found; } };
        const usual = (name: string) => { for (const tag of from) { const value = down(tag, "defRPr")?.attrs[name]; if (value !== undefined) return value; } };
        const base = Number(usual("sz") ?? 1800) / 100 * shrink, ink = from.map(tag => filled(down(tag, "defRPr"))).find(Boolean) ?? color({ name: "", attrs: {}, kids: [{ name: "schemeClr", attrs: { val: "tx1" }, kids: [] }] });
        const runs = tags(paragraph).flatMap(run => {
          if (run.name === "br") return [{ text: "\n" }];
          if (run.name !== "r" && run.name !== "fld") return [];
          const look = down(run, "rPr"), size = look?.attrs.sz, yes = (name: string) => /^(1|true)$/.test(look?.attrs[name] ?? usual(name) ?? "");
          return [{ text: words(down(run, "t")), size: size ? Number(size) / 100 * shrink : undefined, color: filled(look) ?? ink, strong: yes("b") || undefined, slant: yes("i") || undefined, under: look?.attrs.u && look.attrs.u !== "none" ? true : undefined }];
        });
        const side = first(tag => tag?.attrs.algn), none = first(tag => down(tag, "buNone") ? true : down(tag, "buChar") || down(tag, "buAutoNum") ? false : undefined), bullet = first(tag => down(tag, "buChar")?.attrs.char), auto = first(tag => down(tag, "buAutoNum"));
        const written = runs.some(({ text }) => text.trim());
        if (written && none === false && auto) counts[depth] = (counts[depth] ?? 0) + 1;
        if (written) said.push((none === false ? "  ".repeat(depth) + (auto ? counts[depth] + ". " : "- ") : title ? "### " : "") + runs.map(({ text }) => text).join("").replaceAll("\n", " "));
        return { size: base, depth: depth || undefined, side: side === "ctr" ? "center" as const : side === "r" ? "right" as const : undefined, bullet: written && none === false ? auto ? counts[depth] + "." : /[\ue000-\uf8ff]/.test(bullet ?? "") ? "•" : bullet ?? "•" : undefined, runs };
      });
    }
    function put(shapes: Tag[], frame: Frame, links: typeof own, quiet = false) {
      for (const shape of shapes) {
        const look = down(shape, "spPr"), about = deep(shape, "cNvPr")[0]?.attrs;
        if (about?.hidden === "1" || quiet && kindOf(shape)) continue;
        if (shape.name === "grpSp") {
          const at = down(shape, "grpSpPr", "xfrm"), box = spot(at), from = down(at, "chOff")?.attrs, size = down(at, "chExt")?.attrs;
          const x = Number(from?.x ?? 0) / point, y = Number(from?.y ?? 0) / point, across = box && Number(size?.cx) ? box.width / (Number(size!.cx) / point) : 1, along = box && Number(size?.cy) ? box.height / (Number(size!.cy) / point) : 1;
          put(tags(shape), { move: inner => frame.move(box ? { ...inner, x: box.x + (inner.x - x) * across, y: box.y + (inner.y - y) * along, width: inner.width * across, height: inner.height * along } : inner) }, links, quiet);
          continue;
        }
        if (shape.name === "AlternateContent") { put(tags(down(shape, "Fallback") ?? down(shape, "Choice")), frame, links, quiet); continue; }
        const found = spot(down(look, "xfrm") ?? down(shape, "xfrm")) ?? behind(shape).map(tag => spot(down(tag, "spPr", "xfrm"))).find(Boolean);
        if (!found) {
          // Nothing says where it stands, so it cannot be drawn. What it says is still part of the slide.
          const body = down(shape, "txBody"), before = said.length;
          if (body) lines(body, shape);
          if (said.length > before) missing.add("object");
          continue;
        }
        const box = frame.move(found), edge = color(down(look, "ln", "solidFill"));
        if (shape.name === "pic") {
          const to = links.get(deep(shape, "blip")[0]?.attrs["r:embed"] ?? "")?.to, src = to && archive.picture(to);
          if (src) items.push({ kind: "picture", at: [box.width, 0, 0, box.height, box.x, box.y], src, alt: about?.descr }); else missing.add("picture");
          if (about?.descr) said.push(`[${about.descr}]`);
        }
        else if (shape.name === "cxnSp") {
          const turned = down(look, "xfrm")?.attrs, [top, foot] = turned?.flipV === "1" ? [box.y + box.height, box.y] : [box.y, box.y + box.height];
          items.push({ kind: "path", d: `M${box.x} ${top}L${box.x + box.width} ${foot}`, edge: edge ?? "#7f7f7f", width: Number(down(look, "ln")?.attrs.w ?? point) / point });
        }
        else if (shape.name === "graphicFrame") {
          const table = deep(shape, "tbl")[0];
          if (!table) { missing.add(deep(shape, "chart").length ? "chart" : "object"); items.push({ kind: "box", ...box, body: [], edge: "#a6a6a6" }); continue; }
          const columns = tags(down(table, "tblGrid"), "gridCol").map(({ attrs }) => Number(attrs.w) / point), rows = tags(table, "tr");
          let y = box.y;
          for (const [at, row] of rows.entries()) {
            const tall = Number(row.attrs.h ?? 0) / point, cells: string[] = [];
            let x = box.x;
            for (const [i, cell] of tags(row, "tc").entries()) {
              const wide = columns.slice(i, i + Number(cell.attrs.gridSpan ?? 1)).reduce((sum, width) => sum + width, 0), before = said.length, body = down(cell, "txBody");
              if (cell.attrs.hMerge !== "1" && cell.attrs.vMerge !== "1" && body) items.push({ kind: "box", x, y, width: wide, height: rows.slice(at, at + Number(cell.attrs.rowSpan ?? 1)).reduce((sum, row) => sum + Number(row.attrs.h ?? 0) / point, 0), body: lines(body), fill: filled(down(cell, "tcPr")), edge: "#bfbfbf", stand: down(cell, "tcPr")?.attrs.anchor === "ctr" ? "middle" : "top" });
              cells.push(said.splice(before).join(" "));
              x += columns[i] ?? 0;
            }
            said.push(`| ${cells.join(" | ")} |` + (at ? "" : `\n|${" --- |".repeat(cells.length)}`));
            y += tall;
          }
        }
        else if (shape.name === "sp") {
          const body = down(shape, "txBody"), anchor = [shape, ...behind(shape)].map(tag => down(tag, "txBody", "bodyPr")?.attrs.anchor).find(Boolean), form = down(look, "prstGeom")?.attrs.prst ?? "";
          const accent = down(shape, "style", "fillRef"), fill = down(look, "noFill") ? undefined : filled(look) ?? (accent && accent.attrs.idx !== "0" ? color(accent) : undefined), text = body ? lines(body, shape) : [];
          if (fill || edge || text.some(({ runs }) => runs.length)) items.push({ kind: "box", ...box, body: text, fill, edge, stand: anchor === "ctr" ? "middle" : anchor === "b" ? "bottom" : "top", round: /ellipse|round/i.test(form) || undefined });
        }
      }
    }
    const still = { move: (box: Box) => box }, ground = [page, layout, master].map(tag => down(tag, "cSld", "bg")).find(Boolean), kept = said.length;
    if (page?.attrs.showMasterSp !== "0") { if (layout?.attrs.showMasterSp !== "0") put(tags(down(master, "cSld", "spTree")), still, masterLinks, true); put(tags(down(layout, "cSld", "spTree")), still, layoutLinks, true); }
    // What every slide repeats is drawn on each and read on none.
    said.length = kept;
    put(tags(down(page, "cSld", "spTree")), still, own);
    const notes = deep(read(of(own, "notesSlide")), "sp").filter(shape => kindOf(shape)?.type === "body").flatMap(shape => tags(down(shape, "txBody"), "p").map(line => deep(line, "t").map(words).join(""))).join("\n").trim();
    return { width, height, items, text: said.join("\n"), notes: notes || undefined, fill: filled(down(ground, "bgPr")) ?? color(down(ground, "bgRef")) ?? "#ffffff" };
  }

  const leaves = tags(down(deck, "sldIdLst"), "sldId").flatMap(({ attrs }) => links.get(attrs["r:id"] ?? "") ?? []).map(({ to }) => slide(to));
  return { leaves, missing: [...missing] };
}
