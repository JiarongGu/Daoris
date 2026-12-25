import { useRef, type AriaRole, type CSSProperties, type HTMLAttributes, type ReactNode, type Ref } from "react";
import { Portal, useLayer, usePresence, type LayerOptions } from "../core/layers";
import { usePosition, type Anchor, type PlaceOptions } from "../core/position";
import { cx, useMergedRef, type Size } from "../core/react";
import "../../foundation/float.css";
import "../core/tokens.css";
import "./floating.css";

export interface FloatingProps extends PlaceOptions, Omit<LayerOptions, "panel"> {
  /** What it opens beside: an element, or a point on the page. */
  anchor: () => Anchor;
  /** Where the call came from, for the theme. The anchor when that is an element. */
  from?: () => Element | null | undefined;
  matchWidth?: boolean;
  role?: AriaRole;
  id?: string;
  className: string;
  size?: Size;
  style?: CSSProperties;
  /** Attributes of the panel itself. */
  panel?: HTMLAttributes<HTMLDivElement> & { [data: `data-${string}`]: string | undefined };
  ref?: Ref<HTMLDivElement>;
  children: ReactNode;
}

/** A panel beside something, over everything. Menus, popovers and hover cards are this with their own manners. */
export function Floating({ anchor, from, matchWidth, role, id, className, size, style, panel: attributes, ref, children, side, align, gap, offset, padding, ...layer }: FloatingProps) {
  const panel = useRef<HTMLDivElement>(null), merged = useMergedRef(panel, ref), present = usePresence(layer.open, panel);
  usePosition({ open: layer.open, anchor, panel, matchWidth, side, align, gap, offset, padding });
  const { wrap } = useLayer({ ...layer, panel });
  if (!present) return null;
  const source = () => from?.() ?? (() => { const at = anchor(); return at instanceof Element ? at : null; })();
  return <Portal open={layer.open} from={source}>
    <div {...attributes} ref={merged} id={id} role={role} tabIndex={-1} style={style} data-du-nav-layer="" data-size={size} data-state={layer.open ? "open" : "closed"}
      className={cx("du-foundation-float du-navigation-floating du-navigation-scope", className)}>{wrap(children)}</div>
  </Portal>;
}
