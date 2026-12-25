import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { isComposing } from "../../foundation/utils.ts";
import type { DataColumn } from "./types.ts";
import "../styles/base.css";
import "../styles/table.css";

export interface EditState { key: string; column: string; start: string; problem?: string | undefined }

/**
 * 格子里的编辑。回车提交并留在原处，Tab 提交并去下一个可编辑的格子，Escape 放弃，点到别处等于提交。
 * 不合格时不提交，说明原因，输入的内容留着。
 */
export function CellEdit<Row>({ column, state, onCommit, onCancel }: {
  column: DataColumn<Row>; state: EditState; onCommit: (draft: string, then: "stay" | "next" | "back") => void; onCancel: () => void;
}) {
  const [draft, setDraft] = useState(state.start);
  const node = useRef<HTMLInputElement & HTMLSelectElement>(null);
  const left = useRef(false);
  useEffect(() => {
    node.current?.focus({ preventScroll: true });
    if (node.current instanceof HTMLInputElement) node.current.select();
  }, []);
  const editor = column.edit!;
  const commit = (value: string, then: "stay" | "next" | "back") => { if (!left.current) onCommit(value, then); };
  const shared = {
    ref: node, className: "du-data-editor", "aria-label": column.title, "aria-invalid": state.problem ? true : undefined,
    onKeyDown: (event: KeyboardEvent) => {
      if (isComposing(event)) return;
      event.stopPropagation();
      if (event.key === "Enter") { event.preventDefault(); commit(draft, "stay"); }
      else if (event.key === "Tab") { event.preventDefault(); commit(draft, event.shiftKey ? "back" : "next"); }
      else if (event.key === "Escape") { event.preventDefault(); left.current = true; onCancel(); }
    },
    onBlur: () => commit(draft, "stay"),
  };
  return <span className="du-data-edit">
    {editor.kind === "choice"
      ? <select {...shared} value={draft} onChange={(event) => { setDraft(event.currentTarget.value); commit(event.currentTarget.value, "stay"); }}>
          {editor.options?.map((option) => <option key={option.value} value={option.value}>{option.label}</option>)}
        </select>
      : <input {...shared} type="text" inputMode={editor.kind === "number" ? "decimal" : undefined} value={draft} data-align={column.align} onChange={(event) => setDraft(event.currentTarget.value)} />}
    {state.problem && <span className="du-data-edit-problem" role="alert">{state.problem}</span>}
  </span>;
}
