// What waits for the person, as a card they can answer where it stands: over the box of its conversation, or in the inbox.
import { Fragment, useMemo, type ReactNode } from "react";
import type { Detail } from "../../../../../host/src/turns.ts";
import { MessageDiff, type PermissionData } from "@daoris/ui/conversation";
import { Facts, Stack, Text } from "@daoris/ui/foundation";
import { PermissionRequest, QuestionRequest, type QuestionAnswer } from "@daoris/ui/prompt";
import { givenTo, leaveOf } from "../core/calls.ts";
import { keep, kept, useKept } from "../core/kept.ts";
import { usePeople } from "../core/people.ts";
import { call, useStore, type Waiting } from "../core/store.ts";
import { useSay, type Say } from "../core/words.ts";

type Leave = Extract<Detail, { kind: "leave" }>;
/** What is longer is told by its beginning on the card, and whole below it. */
const brief = 240;
const nameOf = (name: string, say: Say) => say.waiting.given[name] ?? (name || say.waiting.all);

function Whole({ detail: { calls, certain, shown }, folder }: { detail: Leave; folder: string }) {
  const say = useSay();
  return <Stack gap={3}>
    {!certain && <Text tone="warning">{say.waiting.unsure}</Text>}
    {!certain && shown && <Text as="pre" size="sm" mono>{shown}</Text>}
    {calls.map(({ name, input }, at) => {
      const { changes, rest } = givenTo(name, input, folder);
      if (!certain && !changes.length) return <Text key={at} as="pre" size="sm" mono>{`${name}\n${typeof input === "string" ? input : JSON.stringify(input, null, 2)}`}</Text>;
      return <Fragment key={at}>{changes.map((change, n) => <MessageDiff key={`${n}/${change.path}`} diff={change} />)}{rest.filter(({ value }) => !certain || value.length > brief).map(({ name, value }) => <Text key={name} as="pre" size="sm" mono>{`${nameOf(name, say)}\n${value}`}</Text>)}</Fragment>;
    })}
  </Stack>;
}

/** An answer that was begun is kept as a draft is, until nothing waits for it. */
function useReply(seq: number) {
  const [replies] = useKept("replies"), reply = replies[seq];
  return { reply, write: (next: QuestionAnswer | undefined) => { const { [seq]: _, ...rest } = kept("replies"); keep("replies", next ? { ...rest, [seq]: next } : rest); } };
}

export function WaitingCard({ wait, more, about, overComposer, drafted }: { wait: Waiting; more?: number; about?: ReactNode; overComposer?: boolean; drafted?: boolean }) {
  const say = useSay(), people = usePeople(), room = useStore(state => state.rooms.find(({ seats }) => seats.some(({ id }) => id === wait.from))), seat = room?.seats.find(({ id }) => id === wait.from), folder = room?.folder ?? "", { reply, write } = useReply(wait.seq);
  const from = useMemo(() => seat ? people.seat(seat) : { id: String(wait.from), name: wait.name }, [seat, people, wait]), detail = wait.detail as Detail | undefined;
  const answer = (given: { choice?: string; text?: string }) => call("person.answer", { question: wait.seq, ...given });
  if (detail?.kind !== "leave") return <QuestionRequest overComposer={overComposer} questions={[{ id: String(wait.seq), from, title: wait.text, state: "waiting", options: wait.options?.map(({ id, label }) => ({ id, label })) ?? [], open: !wait.options?.length || detail?.open }]}
    answers={reply ? { [wait.seq]: reply } : {}} onAnswersChange={given => write(given[wait.seq])} onSubmit={async given => { const { options: [choice], text } = given[wait.seq]!; await answer(choice === undefined ? { text } : { choice }); }} />;
  const [only] = detail.calls, one = only && detail.calls.length === 1 ? givenTo(only.name, only.input, folder) : undefined, refuses = new Set(detail.refusals), leave = leaveOf(detail, folder);
  const permission: PermissionData = {
    id: String(wait.seq), from, title: one?.kind === "tool" ? say.leave.may.tool : leave ? say.leave.may[leave.kind] : wait.text.split("\n")[0]!, reason: detail.reason, state: "waiting", call: one ? { kind: one.kind, target: one.target } : detail.command ? { kind: "command", target: detail.command } : undefined,
    choices: wait.options?.map(({ id, label }) => ({ id, label: say.leave.answers[label] ?? label, effect: refuses.has(id) ? "refuse" : "allow" })),
  };
  // All that is asked for stands on the card, but for what a file would hold and what is long. That is opened on it.
  const opens = !detail.certain || !!one?.changes.length || one?.rest.some(({ value }) => value.length > brief);
  return <PermissionRequest permission={permission} waiting={more} about={about} overComposer={overComposer} drafted={drafted} note={reply?.text ?? ""} onNoteChange={text => write(text ? { options: [], text } : undefined)} details={opens && detail.calls.length > 0 && <Whole detail={detail} folder={folder} />} onAnswer={({ choice, note }) => answer({ choice, text: note })}>
    {one && one.rest.length > 0 && <Facts items={one.rest.map(({ name, value }) => ({ term: nameOf(name, say), key: name, value: <Text as="pre" size="sm" mono>{value.length > brief ? `${value.slice(0, brief)}…` : value}</Text> }))} />}
    {one?.cut !== undefined && <Text as="p" size="sm" tone="warning">{say.waiting.cut(one.cut)}</Text>}
    {wait.notes.map(({ name, text }) => <Text key={name} as="p" size="sm"><b>{say.waiting.said(name)}</b> {text}</Text>)}
  </PermissionRequest>;
}
