import { Row, Stack, Text } from "@daoris/ui/foundation";
import { SettingsChoice, SettingsRow, SettingsValue } from "@daoris/ui/preferences";
import type { SettingsView } from "../../gen/views.ts";
import { givers, handingDraft, handingWords, mayWith, resetDraft, splitOf, whySplit, withDelegates, withSplit, type Handing, type May, type Split } from "../../core/delegating.ts";
import { cellLabel, scopeName, unfinished, type Editing, type SettingItem } from "../../core/settings.ts";
import { ui } from "../../core/translate.ts";
import { SettingRow, weight } from "./parts.tsx";
import { Delegates } from "./values.tsx";

const choices: May[] = ["allow", "ask", "false"];
/// The permission a draft holds. Without a role it is one no file holds yet.
type Held = { view: SettingsView; role?: string; split?: Split; delegates: readonly unknown[] };

/// What the role could do once this is saved, and who said so.
export function MayWords({ view, role, split, delegates }: Held) {
  const why = whySplit(view, role, split);
  return <>
    <Text size="sm" tone="subtle">{handingWords(view, role, mayWith(view, role, split), delegates)}</Text>
    {why && <Text size="sm" tone="subtle">{why}</Text>}
  </>;
}

/// Whether a role in a draft can give work to its colleagues, to read and to choose before the save.
export function MayAssign({ view, role, split, delegates, put, locked }: Held & { put: (split: Split) => void; locked?: string }) {
  return <Stack gap={2}>
    <Row wrap justify="between"><Text weight="medium">{ui("roles.assign")}</Text>
      <SettingsChoice label={ui("roles.assign")} value={mayWith(view, role, split)} locked={locked} onChange={value => put(splitOf(value as May))}
        options={choices.map(value => ({ value, label: cellLabel(value), tone: weight[value] }))} /></Row>
    <MayWords view={view} role={role} split={split} delegates={delegates} />
  </Stack>;
}

/// Whom a role works with (note 224): the colleagues and whether it can give them work, saved together, then the permission by itself, which one press takes
/// back, and who can give work to this role. While the two are being edited the permission stands in the form alone.
export function Assigning({ store, view, role, team, may }: Editing & { role: string; team: SettingItem; may?: SettingItem }) {
  const { actions, editor } = store, draft = actions.draft("settings");
  const open = draft.kind === "handing" && draft.key === team.row.key && draft.scope === view.selected.id ? JSON.parse(draft.text) as Handing : undefined;
  const from = givers(view, role);
  return <>
    <SettingRow store={store} view={view} item={team} note={ui("roles.help.delegates")} form={{ draft: handingDraft(view, role), reset: resetDraft(view, role),
      removing: open && whySplit(view, role, open.split), blocked: open && unfinished("delegates", JSON.stringify(open.delegates)),
      body: open && <Stack gap={4}>
        <Delegates store={store} view={view} value={open.delegates} edit={next => editor.edit({ text: withDelegates(view, role, draft.text, next) })} />
        <Stack gap={2}>
          <MayAssign view={view} role={role} split={open.split} delegates={open.delegates} put={split => editor.edit({ text: withSplit(draft.text, split) })} />
          <Text size="sm" tone="subtle">{view.selected.kind === "person" ? ui("roles.savesTo.person") : ui("roles.savesTo", { place: scopeName(view.selected) })}</Text>
        </Stack>
      </Stack> }} />
    {may && !open && <SettingRow store={store} view={view} item={may} label={ui("roles.assign")} note={<>{handingWords(view, role)} {ui("roles.handing.when")}</>} />}
    <SettingsRow title={ui("roles.receives")}><SettingsValue>{from.join("\n") || ui("roles.receives.none")}</SettingsValue></SettingsRow>
  </>;
}
