import { useMemo, useState } from "react";
import { ChangeReview, CodeBlock, diffText, parsePatch, type DiffMode, type LineAction, type LineRange } from "@daoris/ui/developer";
import { ui } from "../core/translate.ts";
import "./code.css";

/// Where the lines a person picked can go: a conversation, a review. They may be several runs. A line of a change keeps its sign, and runs that do
/// not follow one another each stand under their own `@@`.
export interface Send { label: string; run: (text: string, lines: readonly LineRange[]) => void; disabled?: boolean }

export const sending = (send?: Send): LineAction[] | undefined =>
  send && [{ id: "send", icon: "send", label: send.label, disabled: send.disabled, onSelect: (lines, text) => send.run(text, lines) }];

// The layout a person chose holds for every comparison in the window.
let preferred: DiffMode | undefined;

export interface DiffViewProps {
  /// A patch of one file or many, or the two versions themselves.
  patch?: string;
  before?: string;
  after?: string;
  path?: string;
  label?: string;
  /// The rest of a long patch, asked for as its end comes near.
  more?: () => void;
  loading?: boolean;
  send?: Send;
  /// Read a changed file itself, at the line in view.
  open?: (path: string, line?: number) => void;
}

/// What changed, drawn as a conversation draws it. The page adds what its lines and files lead to, and keeps the layout the person chose.
export function DiffView({ patch, before, after, path = "", label, more, loading, send, open }: DiffViewProps) {
  const files = useMemo(() => patch !== undefined ? parsePatch(patch, path) : before === after ? [] : [diffText(before ?? null, after ?? null, { path })], [patch, before, after, path]);
  const [mode, choose] = useState<DiffMode | "auto">(preferred ?? "auto");
  // A patch no line of which can be read is still what was handed over.
  if (!files.length && patch?.trim()) return <CodeBlock value={patch} language="diff" title={label ?? (path || undefined)} size="small" />;
  return <div className="content-reader">
    <ChangeReview plain files={files} patch={patch} title={label ?? (files[0]?.path ? undefined : ui("inspect.changes"))} size="small" defaultWrap mode={mode} onModeChange={next => choose(preferred = next)}
      actions={sending(send)} partial={more || loading ? { busy: loading, onMore: more } : undefined} onOpenFile={open && ((file, line) => open(file.path || path, line))} />
  </div>;
}
