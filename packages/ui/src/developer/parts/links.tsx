/** 一行里的网址与文件位置，叠在带样式的文字上。终端与调用栈共用。 */
import type { ReactNode } from "react";
import type { FilePlace } from "../core/paths.ts";
import "../styles/base.css";

export type OpenFile = (place: FilePlace) => void;

export function placeText(place: FilePlace): string {
  return place.line === undefined ? place.path : `${place.path}:${place.line}${place.column === undefined ? "" : `:${place.column}`}`;
}

export function FileLink({ place, onOpen, children, title }: {
  place: FilePlace; onOpen?: OpenFile; children?: ReactNode; title?: string;
}) {
  const text = children ?? placeText(place);
  if (!onOpen) return <span className="du-developer-place">{text}</span>;
  return (
    <button type="button" className="du-developer-link" title={title ?? placeText(place)} onClick={() => onOpen(place)}>{text}</button>
  );
}
