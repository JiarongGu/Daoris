import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo } from "react";
import { qrMatrix } from "../core/qr.ts";
import "../styles/base.css";

export interface QrCodeProps extends RootProps<HTMLSpanElement> {
  value: string;
  /** 读屏听到的话，说清扫了会去哪。 */
  label: string;
  size?: number;
}

/** 二维码。在本机画，不联网。深色主题里也是浅底深字，摄像头才认得。放不下时什么都不画。 */
export function QrCode({ value, label, size = 148, className, style, ref }: QrCodeProps) {
  const drawn = useMemo(() => {
    const grid = qrMatrix(value);
    return grid && { side: grid.length + 8, path: grid.flatMap((row, y) => row.map((dark, x) => (dark ? `M${x + 4} ${y + 4}h1v1h-1z` : ""))).join("") };
  }, [value]);
  if (!drawn) return null;
  return (
    <span style={style} ref={ref} className={cx("du-identity-qr", className)} data-theme="light">
      <svg role="img" aria-label={label} width={size} height={size} viewBox={`0 0 ${drawn.side} ${drawn.side}`} shapeRendering="crispEdges"><path d={drawn.path} fill="currentColor" /></svg>
    </span>
  );
}
