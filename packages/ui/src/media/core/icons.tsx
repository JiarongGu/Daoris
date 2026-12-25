import { extendIcons } from "../../foundation/icon.tsx";
import type { MediaKind } from "./types.ts";
import "../styles/base.css";
import "../styles/asset.css";

/* 只有媒体用得上的几个，其余名字与共用图标相同。只作装饰，名字由所在的按钮说。 */
export const Icon = extendIcons({
  captions: "M4.58 4.17h10.83a2.08 2.08 0 0 1 2.08 2.08v7.5a2.08 2.08 0 0 1-2.08 2.08h-10.83a2.08 2.08 0 0 1-2.08-2.08v-7.5a2.08 2.08 0 0 1 2.08-2.08ZM8.75 8.83a1.67 1.67 0 1 0 0 2.33M14.17 8.83a1.67 1.67 0 1 0 0 2.33",
  floating: "M17.08 8.75V5.83A1.67 1.67 0 0 0 15.42 4.17h-10.83a1.67 1.67 0 0 0-1.67 1.67v7.92a1.67 1.67 0 0 0 1.67 1.67H7.5M11.67 10.83h4.58a1.25 1.25 0 0 1 1.25 1.25v2.92a1.25 1.25 0 0 1-1.25 1.25h-4.58a1.25 1.25 0 0 1-1.25-1.25v-2.92a1.25 1.25 0 0 1 1.25-1.25Z",
  broken: "M17.08 10.83V5.83A2.08 2.08 0 0 0 15 3.75h-2.5M8.75 3.75H5A2.08 2.08 0 0 0 2.92 5.83v8.33A2.08 2.08 0 0 0 5 16.25h10a2.08 2.08 0 0 0 1.92-1.25M10.42 2.5l-1.67 3.75 2.92 1.67-2.08 3.75 2.5 1.67-0.83 2.92",
  slide: "M5 4.17h10a2.08 2.08 0 0 1 2.08 2.08v7.5a2.08 2.08 0 0 1-2.08 2.08h-10a2.08 2.08 0 0 1-2.08-2.08v-7.5a2.08 2.08 0 0 1 2.08-2.08ZM10 2.5v15M7.5 8.33l-1.67 1.67 1.67 1.67M12.5 8.33l1.67 1.67-1.67 1.67",
  difference: "M2.92 10a4.58 4.58 0 1 0 9.17 0a4.58 4.58 0 1 0-9.17 0ZM7.92 10a4.58 4.58 0 1 0 9.17 0a4.58 4.58 0 1 0-9.17 0Z",
  here: "M7.5 10a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0-5 0ZM10 2.92V5.83m0 8.33v2.92M2.92 10H5.83m8.33 0h2.92",
});

export type MediaIconName = Parameters<typeof Icon>[0]["name"];

/** 每一类文件画成什么。 */
export const kindIcons: Record<MediaKind, MediaIconName> = { image: "image", audio: "music", video: "video", other: "file" };

/** 前进后退几秒，数字写在箭头圈里。 */
export function SkipIcon({ seconds, size = 20 }: { seconds: number; size?: number }) {
  const back = seconds < 0;
  return (
    <svg className="du-foundation-icon" aria-hidden="true" width={size} height={size} viewBox="0 0 24 24" fill="none"
      stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round">
      <g transform={back ? undefined : "matrix(-1 0 0 1 24 0)"}>
        <path d="M5.7 7.4a8.2 8.2 0 1 1-1.9 5.3" />
        <path d="M5.2 3.3v4.5h4.5" />
      </g>
      <text x="12.1" y="15.7" fontSize="7.6" fontWeight="650" textAnchor="middle" fill="currentColor" stroke="none">
        {Math.abs(seconds)}
      </text>
    </svg>
  );
}
