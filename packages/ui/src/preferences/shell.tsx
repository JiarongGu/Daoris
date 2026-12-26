import { Button } from "../foundation/button.tsx";
import { useId, type ComponentPropsWithRef, type ReactNode } from "react";
import { useRoving } from "../foundation/hooks.ts";
import { renderIcon, type IconSource } from "../foundation/icon.tsx";
import { Counter } from "../foundation/status.tsx";
import { cx, type RootProps } from "../foundation/utils.ts";
import "./shell.css";

export interface SettingsPage {
  id: string;
  title: string;
  /** 一句话说清这一页管什么，写在页头。 */
  description?: ReactNode;
  icon?: IconSource;
  /** 相邻两页的组不同，中间就空开一些。 */
  group?: string;
  /** 有几件事等着人处理。零不显示。 */
  waiting?: number;
  /** 读屏听到的整句，例如“2 个账号等你登录”。 */
  waitingLabel?: string;
}

export interface SettingsShellProps extends RootProps {
  title: string;
  /** 回到打开设置之前的地方。label 写清回到哪里，它一直在最上面，窄窗里往下读时也看得到。 */
  back?: { label: string; onBack: () => void; /** 也能回去的那个键，写法同 aria-keyshortcuts。 */ keys?: string };
  pages: readonly SettingsPage[];
  page: string;
  onPageChange: (id: string) => void;
  /** 页签是 id-页名，内容是 id。同一窗口里有两份时才需要改。 */
  id?: string;
  /** 页头右侧，例如搜索框。窄了会移到标题下面。 */
  actions?: ReactNode;
  /** 不属于某一页、却要先看到的内容，例如正等着答复的请求。 */
  notice?: ReactNode;
  /** 正文读多宽。默认适合逐行阅读，full 占满窗口。 */
  width?: "reading" | "full";
  /** 写到内容那一块上的属性，例如宿主用来定位的记号。 */
  panel?: ComponentPropsWithRef<"div"> & { [data: `data-${string}`]: string | undefined };
  children: ReactNode;
}

/**
 * 设置的外壳。宽的时候页签在左侧，窄了在顶上按空间折行，两种都用方向键、Home、End 走。
 * 切到哪一页、每页里有什么都由调用方决定，它不保存任何东西。
 */
export function SettingsShell({ title, back, pages, page, onPageChange, id, actions, notice, width = "reading", panel, className, children, style, ref }: SettingsShellProps) {
  const auto = useId(), own = id ?? auto;
  const move = useRoving({ selector: "[role=tab]", orientation: "both", onMove: tab => onPageChange(tab.dataset.page!) });
  const shown = pages.find(item => item.id === page) ?? pages[0];
  return <div style={style} ref={ref} className={cx("du-preferences-shell", className)} data-width={width}>
    <div className="du-preferences-shell-frame">
      <div className="du-preferences-rail">
        <div className="du-preferences-top">
          {back && <Button icon="arrowLeft" className="du-preferences-back" title={back.label} aria-keyshortcuts={back.keys} onClick={back.onBack}>{back.label}</Button>}
          <h1>{title}</h1>
        </div>
        <div role="tablist" aria-label={title} aria-orientation="vertical" className="du-preferences-tabs" onKeyDown={move}>
          {pages.map((item, at) => <button key={item.id} type="button" role="tab" id={`${own}-${item.id}`} data-page={item.id}
            data-apart={at > 0 && item.group !== pages[at - 1]!.group || undefined} aria-selected={item === shown} aria-controls={own}
            tabIndex={item === shown ? 0 : -1} onClick={() => onPageChange(item.id)}>
            {renderIcon(item.icon, "md")}
            <span>{item.title}</span>
            {!!item.waiting && <Counter value={item.waiting} tone="warning" strong label={item.waitingLabel} />}
          </button>)}
        </div>
      </div>
      <div className="du-preferences-page">
        {notice}
        <div tabIndex={-1} {...panel} role="tabpanel" id={own} aria-labelledby={shown && `${own}-${shown.id}`} className={cx("du-preferences-panel", panel?.className)}>
          <header className="du-preferences-page-head">
            <div>
              <h2>{shown?.title}</h2>
              {shown?.description && <p>{shown.description}</p>}
            </div>
            {actions && <div className="du-preferences-page-actions">{actions}</div>}
          </header>
          {children}
        </div>
      </div>
    </div>
  </div>;
}
