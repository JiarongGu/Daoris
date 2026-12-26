import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import { Badge } from "../foundation/Status.tsx";
import { useState } from "react";
import type { CSSProperties, ReactNode } from "react";
import "./base.css";
import { formatClock, kindLabel, kindOf, splitName } from "./format.ts";
import { cx } from "./hooks.ts";
import type { FileEntry, FileHue, FileKind } from "./types.ts";

/* 二十四格的类型图案。小尺寸单独用，大尺寸印在纸上。 */
const motifs: Record<Exclude<FileKind, "folder">, { hue: FileHue; path: string }> = {
  image: { hue: 4, path: "M4 5h16v14H4zM4 16l4.5-4.5 3.5 3.5 3-3 5 4.5M15.5 8.75h.01" },
  video: { hue: 7, path: "M4 6h16v12H4zM10 9.25v5.5L14.75 12z" },
  audio: { hue: 8, path: "M4.5 10v4M8.25 7v10M12 4.5v15M15.75 8v8M19.5 10.5v3" },
  document: { hue: 5, path: "M5 6h14M5 10h14M5 14h14M5 18h8" },
  pdf: { hue: 1, path: "M6 18c5-3 7.5-9 6.5-12.5-.4-1.3-2-1-2 .4C10.6 10 14 15 18.5 15c1.8 0 1.6-2-.2-2C14 13 9 15 6 18Z" },
  sheet: { hue: 3, path: "M4 5h16v14H4zM4 9.75h16M4 14.25h16M10 5v14" },
  slides: { hue: 2, path: "M4 5h16v11H4zM12 16v3.5M8.5 19.5h7M8 12.75V11M12 12.75V8.5M16 12.75V10" },
  text: { hue: 6, path: "M5 7h14M5 12h14M5 17h9" },
  code: { hue: 6, path: "m8.5 7-5 5 5 5M15.5 7l5 5-5 5M13.5 5l-3 14" },
  design: { hue: 8, path: "M5 19l1-5L16.5 3.5l4 4L10 18zM14 6l4 4" },
  model: { hue: 5, path: "m12 3.5 7.5 4.25v8.5L12 20.5l-7.5-4.25v-8.5zM4.5 7.75 12 12l7.5-4.25M12 12v8.5" },
  font: { hue: 7, path: "M4 18 9 6l5 12M5.75 14h6.5M20 12v6M20 15a2.6 2.6 0 1 0-5.2 0 2.6 2.6 0 0 0 5.2 0Z" },
  archive: { hue: 2, path: "M4 4.5h16v4H4zM5.5 8.5v11h13v-11M10 12.5h4" },
  other: { hue: 6, path: "M12 12h.01M7 12h.01M17 12h.01" },
};

function hueStyle(hue: FileHue): CSSProperties {
  return { "--du-files-hue": `var(--du-hue-${hue})`, "--du-files-hue-soft": `var(--du-hue-${hue}-soft)` } as CSSProperties;
}

export interface FileGlyphProps extends RootProps<SVGSVGElement> {
  kind: FileKind;
  /** 边长，像素。28 以下画成单个图案，再大画成纸张或文件夹。 */
  size?: number;
  /** 印在纸角的扩展名，不带点。 */
  extension?: string;
  /** 换掉默认的颜色。 */
  hue?: FileHue;
  /** 文件夹张开，用于正在接收拖放。 */
  open?: boolean;
  /** 需要读屏读出来时写。旁边已有名字就不用。 */
  label?: string;
}

