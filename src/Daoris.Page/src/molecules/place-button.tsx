import { number } from "../core/translate.ts";
import { Link } from "../atoms/button.tsx";
import { Count } from "../atoms/chip.tsx";
import { Icon, type Glyph } from "../atoms/icon.tsx";
import "./place-button.css";

/// A place on the activity bar: an icon with its name as the tip and the accessible name; the current one wears an accent rule, and the owner's count rides on it.
export function PlaceButton({ href, glyph, label, current, count }: { href: string; glyph: Glyph; label: string; current: boolean; count?: number }) {
  return (
    <Link href={href} className="place-button" current={current} label={label}>
      <Icon name={glyph} />
      {count ? <Count tone="you">{number(count)}</Count> : null}
    </Link>
  );
}
