// What the page and the main process say to each other. All the page can reach of the machine is here, by name.
import type { Actions, Notices } from "../../host/src/actions.ts";

export type { Actions, Notices };
export type Params<Name extends keyof Actions> = Parameters<Actions[Name]> extends [infer Given, ...unknown[]] ? [params: Given] : [];
export type Result<Name extends keyof Actions> = Awaited<ReturnType<Actions[Name]>>;

/** `gone` says why in the host's own last words. */
export type HostState = { phase: "starting" | "ready" } | { phase: "gone"; why: string };

export type Edit = "undo" | "redo" | "cut" | "copy" | "paste" | "selectAll";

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
  /** In the program the system has for it, or shown in its folder. */
  open(path: string): Promise<void>;
  reveal(path: string): void;
}
