import type { ReactNode } from "react";
import { RoleField } from "../../molecules/directory.tsx";
import { CheckboxGroup, Field, ListEditor, Select, TextArea, TextField } from "@daoris/ui/forms";
import { Grid, InlineMessage } from "@daoris/ui/foundation";
import { OptionPicker } from "@daoris/ui/prompt";
import type { SettingsView } from "../../gen/views.ts";
import { delegatePlaces, placeId } from "../../core/delegating.ts";
import { canName, grounds } from "../../core/handing.ts";
import { useRolesAt } from "../../core/roles.ts";
import { delegatePlace, isJson, isSetup, limitSteps, partLabel, scopeLabel, setupParts, stepLabel, type Delegate, type DelegatePlace } from "../../core/settings.ts";
import type { Store } from "../../core/store.ts";
import { duration, say, ui } from "../../core/translate.ts";

/// Fields side by side while each keeps room to be read, one below the other after that.
export const Fields = ({ children }: { children: ReactNode }) => <Grid min={200} gap={4} align="start">{children}</Grid>;

/// What happens at a usage limit, in order. A step is tried once, so each stands in the list at most once.
function Steps({ value, edit }: { value: string[]; edit: (value: string[]) => void }) {
  const left = limitSteps.filter(step => !value.includes(step));
  return <ListEditor value={value} onValueChange={edit} create={() => left[0]!} max={limitSteps.length} nameOf={stepLabel} addLabel={ui("settings.addStep")}
    renderItem={(step, put, { index }) => <Select aria-label={ui("settings.addStep") + " " + (index + 1)} value={step} onValueChange={next => { if (next) put(next); }}
      options={limitSteps.map(id => ({ value: id, label: stepLabel(id), disabled: id !== step && value.includes(id) }))} />} />;
}

const kinds = { repository: "folder", room: "hash", workspace: "layers" } as const;
const kindOf = ({ repository, room, workspace }: DelegatePlace) => repository ? "repository" as const : room ? "room" as const : workspace ? "workspace" as const : undefined;

/// One colleague: the role, and where it works. A project nobody has yet can be named, and none needs a repository. The roles offered are those of the place.
function Colleague({ store, view, item, put }: { store: Store; view: SettingsView; item: Delegate; put: (value: Delegate) => void }) {
  const { role, ...place } = item, id = placeId(place), kind = place.projects ? undefined : kindOf(place);
  const at = !kind ? undefined : kind === "repository" ? grounds(store).find(ground => ground.repository === place.repository) ?? place : place, there = useRolesAt(store, at);
  const known = at ? there.roles?.map(({ name }) => name) : view.casts.flatMap(({ role }) => role ?? []);
  const places = [...new Map([...delegatePlaces(store), place].map(one => [placeId(one), one]))];
  return <>
    <Fields>
      <Field label={ui("role")}><RoleField source={at ? { store, at } : { view }} value={role} edit={role => put({ ...item, role })} /></Field>
      <Field label={ui("roles.place")}><OptionPicker label={ui("roles.place")} value={id} side="bottom" width={340} search={ui("regulars.assign.search")}
        options={places.map(([id, one]) => { const kind = kindOf(one); return { id, name: delegatePlace(one), icon: kind && kinds[kind], group: kind && scopeLabel(kind) }; })}
        creates={name => canName(name) && !places.some(([, one]) => kindOf(one) === "workspace" && one.workspace === name)} createLabel={name => ui("where.new", { name })}
        onCreate={workspace => put({ role, workspace })} onChange={id => put({ role, ...JSON.parse(id) as DelegatePlace })} /></Field>
    </Fields>
    {role.trim() && known?.length && !known.includes(role) ? <InlineMessage tone="warning">{ui("directory.absent", { roles: role })}</InlineMessage> : null}
  </>;
}

/// Whom a role may hand work to, and where each works.
export function Delegates({ store, view, value, edit }: { store: Store; view: SettingsView; value: Delegate[]; edit: (value: Delegate[]) => void }) {
  return <ListEditor value={value} onValueChange={edit} create={(): Delegate => ({ role: "" })} sortable={false} nameOf={item => item.role || ui("role")}
    addLabel={ui("roles.addDelegate")} empty={ui("settings.none")} renderItem={(item, put) => <Colleague store={store} view={view} item={item} put={put} />} />;
}

/// A text is edited as the text it is, and only what has no other form as JSON.
export function Value({ store, view, leaf, title, text, edit }: { store: Store; view: SettingsView; leaf: string; title: string; text: string; edit: (text: string) => void }) {
  const value: unknown = isJson(text) ? JSON.parse(text) : undefined;
  if (leaf === "askSeconds") return <Field label={ui("permissions.wait")} hint={typeof value === "number" && value > 0 ? duration(value) : undefined}>
    <TextField inputMode="numeric" value={text} onValueChange={edit} /></Field>;
  if (leaf === "onLimit" && Array.isArray(value)) return <Steps value={value} edit={steps => edit(JSON.stringify(steps))} />;
  if (isSetup(leaf) && Array.isArray(value)) return <CheckboxGroup aria-label={title} value={value as string[]} onValueChange={parts => edit(JSON.stringify(parts))}
    options={setupParts.map(part => ({ value: part as string, label: partLabel(part), description: say({ key: `settings.part.${part}.help` }) }))} />;
  if (leaf === "delegates" && Array.isArray(value)) return <Delegates store={store} view={view} value={value} edit={team => edit(JSON.stringify(team))} />;
  if (typeof value === "string" && (leaf === "instructions" || leaf === "description"))
    return <TextArea aria-label={title} minRows={leaf === "instructions" ? 4 : 2} maxRows={18} value={value} onValueChange={words => edit(JSON.stringify(words))} />;
  if (typeof value === "string" && /^(env|cast)\./.test(leaf)) return <TextField aria-label={title} value={value} onValueChange={words => edit(JSON.stringify(words))} />;
  return <Field label={ui("settings.json")}><TextArea code minRows={5} value={text} onValueChange={edit} /></Field>;
}
