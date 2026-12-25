import type { Clock } from './clock.ts'
import type { Gate } from './gate.ts'

export type Id = number

/** The topic of whatever is about nobody in particular. */
export const PUBLIC: Id = 0

export type Attributes = Readonly<Record<string, unknown>>

export interface Identity {
  readonly id: Id
  readonly attributes: Attributes
}

export interface Draft {
  readonly kind: string
  /** The identity it is about, whose readers alone read it. Left out, it is public. */
  readonly about?: Id | undefined
  readonly body?: unknown
  readonly re?: number | undefined
  /** Sent again by the same sender under the same key, it is the first one. */
  readonly key?: string | undefined
}

export interface Message {
  readonly seq: number
  readonly at: number
  readonly from: Id
  readonly about: Id
  readonly kind: string
  readonly body: unknown
  readonly re?: number
  readonly key?: string
  /** The question it puts to whomever it is about: its own number, or that of the question passed on. */
  readonly asks?: number
  /** The question it ends. */
  readonly ends?: number
  /** Why the gate turned it away. Nobody reads it, and it stays on record. */
  readonly refused?: string
}

export interface Question {
  readonly seq: number
  readonly message: Message
  /** Everyone it was put to in turn. The last one has it now. */
  readonly put: readonly Message[]
  readonly ending?: Message
}

export interface Consumer {
  readonly id: Id
  /** Every identity reads what is about itself. Anything else it reads because it subscribes. */
  subscribe(topic: Id, from?: 'now' | 'start'): void
  next(signal?: AbortSignal): Promise<Message>
  /** These are dealt with, and whatever came before them where they were read. The rest is read again after a restart. */
  commit(...messages: readonly Message[]): void

  publish(draft: Draft): Message
  later(at: number, draft: Draft): void

  /** A question is about whoever it names, or whomever the gate says should answer. It ends once. */
  ask(draft: Draft): Message
  ended(question: number, signal?: AbortSignal): Promise<Message>
  answer(question: number, body: unknown): Message
  /** To the next one the gate says, with a word on why. */
  pass(question: number, body?: unknown): Message
  withdraw(question: number): Message
}

export interface Kernel {
  register(attributes: Attributes): Consumer
  /** The same one as before a restart. */
  consumer(id: Id): Consumer
  identity(id: Id): Identity
  describe(id: Id, changes: Attributes): void
  find(attributes: Attributes): Identity[]
  readersOf(topic: Id): Identity[]

  messages(about?: Id): Message[]
  question(seq: number): Question
  questions(filter?: { from?: Id; to?: Id; after?: number; open?: boolean }): Question[]

  /** Told that something was written, not what: whoever wants to know reads. Returns what ends it. */
  watch(told: () => void): () => void
  /** All of it is written, or none. */
  atomically<T>(change: () => T): T
  close(): void
}

export interface KernelOptions {
  file: string
  gate: Gate
  clock?: Clock | undefined
}
