import { renderIcon } from "./Icon.tsx";
import type { IconSource } from "./Icon.tsx";
import { useCallback, useId, useLayoutEffect, useMemo, useRef, type ComponentPropsWithRef, type CSSProperties, type ElementType, type ReactNode } from "react";
import type { As } from "./as.ts";
import { Heading, type HeadingLevel } from "./Text.tsx";
import { cx, length, mergeRefs, space, type Space, type RootProps } from "./utils.ts";
import "./layout.css";

type AlignItems = "start" | "center" | "end" | "stretch" | "baseline";
type Justify = "start" | "center" | "end" | "between";

interface FlowProps {
  gap?: Space | undefined;
  align?: AlignItems | undefined;
  justify?: Justify | undefined;
  /** 内边距。 */
  pad?: Space | undefined;
  padX?: Space | undefined;
  padY?: Space | undefined;
  /** 占满剩余空间，并且允许缩到比内容更窄。 */
  grow?: boolean | undefined;
  children?: ReactNode;
  className?: string | undefined;
  style?: CSSProperties | undefined;
}

const flex = { start: "flex-start", center: "center", end: "flex-end", stretch: "stretch", baseline: "baseline", between: "space-between" } as const;

function flowStyle({ gap, align, justify, pad, padX, padY, style }: FlowProps): CSSProperties {
  return {
    gap: space(gap),
    alignItems: align && flex[align],
    justifyContent: justify && flex[justify],
    paddingInline: space(padX ?? pad),
    paddingBlock: space(padY ?? pad),
    ...style,
  };
}

export type StackProps<T extends ElementType = "div"> = As<T, FlowProps>;

/** 从上往下排。 */
export function Stack<T extends ElementType = "div">({ as, gap = 3, align, justify, pad, padX, padY, grow, className, style, ...rest }: StackProps<T>) {
  const Tag: ElementType = as ?? "div";
  return <Tag {...rest} className={cx("du-foundation-stack", grow && "du-foundation-grow", className)} style={flowStyle({ gap, align, justify, pad, padX, padY, style })} />;
}

export type RowProps<T extends ElementType = "div"> = As<T, FlowProps & {
  /** 放不下时换行。 */
  wrap?: boolean | undefined;
}>;

/** 从左往右排，默认垂直居中。 */
export function Row<T extends ElementType = "div">({ as, gap = 2, align = "center", justify, pad, padX, padY, grow, wrap, className, style, ...rest }: RowProps<T>) {
  const Tag: ElementType = as ?? "div";
  return (
    <Tag {...rest} className={cx("du-foundation-row", wrap && "du-foundation-row-wrap", grow && "du-foundation-grow", className)}
      style={flowStyle({ gap, align, justify, pad, padX, padY, style })} />
  );
}

export type GridProps<T extends ElementType = "div"> = As<T, Omit<FlowProps, "grow" | "justify"> & {
  /** 固定几列，或者整段 grid-template-columns。 */
  columns?: number | string | undefined;
  /** 每格至少这么宽，放得下几列就几列。给了它就不看 columns。 */
  min?: number | string | undefined;
}>;

export function Grid<T extends ElementType = "div">({ as, columns = 2, min, gap = 4, align, pad, padX, padY, className, style, ...rest }: GridProps<T>) {
  const Tag: ElementType = as ?? "div";
  const template = min !== undefined ? `repeat(auto-fill, minmax(min(100%, ${length(min)}), 1fr))` : typeof columns === "number" ? `repeat(${columns}, minmax(0, 1fr))` : columns;
  return <Tag {...rest} className={cx("du-foundation-grid", className)} style={{ ...flowStyle({ gap, align, pad, padX, padY }), gridTemplateColumns: template, ...style }} />;
}

export interface ContainerProps extends ComponentPropsWithRef<"div"> {
  /** reading 适合成段文字，page 适合设置与列表，wide 适合表格。 */
  width?: "reading" | "page" | "wide" | number;
}

/** 居中的一栏，两侧留白随窗口宽窄变化。 */
export function Container({ width = "page", className, style, ...rest }: ContainerProps) {
  const known = { reading: 720, page: 920, wide: 1200 } as const;
  return <div {...rest} className={cx("du-foundation-container", className)} style={{ maxWidth: typeof width === "number" ? width : known[width], ...style }} />;
}

/** 在能占的地方正中间。 */
export function Center({ className, ...rest }: ComponentPropsWithRef<"div">) {
  return <div {...rest} className={cx("du-foundation-center", className)} />;
}

/** 把后面的东西推到另一头。 */
export function Spacer({ className, style, ref }: RootProps<HTMLSpanElement>) {
  return <span style={style} ref={ref} aria-hidden="true" className={cx("du-foundation-spacer", className)} />;
}

export interface DividerProps extends Omit<ComponentPropsWithRef<"div">, "children"> {
  orientation?: "horizontal" | "vertical";
  /** 线中间的字，例如“今天”。 */
  label?: ReactNode;
  /** 上下（或左右）留多少。 */
  gap?: Space;
}

export function Divider({ orientation = "horizontal", label, gap = 0, className, style, ...rest }: DividerProps) {
  const vertical = orientation === "vertical", spacing = vertical ? { marginInline: space(gap) } : { marginBlock: space(gap) };
  return (
    <div role="separator" aria-orientation={orientation} {...rest} style={{ ...spacing, ...style }}
      className={cx("du-foundation-divider", vertical && "du-foundation-divider-vertical", label !== undefined && "du-foundation-divider-labelled", className)}>
      {label !== undefined && <span>{label}</span>}
    </div>
  );
}

