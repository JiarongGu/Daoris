// Files that go with words. A few stand as cards where they are used. Many are one list, which draws only the lines in sight and keeps to its share of the page.
import { useEffect, useRef, useState, type ReactNode, type RefObject } from "react";
import { inferKind } from "../../files/format.ts";
import { FileGlyph } from "../../files/glyph.tsx";
import { formatBytes } from "../../foundation/format.ts";
import { Icon } from "../../foundation/icon.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { List, type ListHandle } from "../../navigation/collections/List.tsx";
import { useBrought, useSoughtIn } from "../core/seek";
import type { Sought } from "../core/find";
import type { Attachment } from "../types";
import "../base.css";
import "./files.css";

/** A file as the list takes it. The composer tells more kinds apart than a message does. */
export type Filed = Omit<Attachment, "kind"> & { kind?: string | undefined };

/** Whether a place that is gone to is this file, or something written in it. */
export const inFile = ({ part }: Pick<Sought, "part">, { id }: Filed) => part === `attachment/${id}` || part.startsWith(`attachment/${id}/`);

/** All of them together, in bytes. Those whose size is not known are left out. */
export const weightOf = (files: readonly Filed[]) => files.reduce((sum, { size = 0 }) => sum + size, 0);

/** The small picture of a file. One that only says how it is fetched is fetched once the element comes into sight: undefined while it may still come, null when there is none. */
export function usePreview({ preview, loadPreview: load }: Pick<Attachment, "preview" | "loadPreview">, spot: RefObject<HTMLElement | null>): string | null | undefined {
  const [read, see] = useState<{ load: unknown; src: string | null }>();
  useEffect(() => {
    if (preview || !load || !spot.current) return;
    let here = true;
    const fetch = () => { load().catch(() => undefined).then(src => { if (here) see({ load, src: src ?? null }); }); };
    const watch = typeof IntersectionObserver === "undefined" ? undefined : new IntersectionObserver(seen => { if (seen.some(({ isIntersecting }) => isIntersecting)) { watch!.disconnect(); fetch(); } });
    if (watch) watch.observe(spot.current); else fetch();
    return () => { here = false; watch?.disconnect(); };
  }, [preview, load, spot]);
  return preview ?? (!load ? null : read?.load === load ? read.src : undefined);
}

/** What stands behind a file's name, and at the end of its line. */
export interface FileFacts { note?: string | undefined; tone?: "warning" | "danger" | undefined; end?: string | undefined }

export interface FileRowsProps<T extends Filed> {
  files: readonly T[];
  label: string;
  facts?: (file: T) => FileFacts;
  onOpen?: ((file: T) => void) | undefined;
  /** For the Delete key on the line the keyboard is at. */
  onRemove?: ((id: string) => void) | undefined;
  actions?: (file: T) => ReactNode;
}

function FileRow<T extends Filed>({ file, facts }: { file: T; facts?: ((file: T) => FileFacts) | undefined }) {
  const { id, name, kind, size, state } = file, spot = useRef<HTMLSpanElement>(null), src = usePreview(file, spot);
  const { note, tone, end = size === undefined ? "" : formatBytes(size) } = facts?.(file) ?? {};
  return <span className="du-conversation-file" title={[name, note].filter(Boolean).join("\n")}>
    <span ref={spot} className="du-conversation-file-face" data-tone={tone}>{state === "loading" ? <Spinner size="sm" /> : state === "failed" ? <Icon name="alert" size="md" />
      : src ? <img src={src} alt="" /> : <FileGlyph kind={kind === "image" || kind === "folder" ? kind : inferKind(name)} size={18} />}</span>
    <span className="du-conversation-file-name" data-part={`attachment/${id}`}>{name}</span>
    {note && <span className="du-conversation-file-note" data-tone={tone}>{note}</span>}
    {end && <span className="du-conversation-file-end">{end}</span>}
  </span>;
}

/** Many files, a line for each. The arrows walk it as one stop, and what is gone to in it is brought into sight. */
export function FileRows<T extends Filed>({ files, label, facts, onOpen, onRemove, actions }: FileRowsProps<T>) {
  const list = useRef<ListHandle>(null), at = (place: Pick<Sought, "part">) => files.find(file => inFile(place, file));
  useBrought(useSoughtIn(place => !!at(place)), place => { const file = at(place); if (file) list.current?.reveal(file.id, "center"); });
  return <div className="du-conversation-files" style={{ "--rows": Math.min(files.length, 7) } as object} onKeyDown={event => {
    if (!onRemove || event.defaultPrevented || event.key !== "Delete" && event.key !== "Backspace") return;
    const row = event.currentTarget.querySelector<HTMLElement>("[data-row][data-active]");
    if (row) { event.preventDefault(); onRemove(row.dataset.row!); }
  }}>
    <List ref={list} label={label} size="md" selectionMode="none" items={files.map(file => ({ id: file.id, label: file.name, data: file }))}
      activateOnPress onActivate={onOpen && (({ data }) => onOpen(data!))} actions={actions && (({ data }) => actions(data!))} render={({ data }) => <FileRow file={data!} facts={facts} />} />
  </div>;
}
