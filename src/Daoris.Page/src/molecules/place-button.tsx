import { Link } from "../atoms/button.tsx";
import { Count } from "../atoms/chip.tsx";
import { Icon, type Glyph } from "../atoms/icon.tsx";
import "./place-button.css";

/// A place on the activity bar: an icon with its name as the tip and the accessible name; the current one wears an accent rule, and the owner's count, as the core
/// worded it, rides on it.
export function PlaceButton({ href, glyph, label, current, count }: { href: string; glyph: Glyph; label: string; current: boolean; count?: string }) {
  return (
    <Link href={href} className="place-button" current={current} label={label}>
      <Icon name={glyph} />
      {count ? <Count tone="you">{count}</Count> : null}
    </Link>
  );
}
