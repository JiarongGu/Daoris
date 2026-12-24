import { en, Field, FormsProvider, TextField, zh } from "@daoris/ui/forms";
import { PickerChip } from "@daoris/ui/prompt";
import type { Store } from "../core/store.ts";
import { useQuery } from "../core/query.ts";
import { lang, say, ui } from "../core/translate.ts";
import { scope, siteAt } from "../core/opening.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Requirements } from "../molecules/task.tsx";
import "./opening.css";

type Props = { store: Store };

function Affected({ store }: { store: Store }) {
  const { actions } = store;
  const { rows, status } = store.read();
  const draft = actions.draft("home"), site = siteAt(store);
  const repository = site.kind === "project" ? site.repo.name : undefined;
  const workspace = draft.workspace?.trim() || undefined;
  const version = rows.get("map/" + repository)?.version;
  const reply = useQuery(() => repository && version !== undefined
    ? actions.query("home", version, "impact", { repository, workspace, text: draft.text }) : undefined,
    [actions, repository, workspace, version, status?.stream], { revalidate: draft.text, wait: 400 });
  if (!repository) return null;
  const impact = reply?.impact;
  // To somebody the person only talks to, that there is no map is nothing they asked about.
  if (draft.direct && !impact && !reply?.refusal) return null;
  return <Box region="draft-impact" layout="toolbar">
    <Text tone="strong">{ui("tasks.affected")}</Text>
    {impact ? <>
      <Text>{impact.affected.join(" · ")}</Text>
      <Text tone={impact.failure ? "warning" : "muted"}>{say(impact.coverage)} {impact.failure}</Text>
    </> : <Text tone="muted">{reply?.refusal ? say(reply.refusal.words) :
      ui(!reply && version !== undefined ? "loading" : "tasks.noMap")}</Text>}
  </Box>;
}

// What can be said of the opening that neither its words nor the controls under them say. A project can lend a name to the workspace, but a folder can have a
// workspace of its own. A room of a workspace is chosen beside it.
function fieldsAt(store: Store): ("title" | "workspace" | "room")[] {
  const { direct } = store.actions.draft("home"), site = siteAt(store), beside = site.kind !== "none" || !!site.folder;
  return [...direct ? [] : ["title" as const], ...beside ? ["workspace" as const] : [],
    ...direct && site.kind !== "project" && (beside || site.kind === "none" && !site.workspace) ? ["room" as const] : []];
}

/// These all edit the same draft as the composer, so there is nothing to confirm: Enter leaves them.
export function OpeningFields({ store, done }: Props & { done?: () => void }) {
  const { actions } = store, draft = actions.draft("home");
  return <FormsProvider words={lang === "zh-Hans" ? zh : en}>
    <Box data-page-slot="" region="opening-fields" layout="stack" padding="regular" onKeyDown={event => {
      if (event.key !== "Enter" || event.nativeEvent.isComposing || !(event.target instanceof HTMLInputElement)) return;
      event.preventDefault();
      done?.();
    }}>
      {fieldsAt(store).map(key => <Field key={key} label={ui(key === "title" ? "tasks.title" : key)}>
        <TextField placeholder={key === "title" ? ui("tasks.titleHint") : undefined} value={draft[key] ?? ""} clearable
          onValueChange={text => key === "title" ? actions.edit("home", { title: text }) : scope(store, key, text)} />
      </Field>)}
    </Box>
  </FormsProvider>;
}

/// The button opposite the project. It says the title and the workspace once they are given, and is not there while it would open on nothing.
export function OpeningOptions({ store }: Props) {
  if (!fieldsAt(store).length) return null;
  const { actions } = store, draft = actions.draft("home"), site = siteAt(store);
  const title = ui(draft.direct ? "start.options" : "tasks.options");
  const workspace = site.kind === "none" && !site.folder || site.kind === "project" && draft.workspace === site.repo.workspace ? undefined : draft.workspace;
  const summary = [!draft.direct && draft.title?.trim(), workspace].filter(Boolean).join(" · ");
  const label = summary ? title + " · " + summary : title;
  return <PickerChip data-command="opening" icon={draft.direct ? "sliders" : "edit"} title={title} aria-label={label} hint={label} align="end" side="bottom" width={352} maxHeight={396}
    tone={summary ? "accent" : "neutral"} panel={close => <OpeningFields store={store} done={close} />}>
    {summary ? <Box as="span" data-page-slot="" region="opening-summary"><Text tone="preview">{summary}</Text></Box> : title}
  </PickerChip>;
}

export const Options = part(function Options({ store }: { store: Store }) {
  const page = store.read().rows.get("place/home");
  if (!page) return null;
  const draft = store.actions.draft("home"), site = siteAt(store);
  const project = !draft.direct && site.kind === "project" ? site.repo : undefined;
  return <Box layout="stack">
    {/* Leaving a project or addressing one agent must not bury a request that still needs a decision. */}
    <Requirements row="home" store={store} destination={project ? { repository: project.name, folder: project.folder, branch: project.line } : draft} feedbackOnly={!project} />
    <Affected store={store} />
  </Box>;
});
