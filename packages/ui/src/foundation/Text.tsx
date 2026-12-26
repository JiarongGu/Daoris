import { useCallback, useLayoutEffect, useMemo, useRef, useState, type ComponentPropsWithRef, type CSSProperties, type ElementType, type HTMLAttributes, type ReactNode } from "react";
import type { As } from "./as.ts";
import { Hint } from "./Hint.tsx";
import { useControlled, useMergedRef } from "./hooks.ts";
import { Icon } from "./Icon.tsx";
import { cx, type Tone, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import { findRanges } from "./search.ts";
import "./text.css";

export type TextScale = "2xs" | "xs" | "sm" | "md" | "lg" | "xl" | "2xl" | "3xl" | "4xl";
export type TextTone = "ink" | "subtle" | "faint" | Exclude<Tone, "neutral">;

export type TextProps<T extends ElementType = "span"> = As<T, {
  size?: TextScale | undefined;
  tone?: TextTone | undefined;
  weight?: "normal" | "medium" | "strong" | undefined;
  align?: "start" | "center" | "end" | undefined;
  /** 等宽字体，用于标识、路径。 */
  mono?: boolean | undefined;
  /** 数字等宽，成列的数对得齐，走动的数不抖。 */
  tabular?: boolean | undefined;
  /** 行长均匀，适合两三行的短文。 */
  balance?: boolean | undefined;
  className?: string | undefined;
  children?: ReactNode;
}>;

export function Text<T extends ElementType = "span">({ as, size, tone, weight, align, mono, tabular, balance, className, ...rest }: TextProps<T>) {
  const Tag: ElementType = as ?? "span";
  return (
    <Tag {...rest} className={cx(
      "du-foundation-text", size && `du-foundation-size-${size}`, tone && `du-foundation-tone-${tone}`, weight && `du-foundation-weight-${weight}`,
      align && `du-foundation-align-${align}`, mono && "du-foundation-mono", tabular && "du-foundation-tabular", balance && "du-foundation-balance", className,
    )} />
  );
}

export type HeadingLevel = 1 | 2 | 3 | 4 | 5 | 6;

export interface HeadingProps extends ComponentPropsWithRef<"h1"> {
  /** 在大纲里是第几级。 */
  level?: HeadingLevel;
  /** 看起来多大。与级别分开，页面结构不迁就外观。 */
  size?: "sm" | "md" | "lg" | "xl" | "2xl" | "3xl";
  /** 用衬线字，只给欢迎语、空白页这类大字。 */
  display?: boolean;
}

const headingSize = { 1: "2xl", 2: "xl", 3: "lg", 4: "md", 5: "sm", 6: "sm" } as const;

export function Heading({ level = 2, size, display, className, ...rest }: HeadingProps) {
  const Tag: ElementType = `h${level}`;
  return <Tag {...rest} className={cx("du-foundation-heading", `du-foundation-heading-${size ?? headingSize[level]}`, display && "du-foundation-heading-display", className)} />;
}

/** 句子里的一小段代码。 */
export function InlineCode({ className, ref, ...rest }: HTMLAttributes<HTMLElement> & Pick<RootProps<HTMLElement>, "ref">) {
  return <code ref={ref} {...rest} className={cx("du-foundation-code", className)} />;
}

export interface LinkProps extends ComponentPropsWithRef<"a"> {
  href: string;
  /** 平时不带下划线，和周围的字同色，悬停才显出来。 */
  quiet?: boolean;
  external?: boolean;
}

export function Link({ quiet, external, className, children, ...rest }: LinkProps) {
  const words = useWords();
  return (
    <a {...(external ? { target: "_blank", rel: "noreferrer" } : {})} {...rest} className={cx("du-foundation-link", quiet && "du-foundation-link-quiet", className)}>
      {children}
      {external && <><Icon name="arrowUpRight" size="1em" className="du-foundation-link-mark" /><span className="du-foundation-hidden">（{words.opensOutside}）</span></>}
    </a>
  );
}

/** 只给读屏听，画面上没有。 */
export function VisuallyHidden({ className, ref, ...rest }: HTMLAttributes<HTMLSpanElement> & Pick<RootProps<HTMLSpanElement>, "ref">) {
  return <span ref={ref} {...rest} className={cx("du-foundation-hidden", className)} />;
}

/** 放在页面第一个，键盘用户按一次 Tab 就能跳过导航。 */
export function SkipLink({ className, ...rest }: ComponentPropsWithRef<"a"> & { href: `#${string}` }) {
  return <a {...rest} className={cx("du-foundation-skip", className)} />;
}

export interface TruncateProps extends Omit<HTMLAttributes<HTMLSpanElement>, "children">, Pick<RootProps<HTMLSpanElement>, "ref"> {
  children: string;
  /** 在哪里省略。middle 保住结尾，路径和文件名用它。 */
  at?: "end" | "middle";
  /** middle 时结尾留几个字；默认留到最后一个斜杠或扩展名。 */
  keep?: number;
}

/** 只占一行，放不下才省略；确实省略了，悬停才给全文。 */
export function Truncate({ children, at = "end", keep, className, ref, ...rest }: TruncateProps) {
  const own = useRef<HTMLSpanElement>(null), outer = useMergedRef(own, ref);
  const [cut, setCut] = useState(false);
  const measure = useCallback(() => {
    const head = own.current?.firstElementChild ?? own.current;
    if (head) setCut(head.scrollWidth > head.clientWidth + 1);
  }, []);
  useLayoutEffect(() => {
    const node = own.current;
    if (!node) return;
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    return () => observer.disconnect();
  }, [measure, children, at]);
  let split = 0;
  if (at === "middle") {
    const slash = Math.max(children.lastIndexOf("/"), children.lastIndexOf("\\"));
    split = keep !== undefined ? children.length - keep : slash > 0 && children.length - slash <= 32 ? slash : Math.max(0, children.length - 10);
  }
  // 前面没有可省的就是一整截，不给省略号留空位。
  const apart = split > 0;
  return (
    <Hint content={children} disabled={!cut} delay={400}>
      <span {...rest} ref={outer} className={cx("du-foundation-truncate", apart && "du-foundation-truncate-middle", className)}>
        {apart ? <><span>{children.slice(0, split)}</span><span>{children.slice(split)}</span></> : children}
      </span>
    </Hint>
  );
}

export interface ClampProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  /** 收起时露出几行。 */
  lines?: number;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (expanded: boolean) => void;
}

