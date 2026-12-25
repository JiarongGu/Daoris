import type { Clock, Draft, Id, Kernel, Message, Question } from '@daoris/kernel'
import { get, isPerson, nameOf, seatsIn, waitsFor } from './cast.ts'
import { introduce } from './introduce.ts'
import { Stopped, type Answer, type Asked, type Colleague, type Hands, type Line, type Memory, type Owner, type Reply, type RunTurn, type Turn } from './outside.ts'

/** How long an agent may give no sign, with none of its commands running, before what others asked it goes to the next. One
 *  that thinks hard can be silent for minutes. After longer than this, whoever waits is better served by the person. */
export const SILENCE = 10 * 60_000

export interface Said {
  text: string
  /** Whom the words are for. Left out, the person's are for everybody there, and anybody else's call on nobody. */
  to?: readonly Id[] | undefined
  /** The words say why a turn came to nothing. */
  failed?: true
  /** They are as far as it had got when the person stopped it. */
  stopped?: true
}

export interface Workplace {
  kernel: Kernel
  clock: Clock
  run: RunTurn
  memory: Memory
  /** The questions nobody had answered yet when Daoris started. Whoever asked them never heard the answer. */
  leftOpen: ReadonlySet<number>
  closing: AbortSignal
}

export interface RunningTurn {
  readonly call: number
  /** Settles once what came of it is written. */
  readonly over: Promise<void>
  /** Takes what the person said to the seat meanwhile into the turn, if its agent lets them in. */
  hear(): void
  stop(): void
  check(): void
}

export function isSaidTo(kernel: Kernel, seat: Id, { kind, about, from, body }: Message): boolean {
  if (kind !== 'said') return false
  if (about === seat) return true
  const { to } = body as Said
  return to ? to.includes(seat) : isPerson(kernel, from)
}

const alike = (one: Asked, other: Asked): boolean => JSON.stringify([one.text, one.detail]) === JSON.stringify([other.text, other.detail])

