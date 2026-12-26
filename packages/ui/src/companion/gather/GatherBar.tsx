import type { RootProps } from "../../foundation/utils.ts";
import { Button, cx, Icon, InlineMessage, Menu, useActing, useRoving, type IconName, type MenuEntry } from "../base.ts";
import type { GatherSource, Handled, MaterialKind } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./gather.css";

export const materialIcon: Record<MaterialKind, IconName> = {
  selection: "quote", screenshot: "image", window: "monitor", app: "layers", files: "file", clipboard: "clipboard", link: "globe",
};

export interface GatherBarProps extends RootProps {
  sources: readonly GatherSource[];
  /** 去取。返回 Promise 时这一项忙到它结束，失败的原因显示在下面。 */
  onGather: (source: GatherSource) => Handled;
  /** 系统还没有许可时按下，由宿主打开对应的系统设置。 */
  onGrant?: (source: GatherSource) => Handled;
  /** 直接露出几个，其余收进“更多”。默认 4。 */
  limit?: number;
  /** 只画图标，适合很窄的小窗。小窗自己变窄时也会这样。 */
  iconsOnly?: boolean;
}

/** 从桌面取材的一排按钮：选中内容、截屏、窗口、应用、剪贴板。不能用的也列着，说得出为什么。 */
export function GatherBar({ sources, onGather, onGrant, limit = 4, iconsOnly, className, style, ref }: GatherBarProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const move = useRoving({ selector: "button" });
  const press = (source: GatherSource) => {
    const ask = source.state === "permission";
    void acting.run(source.id, () => (ask ? onGrant?.(source) : onGather(source)));
  };
  const why = (source: GatherSource) => source.reason ?? (source.state === "permission" ? words.gather.needsPermission : undefined);
  const shown = sources.slice(0, limit);
  const rest = sources.slice(limit).map((source): MenuEntry => ({
    id: source.id, label: source.label, icon: source.icon ?? materialIcon[source.kind], shortcut: source.shortcut,
    description: source.state === "permission" || source.state === "unavailable" ? why(source) : source.description,
    disabled: source.state === "unavailable" || source.state === "busy", onSelect: () => press(source),
  }));
  return (
    <div style={style} ref={ref} className={cx("du-companion-gather", className)}>
      <div role="toolbar" aria-label={words.gather.title} data-icons={iconsOnly || undefined} className="du-companion-gather-bar" onKeyDown={move}>
        {shown.map((source) => {
          const locked = source.state === "permission";
          return (
            <Button key={source.id} size="sm" variant="ghost" icon={source.icon ?? materialIcon[source.kind]} busy={source.state === "busy" || acting.busy === source.id}
              aria-label={[source.label, locked && why(source)].filter(Boolean).join("，")} hint={locked ? `${why(source)}，${words.gather.permission}` : source.description ?? (iconsOnly ? source.label : undefined)}
              disabledReason={source.state === "unavailable" ? why(source) ?? source.label : undefined} end={locked ? <Icon name="lock" size="sm" /> : undefined}
              onClick={() => press(source)}>{source.label}</Button>
          );
        })}
        {rest.length > 0 && <Menu entries={rest} label={words.gather.title} trigger={<Button size="sm" variant="ghost" icon="more" aria-label={words.more}>{words.more}</Button>} />}
      </div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
    </div>
  );
}
