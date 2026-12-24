import type { ClipboardEventHandler, DragEventHandler, ReactNode } from "react";
import { Icon } from "./icon.tsx";
import "./editor.css";

/// The one frame every message, request and answer is written in: what it answers, the words, what goes with them, and one line of tools with the
/// button that sends them at its end.
export function EditorFrame({ children, tools, actions, over, roomy, tall, drop,
  onDragOver, onDragLeave, onDrop, onPaste }: {
  children: ReactNode; tools?: ReactNode; actions?: ReactNode; over?: boolean; roomy?: boolean; tall?: boolean; drop: string;
  onDragOver?: DragEventHandler; onDragLeave?: DragEventHandler; onDrop?: DragEventHandler; onPaste?: ClipboardEventHandler;
}) {
  return <div className={["editor", tall && "tall", roomy && "roomy", over && "over"].filter(Boolean).join(" ")}
    onDragOver={onDragOver} onDragLeave={onDragLeave} onDrop={onDrop} onPaste={onPaste}>
    {children}
    <div className="editor-line">
      <div className="editor-tools">{tools}</div>
      <div className="editor-actions">{actions}</div>
    </div>
    {over && <div className="editor-drop" role="status"><Icon name="attach" />{drop}</div>}
  </div>;
}

/// A passage the words answer, as its first lines beside a rule.
export function Quoted({ from, children, remove, removing }: { from?: string; children: string; remove: () => void; removing: string }) {
  return <blockquote className="quoted">
    <div className="quoted-words">{from && <span className="quoted-from">{from}</span>}<p>{children}</p></div>
    <button type="button" className="quoted-remove" onClick={remove} aria-label={removing} title={removing}><Icon name="close" /></button>
  </blockquote>;
}
