import type { RootProps } from "../../foundation/utils.ts";
import { Avatar, type AvatarSize } from "../../foundation/avatar.tsx";
import { cx } from "../base.ts";
import { sourceName } from "../core/material.ts";
import type { SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./mark.css";

export interface AppMarkProps extends RootProps<HTMLSpanElement> {
  app: SourceApp;
  size?: AvatarSize;
}

/** 应用的小图标。没有图标时用名字的第一个字，同名同色。旁边总要写着名字，所以对读屏隐藏。 */
export function AppMark({ app, size = "xs", className, style, ref }: AppMarkProps) {
  return <Avatar ref={ref} style={style} decorative shape="square" name={app.name} icon={app.icon} hue={app.hue} size={size} data-gone={app.state === "gone" || undefined} className={cx("du-companion-mark", className)} />;
}

export interface SourceChipProps extends Pick<RootProps, "className" | "style"> {
  app: SourceApp;
  /** 给了就可以按，回到来源窗口。 */
  onClick?: () => void;
  size?: "sm" | "md";
}

/** 内容从哪里来：应用、窗口标题，以及它现在还在不在。 */
export function SourceChip({ app, onClick, size = "md", className, style }: SourceChipProps) {
  const words = useCompanionWords();
  const state = app.state && words.gather.sources[app.state];
  const body = (
    <>
      <AppMark app={app} size="xs" />
      <span className="du-companion-chip-words"><b>{app.name}</b>{app.title && <span>{app.title}</span>}</span>
      {state && <span className="du-companion-chip-state" data-state={app.state}>{state}</span>}
    </>
  );
  const shared = { className: cx("du-companion-chip", `du-companion-chip-${size}`, className), title: sourceName(app) };
  return onClick
    ? <button style={style} type="button" {...shared} aria-label={[words.gather.locate, sourceName(app), state].filter(Boolean).join("，")} onClick={onClick}>{body}</button>
    : <span style={style} {...shared}>{body}</span>;
}
