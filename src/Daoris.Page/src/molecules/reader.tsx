import { useEffect, type ReactNode } from "react";
import { imageType } from "@daoris/documents";
import { ZoomPane } from "@daoris/ui/media";
import { ActBar, fileIcon, ReadingHead, type ReadingHeadProps, type ShelfAct, type ShelfActList } from "@daoris/ui/outputs";
import type { Refusal } from "../gen/views.ts";
import { copy } from "../core/clipboard.ts";
import { baseName, drawing, lookOf, type Whole } from "../core/files.ts";
import { attach } from "../core/materials.ts";
import type { Visit } from "../core/navigation.ts";
import { controls } from "../core/press.ts";
import type { Pane, Store } from "../core/store.ts";
import { changes } from "../core/tasks.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { LogView, type CodeViewProps } from "../atoms/code.tsx";
import { DiffView } from "../atoms/diff.tsx";
import { DocumentPreview } from "../atoms/document.tsx";
import { saveFile } from "../atoms/saving.ts";
import { Paragraph, Text } from "../atoms/text.tsx";
import "./reader.css";

/// The line of a conversation or a story something came from, as a place to go to.
export const lineTarget = (row: string) => "row:" + row;

/// Why there is nothing to read, in words, with the way on beside it.
export function Refused({ refusal, retry, children }: { refusal: Refusal; retry?: () => void; children?: ReactNode }) {
  return <Box role="alert" layout="stack" padding="compact">
    <Text tone="warning">{say(refusal.words)}</Text>
    {refusal.text && <Text tone="muted">{refusal.text}</Text>}
    {(retry || children) && <Box layout="toolbar">
      {retry && <Button onClick={retry}>{ui("retry")}</Button>}
      {children}
    </Box>}
  </Box>;
}

const bytes = ({ text, bytes }: Whole) => bytes ?? (text === undefined ? undefined : new Blob([text], { type: "text/plain;charset=utf-8" }));

/// What a person does with a text or a file they are reading: give it to the agent they are talking to, copy it, save it or start new work from it. Each
/// act reads the whole of it first, whatever page is on show, and says why when it could not. What is given or saved is the file itself where there is one,
/// byte for byte, as if the person had picked it.
export function takes({ store, name, text, file, visit }: {
  store: Store; name: string; visit: Visit;
  /** The whole text. Absent for what is not text. */ text?: () => Promise<Whole>;
  /** The file as it stands on disk, where there is one. */ file?: () => Promise<Whole>;
}): ShelfActList {
  const { rows, place, status } = store.read(), here = rows.get(place), title = baseName(name);
  const talks = here && (here.kind === "session" ? controls(here, status?.asks).composer.includes("send") : !!here.task && changes(here));
  const read = async (from: () => Promise<Whole>) => {
    const whole = await from();
    if (whole.refusal) throw new Error([say(whole.refusal.words), whole.refusal.text].filter(Boolean).join(" "));
    return whole;
  };
  const give = async (row: string) => {
    const adding = attach(store.actions, row, [new File([bytes(await read(file ?? text!)) ?? ""], title, { type: imageType(title) ?? "" })]);
    if (row === "home") visit("home", "brief");
    // The editor itself names a file that could not be added.
    const [name] = await adding;
    return name && ui("desk.enclosed", { name });
  };
  return [
    talks && { id: "enclose", icon: "filePlus", label: ui("desk.enclose"), pinned: true, run: () => give(place) },
    text && { id: "copy", icon: "copy", label: ui("desk.copy"), pinned: true, run: async () => {
      if (!await copy((await read(text)).text ?? "")) throw new Error(ui("desk.notCopied"));
      return ui("desk.copied");
    } },
    { id: "save", icon: "download", label: ui("desk.save"), pinned: true, run: async () => { const whole = bytes(await read(file ?? text!)); if (whole) saveFile(title, whole); } },
    place !== "home" && { id: "begin", icon: "compose", label: ui("desk.begin"), run: () => give("home") },
  ];
}

export type Way = { label: string; onBack: () => void };
export type Headed = {
  name: string; title?: string; back?: Way; steps?: ReadingHeadProps["steps"]; acts?: ShelfActList;
  /** Another head already names it, so only what can be done stands here. */ bare?: boolean;
};

