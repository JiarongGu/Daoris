import { useEffect, useState, type ReactNode } from "react";
import { article, filed, flowOf, isDocument, parseMarkdown, readPaper, textOf, toCommas, toExcel, toPage, toWord, values, type Paper, type Trouble } from "@daoris/documents";
import type { ShelfActList } from "@daoris/ui/outputs";
import { baseName, cells, lookOf, type Watch, type Whole } from "../core/files.ts";
import { controls } from "../core/press.ts";
import type { Visit } from "../core/navigation.ts";
import type { Store } from "../core/store.ts";
import type { Refusal } from "../gen/views.ts";
import { ui, wording } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice } from "../atoms/field.tsx";
import { Flow, Leaves, SheetView } from "../atoms/paper.tsx";
import { saveFile } from "../atoms/saving.ts";
import { size } from "../atoms/size.ts";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Refused, takes } from "./reader.tsx";

export { isDocument };
const stem = (name: string) => baseName(name).replace(/\.[^.]+$/, "");

/// A text or a document in another form, as things to do with it. What it can become depends on what it holds: words an article, tables a workbook.
export function forms(name: string, paper: Paper): ShelfActList {
  const title = paper.title || stem(name), sheets = paper.sheets, kind = (bytes: Uint8Array | string) => new Blob([bytes as BlobPart]);
  const all: [string, string, () => Promise<Blob> | Blob][] = [
    [ui("desk.export.word"), ".docx", async () => kind(await toWord(flowOf(paper), wording))],
    ...sheets ? [[ui("desk.export.excel"), ".xlsx", async () => kind(await toExcel(sheets))] as [string, string, () => Promise<Blob>],
      [ui("desk.export.csv"), ".csv", () => kind(toCommas(values(sheets[0]!)))] as [string, string, () => Blob]] : [],
    [ui("desk.export.page"), ".html", () => kind(toPage(flowOf(paper), title, wording))], [ui("desk.export.markdown"), ".md", () => kind(textOf(paper, wording))],
  ];
  return all.filter(([, ending]) => !name.toLowerCase().endsWith(ending)).map(([words, ending, make]) => ({
    id: "export" + ending, icon: "download", label: `${ui("desk.export")} ${words}`, run: async () => saveFile(stem(name) + ending, await make()) }));
}

/// A text the window already holds, as something that can be saved in another form.
export function paperOf(name: string, text: string): Paper | undefined {
  const look = lookOf(name);
  return look === "article" ? { flow: parseMarkdown(article(text), filed) } : look === "table" ? { sheets: [{ name: stem(name), rows: cells(text, name).map(row => row.map(text => ({ text }))) }] } : undefined;
}

type Found = { paper?: Paper; trouble?: Trouble; refusal?: Refusal };

/// An office document, read here from its own bytes. Nothing leaves this computer and no other program is started.
export function Document({ store, name, saveAs = name, bytes, file, visit, line, head }: {
  store: Store; name: string; saveAs?: string; /** The line above it, with what can be done with it. */ head: (acts: ShelfActList) => ReactNode; /** How large it is. */ bytes?: number; visit: Visit; line?: string; file: (watch?: Watch) => Promise<Whole>;
}) {
  const heavy = (bytes ?? 0) > 64 << 20;
  const [found, find] = useState<Found>(), [done, tell] = useState(0), [agreed, agree] = useState(!heavy), [sheet, choose] = useState(0), [zoom, fit] = useState("100");
  useEffect(() => {
    if (!agreed) return;
    const stop = new AbortController();
    void (async () => {
      const whole = await file({ told: tell, stop: stop.signal });
      const next: Found = whole.bytes ? readPaper(name, new Uint8Array(await whole.bytes.arrayBuffer())) : { refusal: whole.refusal };
      if (!stop.signal.aborted) find(next);
    })();
    return () => stop.abort();
    // A new version is a new reading. The words around it changing is not.
  }, [name, line, agreed]);
  const { rows, place, status } = store.read(), here = rows.get(place), paper = found?.paper;
  const talks = here?.kind === "session" && controls(here, status?.asks).composer.includes("send");
  const top = head(takes({ store, visit, name: saveAs, file: () => file(), text: paper && (async () => ({ text: textOf(paper, wording) })) }).concat(paper ? forms(saveAs, paper) : []));
  if (!agreed) return <Box layout="stack">{top}<Paragraph tone="soft">{ui("desk.heavy", { size: size(bytes!) })}</Paragraph><Box layout="toolbar"><Button onClick={() => agree(true)}>{ui("desk.openAnyway")}</Button></Box></Box>;
  if (!found) return <>{top}<Paragraph tone="soft">{done && bytes ? ui("desk.reading", { done: size(done), all: size(bytes) }) : ui("loading")}</Paragraph></>;
  if (!paper) return <>{top}<Refused refusal={found.refusal ?? { words: { key: "desk." + found.trouble } }}>
    {found.trouble === "older" && talks && <Button onClick={() => {
      const before = store.actions.draft(place).text;
      store.actions.edit(place, { text: [before, ui("desk.convertWords", { name })].filter(Boolean).join("\n") });
    }}>{ui("desk.askConvert")}</Button>}
  </Refused></>;
  const sheets = paper.sheets?.filter(({ hidden }) => !hidden) ?? [], shown = sheets[sheet] ?? sheets[0];
  return <Box as="article" layout="stack">
    {top}
    {!!paper.missing?.length && <Text tone="muted">{ui("desk.missing", { what: paper.missing.map(what => ui(`desk.missing.${what}`)).join("、") })}</Text>}
    {sheets.length > 1 && <Box layout="segments" role="group" label={ui("desk.sheet")}>{sheets.map(({ name }, i) => <Button key={i} variant="ghost" aria-pressed={shown === sheets[i]} onClick={() => choose(i)}>{name}</Button>)}</Box>}
    {paper.flow && <Box data-reader-body="read"><Flow body={paper.flow} /></Box>}
    {shown && <SheetView key={shown.name} sheet={shown} />}
    {paper.leaves && <><Choice compact label={ui("desk.zoom")} value={zoom} edit={fit} options={["100", "150", "200", "300"]} display={value => value === "100" ? ui("desk.fit") : value + "%"} /><Leaves leaves={paper.leaves} zoom={Number(zoom)} /></>}
  </Box>;
}
