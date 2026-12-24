import { useEffect, useState, type ReactNode } from "react";
import { ui } from "../../core/translate.ts";
import "./picture.css";

/// A picture, what it shows, and any content that belongs beside it. One that cannot be loaded leaves its words in its place.
export function Picture({ image, alt, caption, children }: { image: string; alt: string; caption?: string; children?: ReactNode }) {
  const [failed, fail] = useState(false);
  useEffect(() => fail(false), [image]);
  const picture = <figure className="shown-picture">
    {failed ? <p role="note">{ui("display.noPicture")} {alt}</p> : <img src={image} alt={alt} loading="lazy" decoding="async" onError={() => fail(true)} />}
    {caption && <figcaption>{caption}</figcaption>}
  </figure>;
  return children ? <div className="shown-illustrated">{picture}<div className="shown-beside">{children}</div></div> : picture;
}
