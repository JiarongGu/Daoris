import { useMemo, type ReactNode, type RefObject } from "react";
import { ToolInput } from "@daoris/ui/conversation";
import { Button, Stack } from "@daoris/ui/foundation";
import { ComposerNotice, draftLength, draftOf, draftText, rebaseDraft, type DraftMeta, type PromptComposerProps, type PromptDraft, type PromptEditorHandle } from "@daoris/ui/prompt";
import type { Permission, Row } from "../gen/views.ts";
import type { Named } from "../core/regulars.ts";
import { companionName } from "../core/settings.ts";
import { named } from "../core/input.ts";
import { attach, lengthy, paste, pasteFiles } from "../core/materials.ts";
import { usePageBox } from "../core/page-box.ts";
import { canCheck, canDiscard, canRetry, definite, gist, housed, placeOf, written, type Actions } from "../core/press.ts";
import { unsettled } from "../core/pressing.ts";
import type { Store } from "../core/store.ts";
import { lang, listed, pressLabel, rule, toldOf, ui } from "../core/translate.ts";
import { sameFolder } from "../core/where.ts";
import { addQuote, attachmentsOf, fileActs, quotesOf, removeQuote } from "./draft.ts";
import { speaker, voiceOf } from "./people.ts";

/// What became of the presses of these places where something is left to do: sent again, let go, or its words taken back into the box. An act named in `told`
/// says so where its own control stands. A chat that somebody did not come to is told of where it was begun too, and only there is it asked for again.
export function Notices({ actions, settings, rows, told = [], visit, folderHeld }: {
  actions: Actions; settings: Named; rows: readonly string[]; told?: readonly string[]; visit: (place: string) => void;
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
      const missed = housed(operation) && reply?.missed, who = missed && listed(missed.map(one => companionName(settings, one.slice(one.indexOf("/") + 1)) ?? ui("companion")));
      if (who && !rows.includes(operation.box)) return <ComposerNotice key={id} tone="warning" detail={reply.refusal?.text} onDismiss={displaced ? undefined : () => actions.dismiss(id)}
        acts={<Button size="sm" variant="ghost" onClick={() => visit(operation.box)}>{ui("editor.openArrived")}</Button>}>{ui("chat.absentThere", { who })}</ComposerNotice>;
      return <ComposerNotice key={id} tone="warning" detail={[who && reply.refusal?.text, displaced && gist(draft)].filter(Boolean).join("\n") || undefined}
        onDismiss={definite(reply) ? () => actions.dismiss(id) : canDiscard(operation) ? () => actions.discard(id) : undefined} acts={<>
          {holder && !displaced && folderHeld?.(holder, id)}
          {canRetry(operation) && <Button size="sm" variant="ghost" onClick={() => void actions.retry(id)}>{ui("retry")}</Button>}
          {canCheck(operation) && <Button size="sm" variant="ghost" onClick={() => void actions.check(id)}>{ui("editor.check")}</Button>}
          {displaced && definite(reply) && <Button size="sm" variant="ghost" onClick={() => actions.takeBack(id)}>{ui("press.takeBack")}</Button>}
        </>}>{who ? ui("chat.absent", { who }) : !reply || reply.refusal ? <>{pressLabel(verb)} · {reply?.refusal ? toldOf(reply.refusal) : ui("views.pending")}</> : ui("editor.unsent")}</ComposerNotice>;
    })}
  </>;
}

/// Takes over what was typed in a box. The last words can leave a moment before the box has drawn itself without them, so what is typed in that moment is taken
/// alone, never with what has gone out. Typed over all of the words that somebody had missed, it is another message, as if the box had been emptied first.
export function type(actions: Actions, key: string, next: PromptDraft, { reason, from }: DraftMeta) {
  if (reason === "clear") return;
  const { text: now, back } = actions.draft(key), text = draftText(from ? rebaseDraft(from, next, draftOf(now)) : next);
  if (back && from?.start === 0 && from.end === draftLength(from.draft)) actions.edit(key, { text: "" });
  actions.edit(key, { text });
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
    draft: words, onDraftChange: (next, meta) => type(actions, key, next, meta),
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
