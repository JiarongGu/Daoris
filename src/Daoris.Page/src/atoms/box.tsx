import type { HTMLAttributes, ReactNode, Ref } from "react";
import "./box.css";

type Container = "div" | "span" | "section" | "header" | "article" | "nav" | "main";
type Structure =
  | { as?: Container; region?: string }
  | { as: "details" | "summary" | "dl" | "dt" | "dd"; region?: never };

/// Shared treatments compose independently of the surface's region name.
/// Only a structural Box emits the layout attribute.
export function Box({ as: As = "div", region, layout, tone, label, data, reference, children,
  fill, padding, shadow, selectable, edge, column, scroll, ...rest }: Structure & {
  layout?: "stack" | "split" | "toolbar" | "grow" | "actions" | "panel" | "compose";
  tone?: "prompt" | "accent";
  label?: string;
  data?: string;
  reference?: Ref<HTMLElement>;
  children?: ReactNode;
  fill?: "page" | "warning";
  padding?: "small" | "compact" | "regular" | "wide" | "inline" | "start";
  shadow?: "floating" | "overlay";
  selectable?: boolean;
  scroll?: boolean;
  edge?: "top" | "bottom" | "end" | "section";
  column?: "regular" | "compact" | "reading";
} & Omit<HTMLAttributes<HTMLElement>, "className" | "children" | "style">) {
  return <As {...rest} data-layout={layout} data-tone={tone} aria-label={label} data-row={data} ref={reference as never}
    data-main={As === "main" || undefined} data-scroll={scroll} data-region={region}
    data-fill={fill} data-padding={padding} data-shadow={shadow}
    data-selectable={selectable} data-edge={edge} data-column={column}>{children}</As>;
}
