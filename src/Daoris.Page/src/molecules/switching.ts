import type { CatalogueNote, RunChoice } from "@daoris/ui/prompt";
import type { Cast, Row } from "../gen/views.ts";
import { changes, inUse, readingAccounts, waitsFor } from "../core/choosing.ts";
import { effortOf, lastRan, lastWent, sizeOf, tuned } from "../core/running.ts";
import type { Store } from "../core/store.ts";
import { amount, lang, ui } from "../core/translate.ts";
import { optionOf, type catalogueOf } from "./models.ts";

/// What a change would mean for the conversation it is made in, said before it is made (note 202). Each sentence is something the record or the makers tell.

// Sentences in Chinese stand against each other, where others keep a space.
const together = (...said: (string | false | undefined)[]) => said.filter(Boolean).join(lang === "zh-Hans" ? "" : " ");

/// Another effort for the same model: when it comes and what it may cost. What the last change here came to is known. Before the first, only that a program which
/// cannot do it in place is given the conversation once more.
export function tuneNote({ read }: Pick<Store, "read">, row: Row): string {
  const { rows } = read(), went = lastWent(rows, row), size = sizeOf(rows, row);
  return together(changes(row) ? ui("tune.same") : ui(`tune.later.${waitsFor(row)}`), went ? ui(`tune.last.${went.how}`) : size !== undefined && ui("tune.may", { size: amount(size) }));
}

/// What really answered last, where its maker told the effort.
export function ranNote({ read }: Pick<Store, "read">, row: Row): string | undefined {
  const effort = lastRan(read().rows, row)?.ran.effort?.trim();
  return effort && ui("tune.ran", { effort });
}

/// That the last reply ran at another effort than the one still chosen.
export function strayNote({ read }: Pick<Store, "read">, row: Row): string | undefined {
  const last = lastRan(read().rows, row);
  return last?.strayed ? ui("tune.strayed", { effort: effortOf(row.evidence.resolved), ran: last.ran.effort! }) : undefined;
}

/// The line at the foot of the list, for whichever model is marked in it.
export function noteOn(store: Store, row: Row, listed: Pick<ReturnType<typeof catalogueOf>, "cast">): (choice: RunChoice) => CatalogueNote | undefined {
  const { rows } = store.read(), now = inUse(rows, row), size = sizeOf(rows, row), same = (to: Cast) => to.provider === now.provider && to.model === now.model && to.account === now.account;
  return choice => {
    if (readingAccounts(store)) return { text: ui("choose.reading") };
    const to = listed.cast(choice), later = !changes(row) && ui(`choose.later.${waitsFor(row)}`);
    if (same(to) && to.effort === now.effort) return { text: together(ui("choose.same"), ranNote(store, row)) };
    if (tuned(now, to)) return { text: tuneNote(store, row) };
    const { context } = optionOf(rows, to);
    if (size !== undefined && context && size > context) return { tone: "warning", text: together(ui("choose.small", { size: amount(size), window: amount(context) }), later) };
    return { text: together(ui("choose.keeps"), size !== undefined && ui("choose.reads", { size: amount(size) }), later) };
  };
}
