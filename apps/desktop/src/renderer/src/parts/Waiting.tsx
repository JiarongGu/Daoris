// What waits for the person, as a card they can answer where it stands: over the box of its conversation, or in the inbox.
import { useMemo, type ReactNode } from "react";
import type { Detail } from "../../../../../host/src/turns.ts";
import { MessageDiff, type PermissionData } from "@daoris/ui/conversation";
import { Stack, Text } from "@daoris/ui/foundation";
import { PermissionRequest, QuestionRequest } from "@daoris/ui/prompt";
import { aboutCall, changesOf, leaveOf } from "../core/calls.ts";
import { usePeople } from "../core/people.ts";
import { call, useStore, type Waiting } from "../core/store.ts";
import { useSay } from "../core/words.ts";

type Leave = Extract<Detail, { kind: "leave" }>;
const words = (input: unknown) => typeof input === "string" ? input : JSON.stringify(input, null, 2);

function Whole({ detail: { calls, certain, shown }, folder }: { detail: Leave; folder: string }) {
  const say = useSay();
  return <Stack gap={3}>
    {!certain && <Text tone="warning">{say.waiting.unsure}</Text>}
    {!certain && shown && <Text as="pre" size="sm" mono>{shown}</Text>}
    {calls.map(({ name, input }, at) => {
      const changes = changesOf(name, input, folder);
      return changes.length ? changes.map(change => <MessageDiff key={`${at}/${change.path}`} diff={change} />) : <Text key={at} as="pre" size="sm" mono>{`${name}\n${words(input)}`}</Text>;
    })}
  </Stack>;
}

export function WaitingCard({ wait, more, about, overComposer, drafted }: { wait: Waiting; more?: number; about?: ReactNode; overComposer?: boolean; drafted?: boolean }) {
  const say = useSay(), people = usePeople(), room = useStore(state => state.rooms.find(({ seats }) => seats.some(({ id }) => id === wait.from))), seat = room?.seats.find(({ id }) => id === wait.from), folder = room?.folder ?? "";
  const from = useMemo(() => seat ? people.seat(seat) : { id: String(wait.from), name: wait.name }, [seat, people, wait]), detail = wait.detail as Detail | undefined;
  const answer = (given: { choice?: string; text?: string }) => call("person.answer", { question: wait.seq, ...given });
  if (detail?.kind !== "leave") return <QuestionRequest overComposer={overComposer} questions={[{ id: String(wait.seq), from, title: wait.text, state: "waiting", options: wait.options?.map(({ id, label }) => ({ id, label })) ?? [], open: !wait.options?.length || detail?.open }]}
    onSubmit={async given => { const { options: [choice], text } = given[wait.seq]!; await answer(choice === undefined ? { text } : { choice }); }} />;
  const [only] = detail.calls, told = only && detail.calls.length === 1 ? aboutCall(only.name, only.input, folder) : undefined, refuses = new Set(detail.refusals), leave = leaveOf(detail, folder);
  const permission: PermissionData = {
    id: String(wait.seq), from, title: leave ? say.leave.may[leave.kind] : wait.text.split("\n")[0]!, reason: detail.reason, state: "waiting", call: told ?? (detail.command ? { kind: "command", target: detail.command } : undefined),
    choices: wait.options?.map(({ id, label }) => ({ id, label: say.leave.answers[label] ?? label, effect: refuses.has(id) ? "refuse" : "allow" })),
  };
  // A command is told whole on the card already. What a file would hold is not.
  const more_ = !detail.certain || told?.kind !== "command";
  return <PermissionRequest permission={permission} waiting={more} about={about} overComposer={overComposer} drafted={drafted} details={more_ && detail.calls.length > 0 && <Whole detail={detail} folder={folder} />} onAnswer={({ choice, note }) => answer({ choice, text: note })}>
    {wait.notes.map(({ name, text }) => <Text key={name} as="p" size="sm"><b>{say.waiting.said(name)}</b> {text}</Text>)}
  </PermissionRequest>;
}
