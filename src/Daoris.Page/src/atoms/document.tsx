import { useMemo, useState } from "react";
import { article, filed, spoken, worded, type DocumentContent } from "@daoris/documents";
import { Article, useMarkdown, type ArticleParts } from "@daoris/ui/documents";
import { cells, drawing as asPicture, leads, lookOf, sealed } from "../core/files.ts";
import { lang, ui, wording } from "../core/translate.ts";
import { CodeView, type CodeViewProps } from "./code.tsx";
import { DiffView } from "./diff.tsx";
import { Grid } from "./grid.tsx";
import { Icon } from "./icon.tsx";
import { partsOf, type Lead } from "./prose.tsx";
import "./document.css";

/// What an address inside the work opens, or nothing where it leads nowhere the window can go.
export type Follow = (address: string) => (() => void) | undefined;

export function ApplicationLink({ address }: { address: string }) {
  return /^https?:\/\/[^\s]+$/i.test(address) &&
    <a className="app-link" target="_blank" rel="noreferrer" href={address}><Icon name="external" /> {ui("inspect.external")} · {address}</a>;
}

// A link opens the web outside the window and a file of the work beside it. Any other stays the words it was given, its address as the tip.
const leading = (follow?: Follow): Lead => (to, children) => {
  const way = leads(to);
  if (way && "web" in way) return <a target="_blank" rel="noreferrer" href={way.web} title={way.web}>{children}</a>;
  const open = follow?.(to);
  return open ? <button type="button" className="reference" title={to} onClick={open}>{children}</button> : <span title={to}>{children}</span>;
};

const still = partsOf(leading());

/// One page to read, in the window's own size of type. The window has its own headings above these.
const Laid = ({ content, parts = still }: { content: DocumentContent; parts?: ArticleParts }) =>
  <Article content={content} parts={parts} measure="full" headingShift={2} titles="own" scale={0.9375} />;

/// A document another reader has already taken apart, in the window's own words where it speaks of the file.
export function Flow({ body }: { body: DocumentContent }) {
  return <Laid content={useMemo(() => worded(body, wording), [body, lang])} />;
}

/// Words as their writer laid them out. A file names its neighbours, so it gives `follow` for them.
/// Someone who speaks `breaks` a line to be read so. A file's lines may only be wrapped, and they run on.
export function Document({ text, follow, breaks }: { text: string; follow?: Follow; breaks?: boolean }) {
  return <Laid content={useMarkdown(text, breaks ? spoken : filed)} parts={useMemo(() => follow && partsOf(leading(follow)), [follow])} />;
}

function Sheet({ path, text }: { path: string; text: string }) {
  const [head = [], ...rows] = useMemo(() => cells(text, path), [text, path]);
  return <Grid label={path} head={head} rows={rows} />;
}

/// A file as its kind is read: a picture, a page, an article, a table, a patch, code or plain words. `raw` shows any of them as it was written.
/// `first` is the number of the first line of what is here, and `more` asks for the rest as the reader comes near it.
export function DocumentPreview({ path, image, text = "", complete, raw, line, first, more, loading, send, follow, breaks }: {
  path: string; image?: string; text?: string; complete: boolean; raw?: boolean; line?: number; follow?: Follow; breaks?: boolean;
} & Pick<CodeViewProps, "first" | "more" | "loading" | "send">) {
  const [failed, fail] = useState(false);
  const look = lookOf(path);
  const code = () => <CodeView path={path} text={text} line={line} first={first} more={more} loading={loading} send={send} />;
  if (raw) return code();
  if (look === "patch") return <DiffView patch={text} label={path} more={more} loading={loading} />;
  const drawing = image ?? (complete && /\.svg$/i.test(path) ? asPicture(text) : undefined);
  if (drawing) return failed ? <p role="alert">{ui("inspect.binary")}</p> :
    <img className="preview-image" alt={path} src={drawing} onError={() => fail(true)} />;
  if (complete && look === "page") return <iframe title={path} className="preview-document" sandbox="" srcDoc={sealed(text)} />;
  if (look === "article") return <Document text={article(text)} follow={follow} breaks={breaks} />;
  if (look === "table") return <Sheet path={path} text={text} />;
  return look === "text" || look === "log" ? <article className="preview-text">{text}</article> : code();
}
