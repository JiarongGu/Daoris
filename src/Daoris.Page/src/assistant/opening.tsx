import { useRef } from "react";
import { Button } from "@daoris/ui/foundation";
import { OptionPicker, PromptChip, PromptComposer, type PromptEditorHandle } from "@daoris/ui/prompt";
import { nameOf } from "../core/branches.ts";
import type { Visit } from "../core/navigation.ts";
import { chatOf } from "../core/context.ts";
import { check, choose, hand, siteAt, startsAt } from "../core/opening.ts";
import { awaySystem } from "../core/overview.ts";
import { written, type Draft } from "../core/press.ts";
import type { Store } from "../core/store.ts";
import { listed, ui } from "../core/translate.ts";
import { lacking, useRolesAt } from "../core/roles.ts";
import { part } from "../core/view.ts";
import { Notices, useDraft } from "../molecules/answering.tsx";
import { held } from "../core/pressing.ts";
import { useDirectory } from "../organisms/directory.tsx";
import { OpeningOptions } from "../organisms/opening.tsx";
import { InRoom, siteNote, Where } from "./where.tsx";
import { chosenIn, gone } from "../molecules/who.tsx";

/// Where new work begins: the words, who gets them beside Send with the role they come in, and under the box where they work, as the box of a conversation has it,
/// and the task options. Neither the team nor one agent needs a place, and both can have any. All of it is the draft the store keeps for this place, so
/// it is there again after a look at another conversation, a refusal or a lost connection. Its options sit opposite the project.
export const Opening = part(function Opening({ store, visit }: { store: Store; visit: Visit }) {
  const { actions } = store, { rows, status, refusal, settings } = store.read(), page = rows.get("place/home"), draft = actions.draft("home");
  const editor = useRef<PromptEditorHandle>(null), shared = useDraft(store, "home", editor), to = (change: Partial<Draft>) => actions.edit("home", change);
  const { direct, group } = draft, called = chosenIn(store), site = siteAt(store), roles = called.length ? called.map(({ role }) => role) : [draft.role?.trim() ?? ""];
  // A folder that was named is being looked at. Words sent now would still go to the last place.
  const looking = actions.operation("home", "folder"), unsure = looking?.request.payload && !looking.reply;
  const blocked = held(actions, "home", "open") ?? held(actions, "home", "start") ?? (direct && roles.some(role => !role) ? ui("views.needRole")
    : site.kind === "gone" ? ui("where.gone", { name: site.name }) : unsure ? ui("where.looking") : called.some(({ companion }) => gone(settings, companion)) ? ui("companion.goneHelp") : undefined);
  const book = useRolesAt(store, startsAt(store)), missing = lacking(store);
  const away = [...new Set(direct ? roles.flatMap(role => { const own = book.roles?.find(cast => cast.name === role); return own && awaySystem(rows, own.cast) || []; }) : [])];
  const back = () => editor.current?.focus();
  const directory = useDirectory(store, visit, back);
  const send = (staff = true) => {
    if (!page) return;
    // A refusal of the other way to begin says nothing about this one.
    actions.forget("home", direct ? "open" : "start");
    void hand(store, page.version, !!direct, staff);
  };

  return <>
    <PromptComposer variant="hero" draft={shared.draft} onDraftChange={shared.onDraftChange} attachments={shared.attachments} quotes={shared.quotes}
      attach={shared.attach} quote={shared.quote} onFiles={shared.onFiles} onLongText={shared.onLongText}
      editorRef={editor} label={ui("brief")} placeholder={direct && called.length === 1 ? ui("home.message", { who: settings?.companions.find(c => c.id === draft.companion)?.name ?? ui("companion") }) : ui("home.example")} activity={!status?.ready || refusal || !page ? "offline" : "idle"}
      notice={<Notices actions={actions} settings={settings} rows={["home"]} told={["preview", "requirements", "impact"]} visit={visit}
        folderHeld={(holder, id) => <>
          <Button size="sm" variant="ghost" onClick={() => visit(chatOf(rows, "session/" + holder))}>{ui("attention.conversation")}</Button>
          <Button size="sm" variant="ghost" onClick={() => { actions.dismiss(id); choose(store, { kind: "none" }); back(); }}>{ui("where.none")}</Button>
        </>} />}
      start={(called.length === 1 || !called.length && !!draft.role?.trim()) && <PromptChip icon="shieldCheck" folds tone={direct ? "neutral" : "accent"} aria-pressed={!direct} aria-label={ui("start.check")} data-command="check" hint={ui(direct ? "start.check.off" : "start.check.on")}
        onClick={() => { check(store, !!direct); back(); }}>{ui("start.check")}</PromptChip>}
      end={<>{directory.to}{directory.as}</>}
      foot={page && <>
        <Where store={store} done={back} />
        <InRoom store={store} done={back} />
        {direct && draft.met && <PromptChip icon="undo" folds data-command="origin" hint={ui("along.origin")} onClick={() => visit(draft.met!)}>{ui("branch.from", { title: nameOf(rows, draft.met) })}</PromptChip>}
        {group && <OptionPicker side="bottom" label={ui("press.group")} value={group} onChange={name => { to({ group: name || undefined }); back(); }} options={[{ id: "", name: ui("ungrouped") }, { id: group, name: group }]} />}
      </>}
      footNote={missing.length ? ui("directory.absent", { roles: listed(missing) }) : unsure ? ui("where.looking") : [...away.map(system => ui("where.system", { system })), site.kind === "none" && !site.folder && !site.workspace && !site.room ? undefined : siteNote(site, direct)].filter(Boolean).join(" · ")}
      footEnd={page && <>
        {!direct && site.kind === "project" && <Button size="sm" variant="ghost" data-command="later" disabled={!written(draft) || !!blocked} onClick={() => send(false)}>{ui("tasks.later")}</Button>}
        <OpeningOptions store={store} />
      </>}
      blocked={blocked} onSubmit={() => send()} />
    {page && directory.directory}
  </>;
});
