import { useRef, type RefObject } from "react";
import { TextButton } from "@daoris/ui/foundation";
import { ModelCatalogue, type PromptEditorHandle } from "@daoris/ui/prompt";
import type { Cast, Row } from "../gen/views.ts";
import { over } from "../core/branches.ts";
import { choosingAt, closeChoosing, inUse, subjectAt } from "../core/choosing.ts";
import { callsOf } from "../core/circle.ts";
import type { Visit } from "../core/navigation.ts";
import { openRelay } from "../core/relaying.ts";
import { seatRow } from "../core/running.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { useCatalogue } from "../molecules/models.ts";
import { noteOn } from "../molecules/switching.ts";

type Props = { store: Store; editor: RefObject<PromptEditorHandle | null>; visit: Visit };

function Window({ store, row, editor, visit }: Props & { row: Row }) {
  const { rows, settings } = store.read(), next = store.choosing.at(row.id), listed = useCatalogue(store, row, inUse(rows, row), next), role = row.evidence.request?.role;
  // Once something was picked the person goes on writing. Leaving it as it was leads back to where they came from.
  const back = useRef<HTMLElement>(null), leave = (then: () => void) => () => { closeChoosing(store); then(); };
  const take = (cast: Cast) => {
    back.current = editor.current?.element ?? null;
    store.choosing.take(row.id, cast);
  };
  return <ModelCatalogue open onOpenChange={open => { if (!open) closeChoosing(store); }} models={listed.models} makers={listed.makers} recent={listed.recent} efforts={listed.efforts} accounts={listed.accounts}
    value={listed.value} wanted={next && listed.choiceOf(next)} onChange={choice => take(listed.cast(choice))} onName={(model, provider, choice) => take(listed.cast(choice, { provider, model }))}
    title={row.circle && ui("choose.title", { who: callsOf(row, settings) })} note={noteOn(store, row, listed)} returnFocus={back}
    onManageAccounts={leave(() => visit("settings", "accounts"))}
    extra={role && <TextButton onClick={leave(() => openRelay(store, row.id))}>{ui("choose.order")}</TextButton>} />;
}

/// The list a conversation's next model, effort and account are picked from (note 195). Every way to change them leads here, from the line under the words, the
/// menu, the keyboard or the team, and what is picked is taken in this very conversation. Its foot says what the marked one would mean here (note 202). In a chat of
/// several it is about one of them, who is named over it.
export const Choosing = part(function Choosing({ store, place, editor, visit }: Props & { place: string }) {
  const { rows } = store.read(), at = subjectAt(rows, place, choosingAt(store)), page = rows.get(place), row = at && page?.seats ? seatRow(rows, page, at.id) : at;
  return row?.evidence.request && !over(row) && <Window key={row.id} store={store} row={row} editor={editor} visit={visit} />;
});
