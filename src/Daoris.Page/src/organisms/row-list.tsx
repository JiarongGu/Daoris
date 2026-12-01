import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { RowView } from "./row-view.tsx";

/// The children of a row, in the order the row gives them, one view per id: a view is kept while its id stays, so a change to one row never redraws its neighbours.
/// `card` draws each as a decision card, for the section that holds what waits on the owner.
export function RowList({ parentId, card = false }: { parentId: string; card?: boolean }) {
  const parent = useRow(parentId);
  return <Box className="list">{(parent?.children ?? []).map((id) => <RowView key={id} id={id} card={card} />)}</Box>;
}