/** The last of `heard` is what calls on the seat. `unheard` goes on filling while the turn runs. */
export function beginTurn(seat: Id, heard: Message[], unheard: Message[], { kernel, clock, run, memory, leftOpen, closing }: Workplace): RunningTurn {
  const me = kernel.consumer(seat)
  const call = heard.at(-1)!
  const { room, role: roleId, companion, session, turn: before } = get(kernel, 'seat', seat)
  const { project: projectId } = get(kernel, 'room', room)
  const project = projectId === undefined ? undefined : get(kernel, 'project', projectId)
  const role = get(kernel, 'role', roleId)
  const question = call.asks === undefined ? undefined : kernel.question(call.asks)
  const resumed = before?.call === call.seq
  const stopping = new AbortController()
  const ending = AbortSignal.any([closing, stopping.signal])
  const missed = resumed ? asked().filter(({ seq }) => leftOpen.has(seq)) : []
  let through = resumed ? before.through : call.seq
  let take: ((lines: readonly Line[]) => Promise<void>) | undefined
  let sign = { at: clock.now(), busy: false }

  if (!resumed) toldThrough(call.seq)
  watch()
  return { call: call.seq, over: work(), hear: () => void hear(), stop: () => stopping.abort(new Stopped('the person stopped it')), check }

  function asked(): Question[] {
    return kernel.questions({ from: seat, after: call.seq }).filter(({ message }) => message.re === call.seq)
  }

  function toldThrough(seq: number): void {
    through = seq
    kernel.describe(seat, { turn: { call: call.seq, through } })
  }

  async function work(): Promise<void> {
    let conclude: () => void
    try {
      const reply = await run(await prepare(), hands())
      conclude = () => stopping.signal.aborted ? giveUp(reply.text, { stopped: true }) : tell(reply)
    } catch (error) {
      closing.throwIfAborted()
      const why = error instanceof Error ? error.message : String(error)
      conclude = () => giveUp(why, stopping.signal.aborted ? { stopped: true } : { failed: true })
    }
    take = undefined
    kernel.atomically(() => {
      for (const { seq } of kernel.questions({ from: seat, open: true })) me.withdraw(seq)
      conclude()
      me.commit(...heard)
    })
  }

  async function prepare(): Promise<Turn> {
    const asks = question?.message.body as Asked | undefined
    const owners: Owner[] = [
      ...companion === undefined ? [] : [{ companion }],
      ...projectId === undefined || (project?.memory ?? 'daoris') !== 'daoris' ? [] : [{ project: projectId }],
    ]
    const remembered = await Promise.all(owners.map(owner => memory.find(owner, asks?.text ?? (call.body as Said).text)))
    const goesOn = session !== undefined && JSON.stringify(session.role) === JSON.stringify(role)
    const earlier = goesOn ? [] : kernel.messages(room).filter(({ seq }) => seq <= through && !heard.some(one => one.seq === seq))
    return {
      seat,
      room,
      folder: project?.folder,
      maker: role.maker,
      model: role.model,
      permissions: role.permissions,
      session: goesOn ? session.id : undefined,
      instructions: introduce({
        role, project, colleagues: colleagues(), companion: companion === undefined ? undefined : get(kernel, 'companion', companion),
      }),
      remembered: remembered.flat(),
      colleagues: colleagues(),
      lines: [...linesOf([...earlier, ...heard]), ...await settledSince()],
      question: asks && { from: nameOf(kernel, question!.message.from), ...asks },
      resumed,
      signal: ending,
    }
  }

  function colleagues(): Colleague[] {
    return seatsIn(kernel, room).filter(({ id }) => id !== seat)
  }

  function linesOf(messages: readonly Message[]): Line[] {
    return messages.filter(({ kind, refused }) => kind === 'said' && refused === undefined)
      .sort((one, other) => one.seq - other.seq)
      .map(({ from, body }) => {
        const { text, to } = body as Said
        return { from: nameOf(kernel, from), text, ...to && { to: to.map(id => nameOf(kernel, id)) } }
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

  async function hear(): Promise<void> {
    if (!unheard.some(message => isSaidTo(kernel, seat, message))) return
    const words = unheard.filter(({ asks }) => asks === undefined)
    const fresh = words.filter(({ seq }) => seq > through)
    if (fresh.length) {
      if (!take) return
      const last = fresh.at(-1)!.seq
      const told = through
      through = last
      try {
        await take(linesOf(fresh))
      } catch {
        through = told
        return
      }
      toldThrough(last)
    }
    heard.push(...words)
    unheard.splice(0, unheard.length, ...unheard.filter(message => !words.includes(message)))
  }

  function watch(): void {
    me.later(sign.at + SILENCE, { kind: 'check', about: seat, body: { call: call.seq } })
  }

  function check(): void {
    const now = clock.now()
    if (sign.busy || kernel.questions({ from: seat, open: true }).length) sign.at = now
    else if (now - sign.at >= SILENCE) {
      for (const { seq } of kernel.questions({ to: seat, open: true })) me.pass(seq, { text: 'There has been no sign of life for 10 minutes.' })
      sign.at = now
    }
    watch()
  }

  function hands(): Hands {
    return {
      session: id => kernel.describe(seat, { session: { id, role } }),
      sign(busy) { sign = { at: clock.now(), busy } },
      listen(to) {
        take = to
        void hear()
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
          owner: ownerOf(whose), text, always, replaces, by: nameOf(kernel, seat), heardFrom: nameOf(kernel, call.from), source: call.seq,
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

  function tell({ text, choice }: Reply): void {
    if (!question) {
      if (text) me.publish({ kind: 'said', about: room, re: call.seq, body: { text } satisfies Said })
      return
    }
    if (kernel.question(question.seq).ending) return
    const { options } = question.message.body as Asked
    if (options && !options.some(({ id, lasting }) => id === choice && !lasting)) giveUp(text)
    else me.answer(question.seq, { text, choice } satisfies Answer)
  }

  /** Without an answer, a question goes on to the next. The room hears of anything else. */
  function giveUp(text: string, how: Pick<Said, 'failed' | 'stopped'> = {}): void {
    if (!question) return void me.publish({ kind: 'said', about: room, re: call.seq, body: { text, ...how } satisfies Said })
    const { ending: end, put: asks } = kernel.question(question.seq)
    if (!end && asks.at(-1)!.about === seat) me.pass(question.seq, { text, ...how })
  }
}
