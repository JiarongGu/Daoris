import { useEffect, useMemo } from "react";
import { Field, MultiSelect, Select, TextArea, TextField } from "@daoris/ui/forms";
import { Button, Callout, InlineMessage, Row, Spinner, Stack, Surface, Text } from "@daoris/ui/foundation";
import { SettingsPart, SettingsValue } from "@daoris/ui/preferences";
import type { RoleCast, SettingsView } from "../gen/views.ts";
import {
  adopted, again, ask, desk, finish, hears, helperOf, helpers, nameProblem, newer, openRole, proposalOf, rename, revise, standing, takeUp, withTeam, type Proposal, type RoleBlock,
} from "../core/role-assist.ts";
import { heldBy } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { cast, label, say, ui } from "../core/translate.ts";
import { OperationFeedback } from "../molecules/press.tsx";
import { MayAssign, MayWords } from "./setting/assigning.tsx";
import { Casting, castProblem, Maker, useCasting } from "./setting/casting.tsx";
import { Editor, Unsaved } from "./setting/parts.tsx";

type Part = { store: Store; view: SettingsView };

/// Runtime judges a cast again whenever the value it is asked about is another object. Typing in another field changes nothing about it.
const useSteady = (value?: RoleCast) => useMemo(() => value, [JSON.stringify(value)]);

/// The wish, and who drafts from it.
function Wish({ store, view }: Part) {
  const { actions } = store, { rows, status } = store.read(), draft = actions.draft(desk), done = adopted(store), begun = actions.operation("settings", "start");
  const all = helpers(rows, view), helper = helperOf(all, draft.role), busy = actions.busy("settings", "start");
  const blocked = !status?.ready ? ui("views.unavailable") : !helper?.ready ? ui("assist.role.unready") : !draft.text.trim() ? ui("assist.role.wishless") : undefined;
  const send = () => { if (!blocked && !busy) void ask(store, view); };
  return <Stack gap={3}>
    {done && !done.ends && <InlineMessage tone={done.ready ? "success" : "warning"}>{done.ready || !done.words ? ui("assist.role.added", { role: done.role }) : say(done.words)}</InlineMessage>}
    <TextArea aria-label={ui("assist.role.wish")} placeholder={ui("assist.role.example")} minRows={2} maxRows={8} value={draft.text} readOnly={busy}
      onValueChange={text => actions.edit(desk, { text })} onKeyDown={event => {
        if (event.key !== "Enter" || !(event.ctrlKey || event.metaKey) || event.nativeEvent.isComposing) return;
        event.preventDefault();
        send();
      }} />
    <Row wrap justify="between">
      {helper ? <Row><Text size="sm" tone="subtle">{ui("assist.role.by")}</Text>
        <Select look="quiet" aria-label={ui("assist.role.by")} value={helper.role} onValueChange={role => { if (role) actions.edit(desk, { role }); }}
          options={all.map(({ role, agent, provider, ready }) => ({ value: role, label: role, description: agent, icon: provider && <Maker name={provider} />,
            disabled: !ready && ui("branch.unready", { agent: agent ?? role }) }))} />
        {helper.agent && <Text size="sm" tone="subtle">{helper.agent}</Text>}</Row>
        : <Button size="sm" variant="ghost" onClick={() => void store.editor.visit("accounts")}>{ui("settings.openAccounts")}</Button>}
      <Button variant="solid" icon="sparkle" busy={busy} disabledReason={blocked} onClick={send}>{ui("assist.role.go")}</Button>
    </Row>
    {begun?.reply?.refusal && <OperationFeedback actions={actions} operation={begun} />}
  </Stack>;
}

