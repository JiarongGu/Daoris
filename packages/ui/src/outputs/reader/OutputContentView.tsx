// 内容交给库里现成的部件去画。这里只决定谁来画、给多大地方。
import { useMemo } from "react";
import { emptyView, headHeight, rowHeights } from "../../data/table/layout.ts";
import type { DataColumn } from "../../data/table/types.ts";
import { DataTable } from "../../data/index.ts";
import { ChangeReview, CodeView, TerminalView, type FilePlace } from "../../developer/index.ts";
import { DisplayBoundary } from "../../displays/index.ts";
import { filed, isOutside, Markdown, OutsidePicture, spoken } from "../../documents/index.ts";
import { Picture, ZoomPane } from "../../media/index.ts";
import { isLive } from "../core/gather.ts";
import { ChangeFiles } from "../parts/Changes.tsx";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import type { ToolOutput } from "../../conversation/types.ts";
import { ToolOutputView } from "../../conversation/ToolCard.tsx";
import type { OutputContent, OutputItem, OutputShown } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/reader.css";

type Table = Extract<OutputContent, { type: "table" }>;
type Row = Table["rows"][number];

/** 对话里能画的查找结果和网址，在旁边也照样画。 */
function Found({ outputs, shown }: { outputs: readonly ToolOutput[]; shown: OutputShown }) {
  const { handlers: { onOpenFile, onOpenLink } } = useOutputParts();
  return (
    <div className="du-outputs-found du-conversation" tabIndex={shown.variant === "reader" ? 0 : undefined}>
      {outputs.map((output, at) => <ToolOutputView key={at} output={output} live={shown.live && at === outputs.length - 1} {...(onOpenFile ? { onOpenTarget: (path: string) => onOpenFile(path, undefined, shown.item) } : {})} {...(onOpenLink ? { onOpenLink: (url: string) => onOpenLink(url, shown.item) } : {})} />)}
    </div>
  );
}

export interface OutputContentViewProps {
  item: OutputItem;
  content: OutputContent;
  variant?: OutputShown["variant"];
  /** 摘录最多几行高。 */
  lines?: number;
  /** 地方小，收起部件自己的工具栏。 */
  tight?: boolean;
  /** 改动里正在看的文件。 */
  file?: string | undefined;
  onFile?: ((path: string) => void) | undefined;
}

// 按摘录的高度预算给出整行，最后一行不用隔着底栏读。
function tableHeight(lines: number) {
  const row = rowHeights[emptyView.rowHeight];
  return headHeight + Math.max(1, Math.floor((lines * 24 - headHeight) / row)) * row;
}

function TableContent({ label, content: { columns, rows }, height }: { label: string; content: Table; height: number | "fill" }) {
  const shown = useMemo(() => columns.map((column): DataColumn<Row> => ({ ...column, minWidth: 72, ...(column.width ? {} : { grow: 1 }) })), [columns]);
  const keys = useMemo(() => new Map(rows.map((row, at) => [row, String(at)] as const)), [rows]);
  return <DataTable<Row> label={label} columns={shown} rows={rows} rowKey={(row) => keys.get(row) ?? ""} height={height} />;
}

function Drawn({ item, content, variant = "reader", lines = 12, tight, file, onFile }: OutputContentViewProps) {
  const { handlers: { onOpenFile, onOpenLink } } = useOutputParts();
  const { open } = useOutputs();
  const reader = variant === "reader", live = isLive(item);
  const toFile = onOpenFile && ((place: FilePlace) => onOpenFile(place.path, place.line, item));
  const toUrl = onOpenLink && ((url: string) => onOpenLink(url, item));
  switch (content.type) {
    case "terminal": return (
      <TerminalView {...(content.buffer ? { buffer: content.buffer } : { text: content.text ?? "", start: content.start })} variant="bare" size="sm" state={live ? "running" : "idle"} label={item.title}
        toolbar={reader && !tight ? true : "over"} {...(reader ? {} : { fit: lines })} onOpenFile={toFile} onOpenLink={toUrl} />
    );
    case "code": return reader
      ? <CodeView value={content.text} path={content.path} language={content.language} variant="bare" size="sm" toolbar={!tight} label={item.title} />
      : <div className="du-outputs-clip" style={{ maxHeight: lines * 18 + 16 }}><CodeView value={content.text} path={content.path} language={content.language} variant="bare" size="sm" toolbar={false} stickyScope={false} label={item.title} /></div>;
    case "markdown": return (
      <div className={reader ? "du-outputs-paper" : "du-outputs-paper du-outputs-clip"} tabIndex={0} role="region" aria-label={item.title} style={reader ? undefined : { maxHeight: lines * 22 }}>
        <Markdown text={content.text} {...(content.breaks ? spoken : filed)} streaming={live} pictures="ask" headingShift={2} onOpenLink={(href, event) => { if (onOpenLink) { event.preventDefault(); onOpenLink(href, item); } }} />
      </div>
    );
    case "table": return <TableContent label={item.title} content={content} height={reader ? "fill" : tableHeight(lines)} />;
    case "image": {
      const picture = reader
      ? <ZoomPane src={content.src} alt={content.alt} width={content.width} height={content.height} variant="plain" toolbar={!tight} />
      : <Picture src={content.src} alt={content.alt} width={content.width} height={content.height} fit="contain" style={{ maxHeight: lines * 24 }} onOpen={() => open(item.id)} />;
      return isOutside(content.src) ? <OutsidePicture src={content.src} alt={content.alt ?? item.title}>{picture}</OutsidePicture> : picture;
    }
    case "changes": {
      if (!reader) return <ChangeFiles changes={content.files.map(({ path, additions, deletions }) => ({ path, added: additions, removed: deletions }))} onReview={(path) => open(item.id, path)} onAll={() => open(item.id)} />;
      const at = content.files.find((one) => one.path === file) ?? content.files[0];
      return (
        <ChangeReview files={content.files} size="sm" defaultLayout="focus" current={at?.id ?? ""} onCurrentChange={(id) => { const next = content.files.find((one) => one.id === id); if (next) onFile?.(next.path); }}
          onOpenFile={onOpenFile && ((one) => onOpenFile(one.path, undefined, item))} />
      );
    }
    case "found": return <Found outputs={content.outputs} shown={{ item, variant, live }} />;
    case "custom": return <>{content.render({ item, variant, live })}</>;
  }
}

/** 按内容的种类选画法。画的时候出了错，只坏这一处，换了内容会再试。 */
export function OutputContentView(props: OutputContentViewProps) {
  const words = useWords();
  return <DisplayBoundary title={words.broken} resetOn={[props.content]}><Drawn {...props} /></DisplayBoundary>;
}
