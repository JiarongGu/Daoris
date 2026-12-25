import type { Draft, Id, Kernel, Message } from '@daoris/kernel'
import { colleaguesOf, get, nameOf, waitsFor } from './cast.ts'
import { introduce } from './introduce.ts'
import type { Answer, Asked, Hands, Line, Memory, Reply, RunTurn, Turn } from './outside.ts'

export interface Said {
  text: string
  /** Whom the words are for. Left out, the person's are for everybody there, and anybody else's call on nobody. */
  to?: readonly Id[] | undefined
  /** The words say why a turn came to nothing. */
  failed?: true
}

export interface Workplace {
  kernel: Kernel
  run: RunTurn
  memory: Memory
  closing: AbortSignal
}

/** Reads for one seat and takes a turn whenever it is called on. What does not call on it is heard with the next words that do. */
export async function tend(seat: Id, place: Workplace): Promise<void> {
  const { kernel, closing } = place
  const me = kernel.consumer(seat)
  let heard: Message[] = []
  try {
    for (;;) {
      const message = await me.next(closing)
      if (message.asks !== undefined && kernel.question(message.asks).ending) continue
      heard.push(message)
      if (!callsOn(kernel, seat, message)) continue
      await takeTurn(seat, message, heard, place)
      heard = []
    }
  } catch (error) {
    if (!closing.aborted) throw error
  }
}

function callsOn(kernel: Kernel, seat: Id, { kind, about, from, body, asks }: Message): boolean {
  if (asks !== undefined) return true
  if (kind !== 'said') return false
  if (about === seat) return true
  const { to } = body as Said
  return to ? to.includes(seat) : kernel.identity(from).attributes.is === 'person'
}

async function takeTurn(seat: Id, call: Message, heard: readonly Message[], { kernel, run, memory, closing }: Workplace): Promise<void> {
  const me = kernel.consumer(seat)
  const { room, role: roleId, companion, session, turn } = get(kernel, 'seat', seat)
  const { project } = get(kernel, 'room', room)
  const role = get(kernel, 'role', roleId)
  const question = call.asks === undefined ? undefined : kernel.question(call.asks)
  const resumed = turn === call.seq
  if (!resumed) kernel.describe(seat, { turn: call.seq })

  let conclude: () => void
  try {
    const reply = await run(await prepare(), hands())
    conclude = () => tell(reply)
  } catch (error) {
    closing.throwIfAborted()
    conclude = () => fail(error instanceof Error ? error.message : String(error))
  }
  kernel.atomically(() => {
    for (const { seq } of kernel.questions({ from: seat, open: true })) me.withdraw(seq)
    conclude()
    me.commit()
  })

  async function prepare(): Promise<Turn> {
    const asked = question?.message.body as Asked | undefined
    const about = asked?.text ?? (call.body as Said).text
    const [own, shared] = await Promise.all([
      companion === undefined ? [] : memory.find({ companion }, about),
      project === undefined ? [] : memory.find({ project }, about),
    ])
    const colleagues = colleaguesOf(kernel, seat)
    const goesOn = session?.maker === role.maker
    const before = goesOn ? [] : kernel.messages(room).filter(({ seq }) => seq < call.seq && !heard.some(one => one.seq === seq))
    const words = [...before, ...heard].sort((one, other) => one.seq - other.seq)
    return {
      seat,
      maker: role.maker,
      model: role.model,
      permissions: role.permissions,
      session: goesOn ? session.id : undefined,
      instructions: introduce({
        role,
        project: project === undefined ? undefined : get(kernel, 'project', project),
        companion: companion === undefined ? undefined : get(kernel, 'companion', companion),
        colleagues, own, shared,
      }),
      colleagues,
      lines: [...words.filter(({ kind, refused }) => kind === 'said' && refused === undefined).map(toLine), ...await settledSince()],
      question: asked && { from: nameOf(kernel, question!.message.from), ...asked },
      resumed,
      signal: closing,
    }
  }

  function toLine({ from, body }: Message): Line {
    const { text, to } = body as Said
    return { from: nameOf(kernel, from), text, ...to && { to: to.map(id => nameOf(kernel, id)) } }
  }

  async function settledSince(): Promise<Line[]> {
    const lines: Line[] = []
    for (const { seq, message } of kernel.questions({ from: seat, after: call.seq })) {
      if (message.re !== call.seq) continue
      const ending = await me.ended(seq, closing)
      if (ending.kind === 'withdrawn') continue
      const { text, options } = message.body as Asked
      const answer = ending.body as Answer
      const chosen = options?.find(({ id }) => id === answer.choice)?.label
      lines.push({ from: nameOf(kernel, seat), text }, { from: nameOf(kernel, ending.from), text: [chosen, answer.text].filter(Boolean).join('. ') })
    }
    return lines
  }

  function hands(): Hands {
    return {
      session: id => kernel.describe(seat, { session: { maker: role.maker, id } }),
      async ask(colleague, text, signal) {
        if (waitsFor(kernel, colleague, seat)) throw new Error(`${nameOf(kernel, colleague)} is waiting for your answer`)
        return await put({ kind: 'question', about: colleague, body: { text } }, signal)
      },
      raise: ({ key, ...body }, signal) => put({ kind: 'question', body, key }, signal),
      async remember(text, whose = 'mine') {
        const id = whose === 'mine' ? companion : project
        if (id === undefined) throw new Error(whose === 'mine' ? 'nobody in particular has no memories' : 'the room belongs to no project')
        await memory.keep({ owner: whose === 'mine' ? { companion: id } : { project: id }, text, source: call.seq })
      },
    }
  }

  async function put(draft: Draft, signal?: AbortSignal): Promise<Answer> {
    const { seq } = me.ask({ ...draft, re: call.seq })
    try {
      return (await me.ended(seq, signal ? AbortSignal.any([closing, signal]) : closing)).body as Answer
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
    if (options && !options.some(({ id }) => id === choice)) me.pass(question.seq, { text })
    else me.answer(question.seq, { text, choice } satisfies Answer)
  }

  function fail(reason: string): void {
    if (!question) me.publish({ kind: 'said', about: room, re: call.seq, body: { text: reason, failed: true } satisfies Said })
    else if (!kernel.question(question.seq).ending) me.pass(question.seq, { text: reason })
  }
}
