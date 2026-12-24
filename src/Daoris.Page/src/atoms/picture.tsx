import { useState, type ReactNode } from "react";
import { Icon } from "./icon.tsx";
import "./picture.css";

/// A picture among words, small enough to read around. Pressing it shows it as large as the page allows, and pressing it again puts it back.
export function Picture({ name, source, missing }: { name: string; source?: string; missing?: ReactNode }) {
  const [wide, widen] = useState(false);
  const [failed, fail] = useState(false);
  if (!source || failed) return <span className="picture-missing"><Icon name="attach" /><span>{name}</span>{missing && <span>{missing}</span>}</span>;
  return <button type="button" className={wide ? "picture wide" : "picture"} aria-pressed={wide} aria-label={name} title={name} onClick={() => widen(!wide)}>
    <img src={source} alt="" onError={() => fail(true)} />
  </button>;
}
