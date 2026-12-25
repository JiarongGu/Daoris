import type { Id } from '@daoris/kernel'

/** Runs one turn on an agent of the maker the turn names, and gives back its last words.
 *  It rejects when the turn fails, and when `turn.signal` aborts: Daoris is closing, and the turn is resumed at the next start. */
export type RunTurn = (turn: Turn, hands: Hands) => Promise<Reply>

export interface Turn {
  readonly seat: Id
  readonly maker: string
  readonly model?: string | undefined
  /** As the role has them. Only the maker's side reads them. */
  readonly permissions?: unknown
  /** The maker's own session to go on with, as `hands.session` named it. None on a first turn or after a change of maker. */
  readonly session?: string | undefined
  readonly instructions: string
  readonly colleagues: readonly Colleague[]
  /** What was said and not heard yet, or all of it where there is no session to go on with. */
  readonly lines: readonly Line[]
  /** What the turn is to answer. With options, `Reply.choice` names one, or the question goes on to the next. */
  readonly question?: Asked & { readonly from: string } | undefined
  /** This turn began before a restart. The answers it had been waiting for are among the lines. */
  readonly resumed: boolean
  readonly signal: AbortSignal
}

export interface Reply {
  readonly text: string
  readonly choice?: string | undefined
}

/** What an agent can do through Daoris while its turn runs. */
export interface Hands {
  session(id: string): void
  /** A colleague's view or help. */
  ask(colleague: Id, text: string, signal?: AbortSignal): Promise<Answer>
  /** What the maker's side wants decided. It goes to whoever the role says, then to the person. Under the same key it is asked once. */
  raise(question: Asked & { readonly key?: string }, signal?: AbortSignal): Promise<Answer>
  remember(text: string, whose?: 'mine' | 'project'): Promise<void>
}

export interface Colleague {
  readonly id: Id
  readonly name: string
  readonly role: string
}

export interface Line {
  readonly from: string
  readonly text: string
  readonly to?: readonly string[] | undefined
}

export interface Asked {
  readonly text: string
  readonly options?: readonly { readonly id: string; readonly label: string }[] | undefined
  /** Whatever the window needs to show it, such as the command. */
  readonly detail?: unknown
}

export interface Answer {
  readonly choice?: string | undefined
  readonly text?: string | undefined
}

export type Owner = { readonly companion: Id } | { readonly project: Id }

/** A companion's memories are found by that companion alone, wherever it works. A project's are found by whoever works there. */
export interface Memory {
  keep(memory: { owner: Owner; text: string; source: number }): void | Promise<void>
  find(owner: Owner, about: string): readonly string[] | Promise<readonly string[]>
}
