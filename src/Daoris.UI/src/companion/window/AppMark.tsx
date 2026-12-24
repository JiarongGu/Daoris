import type { CSSProperties } from "react";
import { cx, hueOf, renderIcon } from "../base.ts";
import { sourceName } from "../core/material.ts";
import type { SourceApp } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./mark.css";

export interface AppMarkProps {
  app: SourceApp;
  /** 边长，像素。 */
  size?: number;
  className?: string;
}

/** 应用的小图标。没有图标时用名字的第一个字，同名同色。旁边总要写着名字，所以对读屏隐藏。 */
export function AppMark({ app, size = 20, className }: AppMarkProps) {
  const hue = app.hue ?? hueOf(app.name);
  return (
    <span aria-hidden="true" data-gone={app.state === "gone" || undefined} className={cx("du-companion-mark", className)}
      style={{ "--_px": `${size}px`, "--_tint": `var(--du-hue-${hue})`, "--_soft": `var(--du-hue-${hue}-soft)` } as CSSProperties}>
      {app.icon ? renderIcon(app.icon, Math.round(size * 0.64)) : [...app.name.trim()][0]?.toUpperCase()}
    </span>
  );
}

export interface SourceChipProps {
  app: SourceApp;
  /** 给了就可以按，回到来源窗口。 */
  onPress?: () => void;
  size?: "sm" | "md";
  className?: string;
}

/** 内容从哪里来：应用、窗口标题，以及它现在还在不在。 */
export function SourceChip({ app, onPress, size = "md", className }: SourceChipProps) {
  const words = useCompanionWords();
  const state = app.state && words.gather.sources[app.state];
  const body = (
    <>
      <AppMark app={app} size={size === "sm" ? 16 : 18} />
      <span className="du-companion-chip-words"><b>{app.name}</b>{app.title && <span>{app.title}</span>}</span>
      {state && <span className="du-companion-chip-state" data-state={app.state}>{state}</span>}
    </>
  );
  const shared = { className: cx("du-companion-chip", `du-companion-chip-${size}`, className), title: sourceName(app) };
  return onPress
    ? <button type="button" {...shared} aria-label={[words.gather.locate, sourceName(app), state].filter(Boolean).join("，")} onClick={onPress}>{body}</button>
    : <span {...shared}>{body}</span>;
}
