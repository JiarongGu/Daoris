import { useState, type ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { useDocumentWords } from "../words.tsx";
import "./outside.css";

/** 图在别人的机器上。 */
export function isOutside(src: string): boolean {
  if (src.startsWith("//")) return true;
  return /^https?:/i.test(src) && URL.canParse(src) && new URL(src).origin !== location.origin;
}

export interface OutsidePictureProps {
  src: string;
  alt: string;
  /** 独占一段。 */
  alone?: boolean;
  /** 按了以后画的，这时才去取。 */
  children: ReactNode;
}

/** 外面的图按一下才取。地址多半不是看的人写的，取一次就可能把话带给地址的主人，或让人知道谁看过。 */
export function OutsidePicture({ src, alt, alone, children }: OutsidePictureProps) {
  const words = useDocumentWords(), [asked, ask] = useState<string>();
  if (asked === src) return <>{children}</>;
  const button = <button type="button" className="du-documents-outside" title={src} onClick={() => ask(src)}><Icon name="image" size="md" />{words.showImage(alt)}</button>;
  return alone ? <p>{button}</p> : button;
}
