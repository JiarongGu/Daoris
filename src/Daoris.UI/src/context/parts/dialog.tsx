import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { firstFocusable } from "../../foundation/focus.ts";
import { useLatest } from "../../foundation/hooks.ts";
import { enterModal } from "../../foundation/layers.ts";
import { cx, isComposing } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { useContextWords } from "../core/words.tsx";
import type { Awaitable } from "../core/types.ts";
import { Field, Input } from "./fields.tsx";
import { Notice } from "./basics.tsx";

export interface DialogProps {
  title: string;
  description?: ReactNode;
  onClose: () => void;
  children?: ReactNode;
  /** 底部按钮。未保存的提醒出现时会让位。 */
  footer?: ReactNode;
  size?: "sm" | "md" | "lg";
  /** 有未保存的内容：按 Esc、点外面或点关闭时先问一句。 */
  dirty?: boolean;
  /** 正在进行，不能关。 */
  busy?: boolean;
  /** 操作没成的原因。固定在按钮上方，内容再长也看得到。 */
  error?: string;
  /** 给了就用 form 包住内容，回车或 Ctrl+Enter 提交。 */
  onSubmit?: () => void;
  className?: string;
}

/** 模态对话框。原生 dialog：焦点锁在里面，关掉后回到原处。 */
export function Dialog({ title, description, onClose, children, footer, size = "md", dirty, busy, error, onSubmit, className }: DialogProps) {
  const { common: w } = useContextWords();
  const box = useRef<HTMLDialogElement>(null);
  const pressed = useRef(false);
  const [asking, setAsking] = useState(false);
  const id = useId();
  const leave = useLatest(() => {
    if (busy) return;
    if (dirty && !asking) { setAsking(true); return; }
    onClose();
  });
  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    if (!node.open) node.showModal();
    // 浏览器会把焦点给右上角的关闭；这里改成先给要填的那一处，没有就给底部第一个按钮，也就是取消
    const part = (name: string) => { const root = node.querySelector(`.du-context-dialog-${name}`); return root && firstFocusable(root); };
    (node.querySelector<HTMLElement>("[data-first]") ?? part("body") ?? part("foot"))?.focus({ preventScroll: true });
    const away = enterModal();
    const stop = (event: Event) => { event.preventDefault(); leave(); };
    node.addEventListener("cancel", stop);
    return () => { away(); node.removeEventListener("cancel", stop); node.close(); };
  }, [leave]);
  useEffect(() => { if (!dirty) setAsking(false); }, [dirty]);
  const content = (
    <>
      <header className="du-context-dialog-head">
        <div>
          <h2 id={`${id}t`}>{title}</h2>
          {description && <p id={`${id}d`}>{description}</p>}
        </div>
        <IconButton label={w.close} icon="close" size="sm" onClick={() => leave()} disabled={busy} />
      </header>
      {children && <div className="du-context-dialog-body">{children}</div>}
      {error && <div className="du-context-dialog-error"><Notice tone="danger" live>{error}</Notice></div>}
      {(footer || asking) && (
        <footer className="du-context-dialog-foot">
          {asking ? (
            <>
              <span role="alert" className="du-context-dialog-ask">{w.discardAsk}</span>
              <Button size="sm" variant="ghost" onClick={() => setAsking(false)}>{w.keepEditing}</Button>
              <Button size="sm" tone="danger" onClick={onClose}>{w.discard}</Button>
            </>
          ) : footer}
        </footer>
      )}
    </>
  );
  return (
    <dialog ref={box} aria-labelledby={`${id}t`} aria-describedby={description ? `${id}d` : undefined} className={cx("du-context", "du-context-dialog", `du-context-dialog-${size}`, className)}
      onPointerDown={(event) => { pressed.current = event.target === box.current; event.stopPropagation(); }}
      onClick={(event) => { event.stopPropagation(); if (pressed.current && event.target === box.current) leave(); pressed.current = false; }}
      onKeyDown={(event: KeyboardEvent<HTMLDialogElement>) => {
        if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) {
          event.preventDefault();
          box.current?.querySelector("form")?.requestSubmit();
        }
        event.stopPropagation();
      }}>
      {onSubmit
        ? <form noValidate className="du-context-dialog-frame" onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); if (!busy) onSubmit(); }}>{content}</form>
        : <div className="du-context-dialog-frame">{content}</div>}
    </dialog>
  );
}

export interface ConfirmProps {
  title: string;
  children?: ReactNode;
  confirm: string;
  danger?: boolean;
  /** 要求照着输入的字，用于不可挽回的事。 */
  typed?: string;
  typedLabel?: string;
  onConfirm: () => Awaitable<unknown>;
  onClose: () => void;
}

/** 确认。失败时留在原处说明原因，成功后自己关上。 */
export function Confirm({ title, children, confirm, danger, typed, typedLabel, onConfirm, onClose }: ConfirmProps) {
  const { common: w } = useContextWords();
  const task = useTask();
  const [text, setText] = useState("");
  const ready = !typed || text.trim() === typed;
  const go = () => { if (ready) void task.run(onConfirm).then((done) => { if (done) onClose(); }); };
  return (
    <Dialog title={title} size="sm" onClose={onClose} busy={task.pending} error={task.error} onSubmit={go}
      footer={<><Button onClick={onClose} disabled={task.pending}>{w.cancel}</Button><Button type="submit" variant="solid" tone={danger ? "danger" : "accent"} disabled={!ready} busy={task.pending}>{confirm}</Button></>}>
      <div className="du-context-stack">
        {children && <div className="du-context-prose">{children}</div>}
        {typed && <Field label={typedLabel ?? typed}>{(field) => <Input {...field} data-first value={text} autoComplete="off" onChange={(event) => setText(event.target.value)} />}</Field>}
      </div>
    </Dialog>
  );
}
