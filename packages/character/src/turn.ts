import type { Clock, Draft, Id, Kernel, Message, Question } from '@daoris/kernel'
import { get, isPerson, keepsSession, nameOf, roleOf, seatsIn, waitsFor } from './cast.ts'
import { introduce } from './introduce.ts'
import { Stopped, type Answer, type Asked, type Colleague, type EndSession, type Hands, type Line, type Memory, type Owner, type Reply, type RunTurn, type Turn } from './outside.ts'

/** How long an agent may give no sign, with none of its commands running, before what others asked it goes to the next. One
 *  that thinks hard can be silent for minutes. After longer than this, whoever waits is better served by the person. */
export const SILENCE = 10 * 60_000

export interface Said {
  /** Empty where somebody finished without a word. */
  text: string
  /** Whom the words are for. Left out, the person's are for everybody there, and anybody else's call on nobody. */
  to?: readonly Id[] | undefined
  /** What the person put with the words, by its path. */
  files?: readonly string[] | undefined
  /** The words say why a turn came to nothing. */
  failed?: true | undefined
  /** They are as far as it had got when the person stopped it. */
  stopped?: true
  /** The person's words the one who was stopped had not got yet, by their numbers. It gets them with the next that call on it. */
  unheard?: readonly number[]
  /** What was cut short in the session before, as the words that called on the seat began another. */
  ended?: readonly string[] | undefined
}

export interface Workplace {
  kernel: Kernel
  clock: Clock
  run: RunTurn
  endSession: EndSession
  memory: Memory
  /** The questions nobody had answered yet when Daoris started. Whoever asked them never heard the answer. */
  leftOpen: ReadonlySet<number>
  /** Who has something to answer, or is at it. */
  atWork: Set<Id>
  /** Somebody has dealt with all there was. */
  rested(seat: Id): void
  /** When Daoris started. What an agent had begun by itself before that was cut off. */
  started: number
  closing: AbortSignal
}

export interface RunningTurn {
  /** The message it is answering. */
  readonly call: number
  /** Settles once what came of it is written. */
  readonly over: Promise<void>
  /** More calls on the seat. The person's words go into the turn. */
  hear(): void
  /** The person stopped it with the message of this number. */
  stop(by: number): void
}

export function isSaidTo(kernel: Kernel, seat: Id, { kind, from, body }: Message): boolean {
  if (kind !== 'said') return false
  const { to } = body as Said
  return to ? to.includes(seat) : isPerson(kernel, from)
}

/** A seat calls on itself once its agent has gone to work without having been called on. */
export const BEGINS = 'begins'
export interface Begins { session: string; begun: string }

const alike = (one: Asked, other: Asked): boolean => JSON.stringify([one.text, one.detail]) === JSON.stringify([other.text, other.detail])

/** Deals with the first of `calls`. Where that is the person's word, with all they have said by then, and with what they say
 *  meanwhile; a colleague's question is answered alone. Whatever it has dealt with it takes out of `calls`. `cutOff` is the
 *  message that was being answered when Daoris was closed.
 *
 *  Two things are kept apart for each of the person's words. Whether the agent has it: until then it is told again, whatever
 *  happened (`session.told`). And whether the room has the answer, a failure or a stop included: until then the word calls on
 *  the seat again after a restart (what the seat has committed). */
