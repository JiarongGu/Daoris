import { Text } from "../atoms/text.tsx";
import { row } from "../gallery/rows.ts";
import { OpensAt } from "./opens-at.tsx";

/// A row that opens a place at the thing it names.
export function Fixture() {
  return <OpensAt row={row("rule", { opens: "settings/rules", subject: "rule/review" })}><Text>See the rule</Text></OpensAt>;
}
