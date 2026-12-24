import { useEffect, useId, useRef } from "react";
import type { ReactNode } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { cx, useEvent } from "./base.ts";
import { useWords } from "./words.tsx";
import { enterModal } from "../../foundation/layers.ts";
import { firstFocusable } from "./popup.tsx";

export interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  /** 标题右侧的动作 */
  actions?: ReactNode;
  footer?: ReactNode;
  wide?: boolean;
  className?: string;
  children: ReactNode;
}

/** 编辑附件、图片、长文本时用的弹窗。浏览器自带的 dialog 负责背景不可用与焦点归还。 */
export function Dialog(props: DialogProps) {
  return props.open ? <Sheet {...props} /> : null;
}

function Sheet({ onClose, title, actions, footer, wide, className, children }: DialogProps) {
  const box = useRef<HTMLDialogElement>(null);
  const heading = useId();
  const words = useWords();
  const close = useEvent(onClose);
  const pressed = useRef(false);

  useEffect(() => {
    const node = box.current;
    if (!node) return;
    const before = document.activeElement as HTMLElement | null;
    if (!node.open) node.showModal();
    const away = enterModal();
    (node.querySelector<HTMLElement>("[data-autofocus]") ?? firstFocusable(node.querySelector(".du-forms-dialog-body") ?? node))?.focus();
    return () => {
      away();
      if (node.open) node.close();
      if (before?.isConnected) before.focus({ preventScroll: true });
    };
  }, []);

  return (
    <dialog
      ref={box}
      aria-labelledby={heading}
      className={cx("du-forms-dialog", wide && "is-wide", className)}
      onCancel={(event) => {
        if (event.target !== event.currentTarget) return;
        event.preventDefault();
        close();
      }}
      // 按下和松开都在外面才算：在里面选字拖出去不该关掉
      onPointerDown={(event) => {
        pressed.current = event.target === event.currentTarget;
      }}
      onClick={(event) => {
        if (event.target === event.currentTarget && pressed.current) close();
      }}
    >
      <div className="du-forms-dialog-sheet">
        <header className="du-forms-dialog-head">
          <h2 id={heading} className="du-forms-dialog-title" title={title}>{title}</h2>
          {actions}
          <IconButton size="sm" icon="close" label={words.close} onClick={close} />
        </header>
        <div className="du-forms-dialog-body">{children}</div>
        {footer ? <footer className="du-forms-dialog-foot">{footer}</footer> : null}
      </div>
    </dialog>
  );
}