export function beginTurn(seat: Id, calls: Message[], cutOff: number | undefined, { kernel, clock, run, endSession, memory, leftOpen, started, closing }: Workplace): RunningTurn {
  const me = kernel.consumer(seat)
  const mine = get(kernel, 'seat', seat), { room, companion, session } = mine
  const { project: projectId } = get(kernel, 'room', room)
  const project = projectId === undefined ? undefined : get(kernel, 'project', projectId)
  let call = calls[0]!
  const question = call.asks === undefined ? undefined : kernel.question(call.asks)
  const { begun, session: begunIn } = call.kind === BEGINS ? call.body as Begins : {} as Partial<Begins>
  /** That session has been ended since, and with it what its agent had gone into there. */
  const isOver = begun !== undefined && begunIn !== session?.id
  /** What an agent went into by itself it does as who it was then. Whoever the seat is by now takes over with the next words, once
   *  this is done. */
  const isBefore = begun !== undefined && session !== undefined && !keepsSession(kernel, mine)
  const role = isBefore ? session.role : roleOf(kernel, mine), choice = isBefore ? undefined : mine.choice
  const opening = question || begun !== undefined ? [call] : words()
  const opener = opening.at(-1)!
  /** The last it has been given to answer. */
  let given = opener
  let sessionId = isBefore || keepsSession(kernel, mine) ? session?.id : undefined
  /** The agent has all of the room up to this message. */
  let told = sessionId === undefined ? 0 : session!.told
  const resumed = cutOff === call.seq || (begun === undefined ? !question && call.seq <= told : call.at < started)
  const missed = resumed ? asked().filter(({ seq }) => leftOpen.has(seq)) : []
  const stopping = new AbortController()
  const ending = AbortSignal.any([closing, stopping.signal])
  let stoppedBy = 0
  let take: ((lines: readonly Line[]) => Promise<void>) | undefined
  let taking = false
  let taken = Promise.resolve()
  let sign = { at: clock.now(), busy: false }
  let cancelCheck = clock.wake(sign.at + SILENCE, check)

  dealtWith(opening)
  kernel.describe(seat, { turn: call.seq })
  return { get call() { return call.seq }, over: work(), hear, stop }

  function words(): Message[] {
    return calls.filter(({ kind, asks }) => kind === 'said' && asks === undefined)
  }

  function dealtWith(messages: readonly Message[]): void {
    calls.splice(0, calls.length, ...calls.filter(message => !messages.includes(message)))
  }

  function asked(): Question[] {
    return kernel.questions({ from: seat, after: call.seq }).filter(({ message }) => message.re === call.seq)
  }

  async function work(): Promise<void> {
    let conclude: () => void
    try {
      const reply = isOver ? {} : await run(await prepare(), hands())
      conclude = () => stoppedBy ? stopHere(reply.text ?? '') : tell(reply)
    } catch (error) {
      closing.throwIfAborted()
      const why = error instanceof Error ? error.message : String(error)
      conclude = () => stoppedBy ? stopHere(error instanceof Stopped ? '' : why) : giveUp({ text: why, failed: true })
    } finally {
      cancelCheck()
    }
    take = undefined
    await taken
    kernel.atomically(() => {
      for (const { seq } of kernel.questions({ from: seat, open: true })) me.withdraw(seq)
      conclude()
      me.commit(opener, given)
    })
  }

  async function prepare(): Promise<Turn> {
    if (sessionId === undefined && session) {
      const { text = '', ended } = await endSession(session.id)
      if (text || ended) say({ text, ended })
    }
    const asks = question?.message.body as Asked | undefined
    const about = asks?.text ?? opening.map(({ body }) => (body as Said).text).join('\n')
    const owners: Owner[] = [
      ...companion === undefined ? [] : [{ companion }],
      ...projectId === undefined || (project?.memory ?? 'daoris') !== 'daoris' ? [] : [{ project: projectId }],
    ]
    const remembered = await Promise.all(owners.map(owner => memory.find(owner, about)))
    return {
      seat,
      room,
      folder: project?.folder,
      maker: role.maker,
      model: choice?.model ?? role.model,
      effort: choice?.effort,
      permissions: choice?.permissions ?? role.permissions,
      session: sessionId,
      instructions: introduce({
        role, project, colleagues: colleagues(), companion: companion === undefined ? undefined : get(kernel, 'companion', companion),
      }),
      remembered: remembered.flat(),
      colleagues: colleagues(),
      lines: begun !== undefined && !resumed ? [] : [...linesAfter(question || begun !== undefined ? told : Math.min(told, call.seq - 1)), ...await settledSince()],
      question: asks && { from: nameOf(kernel, question!.message.from), ...asks },
      begun,
      resumed,
      unheard: call.seq <= told ? linesAfter(told) : undefined,
      signal: ending,
    }
  }

  function colleagues(): Colleague[] {
    return seatsIn(kernel, room).filter(({ id }) => id !== seat)
  }

  /** What was said in the room after a message, through the last that is given. A session knows its own words, but not what
   *  the room was told of a stop or a failure, without which it would take up again what the person has stopped. A new one is told
   *  too what the seat said while these words waited for it, and what ended with the session before, as what came before them. */
  function linesAfter(seq: number, through = given.seq): Line[] {
    const isLate = ({ seq, from }: Message) => sessionId === undefined && from === seat && seq > through
    const place = (message: Message) => isLate(message) ? opening[0]!.seq - 0.5 : message.seq
    return kernel.messages(room, seq).sort((one, other) => place(one) - place(other)).flatMap(message => {
      const { seq, kind, from, body, refused } = message
      const { text, to, files, stopped, failed, ended } = body as Said
      const note = stopped ? '(stopped by the person)' : failed ? '(failed)' : ended ? `(cut short when somebody else took over${ended.length ? `: ${ended.join('; ')}` : ''})` : ''
      if (kind !== 'said' || refused !== undefined || seq > through && !isLate(message) || !note && !text && !files || (ended || !note) && sessionId !== undefined && from === seat) return []
      return { from: nameOf(kernel, from), text: [text, note].filter(Boolean).join(' '), ...to && { to: to.map(id => nameOf(kernel, id)) }, ...files && { files } }
    })
  }

  async function settledSince(): Promise<Line[]> {
    const lines: Line[] = []
    for (const { seq, message } of resumed ? asked() : []) {
      const settled = await me.ended(seq, ending)
      if (settled.kind === 'withdrawn') continue
      const { text, options } = message.body as Asked
      const answer = settled.body as Answer
      const chosen = options?.find(({ id }) => id === answer.choice)?.label
      lines.push({ from: nameOf(kernel, seat), text }, { from: nameOf(kernel, settled.from), text: [chosen, answer.text].filter(Boolean).join('. ') })
    }
    return lines
  }

  function hasAll(through: number): void {
    told = Math.max(told, through)
    if (sessionId !== undefined) kernel.describe(seat, { session: { id: sessionId, role, told } })
  }

  function hear(): void {
    if (!taking) taken = takeIn()
  }

  /** One batch at a time, the next once the agent has the one before, so that nothing is told twice or overtaken. */
  async function takeIn(): Promise<void> {
    taking = true
    try {
      for (let next = words(); take && next.length; next = words()) {
        const last = next.at(-1)!
        await take(linesAfter(told, last.seq))
        given = last
        dealtWith(next)
        hasAll(last.seq)
      }
    } catch {
      take = undefined
    } finally {
      taking = false
    }
  }

  function stop(by: number): void {
    stoppedBy = by
    stopping.abort(new Stopped('the person stopped it'))
  }

  function check(): void {
    const now = clock.now()
    if (sign.busy || kernel.questions({ from: seat, open: true }).length) sign.at = now
    else if (now - sign.at >= SILENCE) {
      for (const { seq } of kernel.questions({ to: seat, open: true })) me.pass(seq, { text: 'There has been no sign of life for 10 minutes.' })
      sign.at = now
    }
    cancelCheck = clock.wake(sign.at + SILENCE, check)
  }

  function hands(): Hands {
    return {
      session(id) {
        sessionId = id
        hasAll(given.seq)
      },
      sign(busy) { sign = { at: clock.now(), busy } },
      listen(to) {
        if (question || isBefore) return
        take = to
        hear()
      },
      answered(text, failed) {
        kernel.atomically(() => {
          if (text !== undefined) say({ text, failed })
          me.commit(opener, given)
          call = words()[0] ?? call
          kernel.describe(seat, { turn: call.seq })
        })
      },
      async ask(colleague, text) {
        const same = asked().find(({ message, put, ending: end }) =>
          put[0]!.about === colleague && (message.body as Asked).text === text && end?.kind !== 'withdrawn')
        if (same) return (await me.ended(same.seq, ending)).body as Answer
        if (waitsFor(kernel, colleague, seat)) throw new Error(`${nameOf(kernel, colleague)} is waiting for your answer`)
        return await put({ kind: 'question', about: colleague, body: { text } })
      },
      async raise(wanted, signal) {
        const at = missed.findIndex(({ message }) => alike(message.body as Asked, wanted))
        const settled = at < 0 ? undefined : kernel.question(missed.splice(at, 1)[0]!.seq).ending
        return settled?.kind === 'answer' ? settled.body as Answer : await put({ kind: 'question', body: wanted }, signal)
      },
      async remember({ text, whose, always = false, replaces }) {
        return await memory.keep({
          owner: ownerOf(whose), text, always, replaces, by: nameOf(kernel, seat), heardFrom: nameOf(kernel, given.from), source: given.seq,
        })
      },
    }
  }

  function ownerOf(whose: 'mine' | 'project'): Owner {
    if (whose === 'mine') {
      if (companion === undefined) throw new Error('nobody in particular has no memories of their own')
      return { companion }
    }
    if (projectId === undefined) throw new Error('this room belongs to no project')
    if (project?.memory === 'documents') throw new Error('this project keeps what it learns in its folder: write it in AGENTS.md or docs there')
    if (project?.memory === 'none') throw new Error('this project keeps no memories')
    return { project: projectId }
  }

  async function put(draft: Draft, signal?: AbortSignal): Promise<Answer> {
    const { seq } = me.ask({ ...draft, re: call.seq })
    try {
      return (await me.ended(seq, signal ? AbortSignal.any([ending, signal]) : ending)).body as Answer
    } catch (error) {
      if (!closing.aborted && !kernel.question(seq).ending) me.withdraw(seq)
      throw error
    }
  }

  function say(said: Said): void {
    me.publish({ kind: 'said', about: room, re: call.seq, body: said })
  }

  function tell({ text, choice }: Reply): void {
    if (text === undefined) return
    if (!question) return say({ text })
    if (kernel.question(question.seq).ending) return
    const { options } = question.message.body as Asked
    if (options && !options.some(({ id, lasting }) => id === choice && !lasting)) giveUp({ text })
    else me.answer(question.seq, { text, choice } satisfies Answer)
  }

  /** Without an answer, a question goes on to the next. The room hears of anything else. */
  function giveUp(said: Said): void {
    if (!question) return say(said)
    const { ending: end, put: asks } = kernel.question(question.seq)
    if (!end && asks.at(-1)!.about === seat) me.pass(question.seq, said)
  }

  /** A stop holds for all the person had said by then, so none of it calls on the seat any more. What the agent had not got is
   *  told with the next that does, and the room hears which words those are. */
  function stopHere(text: string): void {
    const before = words().filter(({ seq }) => seq < stoppedBy)
    dealtWith(before)
    me.commit(...before)
    const known = Math.max(told, session?.told ?? 0)
    const unheard = kernel.messages(room, known).filter(message => message.seq < stoppedBy && isSaidTo(kernel, seat, message)).map(({ seq }) => seq)
    giveUp({ text, stopped: true, ...!question && unheard.length && { unheard } })
    if (question && unheard.length) say({ text: '', stopped: true, unheard })
  }
}
