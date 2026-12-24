import { RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ParticipantMark } from "@daoris/ui/conversation";
import { IconButton } from "@daoris/ui/foundation";
import type { Row } from "../gen/views.ts";
import { invite, open as openTo, seatsOf } from "../core/circle.ts";
import { giveTo, groundOf } from "../core/handing.ts";
import type { Visit } from "../core/navigation.ts";
import { handOut } from "../core/pressing.ts";
import { lastWith, matesAt, scopeFor } from "../core/regulars.ts";
import type { Store } from "../core/store.ts";
import { label, ui } from "../core/translate.ts";
import { seated } from "../molecules/people.ts";
import { toneOf } from "./rail.tsx";

/// Whom the person usually works with where this is, what each is there for, and the ways to turn to one of them: a part of the work, or a word in this chat.
export function Regulars({ row, store, visit }: { row: Row; store: Store; visit: Visit }) {
  const { rows, settings } = store.read(), at = groundOf(row), scope = scopeFor(at), hand = handOut(store, row);
  if (!scope || !settings?.companions?.length) return null;
  const people = matesAt(settings, at).filter(({ regular }) => regular), here = seatsOf(row).map(({ companion }) => companion);
  const change = () => { void store.editor.visit("roles", { ...scope, workspace: scope.workspace }); visit("settings"); };
  return <RailSection id="rail/regulars" title={ui("regulars.title")} count={people.length || undefined} summary={people.map(({ name }) => name).join(", ") || ui("regulars.none")}
    actions={people.length > 0 && <IconButton size="xs" icon="settings" label={ui("regulars.change")} onClick={change} />}>
    <RailRows>{people.length ? people.map(({ id, name, instructions, regular }) => {
      const last = lastWith(rows, id, at), busy = last && last.section !== "earlier" ? label(last.detail) : undefined;
      return <RailRow key={id} mark={<ParticipantMark who={seated({ row: id, companion: id, named: name, role: regular!.role ?? "" })} size={20} />} label={name}
        detail={[regular!.role, busy].filter(Boolean).join(" · ")} tone={busy ? toneOf(last!) : undefined} note={regular!.for} hint={[name, instructions].filter(Boolean).join("\n")}
        onOpen={last && last.id !== row.id ? () => visit(last.id) : undefined} actions={<>
          {hand && <IconButton size="xs" icon="share" label={ui("regulars.give", { name })} disabled={hand.busy} onClick={() => giveTo(store, row, id, hand.run)} />}
          {openTo(row) && !here.includes(id) && <IconButton size="xs" icon="chat" label={ui("regulars.invite", { name })} onClick={() => invite(store.actions, row, id)} />}
        </>} />;
    }) : <RailRow icon="plus" label={ui("regulars.choose")} onOpen={change} />}</RailRows>
  </RailSection>;
}