/** 长文先露几行。内容没超出就没有展开按钮。 */
export function Clamp({ lines = 3, open: expanded, defaultOpen = false, onOpenChange, className, children, ref, ...rest }: ClampProps) {
  const words = useWords();
  const body = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useControlled(expanded, defaultOpen, onOpenChange);
  const [over, setOver] = useState(false);
  useLayoutEffect(() => {
    const node = body.current;
    if (!node || open) return;
    const measure = () => setOver(node.scrollHeight > node.clientHeight + 1);
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    return () => observer.disconnect();
  }, [open, lines, children]);
  return (
    <div ref={ref} {...rest} className={cx("du-foundation-clamp", className)}>
      <div ref={body} className={cx("du-foundation-clamp-body", !open && "du-foundation-clamp-closed")} style={{ "--_lines": lines } as CSSProperties}>{children}</div>
      {(over || open) && (
        <button type="button" className="du-foundation-clamp-more" aria-expanded={open} onClick={() => setOpen(!open)}>
          {open ? words.less : words.more}<Icon name={open ? "chevronUp" : "chevronDown"} size="sm" />
        </button>
      )}
    </div>
  );
}

export interface HighlightProps {
  children: string;
  /** 要标出来的词。一句话按空格拆开，每个词都标。 */
  query?: string | readonly string[] | undefined;
  /** 已经知道命中在哪里时直接给位置，例如按拼音首字母找到的。 */
  ranges?: readonly (readonly [start: number, end: number])[] | undefined;
}

/** 搜索结果里标出命中的字，大小写和全角半角不论。 */
export function Highlight({ children, query, ranges }: HighlightProps) {
  const found = useMemo(() => ranges ?? (query ? findRanges(children, query) : []), [children, query, ranges]);
  if (!found.length) return <>{children}</>;
  const parts: ReactNode[] = [];
  let at = 0;
  for (const [start, end] of found) {
    if (start > at) parts.push(children.slice(at, start));
    parts.push(<mark key={start} className="du-foundation-mark">{children.slice(start, end)}</mark>);
    at = end;
  }
  return <>{parts}{children.slice(at)}</>;
}
