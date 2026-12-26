import type { IconSize } from "./Icon.tsx";
import { cx, type RootProps } from "./utils.ts";
import "./icon.css";
import "./spinner.css";

export interface SpinnerProps extends RootProps<SVGSVGElement> {
  size?: IconSize;
  /** 单独出现时说明在等什么；旁边有字就不要给。 */
  label?: string;
}

/** 转动的一段弧。减少动态效果时改为缓慢明暗，不转。 */
export function Spinner({ size = "md", label, className, style, ref }: SpinnerProps) {
  return (
    <svg style={style} ref={ref} viewBox="0 0 20 20" data-size={size} fill="none" stroke="currentColor" strokeLinecap="round" focusable="false"
      strokeWidth={size === "xl" ? 1.8 : 2.1} className={cx("du-foundation-spinner", className)}
      {...(label ? { role: "status", "aria-label": label } : { "aria-hidden": true })}>
      <circle cx="10" cy="10" r="7.2" opacity="0.2" />
      <path d="M10 2.8a7.2 7.2 0 0 1 7.2 7.2" />
    </svg>
  );
}
