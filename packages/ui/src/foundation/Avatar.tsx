import { Children, useState, type CSSProperties, type HTMLAttributes, type ReactNode } from "react";
import { Hint } from "./Hint.tsx";
import { renderIcon, type IconSource } from "./Icon.tsx";
import { cx, hueOf, initials, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./avatar.css";

export type AvatarSize = "xs" | "sm" | "md" | "lg" | "xl";
export type Presence = "online" | "busy" | "away" | "offline";


const inks = { ink: ["var(--du-bg)", "var(--du-ink)"], neutral: ["var(--du-subtle)", "var(--du-muted)"] } as const;

/** 人是圆的，智能体和小组是方的，不读名字也分得清。颜色按名字取；用软件的这个人自己用 hue="ink"。 */
export type PersonKind = "person" | "agent" | "team";

export interface AvatarProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  kind?: PersonKind | undefined;
  /** 是谁。没有图片时取其中的字，颜色也由它决定。 */
  name: string;
  src?: string | undefined;
  /** 用图标代替文字，例如智能体、项目。 */
  icon?: IconSource;
  size?: AvatarSize;
  /** 人用 circle，智能体、项目、应用用 square，一眼分得开。 */
  shape?: "circle" | "square";
  /** 指定 1 到 8 号分类色；默认由名字算出，同名同色。ink 是墨底反白，neutral 是灰底，给不该带颜色的人和系统。 */
  hue?: number | "ink" | "neutral" | undefined;
  presence?: Presence | undefined;
  /** 正在做事：外圈有一段弧在走。 */
  busy?: boolean | undefined;
  /** 右下角另放一个小记号，例如这个智能体此刻的状态。它的意思要写进读屏名字里。 */
  badge?: ReactNode;
  /** 旁边已经写了名字时设为 true，读屏不重复念。 */
  decorative?: boolean;
}

export function Avatar({ name, src, icon, size = "md", kind, shape = kind === undefined || kind === "person" ? "circle" : "square", hue = kind === "team" ? "neutral" : undefined, presence, busy, badge, decorative, className, style, ref, ...rest }: AvatarProps) {
  const words = useWords();
  const [broken, setBroken] = useState<string>();
  const tint = typeof hue === "string" ? inks[hue] : [`var(--du-hue-${hue ?? hueOf(name)})`, `var(--du-hue-${hue ?? hueOf(name)}-soft)`];
  const letters = initials(name, size === "lg" || size === "xl" ? 2 : 1);
  const spoken = presence ? `${name}，${words[presence]}` : name;
  return (
    <span ref={ref} {...(decorative ? { "aria-hidden": true } : { role: "img", "aria-label": spoken })} {...rest}
      data-size={size}
      className={cx("du-foundation-avatar", `du-foundation-avatar-${shape}`, className)}
      style={{ "--_tint": tint[0], "--_soft": tint[1], ...style } as CSSProperties}>
      <span className="du-foundation-avatar-face">
        {src && broken !== src
          ? <img src={src} alt="" draggable={false} onError={() => setBroken(src)} />
          : icon ? renderIcon(icon) : <span className="du-foundation-avatar-letters" data-count={letters.length}>{letters}</span>}
      </span>
      {busy && (
        <svg className="du-foundation-avatar-orbit" viewBox="0 0 40 40" aria-hidden="true">
          {shape === "circle" ? <circle cx="20" cy="20" r="18.6" pathLength="100" /> : <rect x="1.4" y="1.4" width="37.2" height="37.2" rx="11" pathLength="100" />}
        </svg>
      )}
      {badge && <span className="du-foundation-avatar-badge">{badge}</span>}
      {presence && <span className={cx("du-foundation-avatar-presence", `du-foundation-avatar-${presence}`)} />}
    </span>
  );
}

export interface AvatarGroupProps extends HTMLAttributes<HTMLSpanElement>, Pick<RootProps<HTMLSpanElement>, "ref"> {
  /** 这群人是谁，例如“参与者”。 */
  label: string;
  /** 最多画几个，其余合成一个 +N。 */
  max?: number;
  size?: AvatarSize;
  /** 藏起来的那些名字，悬停 +N 时列出。 */
  hiddenNames?: readonly string[] | undefined;
  /** 自己画 +N，例如一个点开看全部的按钮。样子用类名 du-foundation-avatar-more。 */
  more?: ((hidden: number) => ReactNode) | undefined;
  children: ReactNode;
}

export function AvatarGroup({ label, max = 4, size = "sm", hiddenNames, more: drawMore, className, style, children, ref, ...rest }: AvatarGroupProps) {
  const { list: listed } = useWords();
  const words = useWords();
  const all = Children.toArray(children);
  const shown = all.length > max ? all.slice(0, max) : all;
  const over = all.length - shown.length;
  const more = <span className="du-foundation-avatar-more" role="img" aria-label={words.others(over)}>+{over}</span>;
  return (
    <span ref={ref} role="group" aria-label={label} {...rest} data-size={size} className={cx("du-foundation-avatars", className)} style={style}>
      {shown}
      {over > 0 && (drawMore ? drawMore(over) : hiddenNames?.length ? <Hint content={listed(hiddenNames)}>{more}</Hint> : more)}
    </span>
  );
}
