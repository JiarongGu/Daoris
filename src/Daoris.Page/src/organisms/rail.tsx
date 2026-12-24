import { useMemo, type ReactNode } from "react";
import { ContextRail, ContextWordsProvider, RailRow, RailRows, RailSection, RailSlot } from "@daoris/ui/context";
import type { Row, Signal } from "../gen/views.ts";
import { displays } from "../core/desk.ts";
import { phrase } from "../core/display.ts";
import type { Store } from "../core/store.ts";
import { lang, ui } from "../core/translate.ts";

const tones: Partial<Record<Signal, "warning" | "accent" | "danger">> = { you: "warning", live: "accent", fail: "danger" };
/// How a line that stands for a task or a conversation is told: what waits for the person first of all.
export const toneOf = ({ signal }: Row) => signal && tones[signal];

const spoken = () => ({ rail: {
  more: (number: number) => ui("rail.more", { number: String(number) }), less: ui("show.less"),
  arrange: (name: string) => ui("rail.arrange", { name }), up: ui("rail.up"), down: ui("rail.down"), hide: ui("rail.hide"), show: ui("rail.show"), needed: ui("rail.needed"),
  hidden: (number: number) => ui("rail.hidden", { number: String(number) }), ordered: ui("rail.ordered"), reset: ui("rail.reset"),
  movedTo: (name: string, at: number, total: number) => ui("rail.movedTo", { name, at: String(at), total: String(total) }),
  gone: (name: string) => ui("rail.gone", { name }), back: (name: string) => ui("rail.back", { name }),
} });
const usual = { order: [], hidden: [] };

/// The overview's groups in the window's language, each under the id its section has, in the order they stand until the person arranges them. Which are
/// folded is kept with the list's own folds. Their order and which are put away are kept for each kind of page, since a task and a conversation hold
/// different groups. All of it stays from one page to the next and after a restart.
export function Rail({ store, kind, groups }: { store: Store; kind: "session" | "task"; groups: Readonly<Record<string, ReactNode>> }) {
  const words = useMemo(spoken, [lang]), { folded, rails } = store.look();
  return <ContextWordsProvider words={words}>
    <ContextRail label={ui("beside.work")} folded={folded} onFoldedChange={folded => store.arrange({ folded })}
      arrangement={rails?.[kind] ?? usual} onArrangementChange={arrangement => store.arrange({ rails: { ...rails, [kind]: arrangement } })}>
      {Object.entries(groups).map(([id, group]) => <RailSlot key={id} id={id}>{group}</RailSlot>)}
    </ContextRail>
  </ContextWordsProvider>;
}

/// What the extensions show for this page, by the name each gives its panel.
export function Extensions({ store }: { store: Store }) {
  const all = displays(store.read());
  return all.length > 0 && <RailSection id="rail/panels" title={ui("extensions.title")} count={all.length}>
    <RailRows most={3}>{all.map(({ id, panel }) => <RailRow key={id} icon="puzzle" label={phrase(panel!.title) ?? id} detail={panel!.trouble ?? phrase(panel!.summary)} tone={panel!.trouble ? "danger" : undefined}
      hint={panel!.trouble} onOpen={() => store.choosePane({ tab: "displays", path: id.slice("panel/".length) })} />)}</RailRows>
  </RailSection>;
}