/// The one line above whatever is read here: the way back, what it is, and what can be done with it.
export function Head({ name, title, back, steps, acts = [], bare, note }: Headed & { note?: ReactNode }) {
  return bare ? <ActBar label={ui("desk.tools")} acts={acts} />
    : <ReadingHead name={title ?? baseName(name)} title={title ? undefined : name} icon={fileIcon(name)} back={back} steps={steps} acts={acts}
      detail={note && <Box as="span" data-page-slot="">{note}</Box>} />;
}

export type Other = { key: string; name: string; text: string };

/// One thing to read, whatever it is. `others` are texts it can be compared with; `patch` is a comparison the host made, for a version it alone can reach.
/// A long text grows as it is read: `rest` is how, and where what is here begins.
export function Reader({ store, pane, choose = store.choosePane, name, title, back, steps, bare, note, text, image, complete = true, rest, line, others = [], more = [], patch, acts = [], source, follow, breaks, children }: Headed & {
  store: Store; pane: Pane; /** Reads it another way. The column beside the page does so where nothing is given. */ choose?: (pane: Pane) => void; note?: ReactNode;
  text?: string; image?: string; complete?: boolean; line?: number;
  rest?: Pick<CodeViewProps, "first" | "more" | "loading" | "send">;
  others?: Other[]; more?: { key: string; name: string }[]; patch?: ReactNode; /** The way back to where it came from. */ source?: ShelfAct;
  follow?: (address: string) => (() => void) | undefined; breaks?: boolean; children?: ReactNode;
}) {
  const look = lookOf(name), against = others.find(({ key }) => key === pane.against);
  const set = (change: Partial<Pane>) => choose({ ...pane, ...change });
  const choices = [...others, ...more], comparing = !!against || !!patch;
  const laid = !["code", "text", "patch", "log"].includes(look) && text !== undefined;
  const changed = against && text !== undefined ? against.text !== text : undefined;
  // A line number names a line of the text as it was written, so that is how the text opens. The other way is one press off.
  const raw = pane.raw ?? ((line ?? 0) > 1 && (laid || look === "text" || look === "log"));
  const framed = raw || look === "code" || look === "table" || look === "patch";
  const picture = raw || look !== "image" ? undefined : image ?? (complete && text ? drawing(text) : undefined);
  // A reader of code or a patch asks for the rest as the person comes near it. Everything else is laid out from its whole text.
  const grows = raw || look === "code" || look === "patch", short = (text?.length ?? 0) < 1 << 20;
  useEffect(() => { if (!grows && short) rest?.more?.(); });
  return <Box as="article" layout="stack">
    <Head name={name} title={title} back={back} steps={steps} bare={bare} note={note} acts={[
      source,
      laid && !comparing && { id: "raw", icon: "code", label: ui("desk.raw"), pinned: true, pressed: raw, run: () => set({ raw: !raw }) },
      choices.length > 0 && { id: "against", icon: "diff", label: ui("desk.against"), pinned: true, entries: choices.map(({ key, name }) => ({
        id: key, label: name, checked: key === pane.against, onSelect: () => set({ against: key === pane.against ? undefined : key }) })) },
      ...acts,
    ]} />
    {comparing && <Box layout="split" role="status">
      <Text tone="muted">{ui("desk.comparing", { name: choices.find(({ key }) => key === pane.against)?.name ?? "" })}</Text>
      <Button variant="ghost" onClick={() => set({ against: undefined })}>{ui("desk.endCompare")}</Button>
    </Box>}
    {children}
    <Box data-reader-body={comparing || framed || look === "page" ? "work" : picture ? "picture" : "read"}>
      {patch ?? (changed !== undefined ? changed ? <DiffView before={against!.text} after={text} path={name} label={baseName(name)} /> : <Paragraph tone="soft">{ui("desk.same")}</Paragraph>
        : text === "" ? <Paragraph tone="soft">{ui("inspect.emptyFile")}</Paragraph>
        : picture ? <ZoomPane src={picture} alt={baseName(name)} />
        : look === "log" && !raw && text !== undefined ? <LogView label={name} text={text} />
        : framed ? <DocumentPreview path={name} raw={raw} text={text} complete={complete} line={line}
          first={rest?.first} more={rest?.more} loading={rest?.loading} send={rest?.send} />
        : <Box role="region" label={name} tabIndex={0}><DocumentPreview path={name} text={text} image={image} complete={complete} follow={follow} breaks={breaks} /></Box>)}
    </Box>
    {!grows && !short && rest?.more && <Box layout="toolbar"><Button disabled={rest.loading} onClick={rest.more}>{ui("show.more")}</Button></Box>}
  </Box>;
}
