// What the page and the main process say to each other. All the page can reach of the machine is here, by name.
import type { Actions, Notices } from "../../host/src/actions.ts";

export type { Actions, Notices };
export type Params<Name extends keyof Actions> = Parameters<Actions[Name]> extends [infer Given, ...unknown[]] ? [params: Given] : [];
export type Result<Name extends keyof Actions> = Awaited<ReturnType<Actions[Name]>>;

/** `gone` says why in the host's own last words. */
export type HostState = { phase: "starting" | "ready" } | { phase: "gone"; why: string };

export type Edit = "undo" | "redo" | "cut" | "copy" | "paste" | "selectAll";

/** What is only looked at, and may be opened in its own program. Agents write files too, and whatever is not known to be one of these
 *  could be run by the system: that is only pointed out in its folder. */
export const canOpen = (path: string) => /\.(pdf|docx?|xlsx?|pptx?|odt|ods|odp|rtf|txt|md|markdown|csv|tsv|png|jpe?g|gif|webp|bmp|tiff?|heic)$/i.test(path);

export interface Bridge {
  platform: NodeJS.Platform;
  host: {
    /** Waits for a host that is only starting. */
    call<Name extends keyof Actions>(name: Name, ...params: Params<Name>): Promise<Result<Name>>;
    onNotice(hear: <Name extends keyof Notices>(name: Name, params: Notices[Name]) => void): () => void;
    state(): Promise<HostState>;
    onState(hear: (state: HostState) => void): () => void;
    restart(): Promise<void>;
  };
  window: {
    /** The caption buttons are the system's, drawn over the page in its colours. */
    paint(colours: { ground: string; ink: string }): void;
    /** To the front, from wherever it is. */
    show(): void;
    /** As the keys for it do, where the person is writing. */
    edit(what: Edit): void;
  };
  /** Undefined where nobody chose one. */
  chooseFolder(): Promise<string | undefined>;
  /** A folder, or a file that `canOpen`. Any other file is pointed out in its folder. */
  open(path: string): Promise<void>;
  reveal(path: string): void;
}
