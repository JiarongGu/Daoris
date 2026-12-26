// Panels made small: still running, still worth a look, out of the way. They stand under the details, or float in a corner of the conversation while the details are put away.
import { cx } from "../../foundation/utils.ts";
import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { renderIcon, type IconSource } from "../../foundation/Icon.tsx";
import { useControlled, useSize } from "../core/hooks";
import type { ConversationListWords } from "../core/list-words";
import { useListWords } from "../list/use-words";
import { StateMark } from "../parts/StateMark";
import type { ConversationSize, RunState } from "../types";
import "../base.css";
import { beginDrag } from "../../foundation/drag.ts";
import "./panels.css";

export interface ConversationPanel {
  id: string;
  title: string;
  icon?: IconSource;
  state?: RunState;
  /** 标题旁的一句，例如最近一行输出。 */
  description?: string;
  /** 缩小后的样子。只看不点，点了就放大。 */
  preview?: ReactNode;
}

export type ConversationCorner = "top-left" | "top-right" | "bottom-left" | "bottom-right";

export interface MinimizedPanelsProps extends RootProps<HTMLElement> {
  panels: readonly ConversationPanel[];
  /** 放回原来的大小。 */
  onRestore: (id: string) => void;
  onClose?: (id: string) => void;
  /** 浮在会话流的一角。放进 `ConversationFlow` 的 `children`，或者任何有定位的容器里。 */
  floating?: boolean;
  corner?: ConversationCorner;
  defaultCorner?: ConversationCorner;
  onCornerChange?: (corner: ConversationCorner) => void;
  size?: ConversationSize;
  words?: Partial<ConversationListWords>;
}

export function MinimizedPanels({ panels, onRestore, onClose, floating, corner: held, defaultCorner = "bottom-right", onCornerChange, size, words, className, style, ref }: MinimizedPanelsProps) {
  const scale = useSize(size), say = useListWords(words), root = useRef<HTMLElement>(null), [corner, setCorner] = useControlled(held, defaultCorner, onCornerChange), [pulled, setPulled] = useState<{ dx: number; dy: number }>();
  const outer = useMergedRef(root, ref);
  if (!panels.length) return null;
  const grab = (event: PointerEvent) => {
    const button = (event.target as Element).closest("button");
    if (!floating || button && !button.hasAttribute("data-grip")) return;
    beginDrag(event, {
      cursor: "move", onStart: () => setPulled({ dx: 0, dy: 0 }), onMove: ({ dx, dy }) => setPulled({ dx, dy }),
      onEnd: kept => {
        const box = root.current?.getBoundingClientRect(), room = root.current?.offsetParent?.getBoundingClientRect();
        setPulled(undefined);
        if (!kept || !box || !room) return;
        setCorner(`${box.top + box.height / 2 < room.top + room.height / 2 ? "top" : "bottom"}-${box.left + box.width / 2 < room.left + room.width / 2 ? "left" : "right"}`);
      },
    });
  };
  const keyed = (event: KeyboardEvent) => {
    const [y, x] = corner.split("-") as ["top" | "bottom", "left" | "right"];
    const next = event.key === "ArrowLeft" ? `${y}-left` as const : event.key === "ArrowRight" ? `${y}-right` as const : event.key === "ArrowUp" ? `top-${x}` as const : event.key === "ArrowDown" ? `bottom-${x}` as const : undefined;
    if (!next) return;
    event.preventDefault();
    event.stopPropagation();
    setCorner(next);
  };
  return <section ref={outer} className={cx("du-conversation du-conversation-panels", className)} data-size={scale} data-floating={floating || undefined} data-corner={floating ? corner : undefined} data-pulled={pulled ? true : undefined} aria-label={say.panels}
    style={{ ...(pulled && { transform: `translate(${pulled.dx}px, ${pulled.dy}px)` }), ...style }}>
    {panels.map(({ id, title, icon = "panelBottom", state, description, preview }, n) => <article key={id} className="du-conversation-panel" aria-label={title}>
      <header onPointerDown={grab}>
        {renderIcon(icon, "sm")}<span className="du-conversation-panel-title" title={description ? `${title}\n${description}` : title}>{title}{description && <small>{description}</small>}</span>{state && state !== "idle" && <StateMark state={state} label size="sm" />}
        {floating && n === 0 && <IconButton size="xs" icon="drag" data-grip="" label={say.movePanels} hint={say.moveHint} onKeyDown={keyed} onClick={() => setCorner(corner === "bottom-right" ? "bottom-left" : corner === "bottom-left" ? "top-left" : corner === "top-left" ? "top-right" : "bottom-right")} />}
        <IconButton size="xs" icon="expand" label={say.restore(title)} onClick={() => onRestore(id)} />
        {onClose && <IconButton size="xs" icon="close" label={say.shut(title)} onClick={() => onClose(id)} />}
      </header>
      {/* The buttons above say the same for the keyboard, so the picture is a second way for the pointer only. */}
      {preview && <div className="du-conversation-panel-preview" onClick={() => onRestore(id)}><div inert>{preview}</div></div>}
    </article>)}
  </section>;
}