export type SurfaceProps<T extends ElementType = "div"> = As<T, {
  /** flat 只有底色；outlined 加细线；raised 浮起；sunken 凹下，用来装次要内容。 */
  level?: "flat" | "outlined" | "raised" | "sunken" | undefined;
  pad?: Space | undefined;
  radius?: "sm" | "md" | "lg" | "xl" | "none" | undefined;
  className?: string | undefined;
  style?: CSSProperties | undefined;
  children?: ReactNode;
}>;

/** 一块面。细线和阴影只用一样。 */
export function Surface<T extends ElementType = "div">({ as, level = "outlined", pad = 4, radius = "lg", className, style, ...rest }: SurfaceProps<T>) {
  const Tag: ElementType = as ?? "div";
  const round = radius === "none" ? 0 : radius === "md" ? "var(--du-radius)" : `var(--du-radius-${radius})`;
  return <Tag {...rest} className={cx("du-foundation-surface", `du-foundation-surface-${level}`, className)} style={{ padding: space(pad), borderRadius: round, ...style }} />;
}

export interface SectionHeadProps {
  title?: ReactNode;
  description?: ReactNode;
  /** 标题右侧的操作。 */
  actions?: ReactNode;
  icon?: IconSource | undefined;
  level?: HeadingLevel;
  /** 标题的 id，外层用它给自己起名。 */
  id?: string;
  className?: string | undefined;
}

/** 一段或一块的开头：标题、一句说明、右边的操作。 */
export const SectionHead = ({ title, description, actions, icon, level = 2, id, className }: SectionHeadProps) => (
  <header className={cx("du-foundation-section-head", className)}>
    {icon && <span className="du-foundation-section-icon">{renderIcon(icon, "md")}</span>}
    <div className="du-foundation-section-words">
      {title && <Heading level={level} size={level <= 2 ? "lg" : "md"} id={id}>{title}</Heading>}
      {description && <p>{description}</p>}
    </div>
    {actions && <div className="du-foundation-section-actions">{actions}</div>}
  </header>
);

export interface SectionProps extends Omit<ComponentPropsWithRef<"section">, "title">, Omit<SectionHeadProps, "id" | "className"> {
  gap?: Space;
}

/** 有标题的一段。 */
export function Section({ title, description, actions, icon, level = 2, gap = 4, className, children, ...rest }: SectionProps) {
  const id = useId(), headed = title || actions;
  return (
    <section {...(title ? { "aria-labelledby": id } : {})} {...rest} className={cx("du-foundation-section", className)} style={{ gap: space(gap), ...rest.style }}>
      {headed && <SectionHead title={title} description={description} actions={actions} icon={icon} level={level} id={id} />}
      {children}
    </section>
  );
}

export interface ScrollAreaProps extends ComponentPropsWithRef<"div"> {
  axis?: "vertical" | "horizontal";
  maxHeight?: number | string;
  /** 滚动区的名字。内容超出时可以用键盘走进来滚动。 */
  label: string;
  /** 还有内容的那一边渐隐，默认开。 */
  fade?: boolean;
}

/** 会滚动的区域。哪一边还有内容，哪一边就淡出去。 */
export function ScrollArea({ axis = "vertical", maxHeight, label, fade = true, className, style, onScroll, ref, children, ...rest }: ScrollAreaProps) {
  const own = useRef<HTMLDivElement>(null);
  const merged = useMemo(() => mergeRefs(own, ref), [ref]);
  const measure = useCallback(() => {
    const node = own.current;
    if (!node) return;
    const [at, seen, whole] = axis === "vertical"
      ? [node.scrollTop, node.clientHeight, node.scrollHeight]
      : [Math.abs(node.scrollLeft), node.clientWidth, node.scrollWidth];
    const over = whole - seen > 1;
    node.toggleAttribute("data-before", over && at > 1);
    node.toggleAttribute("data-after", over && at + seen < whole - 1);
    if (over) node.tabIndex = 0; else node.removeAttribute("tabindex");
  }, [axis]);
  useLayoutEffect(() => {
    const node = own.current;
    if (!node) return;
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    for (const child of node.children) observer.observe(child);
    const changes = new MutationObserver((records) => {
      for (const record of records) for (const added of record.addedNodes) if (added instanceof Element) observer.observe(added);
      measure();
    });
    changes.observe(node, { childList: true });
    return () => { observer.disconnect(); changes.disconnect(); };
  }, [measure]);
  return (
    <div role="region" aria-label={label} {...rest} ref={merged} onScroll={(event) => { measure(); onScroll?.(event); }}
      style={{ maxHeight: length(maxHeight), ...style }} className={cx("du-foundation-scroll", `du-foundation-scroll-${axis}`, fade && "du-foundation-scroll-fade", className)}>
      {children}
    </div>
  );
}

export interface AspectProps extends ComponentPropsWithRef<"div"> {
  /** 宽比高，例如 16 / 9。 */
  ratio?: number;
}

/** 固定比例的框，图片没到之前位置先占好。 */
export function Aspect({ ratio = 16 / 9, className, style, ...rest }: AspectProps) {
  return <div {...rest} className={cx("du-foundation-aspect", className)} style={{ aspectRatio: String(ratio), ...style }} />;
}
