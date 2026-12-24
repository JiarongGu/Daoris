import type { Row } from "../gen/views.ts";
import { recordOf } from "../core/evidence.ts";
import { Facts } from "./facts.tsx";

/// The whole record of one row, for a fold.
export const Evidence = ({ row }: { row: Row }) => <Facts items={recordOf(row)} />;
