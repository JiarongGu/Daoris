import { useMemo, type ReactNode, type RefObject } from "react";
import { ToolInput } from "@daoris/ui/conversation";
import { Button, Stack } from "@daoris/ui/foundation";
import { ComposerNotice, draftOf, draftText, rebaseDraft, type PromptComposerProps, type PromptEditorHandle } from "@daoris/ui/prompt";
import type { Permission, Row } from "../gen/views.ts";
import { named } from "../core/input.ts";
import { attach, lengthy, paste, pasteFiles } from "../core/materials.ts";
import { usePageBox } from "../core/page-box.ts";
import { canRetry, definite, gist, placeOf, written, type Actions } from "../core/press.ts";
import { unsettled } from "../core/pressing.ts";
import type { Store } from "../core/store.ts";
import { lang, pressLabel, rule, toldOf, ui } from "../core/translate.ts";
import { sameFolder } from "../core/where.ts";
import { addQuote, attachmentsOf, fileActs, quotesOf, removeQuote } from "./draft.ts";
import { speaker, voiceOf } from "./people.ts";

/// What became of the presses of these places where something is left to do: sent again, let go, or its words taken back into the box. An act named in `told`
/// says so where its own control stands.
export function Notices({ actions, rows, told = [], visit, folderHeld }: {
  actions: Actions; rows: readonly string[]; told?: readonly string[]; visit: (place: string) => void;
  folderHeld?: (session: string, operation: string) => ReactNode;
}) {
  const open = new Set(rows.flatMap(row => unsettled(actions, row)).filter(({ request }) => !told.includes(request.verb))), left = new Set(rows.flatMap(row => actions.departed(row) ?? []));
  return <>
    {[...left].filter(operation => !open.has(operation)).map(({ request: { operationId: id }, reply, box }) => {
      if (!reply) return <ComposerNotice key={id}>{ui("editor.checking")}</ComposerNotice>;
      if (reply.unsent && !written(actions.draft(box))) return null;
      const made = reply.unsent ? undefined : placeOf(reply);
      return <ComposerNotice key={id} tone={reply.unsent ? "warning" : "neutral"} onDismiss={() => actions.dismiss(id)}
        acts={made && !rows.includes(made) && <Button size="sm" variant="ghost" onClick={() => visit(made)}>{ui("editor.openArrived")}</Button>}>
        {ui(reply.unsent ? "editor.unsent" : "editor.arrived")}</ComposerNotice>;
    })}
    {[...open].map(operation => {
      const { request: { operationId: id, verb }, reply, draft, displaced } = operation;
      const words = reply?.refusal?.words, holder = words?.key === "views.folderHeld" && words.args?.session;
      if (holder && !displaced && !sameFolder(draft.folder ?? "", actions.draft(operation.box).folder ?? "")) return null;
      return <ComposerNotice key={id} tone="warning" detail={displaced ? gist(draft) : undefined}
        onDismiss={reply && (() => definite(reply) ? actions.dismiss(id) : actions.discard(id))} acts={<>
          {holder && !displaced && folderHeld?.(holder, id)}
          {canRetry(operation) && <Button size="sm" variant="ghost" onClick={() => void actions.retry(id)}>{ui("retry")}</Button>}
          {displaced && <Button size="sm" variant="ghost" onClick={() => actions.takeBack(id)}>{ui("press.takeBack")}</Button>}
        </>}>{!reply || reply.refusal ? <>{pressLabel(verb)} · {reply?.refusal ? toldOf(reply.refusal) : ui("views.pending")}</> : ui("editor.unsent")}</ComposerNotice>;
    })}
  </>;
}

/// What every box shares: the draft the store keeps under `key`, with its files and the passages it answers. The store lets go of the words once they are on
/// record, so a box that was told to send never empties itself. The one in `editor` is the page's own: files and selected words reach it from anywhere on it.
export function useDraft(store: Store, key: string, editor?: RefObject<PromptEditorHandle | null>, current?: Row): Pick<PromptComposerProps, "draft" | "onDraftChange" | "attachments" | "quotes" | "attach" | "quote" | "onFiles" | "onLongText"> {
  const { actions } = store, draft = actions.draft(key), words = useMemo(() => draftOf(draft.text), [draft.text]);
  // Hundreds of files can stand in the box while the person types, so their cards are made again only when they change.
  const { materials, reading, unreadable, lost } = draft, had = current?.task?.materials;
  const attachments = useMemo(() => attachmentsOf({ materials, reading, unreadable, lost }, store.pictures, had), [materials, reading, unreadable, lost, store, had, lang]);
  const acts = useMemo(() => fileActs(actions, key), [actions, key]);
  const drop = (files: File[]) => void attach(actions, key, files);
  usePageBox({ field: () => editor?.current?.element, focus: () => editor?.current?.focus("end"), files: drop, quote(text, line) {
    const { rows } = store.read(), said = line ? rows.get(line) : undefined;
    addQuote(actions, key, text, said && (said.step ? speaker(said.step.who) : voiceOf(said, rows)).name);
  } });
  return {
    // The last words can leave a moment before the box has drawn itself without them. What is typed in that moment is taken alone, never with what has gone out.
    draft: words, onDraftChange(next, { reason, from }) { if (reason !== "clear") actions.edit(key, { text: draftText(from ? rebaseDraft(from, next, draftOf(actions.draft(key).text)) : next) }); },
    attachments, quotes: quotesOf(draft), attach: acts,
    quote: { onRemove: id => removeQuote(actions, key, id) },
    onFiles(files, via) {
      if (via === "paste") void pasteFiles(actions, key, files, number => ui("materials.picture", { number: String(number) }));
      else drop(files);
    },
    onLongText: text => lengthy(text) ? paste(actions, key, text, number => ui("materials.pasted", { number: String(number) })) : false,
  };
}

export const inputOf = (input: string) => { const values = named(input); return values ? Object.fromEntries(values) : input; };

/// What stands behind a live card, for a person who checks before they answer: everything the act was asked to use, the ways it may go and what the record
/// calls it.
export function CardDetail({ card }: { card: Permission }) {
  const doors = card.doors.map(name => rule(name, card.declarations?.[name])).join(", ");
  return <Stack gap={2}>
    {card.input && <ToolInput input={inputOf(card.input)} />}
    <ToolInput input={{ [ui("kind")]: card.kind, [ui("subject")]: card.subject, [ui("doors")]: doors || undefined, [ui("role")]: card.role, [ui("record")]: card.seq }} />
  </Stack>;
}