/// A drafted role as it would be saved, to read before anything is.
function Preview({ store, view, proposal, act }: Part & { proposal: Proposal; act: boolean }) {
  const { name, block, why, dropped } = proposal, value = useSteady(block.cast)!, verdicts = useCasting(store, value), held = heldBy({ store, view });
  const begin = () => takeUp(store, view, proposal);
  return <Surface pad={4}><Stack gap={3}>
    <Stack gap={1}><Text weight="strong" size="lg">{name}</Text>{block.description && <Text tone="subtle">{block.description}</Text>}</Stack>
    <SettingsValue lines={12}>{block.instructions}</SettingsValue>
    <Casting value={value} store={store} verdicts={verdicts} />
    {block.delegates && <Stack gap={1}><Text size="sm">{ui("settings.delegates")} · {block.delegates.map(({ role }) => role).join(" · ")}</Text>
      <MayWords view={view} split={block.doors?.split} delegates={block.delegates} /></Stack>}
    {why && <Text size="sm" tone="subtle">{ui("assist.role.why")} · {why}</Text>}
    {dropped.length > 0 && <InlineMessage tone="warning">{ui("assist.role.dropped", { names: dropped.join(" · ") })}</InlineMessage>}
    {act && <Row wrap justify="end">
      <Button disabledReason={held} onClick={begin}>{ui("assist.role.edit")}</Button>
      <Button variant="solid" disabledReason={held ?? nameProblem(view, name) ?? castProblem(value, verdicts)} onClick={() => { begin(); void store.editor.save(); }}>{ui("assist.role.adopt")}</Button>
    </Row>}
  </Stack></Surface>;
}

/// The same role in the one editor Settings has. Its save, its conflicts and what happens when the person leaves are those of every other setting.
function Form({ store, view, name, text }: Part & { name: string; text: string }) {
  const { editor } = store, block = useMemo(() => JSON.parse(text) as RoleBlock, [text]), value = useSteady(block.cast)!, verdicts = useCasting(store, value);
  const saving = !!editor.pending("roles." + name), put = (next: RoleBlock) => editor.edit({ text: JSON.stringify(next) });
  const roles = view.casts.flatMap(({ role }) => role && role !== name ? [{ value: role, label: role }] : []);
  return <Editor store={store} view={view} blocked={nameProblem(view, name) ?? (block.instructions.trim() ? castProblem(value, verdicts) : ui("assist.role.speechless"))}>
    <Field label={ui("settings.name")} disabled={saving}><TextField value={name} onValueChange={next => rename(store, view, next)} onCommit={next => rename(store, view, next.trim())} /></Field>
    <Field label={ui("settings.description")} disabled={saving}><TextArea minRows={2} value={block.description} onValueChange={description => put({ ...block, description })} /></Field>
    <Field label={ui("settings.instructions")} disabled={saving}><TextArea minRows={6} maxRows={20} value={block.instructions} onValueChange={instructions => put({ ...block, instructions })} /></Field>
    <Casting value={value} store={store} verdicts={verdicts} edit={saving ? undefined : next => put({ ...block, cast: next })} />
    {roles.length > 0 && <Field label={ui("settings.delegates")} disabled={saving} >
      <MultiSelect options={roles} value={block.delegates?.map(({ role }) => role) ?? []} onValueChange={team => put(withTeam(view, block, team))} /></Field>}
    {(block.delegates || block.doors) && <MayAssign view={view} split={block.doors?.split} delegates={block.delegates ?? []} locked={saving ? ui("settings.saving") : undefined}
      put={split => put({ ...block, doors: { split } })} />}
  </Editor>;
}

