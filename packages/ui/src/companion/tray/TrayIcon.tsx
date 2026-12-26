import type { RootProps } from "../../foundation/utils.ts";
import { cx } from "../base.ts";
import type { CompanionStatus } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./tray.css";

/*
  二十格的单色图形，形状各不相同，不靠颜色也分得清。主体是一枚留着缺口的圆环，
  缺口里的记号说明此刻的处境。同一份路径既画在页面里，也能写成托盘用的图。
*/
const ring = "M16.6 7.3A7.2 7.2 0 1 0 17.2 10";
const whole = "M10 2.8a7.2 7.2 0 1 1 0 14.4 7.2 7.2 0 0 1 0-14.4Z";
const shapes: Record<CompanionStatus, { line: string; fill?: string; faint?: boolean }> = {
  idle: { line: whole, fill: "M10 7.9a2.1 2.1 0 1 1 0 4.2 2.1 2.1 0 0 1 0-4.2Z" },
  listening: { line: `${whole}M7.2 8.8v2.4M10 7.2v5.6M12.8 8.8v2.4` },
  working: { line: `${ring}M7 10h.01M10 10h.01M13 10h.01` },
  "needs-you": { line: `${ring}M10 6.6v3.9M10 13.3h.01`, fill: "M16.2 1.6a2.7 2.7 0 1 1 0 5.4 2.7 2.7 0 0 1 0-5.4Z" },
  paused: { line: `${whole}M8.2 7.7v4.6M11.8 7.7v4.6` },
  offline: { line: `${whole}M4.2 15.8 15.8 4.2`, faint: true },
  trouble: { line: `${whole}M7.8 7.8l4.4 4.4M12.2 7.8l-4.4 4.4` },
};

export interface TrayIconProps extends RootProps<SVGSVGElement> {
  status: CompanionStatus;
  size?: number;
  /** 有几件在等人，读屏会念出来。 */
  count?: number;
  /** 旁边或外层已经说明了，就不再念。 */
  decorative?: boolean;
}

/** 托盘图标，跟着文字颜色走，深浅任务栏都看得见。 */
export function TrayIcon({ status, size = 16, count = 0, decorative, className, style, ref }: TrayIconProps) {
  const words = useCompanionWords();
  const { line, fill, faint } = shapes[status];
  return (
    <svg style={style} ref={ref} viewBox="0 0 20 20" width={size} height={size} fill="none" stroke="currentColor" strokeWidth={size < 20 ? 1.8 : 1.6} strokeLinecap="round" strokeLinejoin="round" focusable="false"
      className={cx("du-companion-tray-icon", className)} opacity={faint ? 0.62 : undefined}
      {...(decorative ? { "aria-hidden": true } : { role: "img", "aria-label": words.tray.icon(words.status[status], count) })}>
      <path d={line} />
      {fill && <path d={fill} fill="currentColor" stroke="none" />}
    </svg>
  );
}

export interface TrayImageOptions {
  size?: number;
  /** 系统托盘认不得页面里的变量，要给实在的颜色。 */
  color?: string;
}

/** 同一个图标写成 SVG 文字，宿主转成系统托盘要的格式。 */
export function trayImage(status: CompanionStatus, { size = 32, color = "#000000" }: TrayImageOptions = {}): string {
  const { line, fill, faint } = shapes[status];
  const ink = color.replace(/[^#\w(),.%\s-]/gu, "");
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" width="${size}" height="${size}" fill="none" stroke="${ink}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"${faint ? ' opacity="0.62"' : ""}><path d="${line}"/>${fill ? `<path d="${fill}" fill="${ink}" stroke="none"/>` : ""}</svg>`;
}
