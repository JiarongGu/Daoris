import { useState } from "react";
import { Field, FilePicker, TextArea, TextField } from "@daoris/ui/forms";
import { Button, Callout, Row, Stack, StatusDot, Truncate } from "@daoris/ui/foundation";
import { Cropper, mediaChinese, mediaEnglish, MediaWordsProvider, useObjectUrl } from "@daoris/ui/media";
import { Dialog } from "@daoris/ui/navigation";
import { SettingsConfirm, SettingsEntry, SettingsRow, SettingsRows, SettingsValue } from "@daoris/ui/preferences";
import type { Companion, SettingsView } from "../gen/views.ts";
import { composing } from "../core/keys.ts";
import type { Visit } from "../core/navigation.ts";
import { asText } from "../core/pictures.ts";
import { companionDraft, companionText, heldBy, lockOf, matching } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { lang, ui } from "../core/translate.ts";
import { useNewName } from "../core/typing.ts";
import { CompanionAvatar } from "../atoms/CompanionAvatar.tsx";
import { Editor, Nothing, Saved, Unsaved } from "./setting/parts.tsx";
import { placesLine, Posts } from "./setting/regulars.tsx";

type Part = { store: Store; view: SettingsView; query: string; visit: Visit };

// The settings are read whole each time, so what is kept of a picture is a square of it, drawn anew at the size a large portrait needs.
const square = [{ id: "1:1", label: "1:1", value: 1 }], drawn = { type: "image/webp", quality: .86, longest: 320 } as const;

/// A picture just chosen, and which part of it shows. Nothing is changed where the person leaves without taking it.
function Framing({ file, done }: { file: File; done: (avatar?: string) => void }) {
  const source = useObjectUrl(file), words = { ...lang === "zh-Hans" ? mediaChinese : mediaEnglish, apply: ui("companions.picture.use") };
  return <Dialog open title={ui("companions.picture.frame")} description={ui("companions.picture.frameHelp")} onOpenChange={() => done()}>
    <MediaWordsProvider words={words}>{source && <Cropper whole adjust={false} src={source} alt={file.name} ratios={square} output={drawn}
      onCancel={() => done()} onApply={async picture => done(await asText(picture))} />}</MediaWordsProvider>
  </Dialog>;
}

/// Who the companion is, as one thing: a name to call them by, the words that say what they are like and a picture to know them by. Under it stands where they work.
function Card({ store, view, visit, item, now, open, toggle }: Omit<Part, "query"> & { item: Companion; now: number; open: boolean; toggle: () => void }) {
  const { actions, editor } = store, draft = actions.draft("settings"), prepared = companionDraft(view, item);
  const opened = draft.scope === view.selected.id && draft.key === prepared.key && !draft.reset, held = heldBy({ store, view });
  const value = opened ? JSON.parse(draft.text) as Companion : item, edit = (change: Partial<Companion>) => editor.edit({ text: companionText({ ...value, ...change }) });
  const [picked, pick] = useState<File>(), person = { ...value, id: item.id };
  const saved = view.companions.some(({ id }) => id === item.id);
  const places = open || !saved ? undefined : placesLine(view, item.id, now), first = item.instructions.split("\n", 1)[0];
  return <SettingsEntry data-command={"companion/" + item.id} title={item.name} mark={<CompanionAvatar person={person} size={44} />} open={open} onOpenChange={toggle}
    summary={!open && <>{first && <Truncate>{first}</Truncate>}
      {places && <Row as="span" gap={1}>{places.now > 0 && <StatusDot tone="accent" size={6} />}<Truncate>{places.words}</Truncate></Row>}</>}>
    <SettingsRow data-command={"setting/" + prepared.key} title={ui("companions.who")} note={ui("companions.who.help")} state={<Saved store={store} view={view} setting={prepared.key} />}
      control={!opened && <>
        <Button size="sm" disabledReason={held} aria-label={ui("settings.edit") + " " + item.name} onClick={() => editor.begin(prepared)}>{ui("settings.edit")}</Button>
        {saved && <SettingsConfirm label={ui("roles.remove") + " " + item.name} words={ui("companions.removing", { name: item.name })} confirm={ui("roles.remove")} cancel={ui("press.cancel")}
          locked={lockOf({ store, view })} onConfirm={() => void editor.choose({ key: prepared.key!, path: prepared.path, modified: true, effective: { file: "", path: "" } })}>{ui("roles.remove")}</SettingsConfirm>}
      </>}>
      {opened ? <Editor store={store} view={view} blocked={value.name.trim() ? undefined : ui("companions.nameless")}><Row gap={5} align="start">
        <Stack gap={3} grow>
          <Field label={ui("companions.name")}><TextField value={value.name} onValueChange={name => edit({ name })} /></Field>
          <Field label={ui("companions.like")}><TextArea minRows={4} maxRows={18} placeholder={ui("companions.like.example")} value={value.instructions} onValueChange={instructions => edit({ instructions })} /></Field>
        </Stack>
        <Stack gap={2} align="center" role="group" aria-label={ui("companions.picture")}>
          <CompanionAvatar person={person} size={112} />
          <FilePicker size="sm" icon="image" accept="image/*" multiple={false} onFiles={([file]) => pick(file)}>{ui(value.avatar ? "companions.picture.replace" : "companions.picture.choose")}</FilePicker>
          {value.avatar && <Button size="sm" variant="ghost" onClick={() => edit({ avatar: undefined })}>{ui("companions.picture.remove")}</Button>}
        </Stack>
      </Row></Editor> : (item.instructions.trim() || item.avatar) && <Row gap={5} align="start">
        <Stack grow><SettingsValue lines={6}>{item.instructions}</SettingsValue></Stack>
        {item.avatar && <CompanionAvatar person={person} size={112} />}
      </Row>}
      {picked && <Framing file={picked} done={avatar => { pick(undefined); if (avatar) edit({ avatar }); }} />}
      <Unsaved store={store} view={view} setting={prepared.key} />
    </SettingsRow>
    {saved && <Posts store={store} view={view} person={item} visit={visit} />}
  </SettingsEntry>;
}

