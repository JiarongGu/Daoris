import type { Id } from '@daoris/kernel'

/** Runs one turn on an agent of the maker the turn names, and gives back its last words.
 *  When `turn.signal` aborts, the reason says which: with `Stopped`, stop the agent and give back what it had written;
 *  with anything else Daoris is closing, so reject, and the turn is taken up again at the next start. */
export type RunTurn = (turn: Turn, hands: Hands) => Promise<Reply>

export class Stopped extends Error {
  override readonly name = 'Stopped'
}

export interface Turn {
  readonly seat: Id
  readonly room: Id
  /** The project's folder, where it has one. */
  readonly folder?: string | undefined
  readonly maker: string
  readonly model?: string | undefined
  readonly effort?: string | undefined
  /** As the role has them, or the person chose for this room. Only the maker's side reads them. */
  readonly permissions?: unknown
  /** The maker's own session to go on with, as `hands.session` named it. None before one has taken any words in, or once the
   *  role changed. */
  readonly session?: string | undefined
  /** What holds for a whole session: tell it where one begins. */
  readonly instructions: string
  readonly remembered: readonly Remembered[]
  readonly colleagues: readonly Colleague[]
  /** What was said and has not reached the agent yet, or all of it where there is no session to go on with. */
  readonly lines: readonly Line[]
  /** What the turn is to answer. With options, `Reply.choice` names one, or the question goes on to the next. */
  readonly question?: Asked & { readonly from: string } | undefined
  /** What the maker's side calls work that the agent went into by itself. It is at it already, so it is told nothing: the turn is
   *  there to see to it, and what comes of it is the reply. Resumed, it has to be told to go on. It runs on what its session runs
   *  on, also where the seat's role is another by now: the maker, the model and what it may do are for the words that come next. */
  readonly begun?: string | undefined
  /** This turn began before a restart. The answers it had been waiting for are among the lines. */
  readonly resumed: boolean
  /** Of the lines, those that came after what the agent has. Left out where it has not even what the turn begins with. */
  readonly unheard?: readonly Line[] | undefined
  readonly signal: AbortSignal
}

/** Ends a session that the room goes on without, with all its agent still has going there, so that whoever comes next is alone at
 *  the work. Rejects where that cannot be made sure of. */
export type EndSession = (session: string) => Promise<Leftover>

export interface Leftover {
  /** What its agent had come to say by itself and the room has not heard. */
  readonly text?: string | undefined
  /** What was cut short, by its commands where it has any. None are named where the agent was only thinking or writing, and this is
   *  left out where it was at nothing. */
  readonly ended?: readonly string[] | undefined
}

export interface Reply {
  /** Left out where the agent had gone to work by itself and nothing came of it, so that the room hears nothing. */
  readonly text?: string | undefined
  readonly choice?: string | undefined
}

/** What an agent can do through Daoris while its turn runs. */
export interface Hands {
  /** The agent has what the turn told it, in this session of its maker's. Until this is said, all of it will be told again. */
  session(id: string): void
  /** The agent did or wrote something. `busy` while a command of its own still runs, or it waits for its account to have room. */
  sign(busy: boolean): void
  /** How the person's words reach the agent in the middle of its turn. `take` resolves once the agent has them, and in any
   *  case settles before the turn is over. What it refuses waits for the next turn. */
  listen(take: (lines: readonly Line[]) => Promise<void>): void
  /** The agent has dealt with all it had so far, and goes on with words it is only now getting. The text is its answer, or
   *  says why there is none, or is left out as in a `Reply`. To be said before `take` resolves for those words. */
  answered(text: string | undefined, failed?: true): void
  /** A colleague's view or help. The same words to the same one in the same turn are one question. */
  ask(colleague: Id, text: string): Promise<Answer>
  /** What the maker's side wants decided. It goes to whomever the role says, then to the person. */
  raise(question: Asked, signal?: AbortSignal): Promise<Answer>
  remember(note: Pick<Note, 'text' | 'replaces'> & { whose: 'mine' | 'project'; always?: boolean | undefined }): Promise<Kept>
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
  /** What came with the words, by its path. */
  readonly files?: readonly string[] | undefined
}

export interface Option {
  readonly id: string
  readonly label: string
  /** It holds beyond this once, so only the person can pick it. */
  readonly lasting?: true | undefined
}

export interface Asked {
  readonly text: string
  readonly options?: readonly Option[] | undefined
  /** Whatever the window needs to show it, such as the command. */
  readonly detail?: unknown
  /** What the maker's side calls this very question. Asked again after a restart it is another one there, and the same one here. */
  readonly mark?: string | undefined
  readonly personOnly?: true | undefined
}

export interface Answer {
  readonly choice?: string | undefined
  readonly text?: string | undefined
}

export type Owner = { readonly companion: Id } | { readonly project: Id }

export interface Remembered {
  readonly id: number
  readonly text: string
}

/** Kept under its number. Or not yet: these hold now and may be what it replaces, for whoever says it to tell. */
export type Kept = { readonly kept: number } | { readonly mayReplace: readonly Remembered[] }

export interface Note {
  readonly owner: Owner
  readonly text: string
  /** To be told every time, and not only when it comes up. */
  readonly always: boolean
  /** Who had it kept, whose words it came from, and the message those words are. */
  readonly by: string
  readonly heardFrom: string
  readonly source: number
  /** Left out, nobody has said yet whether it replaces anything. */
  readonly replaces?: readonly number[] | undefined
}

/** A companion's memories are found by that companion alone, wherever it works. A project's are found by whoever works there. */
export interface Memory {
  keep(note: Note): Promise<Kept>
  find(owner: Owner, about: string): Promise<readonly Remembered[]>
}
