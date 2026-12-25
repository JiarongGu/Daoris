import type { ReactElement, SVGProps } from "react";
import { glyphs, type Glyph, type GlyphParts, type IconName } from "./glyphs.ts";
import { cx } from "./utils.ts";
import "./icon.css";

export { iconNames, type Glyph, type GlyphParts, type IconName } from "./glyphs.ts";

/** 可以放图标的地方都收这两种：图标名，或者自己的元素（品牌标志、头像）。 */
export type IconSource = IconName | ReactElement;

/** 五档：12、14、16、20、24 像素。写 "1em" 就跟着文字走。 */
export type IconSize = "xs" | "sm" | "md" | "lg" | "xl" | "1em";

export interface GlyphDrawingProps extends Omit<SVGProps<SVGSVGElement>, "name" | "children"> {
  glyph: Glyph;
  size?: IconSize;
  /** 图标单独表意时给它名字；旁边有字就不要给，默认对读屏隐藏。 */
  label?: string;
  spin?: boolean;
}

/** 小图标的线粗一点，大图标的线细一点，看起来才是同一支笔。 */
const strokes: Record<IconSize, number> = { xs: 1.89, sm: 1.76, md: 1.66, lg: 1.5, xl: 1.38, "1em": 1.66 };

/** 把一组笔画画成图标。线粗、大小、读屏只在这里管，不论笔画写在哪个目录。 */
export function GlyphDrawing({ glyph, size = "md", label, spin, className, ...rest }: GlyphDrawingProps) {
  const parts: GlyphParts = typeof glyph === "string" ? { line: glyph } : glyph;
  const stroke = strokes[size];
  return (
    <svg
      viewBox="0 0 20 20"
      data-size={size}
      fill="none"
      stroke="currentColor"
      strokeWidth={stroke}
      strokeLinecap="round"
      strokeLinejoin="round"
      focusable="false"
      {...(label ? { role: "img", "aria-label": label } : { "aria-hidden": true })}
      {...rest}
      className={cx("du-foundation-icon", spin && "du-foundation-icon-spin", className)}
    >
      {parts.wash && <path d={parts.wash} fill="currentColor" stroke="none" opacity={0.22} />}
      {parts.line && <path d={parts.line} />}
      {parts.dot && <path d={parts.dot} strokeWidth={stroke * 1.45} />}
      {parts.fill && <path d={parts.fill} fill="currentColor" stroke="none" />}
    </svg>
  );
}

export interface IconProps extends Omit<GlyphDrawingProps, "glyph"> {
  name: IconName;
}

export function Icon({ name, ...rest }: IconProps) {
  return <GlyphDrawing glyph={glyphs[name]} {...rest} />;
}

/**
 * 某个目录自己才用得上的几个图标。只交笔画（同一张 20 格画布），得到的 Icon 认得共用的名字和自己的名字，
 * 画出来与共用图标是同一支笔。两处以上要用的，写进 glyphs.ts。
 */
export function extendIcons<Own extends Record<string, Glyph>>(own: Own) {
  const all: Record<string, Glyph> = { ...glyphs, ...own };
  return function ExtendedIcon({ name, ...rest }: Omit<GlyphDrawingProps, "glyph"> & { name: IconName | (keyof Own & string) }) {
    return <GlyphDrawing glyph={all[name]} {...rest} />;
  };
}

/** 把 IconSource 画出来；自带的元素原样返回。 */
export function renderIcon(source: IconSource | undefined, size: IconSize = "md") {
  if (source === undefined) return null;
  return typeof source === "string" ? <Icon name={source} size={size} /> : source;
}
