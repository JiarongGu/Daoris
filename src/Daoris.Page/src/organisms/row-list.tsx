import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { RowView } from "./row-view.tsx";
import "./row-list.css";

/// The children of a row, in the order the row gives them, one view per id: a view is kept while its id stays, so a change to one row never redraws its neighbours.
export function RowList({ parentId, tight = false }: { parentId: string; tight?: boolean }) {
  const parent = useRow(parentId);
  return <Box className={tight ? "row-list tight" : "row-list"}>{(parent?.children ?? []).map((id) => <RowView key={id} id={id} />)}</Box>;
}
