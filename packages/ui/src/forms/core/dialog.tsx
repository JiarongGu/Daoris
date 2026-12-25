import { useId } from "react";
import type { ReactNode } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { cx } from "./base.ts";
import { useWords } from "./words.tsx";
import { firstFocusable } from "../../foundation/focus.ts";
import { useModal } from "../../foundation/modal.ts";
import "../styles/base.css";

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

/** 编辑附件、图片、长文本时用的弹窗。 */
export function Dialog(props: DialogProps) {
  return props.open ? <Sheet {...props} /> : null;
}

function Sheet({ onClose, title, actions, footer, wide, className, children }: DialogProps) {
  const heading = useId();
  const words = useWords();
  const modal = useModal({ onLeave: onClose, focus: (node) => firstFocusable(node.querySelector(".du-forms-dialog-body") ?? node), outside: true });

  return (
    <dialog
      {...modal}
      aria-labelledby={heading}
      className={cx("du-forms-dialog", wide && "is-wide", className)}
    >
      <div className="du-forms-dialog-sheet">
        <header className="du-forms-dialog-head">
          <h2 id={heading} className="du-forms-dialog-title" title={title}>{title}</h2>
          {actions}
          <IconButton size="sm" icon="close" label={words.close} onClick={onClose} />
        </header>
        <div className="du-forms-dialog-body">{children}</div>
        {footer ? <footer className="du-forms-dialog-foot">{footer}</footer> : null}
      </div>
    </dialog>
  );
}