/// Those the person works with by name, whatever the work is. What they may do and where stays with the roles and the projects.
export function Companions({ store, view, query, visit }: Part) {
  const [name, rename] = useNewName(store, "companion"), { actions, editor } = store, at = actions.draft("settingsSearch"), draft = actions.draft("settings");
  const [root, added] = draft.scope === view.selected.id && !draft.reset && draft.path || [], matches = matching(query);
  // One being added has their card before any file knows them.
  const everyone = root === "companions" && added && !view.companions.some(({ id }) => id === added)
    ? [...view.companions, { ...JSON.parse(draft.text) as Companion, id: added }] : view.companions;
  const held = heldBy({ store, view }), shown = everyone.filter(({ name, instructions }) => matches(ui("settings.companions"), name, instructions));
  // Count current conversations once for the whole grid. Only the open card needs each conversation and its place.
  const active = new Map<string, number>();
  for (const row of store.list("session")) {
    const id = row.evidence.request?.companion;
    if (id && row.section !== "earlier") active.set(id, (active.get(id) ?? 0) + 1);
  }
  const add = () => {
    if (!name.trim() || held) return;
    // The name can change. What they learn is kept by this.
    const id = crypto.randomUUID().slice(0, 8);
    rename("");
    editor.begin(companionDraft(view, { id, name: name.trim(), instructions: "" }), id);
  };
  return <>
    {!everyone.length && !query && <Callout icon="heart" title={ui("companions.empty")}>{ui("companions.emptyHelp")}</Callout>}
    {!shown.length && !!query && <Nothing store={store} query={query} />}
    <SettingsRows layout="cards" label={ui("settings.companions")}>
      {shown.map(item => <Card key={item.id} store={store} view={view} visit={visit} item={item} now={active.get(item.id) ?? 0} open={at.key === item.id} toggle={() => actions.edit("settingsSearch", { key: at.key === item.id ? "" : item.id })} />)}
      {!query && <SettingsRow data-open="" data-command="addCompanion" title={ui("companions.new")} note={ui("companions.newHelp")} control={
        <TextField aria-label={ui("companions.new")} value={name} onValueChange={rename} onKeyDown={event => { if (event.key === "Enter" && !composing(event)) add(); }}
          end={<Button size="xs" variant="ghost" icon="plus" disabled={!name.trim()} disabledReason={name.trim() ? held : undefined} onClick={add}>{ui("companions.add")}</Button>} />} />}
    </SettingsRows>
  </>;
}
