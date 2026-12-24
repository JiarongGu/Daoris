import { useEffect, useState } from "react";
import type { ConversationMenuEntry } from "@daoris/ui/conversation";
import { Field, TextArea, TextField } from "@daoris/ui/forms";
import { Button, InlineMessage, Row, Spinner, Stack, Text } from "@daoris/ui/foundation";
import { Dialog } from "@daoris/ui/navigation";
import type { Visit } from "../core/navigation.ts";
import { add, ask, draftOf, drop, formOf, goAlong, keep, practicesOf, spoken, take, writerFor, type Met } from "../core/along.ts";
import { contextOf } from "../core/context.ts";
import { toldOf } from "../core/pressing.ts";
import { useQuery } from "../core/query.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";

/// What the menu of a conversation offers about whoever is in it: one press goes on with a companion alone, and an agent that is nobody yet can be kept.
export const alongEntries = (store: Store, visit: Visit, met: readonly Met[], begin: (session: string) => void): ConversationMenuEntry[] => met.map((one, i) => one.companion
  ? { id: "along/" + one.session, label: ui("along.chat", { who: one.name }), icon: "chat", apart: !i, onSelect: () => goAlong(store, visit, one) }
  : { id: "keep/" + one.session, label: met.length > 1 ? ui("along.keepOne", { role: one.role }) : ui("along.keep"), icon: "personAdd", apart: !i, onSelect: () => begin(one.session) });

type Part = { store: Store; one: Met };

/// A first draft of the habits, asked for with one press and read before anything is kept.
function Draft({ store, one }: Part) {
  const { rows } = store.read(), { stage, row, refused, said } = draftOf(store, one), helper = writerFor(store, one), typed = store.actions.draft(formOf(one)).text.trim();
  // What the person asked for goes straight into the empty field. Words of their own are only replaced by their own press.
  useEffect(() => { if (said && !typed) take(store, one); }, [said, typed]);
  if (!spoken(rows, one).length) return null;
  if (stage === "wish") return <Stack gap={2}>
    <Row wrap>
      <Button size="sm" icon="sparkle" data-command="draft" disabledReason={helper ? undefined : ui("along.unready")} onClick={() => void ask(store, one)}>{ui("along.draft")}</Button>
      {helper && <Text size="sm" tone="subtle">{ui("along.draft.how", { agent: helper.agent ?? helper.role })}</Text>}
    </Row>
    {refused && <InlineMessage tone="danger">{toldOf(refused.reply!.refusal!)}</InlineMessage>}
  </Stack>;
  return <Row wrap justify="between">
    {stage === "drafting" ? <InlineMessage icon={<Spinner size={14} />}>{ui("along.drafting")}</InlineMessage>
      : <InlineMessage tone={said ? "success" : "warning"}>{ui(said ? "along.drafted" : stage === "waits" ? "assist.role.waits" : "assist.role.ended")}</InlineMessage>}
    <Row wrap>
      {said ? <Button size="sm" onClick={() => take(store, one)}>{ui("along.useDraft")}</Button>
        : stage !== "drafting" && <Button size="sm" onClick={() => void ask(store, one)}>{ui("assist.role.retry")}</Button>}
      {row && !said && <Button size="sm" variant="ghost" onClick={() => void store.open({ place: row.id })}>{ui("assist.role.open")}</Button>}
      <Button size="sm" variant="ghost" onClick={() => drop(store, one)}>{ui("assist.role.drop")}</Button>
    </Row>
  </Row>;
}

/// Who they will be: a name, habits in the person's own words, and what this time together has to offer for them.
export function KeepForm({ store, one, refusal }: Part & { refusal?: string }) {
  const { actions } = store, { rows } = store.read(), draft = actions.draft(formOf(one)), write = (change: object) => actions.edit(formOf(one), change);
  const reply = useQuery(() => contextOf(store, one.session.slice(8)), [store, one.session]), learned = practicesOf(rows, one, reply?.learned).filter(({ text }) => !draft.text.includes(text));
  return <Stack gap={4}>
    <Field label={ui("companions.name")}><TextField data-autofocus="" placeholder={ui("along.name.example")} value={draft.title ?? ""} onValueChange={title => write({ title })} /></Field>
    <Field label={ui("companions.like")}><TextArea minRows={4} maxRows={12} placeholder={ui("companions.like.example")} value={draft.text} onValueChange={text => write({ text })} /></Field>
    <Draft store={store} one={one} />
    {learned.length > 0 && <Stack gap={2} role="group" aria-label={ui("along.learned")}>
      <Text size="sm" tone="subtle">{ui("along.learned")}</Text>
      {learned.map(({ id, text }) => <Row key={id} justify="between"><Text size="sm">{text}</Text><Button size="xs" icon="plus" aria-label={ui("along.add") + " " + text} onClick={() => add(store, one, text)}>{ui("along.add")}</Button></Row>)}
    </Stack>}
    {refusal && <InlineMessage tone="danger">{refusal}</InlineMessage>}
  </Stack>;
}

/// Makes an agent the person worked with a companion of theirs. What is written stays where the window is closed, and nothing is kept until they say so. Once it
/// is, the same window tells so and leads on.
export function Keeping({ store, visit, one, close }: Part & { visit: Visit; close: () => void }) {
  const [saving, save] = useState(false), [refusal, tell] = useState<string>(), nameless = !store.actions.draft(formOf(one)).title?.trim(), { status } = store.read();
  const blocked = !status?.ready ? ui("views.unavailable") : nameless ? ui("companions.nameless") : undefined;
  const send = async (go: boolean) => {
    if (blocked || saving) return;
    save(true);
    tell(undefined);
    const { companion, refusal } = await keep(store, one);
    save(false);
    if (refusal) return tell(refusal);
    if (!go) return;
    close();
    goAlong(store, visit, { ...one, companion });
  };
  const leave = () => { close(); goAlong(store, visit, one); };
  return one.companion && !saving ? <Dialog open width="sm" title={ui("along.kept", { who: one.name })} description={ui("along.kept.how")} onOpenChange={close} onSubmit={leave}
    footer={<><Button onClick={close}>{ui("along.stay")}</Button><Button type="submit" variant="solid">{ui("along.chat", { who: one.name })}</Button></>} />
    : <Dialog open title={ui("along.keep")} description={ui("along.keep.how")} busy={saving} onOpenChange={close} onSubmit={() => void send(true)}
      footer={<>
        <Button variant="ghost" disabled={saving} onClick={close}>{ui("press.cancel")}</Button>
        <Button disabledReason={blocked} disabled={saving} data-command="keep" onClick={() => void send(false)}>{ui("along.only")}</Button>
        <Button type="submit" variant="solid" busy={saving} disabledReason={blocked} data-command="along">{ui("along.go")}</Button>
      </>}><KeepForm store={store} one={one} refusal={refusal} /></Dialog>;
}
