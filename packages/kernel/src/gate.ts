import type { Draft, Id, Identity } from './types.ts'

/** The rules come from outside. A topic left out is the public one. */
export interface Gate {
  mayRead(reader: Identity, topic?: Identity): boolean
  maySend(sender: Identity, draft: Draft, topic?: Identity): boolean
  /** Who answers next, where these were asked already. Nobody, where there is nobody left. */
  whoAnswers(asker: Identity, question: Draft, asked: readonly Id[]): Id | undefined
}

export class RefusedError extends Error {
  override readonly name = 'RefusedError'
  readonly from: Id
  readonly draft: Draft

  constructor(from: Id, draft: Draft, reason: string) {
    super(reason)
    this.from = from
    this.draft = draft
  }
}
