// 调度中心的架子：左边几处，中间一处的内容，右边看细节。里面放什么由外面组合。
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { useWords } from "../settings.tsx";
import { cx, Icon, IconButton, useControlled, useRoving, type IconName } from "../parts/shared.ts";
import "../base.css";
import "./center.css";

export interface CenterSection {
  id: string;
  label: string;
  icon: IconName;
  /** 数字是还要处理的件数；true 只画一个点。 */
  badge?: number | boolean;
  /** 数字是要紧的，画成主色。 */
  urgent?: boolean;
  /** 只有打开时才会画。 */
  content: () => ReactNode;
}

export interface OperationsCenterProps extends RootProps {
  title?: ReactNode;
  sections: readonly CenterSection[];
  section?: string;
  defaultSection?: string;
  onSectionChange?: (section: string) => void;
  /** 顶部右边：铃铛、后台、新建。 */
  tools?: ReactNode;
  /** 内容上方始终看得见的一条：断线、额度用完、正在接手。 */
  banner?: ReactNode;
  /** 右边的细节。没有就不占地方；窄的时候盖在内容上。 */
  aside?: ReactNode;
  /** 细节这一栏的名字，给读屏。 */
  asideLabel?: string;
  onAsideClose?: () => void;
  /** 左栏底部。 */
  footer?: ReactNode;
}

export function OperationsCenter({ title, sections, section, defaultSection, onSectionChange, tools, banner, aside, asideLabel, onAsideClose, footer, className, style, ref }: OperationsCenterProps) {
  const words = useWords(), w = words.center, id = useId(), body = useRef<HTMLDivElement>(null), detail = useRef<HTMLElement>(null), opener = useRef<HTMLElement>(null);
  const [now, setNow] = useControlled(section, defaultSection ?? sections[0]?.id ?? "", onSectionChange);
  const move = useRoving({ selector: "[data-section]", orientation: "both", onMove: (element) => setNow(element.dataset.section!) });
  const here = sections.find((one) => one.id === now) ?? sections[0], open = aside !== undefined && aside !== null && aside !== false;
  // 换了一处就从头看起。
  useEffect(() => { body.current?.scrollTo({ top: 0 }); }, [here?.id]);
  // 细节盖住内容时，焦点跟过去；收起后回到打开它的那一行。并排时不抢焦点。
  useEffect(() => {
    const node = detail.current;
    if (!open || !node || getComputedStyle(node).position !== "absolute") return;
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    node.focus({ preventScroll: true });
    return () => opener.current?.focus({ preventScroll: true });
  }, [open]);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-center", className)}>
      <div className={cx("du-operations-center-grid", open && "has-aside")}>
        <header className="du-operations-center-top"><h2>{title ?? w.title}</h2><div>{tools}</div></header>
        <nav className="du-operations-center-nav" aria-label={w.sections}>
          <div role="tablist" aria-orientation="vertical" onKeyDown={move}>
            {sections.map((one) => (
              <button key={one.id} type="button" role="tab" data-section={one.id} id={`${id}-${one.id}`} aria-selected={one === here} aria-controls={`${id}-panel`} tabIndex={one === here ? 0 : -1} onClick={() => setNow(one.id)}>
                <Icon name={one.icon} size="md" /><span>{one.label}</span>
                {!!one.badge && <b data-urgent={one.urgent || undefined} data-dot={one.badge === true || undefined}>{one.badge === true ? "" : one.badge > 99 ? "99+" : one.badge}</b>}
              </button>
            ))}
          </div>
          {footer && <footer>{footer}</footer>}
        </nav>
        <div ref={body} className="du-operations-center-body" role="tabpanel" id={`${id}-panel`} aria-labelledby={here && `${id}-${here.id}`} tabIndex={-1}>
          {banner && <div className="du-operations-center-banner">{banner}</div>}
          <div key={here?.id} className="du-operations-center-content">{here?.content()}</div>
        </div>
        {open && (
          <aside ref={detail} className="du-operations-center-aside" aria-label={asideLabel ?? w.detail} tabIndex={-1} onKeyDown={(event) => { if (event.key === "Escape" && !event.defaultPrevented && onAsideClose) { event.stopPropagation(); onAsideClose(); } }}>
            {onAsideClose && <div className="du-operations-center-close"><IconButton size="sm" icon="close" label={w.closeDetail} onClick={onAsideClose} /></div>}
            {aside}
          </aside>
        )}
      </div>
    </div>
  );
}
