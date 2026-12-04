import type { ReactNode } from "react";
import type { Row } from "../gen/contract.ts";
import { reveal } from "../core/shown.ts";
import { Link } from "../atoms/button.tsx";

/// A row that opens a place at a thing (*See the rule*): the place it opens is shown, and there the thing it names (its subject) is opened, brought into view and
/// marked, by the one rule for what an act made.
export function OpensAt({ row, children }: { row: Row; children: ReactNode }) {
  return <Link href={`#${row.opens}`} onClick={() => { if (row.subject) reveal(row.subject); }}>{children}</Link>;
}
