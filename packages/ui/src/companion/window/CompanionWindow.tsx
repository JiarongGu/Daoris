import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Children, useEffect, useId, useLayoutEffect, useRef, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { cx, firstFocusable, IconButton, isComposing, Spinner, useLatest } from "../base.ts";
import type { CompanionStatus, Size, SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { SourceChip } from "./AppMark.tsx";
import "./window.css";

export type HideReason = "escape" | "button" | "blur";

export interface CompanionWindowProps extends RootProps<HTMLElement> {
  /** 刚被唤起时为真。变成真的那一刻，焦点进到输入框；没有输入框就进正文。 */
  open?: boolean;
  /** 读屏用的名字，默认就是标题。 */
  label?: string;
  title?: ReactNode;
  /** bar 只有一条输入；panel 上面还有内容。不写就看有没有内容。 */
  variant?: "bar" | "panel";
  status?: CompanionStatus;
  /** 正在看哪个应用。 */
  source?: SourceApp;
  onSource?: () => void;
  /** 标题旁边的内容，例如选会话的 SessionSwitch。 */
  heading?: ReactNode;
  /** 标题栏右边，按钮之前。 */
  actions?: ReactNode;
  /** 横在标题下面的一条，例如 SharingBar 或断网提醒。 */
  notice?: ReactNode;
  /** 取来的内容，排在输入框上面，例如 MaterialList。 */
  materials?: ReactNode;
  /** 输入框。放已有的提示栏，这里不自己画。 */
  composer?: ReactNode;
  /** 最下面一行，例如取材的 GatherBar。 */
  footer?: ReactNode;
  /** 对话、改写结果，或者别的正文。 */
  children?: ReactNode;
  /** 正文最多多高，再多就在里面滚动。 */
  bodyHeight?: number | string;
  pinned?: boolean;
  onPinnedChange?: (pinned: boolean) => void;
  onExpand?: () => void;
  /** 要求收起。Esc 先给里面的浮层和输入框，它们都不用时才到这里。 */
  onHide?: (reason: HideReason) => void;
  /** 小窗所在的网页失去焦点时也收起，钉住时不收。默认不管，由宿主自己判断更准。 */
  hideOnBlur?: boolean;
  /** 在标题栏上按下，宿主从这里开始移动窗口。 */
  onMoveStart?: (event: PointerEvent<HTMLElement>) => void;
  /** 内容要多大。宿主按它调整窗口，免得留白或者被裁掉。 */
  onMeasure?: (size: Size) => void;
}

/** 从桌面唤起的小窗：标题、正文、取来的内容、输入框和底栏，都是槽位。 */
export function CompanionWindow({
  open = true, label, title, variant, status, source, onSource, heading, actions, notice, materials, composer, footer, children, bodyHeight,
  pinned, onPinnedChange, onExpand, onHide, hideOnBlur, onMoveStart, onMeasure, className, style, ref,
}: CompanionWindowProps) {
  const words = useCompanionWords();
  const id = useId();
  const root = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const input = useRef<HTMLDivElement>(null);
  const body = useRef<HTMLDivElement>(null);
  const hide = useLatest(onHide);
  const measure = useLatest(onMeasure);

  // 唤起之后马上能打字。已经在里面的焦点不抢。
  useEffect(() => {
    const node = root.current;
    if (!open || !node || node.contains(document.activeElement)) return;
    // 输入栏里还藏着选文件用的 input，只认能打字的。
    const typing = input.current?.querySelector<HTMLElement>('[contenteditable="true"], textarea:not(:disabled), input:is([type="text"], [type="search"], :not([type])):not(:disabled)');
    (typing ?? (body.current && firstFocusable(body.current)) ?? firstFocusable(node) ?? node).focus({ preventScroll: true });
  }, [open]);

  useEffect(() => {
    if (!open || !hideOnBlur || pinned) return;
    const away = () => { if (!document.hasFocus()) hide("blur"); };
    // 失去焦点的那一刻，焦点可能只是进了页面里的内嵌框。
    const later = () => setTimeout(away, 0);
    window.addEventListener("blur", later);
    return () => window.removeEventListener("blur", later);
  }, [open, hideOnBlur, pinned, hide]);

  const measured = onMeasure !== undefined;
  useLayoutEffect(() => {
    const node = root.current;
    if (!open || !node || !measured) return;
    const tell = () => { measure({ width: Math.ceil(node.offsetWidth), height: Math.ceil(node.offsetHeight) }); };
    const watch = new ResizeObserver(tell);
    watch.observe(node);
    return () => watch.disconnect();
  }, [open, measured, measure]);

  if (!open) return null;
  const keys = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Escape" || event.defaultPrevented || isComposing(event) || !onHide) return;
    // 从里面的浮层冒上来的键不是给小窗的。
    if (!event.currentTarget.contains(event.target as Node)) return;
    event.preventDefault();
    event.stopPropagation();
    onHide("escape");
  };
  const press = (event: PointerEvent<HTMLElement>) => {
    if (event.button !== 0 || (event.target as Element).closest("button, a, input, select, textarea, [role=button]")) return;
    onMoveStart?.(event);
  };
  // toArray 会去掉 false 和 null，只写了条件、什么都没显示时不留空白。
  const hasBody = Children.toArray(children).length > 0;
  const head = title || heading || source || actions || onPinnedChange || onExpand || onHide || status;
  return (
    <section style={style} ref={outer} tabIndex={-1} role="dialog" {...(label ? { "aria-label": label } : title ? { "aria-labelledby": id } : { "aria-label": words.handle.open })}
      data-variant={variant ?? (hasBody ? "panel" : "bar")} data-status={status} data-pinned={pinned || undefined} className={cx("du-companion-window", className)} onKeyDown={keys}>
      {head && (
        <header className="du-companion-window-head" data-du-companion-drag="" data-movable={onMoveStart ? "" : undefined} onPointerDown={press}>
          <div className="du-companion-window-title">
            {status && status !== "idle" && (
              <span className="du-companion-window-status" role="status">
                {status === "working" ? <Spinner size="sm" /> : <i aria-hidden="true" />}<span>{words.status[status]}</span>
              </span>
            )}
            {title && <h2 id={id}>{title}</h2>}
            {heading}
            {source && <SourceChip app={source} size="sm" onClick={onSource} />}
          </div>
          <div className="du-companion-window-acts">
            {actions}
            {onPinnedChange && <IconButton icon="pin" size="xs" label={pinned ? words.window.unpin : words.window.pin} pressed={pinned ?? false} onClick={() => onPinnedChange(!pinned)} />}
            {onExpand && <IconButton icon="expand" size="xs" label={words.window.expand} onClick={onExpand} />}
            {onHide && <IconButton icon="close" size="xs" label={words.window.hide} shortcut="esc" onClick={() => onHide("button")} />}
          </div>
        </header>
      )}
      {notice}
      {hasBody && <div ref={body} className="du-companion-window-body" style={{ maxHeight: bodyHeight }}>{children}</div>}
      {(materials || composer || footer) && (
        <div className="du-companion-window-foot">
          {materials}
          {composer && <div ref={input} className="du-companion-window-input">{composer}</div>}
          {footer && <div className="du-companion-window-bar">{footer}</div>}
        </div>
      )}
    </section>
  );
}
