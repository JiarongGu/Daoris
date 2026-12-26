/** 一行里的网址与文件位置，叠在带样式的文字上。终端与调用栈共用。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import type { FilePlace } from "../core/paths.ts";
import "../styles/base.css";

export type OpenFile = (place: FilePlace) => void;

export function placeText(place: FilePlace): string {
  return place.line === undefined ? place.path : `${place.path}:${place.line}${place.column === undefined ? "" : `:${place.column}`}`;
}

export function FileLink({ place, onOpen, children, title, className, style }: {
  place: FilePlace; onOpen?: OpenFile; children?: ReactNode; title?: string;
} & Pick<RootProps, "className" | "style">) {
  const text = children ?? placeText(place);
  if (!onOpen) return <span style={style} className={cx("du-developer-place", className)}>{text}</span>;
  return (
    <button style={style} type="button" className={cx("du-developer-link", className)} title={title ?? placeText(place)} onClick={() => onOpen(place)}>{text}</button>
  );
}