/** 文件类型的图形。同一类型在所有尺寸里颜色一致。 */
export function FileGlyph({ kind, size = 20, extension, hue, open, label, className, style, ref }: FileGlyphProps) {
  const naming = label ? { role: "img", "aria-label": label } : { "aria-hidden": true };
  if (kind === "folder") {
    return (
      <svg ref={ref}
        viewBox="0 0 48 48"
        width={size}
        height={size}
        className={cx("du-files-glyph du-files-glyph-folder", className)}
        data-open={open || undefined}
        style={{ ...hueStyle(hue ?? 2), ...style }}
        {...naming}
      >
        <path className="du-files-glyph-back" d="M5 13.5C5 10.9 6.7 9 9.2 9h9.1c1.3 0 2.4.5 3.2 1.5l2.4 2.9h15c2.5 0 4.1 1.7 4.1 4.2v17.2c0 2.6-1.6 4.2-4.1 4.2H9.2C6.7 39 5 37.4 5 34.8z" />
        {size >= 28 && <path className="du-files-glyph-sheet" d="M9.5 16.5h29v12h-29z" />}
        <path
          className="du-files-glyph-front"
          d={open ? "M3.6 22.9C3.3 21 4.5 19.5 6.4 19.5h35.2c1.9 0 3.1 1.5 2.8 3.4l-2.1 12.7c-.3 2.1-1.8 3.4-3.9 3.4H9.6c-2.1 0-3.6-1.3-3.9-3.4z" : "M5 20.8c0-2.1 1.3-3.3 3.3-3.3h31.4c2 0 3.3 1.2 3.3 3.3v14c0 2.6-1.6 4.2-4.1 4.2H9.1C6.6 39 5 37.4 5 34.8z"}
        />
      </svg>
    );
  }
  const motif = motifs[kind];
  const tint = hueStyle(hue ?? motif.hue);
  if (size < 28) {
    return (
      <svg ref={ref} viewBox="0 0 24 24" width={size} height={size} className={cx("du-files-glyph du-files-glyph-line", className)} style={{ ...tint, ...style }} {...naming}>
        <path d={motif.path} />
      </svg>
    );
  }
  const badge = extension?.slice(0, 4).toUpperCase();
  return (
    <svg ref={ref} viewBox="0 0 48 48" width={size} height={size} className={cx("du-files-glyph du-files-glyph-paper", className)} style={{ ...tint, ...style }} {...naming}>
      <path className="du-files-glyph-page" d="M11 7.5C11 5.6 12.2 4.5 14 4.5h14.5l9 9v27c0 1.9-1.2 3-3 3H14c-1.8 0-3-1.1-3-3z" />
      <path className="du-files-glyph-fold" d="M28.5 4.5v6.3c0 1.7 1 2.7 2.7 2.7h6.3z" />
      <g transform={badge ? "translate(15.8 14.5) scale(.7)" : "translate(14.4 18) scale(.8)"} className="du-files-glyph-motif">
        <path d={motif.path} />
      </g>
      {badge && (
        <text x="24.25" y="38.6" textAnchor="middle" className="du-files-glyph-ext" fontSize={badge.length > 3 ? 6.2 : 7}>
          {badge}
        </text>
      )}
    </svg>
  );
}

export interface FileThumbProps extends RootProps<HTMLSpanElement> {
  entry: Pick<FileEntry, "name" | "kind" | "thumbnail" | "thumbnailAlt" | "cover" | "duration" | "hue">;
  /** 没有缩略图时图形的大小。 */
  glyphSize?: number;
  /** cover 裁满，contain 完整放下。 */
  fit?: "cover" | "contain";
  /** 文件夹张开。 */
  open?: boolean;
  children?: ReactNode;
}