/// The conversation that drafts: how far it is, what came of it and what the person says next.
function Drafting({ store, view }: Part) {
  const { actions, editor } = store, { rows } = store.read(), now = standing(store), { stage, row, answer, assist } = now, draft = actions.draft(desk);
  const resolved = row?.evidence.resolved, ran = row?.evidence.ran, last = answer ?? assist?.asked?.text, version = rows.get("accounts")?.version;
  const proposal = useMemo(() => proposalOf(rows, view, last, resolved, assist), [view, last, resolved, version, assist]);
  const open = openRole(store, view), fresh = newer(now), words = !proposal || stage === "words", sending = row && actions.operation(row.id, "send");
  const send = () => void revise(store, view, proposal), drop = () => finish(store);
  const acts = <>
    {stage === "ended" && <Button size="sm" onClick={() => void again(store, view)}>{ui("assist.role.retry")}</Button>}
    {row && <Button size="sm" variant="ghost" onClick={() => void store.open({ place: row.id })}>{ui("assist.role.open")}</Button>}
    <Button size="sm" variant="ghost" onClick={drop}>{ui("assist.role.drop")}</Button>
  </>;
  const why = [label(row?.evidence.reason), row?.evidence.close?.failed ?? row?.evidence.why].filter(Boolean).join(" ");
  return <Stack gap={4}>
    {assist && <Text size="sm" tone="subtle">{assist.wish}</Text>}
    {stage === "drafting" ? <Row wrap justify="between">
      <InlineMessage icon={<Spinner size={14} />}>{[ui("assist.role.drafting"), cast(resolved), row?.detail && say(row.detail)].filter(Boolean).join(" · ")}</InlineMessage><Row wrap>{acts}</Row></Row>
      : stage === "waits" || stage === "ended" ? <Callout live tone="warning" title={ui(stage === "waits" ? "assist.role.waits" : "assist.role.ended")} actions={acts}>
        {[row?.detail && say(row.detail), why].filter(Boolean).join(" · ")}</Callout>
      : <Row wrap justify="between"><Stack gap={1}>
        {stage === "draft" && !open && <InlineMessage tone="success">{ui("assist.role.ready")}</InlineMessage>}
        <Text size="sm" tone="subtle">{ran?.model ? ui("assist.role.ran", { agent: cast(ran) }) : ui("assist.role.unreported", { agent: cast(resolved) })}</Text>
      </Stack><Row wrap>{acts}</Row></Row>}
    {stage === "words" && <Stack gap={1}><Text size="sm" tone="subtle">{ui("assist.role.said")}</Text><SettingsValue lines={12}>{answer}</SettingsValue></Stack>}
    {open && fresh && stage === "draft" && <Callout live tone="info" title={ui("assist.role.newer")}
      actions={<Button size="sm" disabled={!!editor.pending(open.key)} onClick={editor.discard}>{ui("assist.role.showNewer")}</Button>} />}
    {open ? <Stack gap={2}><Form store={store} view={view} name={open.path![1]!} text={open.text} /><Unsaved store={store} view={view} setting={open.key} /></Stack> : proposal && <Stack gap={2}>
      {stage !== "draft" && <Text size="sm" tone="subtle">{ui("assist.role.earlier")}</Text>}
      <Preview store={store} view={view} proposal={proposal} act={stage !== "drafting"} />
    </Stack>}
    {hears(row) && stage !== "drafting" && <Stack gap={2}>
      <TextArea aria-label={ui(words ? "assist.role.answer" : "assist.role.change")} placeholder={ui(words ? "assist.role.answer" : "assist.role.change")} minRows={1} maxRows={6}
        value={draft.text} onValueChange={text => actions.edit(desk, { text })} />
      <Row justify="end"><Button size="sm" disabled={!draft.text.trim()} onClick={send}>{ui(words ? "assist.role.answer" : "assist.role.send")}</Button></Row>
    </Stack>}
    {sending?.reply?.refusal && <OperationFeedback actions={actions} operation={sending} />}
  </Stack>;
}

/// A role from a sentence. An agent the person already has drafts it in a real conversation, on whatever maker its role runs on. Nothing is saved until the
/// person adopts it, and what is saved is a role like any other.
export function RoleAssist({ store, view }: Part) {
  const { stage } = standing(store), done = adopted(store);
  useEffect(() => { if (done?.ends) finish(store, done); }, [done?.id, done?.ends]);
  return <SettingsPart title={ui("assist.role")} description={ui("assist.role.help")} data-command={desk}>
    {stage === "wish" ? <Wish store={store} view={view} /> : <Drafting store={store} view={view} />}
  </SettingsPart>;
}
