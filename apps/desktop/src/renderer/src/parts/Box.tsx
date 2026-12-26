// The box to speak in, on the page where work begins and in every conversation: the words, what goes with them, and what whoever
// they are for runs on. All of that is changed here and holds for this conversation alone.
import { useEffect, useMemo, useRef, useState, type RefObject } from "react";
import { ContextGauge, type ContextUsage } from "@daoris/ui/context";
import { ModelCatalogue, PromptComposer, RunSwitch, type PermissionMode, type PromptComposerProps, type SendHow } from "@daoris/ui/prompt";
import { setDraft } from "../core/desk.ts";
import { useFiles } from "../core/files.ts";
import { useKept } from "../core/kept.ts";
import { fromKey, modelKey, useModels, type Runs } from "../core/running.ts";
import { bridge, readModels, useStore, type Choice } from "../core/store.ts";
import { useSay } from "../core/words.ts";

export interface BoxProps extends Omit<PromptComposerProps, "draft" | "onDraftChange" | "attachments" | "onFiles" | "attach" | "run" | "permission" | "footEnd" | "onSubmit" | "ref"> {
  /** The words and files that were not sent yet are kept under this. */
  draftId: string;
  /** What the one the words are for runs on. Left out where they are for several, or for nobody yet. */
  run?: Runs | undefined;
  /** What it runs on until its turn is over, where something else was chosen meanwhile. */
  still?: Runs | undefined;
  /** What was chosen for it here so far. */
  choice?: Choice | undefined;
  who?: string | undefined;
  filling?: ContextUsage | undefined;
  onRun: (choice: Choice) => void;
  onSend: (text: string, files: readonly string[], how: SendHow) => Promise<unknown>;
}

export function Box({ draftId, run, still, choice, who = "", filling, onRun, onSend, ...composer }: BoxProps) {
  const all = useSay(), say = all.run, [drafts] = useKept("drafts"), maker = useStore(state => state.makers.find(({ agent }) => agent === run?.maker)), [looking, look] = useState(false), root = useRef<HTMLDivElement>(null);
  /** Once the model is chosen the next thing is to write. */
  const words = useMemo((): RefObject<HTMLElement | null> => ({ get current() { return root.current?.querySelector<HTMLElement>("[contenteditable='true']") ?? null; } }), []);
  const files = useFiles(draftId, { tooLarge: say.tooLarge, blind: maker && !maker.pictures ? say.blind : undefined }), { models, makers, efforts, offered, usual } = useModels(run ? [run.maker] : [], all), wanted = looking ? offered.join() : run?.maker ?? "";
  useEffect(() => { for (const agent of wanted.split(",").filter(Boolean)) readModels(agent); }, [wanted]);

  const at = run && (run.model ?? usual(run.maker)), option = at === undefined ? undefined : models.find(({ id }) => id === modelKey(run!.maker, at)), change = (next: Choice) => onRun({ ...choice, maker: run!.maker, ...next });
  const nameOf = ({ maker, model = usual(maker) }: Runs) => models.find(({ id }) => id === modelKey(maker, model ?? ""))?.name ?? model ?? say.usual;
  const modes = maker?.permissions.map((id): PermissionMode => ({ id, name: all.cast.permissions[id]?.[0] ?? id, description: all.cast.permissions[id]?.[1] ?? "", ...id === "full-access" && { tone: "warning", confirm: say.full } }));
  const foot = run && <>
    {filling && <ContextGauge usage={filling} />}
    <RunSwitch label={say.label(who)} name={nameOf(still ?? run)} next={still && { name: nameOf(run) }} open={looking} onOpen={() => look(true)}
      effort={option?.efforts?.length ? { efforts, model: option, value: run.effort, now: still?.effort, resettable: option.defaultEffort !== undefined, description: composer.activity === "running" ? say.next : undefined, onChange: effort => change({ effort: effort ?? option.defaultEffort }) } : undefined} />
    <ModelCatalogue open={looking} onOpenChange={look} title={say.title(who)} models={models} makers={makers} efforts={efforts} value={{ model: option?.id ?? "", effort: run.effort }} note={composer.activity === "running" ? say.next : undefined} returnFocus={words}
      onChange={({ model, effort }) => { const { maker, model: name } = fromKey(model); onRun(maker === run.maker ? { ...choice, maker, model: name, effort } : { maker, model: name, effort }); }} />
  </>;
  return <PromptComposer {...composer} ref={root} draft={drafts[draftId] ?? []} onDraftChange={draft => setDraft(draftId, draft)}
    attachments={files.items} onFiles={files.add} attach={{ onRemove: files.remove, onRetry: files.retry, onOpen: id => { const path = files.pathOf(id); if (path) void bridge.open(path); } }}
    permission={run && modes?.length ? { modes, value: run.permissions ?? "ask", onChange: permissions => change({ permissions }) } : undefined} footEnd={foot}
    onSubmit={async ({ text, how }) => { await onSend(text, files.paths, how); setDraft(draftId, []); files.clear(); }} />;
}
