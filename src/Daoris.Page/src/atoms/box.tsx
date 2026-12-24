import type { HTMLAttributes, ReactNode, Ref } from "react";
import "./box.css";

type Container = "div" | "span" | "section" | "header" | "article" | "nav" | "main";
type Structure =
  | { as?: Container; region?: string }
  | { as: "details" | "summary" | "dl" | "dt" | "dd"; region?: never };

/// Shared treatments compose independently of the surface's region name.
/// Only a structural Box emits the layout attribute.
export function Box({ as: As = "div", region, layout, tone, label, data, reference, children,
  fill, padding, shadow, selectable, edge, column, scroll, "data-page-slot": slot, ...rest }: Structure & {
  "data-page-slot"?: "";
  layout?: "stack" | "split" | "toolbar" | "grow" | "actions" | "panel" | "cards" | "label" | "segments" | "form" | "inline" | "rows";
  tone?: "prompt" | "accent";
  label?: string;
  data?: string;
  reference?: Ref<HTMLElement>;
  children?: ReactNode;
  fill?: "page" | "raised" | "sheet" | "sunken" | "warning";
  padding?: "small" | "compact" | "regular" | "wide" | "inline" | "start";
  shadow?: "floating";
  selectable?: boolean;
  scroll?: boolean;
  open?: boolean;
  edge?: "top" | "bottom" | "end" | "section";
  column?: "regular" | "compact" | "reading";
} & Omit<HTMLAttributes<HTMLElement>, "className" | "children" | "style">) {
  const box = <As {...rest} data-layout={layout} data-tone={tone} aria-label={label} data-row={data} ref={reference as never}
    data-main={As === "main" || undefined} data-scroll={scroll} data-region={region}
    data-fill={fill} data-padding={padding} data-shadow={shadow}
    data-selectable={selectable} data-edge={edge} data-column={column}>{children}</As>;
  // A scoped selector matches below its root. The first box inside a component needs the page's layout too.
  if (slot === undefined) return box;
  const Slot = As === "span" ? "span" : "div";
  return <Slot data-page-slot="">{box}</Slot>;
}
