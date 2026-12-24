import type { ReactNode } from "react";
import { RoleField } from "../../molecules/directory.tsx";
import { CheckboxGroup, Field, ListEditor, Select, TextArea, TextField } from "@daoris/ui/forms";
import { Grid } from "@daoris/ui/foundation";
import type { SettingsView } from "../../gen/views.ts";
import { delegatePlace, isJson, isSetup, limitSteps, partLabel, setupParts, stepLabel, type Delegate, type DelegatePlace } from "../../core/settings.ts";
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

/// Whom a role may hand work to, and where each works. Only the roles in force here are known, so one of another place is typed.
function Delegates({ view, value, edit }: { view: SettingsView; value: Delegate[]; edit: (value: Delegate[]) => void }) {
  const known = (kind: string) => view.scopes.filter(g => g.kind === kind).flatMap(g => g.choices).flatMap(c => c.name && !c.grants ? [c.name] : []);
  const spelled = ({ workspace, room, repository, projects }: DelegatePlace) => JSON.stringify({ workspace, room, repository, projects: projects || undefined });
  const rooms = view.scopes.filter(g => g.kind === "room").flatMap(g => g.choices)
    .flatMap(c => c.name && c.workspace && !c.grants ? [{ workspace: c.workspace, room: c.name }] : []);
  const places: DelegatePlace[] = [{}, ...known("workspace").flatMap(workspace => [{ workspace }, { workspace, projects: true }]),
    ...rooms, ...known("repository").map(repository => ({ repository })), { projects: "any" }];
  return <ListEditor value={value} onValueChange={edit} create={(): Delegate => ({ role: "" })} sortable={false} nameOf={item => item.role || ui("role")}
    addLabel={ui("roles.addDelegate")} empty={ui("settings.none")} renderItem={(item, put) => <Fields>
      <Field label={ui("role")}><RoleField source={{ view }} value={item.role} edit={role => put({ ...item, role })} /></Field>
      <Field label={ui("roles.place")}><Select value={spelled(item)}
        options={[...new Set([...places.map(spelled), spelled(item)])].map(place => ({ value: place, label: delegatePlace(JSON.parse(place)) }))}
        onValueChange={place => { if (place) put({ role: item.role, ...JSON.parse(place) as DelegatePlace }); }} /></Field>
    </Fields>} />;
}

/// A text is edited as the text it is, and only what has no other form as JSON.
export function Value({ view, leaf, title, text, edit }: { view: SettingsView; leaf: string; title: string; text: string; edit: (text: string) => void }) {
  const value: unknown = isJson(text) ? JSON.parse(text) : undefined;
  if (leaf === "askSeconds") return <Field label={ui("permissions.wait")} hint={typeof value === "number" && value > 0 ? duration(value) : undefined}>
    <TextField inputMode="numeric" value={text} onValueChange={edit} /></Field>;
  if (leaf === "onLimit" && Array.isArray(value)) return <Steps value={value} edit={steps => edit(JSON.stringify(steps))} />;
  if (isSetup(leaf) && Array.isArray(value)) return <CheckboxGroup aria-label={title} value={value as string[]} onValueChange={parts => edit(JSON.stringify(parts))}
    options={setupParts.map(part => ({ value: part as string, label: partLabel(part), description: say({ key: `settings.part.${part}.help` }) }))} />;
  if (leaf === "delegates" && Array.isArray(value)) return <Delegates view={view} value={value} edit={team => edit(JSON.stringify(team))} />;
  if (typeof value === "string" && (leaf === "instructions" || leaf === "description"))
    return <TextArea aria-label={title} minRows={leaf === "instructions" ? 4 : 2} maxRows={18} value={value} onValueChange={words => edit(JSON.stringify(words))} />;
  if (typeof value === "string" && /^(env|cast)\./.test(leaf)) return <TextField aria-label={title} value={value} onValueChange={words => edit(JSON.stringify(words))} />;
  return <Field label={ui("settings.json")}><TextArea code minRows={5} value={text} onValueChange={edit} /></Field>;
}
