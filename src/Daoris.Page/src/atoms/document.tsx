import { useState } from "react";
import { ui } from "../core/translate.ts";
import "./document.css";

export function ApplicationLink({ address }: { address: string }) {
  return /^https?:\/\/[^\s]+$/i.test(address) &&
    <a className="app-link" target="_blank" rel="noreferrer" href={address}>{ui("inspect.external")} ↗ {address}</a>;
}

export function DocumentPreview({ path, image, text = "", complete }: {
  path: string; image?: string; text?: string; complete: boolean;
}) {
  const [failed, fail] = useState(false);
  if (image) return failed ? <p role="alert">{ui("inspect.binary")}</p> :
    <img className="preview-image" alt={path} src={image} onError={() => fail(true)} />;
  if (complete && /\.html?$/i.test(path)) return <iframe title={path} className="preview-document" sandbox=""
    srcDoc={'<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; style-src \'unsafe-inline\'; img-src data:">' + text} />;
  const markdown = /\.(md|markdown)$/i.test(path);
  const parts = text.split(/^(#{1,3} [^\n]*)$/gm);
  return <article className="preview-text">{parts.map((part, i) => markdown && i % 2
    ? <h3 key={i}>{part.replace(/^#+ /, "")}</h3> : part)}</article>;
}
