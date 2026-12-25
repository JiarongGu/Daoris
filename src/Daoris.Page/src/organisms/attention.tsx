import { useRef, type ReactNode } from "react";
import { Maker } from "./setting/casting.tsx";
import { Prose } from "@daoris/ui/conversation";
import { Button, Callout, Clamp, Row as Line, Stack, Text, TextButton } from "@daoris/ui/foundation";
import { Menu } from "@daoris/ui/navigation";
import { ComposerNotice, OptionPicker, PermissionRequest, PromptComposer, RequestCard, RequestChoices, RequestList, useChoiceKeys, type RequestItem } from "@daoris/ui/prompt";
import type { Permission, Row } from "../gen/views.ts";
import { answerWords, asked } from "../core/asked.ts";
import { aboutOf, askedAt, cardWords, rowWords, takingOn } from "../core/calling.ts";
import { composing } from "../core/keys.ts";
import { projectName, standing, untilOf, type Visit } from "../core/navigation.ts";
import { overtakenOf } from "../core/outputs.ts";
import { askRow, canRetry, controls, definite, written, type Operation } from "../core/press.ts";
import { useRolesAt } from "../core/roles.ts";
import { answer, held } from "../core/pressing.ts";
import type { Rows, Store } from "../core/store.ts";
import { changes, formOf, plain, taskControls, taskLabel } from "../core/tasks.ts";
import { bearerOf, nameOf, reach, waiting } from "../core/team.ts";
import { instant, label, say, toldOf, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { CardDetail, Notices, useDraft } from "../molecules/answering.tsx";
import { permissionOf } from "../molecules/card.ts";
import { agent, companionIn } from "../molecules/people.ts";

type Props = { row: Row; store: Store; visit: Visit };

/// How far an answer that was given from here has come, for a line that is not open.
const progress = (operation?: Operation) => operation && !definite(operation.reply) ? ui(operation.reply ? "notConfirmed" : "editor.sending") : undefined;

/// The box an answer is written in where the question stands. It holds the draft of the row's own page, so the same words are there when that is opened.
function Words({ row, store, verb, name, hint = name, notices, current, start, send }: {
  row: Row; store: Store; verb: string; name: string; hint?: string; notices: ReactNode; current?: Row; start?: ReactNode; send: () => void;
}) {
  const { draft, onDraftChange, attachments, quotes, attach, quote, onFiles, onLongText } = useDraft(store, row.id, undefined, current);
  return <PromptComposer variant="inline" label={name} placeholder={hint} draft={draft} onDraftChange={onDraftChange} attachments={attachments} quotes={quotes} attach={attach} quote={quote}
    onFiles={onFiles} onLongText={onLongText} notice={notices} start={start} blocked={held(store.actions, row.id, verb)} escapeStops={false} activity={store.read().status?.ready ? "idle" : "offline"} onSubmit={send} />;
}

/// One live card. Its choices are the host's. While one of them is on its way, or nobody knows whether it arrived, only that same answer can go again.
function Permit({ card, store, visit, more }: { card: Permission; store: Store; visit?: Visit; more: number }) {
  const { actions } = store, { rows, settings } = store.read(), row = askRow(card), session = rows.get("session/" + card.session), { roles } = useRolesAt(store, askedAt(card, rows));
  const given = actions.operation(row, "answer"), refusal = given?.reply?.refusal, open = !given || !!refusal && definite(given.reply);
  const { answer: key, scope } = (given?.request.payload ?? {}) as { answer?: string; scope?: string };
  return <>
    <PermissionRequest permission={permissionOf(card, session, takingOn(card, rows, settings, roles))} waiting={more} overComposer={false} details={<CardDetail card={card} />}
      about={session && <>{aboutOf(rows, session)} {visit && <TextButton onClick={() => visit(session.id, "answer")}>{ui("attention.conversation")}</TextButton>}</>}
      answering={open ? undefined : String(card.choices.findIndex(choice => choice.key === key && choice.args?.scope === scope))}
      note={actions.draft(row).text} onNoteChange={text => actions.edit(row, { text })}
      // What became of it is told below, where it still stands after the person has been elsewhere.
      onAnswer={({ choice, note }) => answer(store, card, Number(choice), note).catch(() => {})} />
    {refusal && <ComposerNotice tone="warning" onDismiss={() => definite(given!.reply) ? actions.dismiss(given!.request.operationId) : actions.discard(given!.request.operationId)}
      acts={canRetry(given!) && <Button size="sm" variant="ghost" onClick={() => void actions.retry(given!.request.operationId)}>{ui("retry")}</Button>}>{toldOf(refusal)}</ComposerNotice>}
  </>;
}

/// An agent that stands still until the person says something. What it offered to pick from is one press. Words are its conversation's own draft, so they are
/// there too when it is opened instead.
/// Once the answer is with the agent nothing asks for it again. The next question comes with a new version of the row.
function Question({ row, store, visit }: Props) {
  const { actions } = store, { rows, status, settings } = store.read(), keys = useChoiceKeys(row.id + row.question);
  const sent = actions.operation(row.id, "send"), arrived = !!sent && !sent.request.rejoin && definite(sent.reply) && !sent.reply!.refusal;
  const notices = <Notices actions={actions} settings={settings} rows={[row.id]} visit={visit} />, { title, about } = rowWords(row, rows, settings), { words, choices } = asked(row.question ?? "");
  const open = !arrived && controls(row, status?.asks).composer.includes("send"), shut = !!held(actions, row.id, "send") || !status?.ready;
  const reply = (options: readonly string[], delegated?: boolean) => void actions.run(row.id, row.version, "send", { text: answerWords(choices, { options, delegated }) });
  return <RequestCard from={companionIn(row, settings) ?? agent(row.who)} lead={about} about={<TextButton onClick={() => visit(row.id, "answer")}>{ui("attention.conversation")}</TextButton>} title={title} onKeyDown={keys}>
    {row.question ? <Prose text={words} /> : row.latest && <Clamp lines={6}><Prose text={row.latest} /></Clamp>}
    {open && choices.length > 0 && <RequestChoices label={title} choices={choices} disabled={shut} onPick={id => reply([id])} />}
    {arrived ? <>{notices}<Text size="sm" tone="subtle" role="status">{ui("attention.arrived")}</Text></>
      : !open ? notices
      : <Words row={row} store={store} verb="send" name={ui("attention.answer")} notices={notices} send={() => void actions.run(row.id, row.version, "send")}
          start={row.question && !written(actions.draft(row.id)) && <Button size="sm" variant="ghost" data-command="decide" disabled={shut} hint={ui("attention.decideWords")}
            onClick={() => reply([], true)}>{ui("attention.decide")}</Button>} />}
  </RequestCard>;
}

/// What one act does, how far it reaches and whom, before it happens. It is confirmed for the task as the person saw it.
function Confirm({ row, store, verb, cancel }: { row: Row; store: Store; verb: string; cancel: (from: HTMLElement) => void }) {
  const { actions } = store, { rows } = store.read(), form = formOf(row.id), draft = actions.draft(form), task = row.task!;
  const steer = task.steering.find(({ action }) => action === verb);
  const back = <Button size="sm" variant="ghost" onClick={event => cancel(event.currentTarget)}>{ui("press.cancel")}</Button>;
  if (draft.tree !== undefined && draft.tree !== task.revision) return <Callout tone="warning" live actions={<>
    <Button size="sm" onClick={() => store.tasks.begin(row, verb)}>{ui("attention.again")}</Button>{back}
  </>}>{ui("tasks.changed")}</Callout>;
  const reached = steer && verb !== "resume" ? reach(rows, row, verb, draft.subtree) : undefined;
  return <Callout icon={false} title={taskLabel(verb)} actions={<>
    <Button size="sm" variant="solid" tone={["stop", "abandon"].includes(verb) ? "danger" : undefined} autoFocus busy={actions.busy(row.id, verb)} data-command="confirm"
      onClick={() => void store.tasks.submit(row, verb)}>{ui("tasks.confirm")}</Button>
    {back}
    {steer && row.children.length > 0 && <OptionPicker label={ui("tasks.scope")} icon="tree" value={draft.subtree ? "tree" : "single"} onChange={scope => actions.edit(form, { subtree: scope === "tree" })}
      options={[...steer.single ? [{ id: "single", name: ui("tasks.single") }] : [], { id: "tree", name: ui("tasks.tree", { number: String(steer.count) }) }]} />}
  </>}>
    {say({ key: "tasks.effect." + verb })}
    {verb === "land" && <> {[task.repository, task.branch, task.pin?.commit].filter(Boolean).join(" · ")}</>}
    {reached && <> {reached.length ? ui("team.reaches", { who: reached.map(nameOf).join(" · ") }) : ui("team.reachesNobody")}</>}
  </Callout>;
}

/// Who a decision is seen to come from: whoever its state names, or whoever has the task or had it last.
const bearer = (row: Row, rows: Rows) => agent(row.detail?.args?.who || bearerOf(rows, row)?.who);

/// A task that goes on only once the person has decided: why, what it rests on, and every answer to it. What it can do next stands first, and words about
/// what should change go straight to it. A task of which only the line is here is decided on its own page.
function Decision({ row, store, visit }: Props) {
  const { actions } = store, { rows, settings } = store.read(), { task } = row;
  const { next, brakes, more } = task ? taskControls(row) : { next: [], brakes: [], more: [] }, rest = [...brakes, ...more].filter(verb => plain.has(verb));
  const chosen = actions.draft(formOf(row.id)).kind, asked = chosen && [...next, ...rest].includes(chosen) && plain.has(chosen) ? chosen : undefined;
  const begin = (verb: string) => { if (!store.tasks.begin(row, verb)) void store.tasks.run(row.id, row.version, verb, {}); };
  // The act is let go of and the keyboard stays on the decision.
  const cancel = (from: HTMLElement) => { from.closest<HTMLElement>("[data-request]")?.focus(); store.tasks.drop(row.id); };
  const { findings, text } = task?.result ?? {}, place = [task?.repository && projectName(task.repository), task?.branch].filter(Boolean).join(" · ");
  const notices = <Notices actions={actions} settings={settings} rows={[row.id]} told={["requirements", "record"]} visit={visit} />;
  const { title, about } = rowWords(row, rows);
  return <RequestCard from={bearer(row, rows)} title={title} lead={[about, place, untilOf(row, instant)].filter(Boolean).join(" · ")}
    about={<TextButton onClick={() => visit(row.id)}>{ui("attention.task")}</TextButton>}
    onKeyDown={event => { if (asked && event.key === "Escape" && !composing(event)) { event.preventDefault(); cancel(event.target as HTMLElement); } }}>
    {findings && <Evidence title={ui("views.review.findings")}><Prose text={findings} /></Evidence>}
    {text && <Evidence title={[ui("attention.result"), overtakenOf(row)].filter(Boolean).join(" · ")}><Prose text={text} /></Evidence>}
    {asked ? <Confirm row={row} store={store} verb={asked} cancel={cancel} /> : next.length + rest.length > 0 && <Line wrap>
      {next.map((verb, i) => <Button key={verb} size="sm" data-command={verb} variant={i ? "outline" : "solid"} busy={actions.busy(row.id, verb)} onClick={() => begin(verb)}>{taskLabel(verb)}</Button>)}
      {rest.length > 0 && <Menu label={ui("request.more")} entries={rest.map(verb => ({ id: verb, label: taskLabel(verb), danger: ["stop", "abandon"].includes(verb), onSelect: () => begin(verb) }))}
        trigger={<Button size="sm" variant="ghost" trailing="chevronDown">{ui("request.more")}</Button>} />}
    </Line>}
    {task && changes(row) ? <Words row={row} store={store} verb="redirect" name={taskLabel("redirect")} hint={ui("attention.change")} notices={notices} current={row} send={() => void store.tasks.change(row)} /> : notices}
  </RequestCard>;
}

const Evidence = ({ title, children }: { title: string; children: ReactNode }) => <Stack gap={1}><Text size="sm" weight="medium" tone="subtle">{title}</Text><Clamp lines={6}>{children}</Clamp></Stack>;

const askItem = (card: Permission, { actions, read }: Store, rows: Rows): RequestItem => {
  const row = askRow(card), { from } = permissionOf(card, rows.get("session/" + card.session));
  return { id: row, from, ...cardWords(card, rows, read().settings), since: card.askedAt, deadline: card.deadline, status: progress(actions.operation(row, "answer")) };
};
const rowItem = (row: Row, { actions, read }: Store, rows: Rows): RequestItem => {
  const { settings } = read(), task = row.kind === "task", status = progress(actions.operation(row.id, task ? "redirect" : "send")) ?? (actions.unsent(row.id) === undefined ? undefined : ui("editor.draft"));
  // One with choices opens on them, and any other on the words to write.
  return { id: row.id, from: task ? bearer(row, rows) : companionIn(row, settings) ?? agent(row.who), ...rowWords(row, rows, settings), since: row.at, status, writes: !task && !asked(row.question ?? "").choices.length };
};

type Waits = { store: Store; title: string; asks: readonly Permission[]; waits?: readonly Row[]; visit?: Visit; edge?: boolean };

function Waiting({ store, title, asks, waits = [], visit, edge }: Waits) {
  const { rows } = store.read(), area = useRef<HTMLElement>(null), cards = new Map(asks.map(card => [askRow(card), card])), number = asks.length + waits.length;
  // The place stays while nothing waits, so the keyboard is not lost with the last thing that did.
  return <Box as="section" region="attention" edge={edge && number ? "section" : undefined} hidden={!number} reference={area} tabIndex={-1} label={number ? title : undefined}>
    <RequestList title={title} onEmpty={() => document.querySelector<HTMLElement>("[data-main]")?.focus()}
      items={[...asks.map(card => askItem(card, store, rows)), ...waits.map(row => rowItem(row, store, rows))]}>{({ id }) => {
        const card = cards.get(id), row = rows.get(id);
        return card ? <Permit key={card.version} card={card} store={store} visit={visit} more={number - 1} /> : !row || !visit ? null
          : row.kind === "task" ? <Decision row={row} store={store} visit={visit} /> : <Question row={row} store={store} visit={visit} />;
      }}</RequestList>
  </Box>;
}

/// What waits for the person and nobody else, settled where it stands: live permissions first, because they run out, then what has waited longest. One is
/// open and the rest take a line each. Home shows all of it. A task's page shows what its parts wait for (`within`): its own decision stands in its heading,
/// and its own box goes through the permissions and the question that belong to it (`own`).
export const Attention = part(function Attention({ store, visit, within, own }: { store: Store; visit: Visit; within?: ReadonlySet<string>; own?: string }) {
  const { asks, waits } = waiting(store.read(), within, own);
  return <Waiting store={store} title={ui("needsYou")} asks={own ? [] : asks} waits={waits} visit={visit} edge={!within} />;
});

/// The live cards, in a place that is not about them: over Settings, and in a column that covers its conversation.
export const Requests = part(function Requests({ store }: { store: Store }) {
  return <Waiting store={store} title={ui("asks")} asks={store.read().status?.asks ?? []} />;
});

/// Without an account no agent can start, and nothing else on the page says why. It leads straight to signing in.
export function SignIn({ store, visit }: { store: Store; visit: Visit }) {
  const { rows } = store.read(), notice = rows.get("notice/signIn");
  if (!notice) return null;
  const providers = rows.get("accounts")?.providers ?? [], manage = () => visit("settings", "accounts");
  const quick = providers.filter(group => !group.problem).slice(0, 3);
  if (quick.length && !providers.some(group => group.accounts.length)) return <Line wrap gap={2} role="group" aria-label={ui("home.connect")}>
    <Text size="sm" tone="subtle">{ui("home.connect")}</Text>
    {quick.map(({ provider }) => <Button variant="outline" size="sm" key={provider} onClick={() => visit("settings", "connect/" + provider)}>
      <Line as="span" gap={2}><Maker name={provider} />{provider}</Line>
    </Button>)}
    <Button size="sm" variant="ghost" onClick={manage}>{ui("accounts.manage")}</Button>
  </Line>;
  return <Line wrap gap={2}><Text size="sm" tone="subtle">{say(notice.words)}</Text>
    <Button size="sm" variant="outline" onClick={manage}>{ui("accounts.manage")}</Button></Line>;
}