/** 缩略图。图没到时留着底色，图坏了退回类型图形，不会闪也不会塌。 */
export function FileThumb({ entry, glyphSize = 48, fit = "cover", open, className, children, style, ref }: FileThumbProps) {
  /* 连地址一起记：换了图，旧图的结果自然作废。 */
  const [seen, setSeen] = useState<{ source: string; state: "ready" | "broken" } | null>(null);
  const source = entry.thumbnail;
  const state = seen !== null && seen.source === source ? seen.state : "waiting";
  const kind = kindOf(entry);
  const pictured = Boolean(entry.cover) || (Boolean(source) && state !== "broken");
  return (
    <span style={style} ref={ref} className={cx("du-files-thumb", className)} data-fit={fit} data-state={pictured ? (entry.cover ? "ready" : state) : "glyph"} data-kind={kind}>
      {entry.cover ? (
        <span className="du-files-thumb-cover">{entry.cover}</span>
      ) : source && state !== "broken" ? (
        <img
          src={source}
          alt={entry.thumbnailAlt ?? ""}
          loading="lazy"
          decoding="async"
          draggable={false}
          onLoad={() => setSeen({ source, state: "ready" })}
          onError={() => setSeen({ source, state: "broken" })}
        />
      ) : (
        <FileGlyph
          kind={kind}
          size={glyphSize}
          extension={splitName(entry.name).extension.slice(1)}
          hue={entry.hue}
          open={open}
        />
      )}
      {kind === "video" && pictured && (
        <span className="du-files-thumb-play" aria-hidden="true">
          <svg viewBox="0 0 20 20" width="14" height="14">
            <path d="M7 4.75v10.5L15 10z" fill="currentColor" />
          </svg>
        </span>
      )}
      {entry.duration !== undefined && (kind === "video" || kind === "audio") && (
        <Badge size="sm" variant="media" className="du-files-thumb-clock">{formatClock(entry.duration)}</Badge>
      )}
      {children}
    </span>
  );
}

function marks(text: string, query: string): ReactNode {
  const words = query.trim().split(/\s+/).filter(Boolean);
  if (words.length === 0) return text;
  const lower = text.toLocaleLowerCase();
  const hit = new Uint8Array(text.length);
  for (const word of words) {
    const needle = word.toLocaleLowerCase();
    for (let at = lower.indexOf(needle); at !== -1; at = lower.indexOf(needle, at + needle.length)) hit.fill(1, at, at + needle.length);
  }
  const parts: ReactNode[] = [];
  for (let from = 0; from < text.length; ) {
    let to = from + 1;
    while (to < text.length && hit[to] === hit[from]) to += 1;
    const piece = text.slice(from, to);
    parts.push(hit[from] ? <mark key={from}>{piece}</mark> : piece);
    from = to;
  }
  return parts;
}

export interface FileNameProps extends RootProps<HTMLSpanElement> {
  name: string;
  /** 标出匹配的字。 */
  query?: string;
  /** 1 从中间省略，扩展名总能看见；2 折成两行。 */
  lines?: 1 | 2;
}

/** 文件名。放不下时省略中间，留住开头和扩展名，所以“第 3 版”和“第 4 版”分得开。 */
export function FileName({ name, query = "", lines = 1, className, style, ref }: FileNameProps) {
  if (lines === 2) {
    return (
      <span style={style} ref={ref} className={cx("du-files-name du-files-name-two", className)} title={name}>
        {marks(name, query)}
      </span>
    );
  }
  const { stem, extension } = splitName(name);
  const kept = stem.length > 12 ? 4 : 0;
  const head = kept ? stem.slice(0, -kept) : stem;
  const tail = (kept ? stem.slice(-kept) : "") + extension;
  return (
    <span style={style} ref={ref} className={cx("du-files-name", className)} title={name}>
      <span className="du-files-name-head">{marks(head, query)}</span>
      {tail && <span className="du-files-name-tail">{marks(tail, query)}</span>}
    </span>
  );
}

/** 类型加名字，一行。用在清单、菜单和提示里。 */
export function FileLabel({ entry, size = 18, query, className, style, ref }: { entry: Pick<FileEntry, "name" | "kind" | "hue">; size?: number; query?: string } & RootProps<HTMLSpanElement>) {
  const w = useFileWords();
  const kind = kindOf(entry);
  return (
    <span style={style} ref={ref} className={cx("du-files-label", className)}>
      <FileGlyph kind={kind} size={size} label={kindLabel(w, kind)} hue={entry.hue} />
      <FileName name={entry.name} query={query} />
    </span>
  );
}
