import { EventEmitter, once } from 'node:events'
import { systemClock } from './clock.ts'
import { RefusedError } from './gate.ts'
import { Store, type Entry } from './store.ts'
import { PUBLIC, type Attributes, type Consumer, type Draft, type Id, type Identity, type Kernel, type KernelOptions, type Message, type Question } from './types.ts'

export function openKernel({ file, gate, clock = systemClock }: KernelOptions): Kernel {
  const store = new Store(file)
  const news = new EventEmitter().setMaxListeners(0)
  const consumers = new Map<Id, Consumer>()
  const identities = new Map<Id, Identity>()
  let changing = false
  let appended = false
  let cancelTimer: (() => void) | undefined

  loadIdentities()
  let lastId = Math.max(PUBLIC, ...identities.keys())
  armTimer()

  function loadIdentities(): void {
    identities.clear()
    for (const identity of store.identities()) identities.set(identity.id, identity)
  }

  function atomically<T>(change: () => T): T {
    if (changing) return change()
    changing = true
    appended = false
    let result: T
    try {
      store.begin()
      result = change()
      store.commit()
    } catch (error) {
      store.rollback()
      loadIdentities()
      if (error instanceof RefusedError) recordRefusal(error)
      throw error
    } finally {
      changing = false
    }
    if (appended) news.emit('news')
    return result
  }

  function append(entry: Omit<Entry, 'at'>): Message {
    appended = true
    return store.append({ ...entry, at: clock.now() })
  }

  function recordRefusal({ from, draft: { kind, about = PUBLIC, body, re }, message }: RefusedError): void {
    append({ from, about, kind, body, re, refused: message })
  }

  function identity(id: Id): Identity {
    const found = identities.get(id)
    if (!found) throw new Error(`no identity ${id}`)
    return found
  }

  const topicOf = (about: Id): Identity | undefined => about === PUBLIC ? undefined : identity(about)

  function describe(id: Id, attributes: Attributes): void {
    atomically(() => {
      store.describe(id, clock.now(), attributes)
      identities.set(id, { id, attributes })
    })
  }

  function mustSend(from: Id, draft: Draft): void {
    if (!gate.maySend(identity(from), draft, topicOf(draft.about ?? PUBLIC))) {
      throw new RefusedError(from, draft, `${from} may not send ${draft.kind} about ${draft.about ?? 'nobody'}`)
    }
  }

  function question(seq: number): Question {
    const put = store.asked(seq)
    if (!put[0]) throw new Error(`${seq} is no question`)
    const ending = store.ending(seq)
    return { seq, message: put[0], put, ...ending && { ending } }
  }

  function openQuestion(seq: number): Question {
    const found = question(seq)
    if (found.ending) throw new Error(`question ${seq} has ended`)
    return found
  }

  function nextToAnswer(from: Id, draft: Draft, asked: readonly Id[]): Id {
    const next = gate.whoAnswers(identity(from), draft, asked)
    if (next === undefined) throw new RefusedError(from, draft, `there is nobody ${asked.length ? 'else ' : ''}to answer ${draft.kind}`)
    return next
  }

  async function until<T>(found: () => T | undefined, signal?: AbortSignal): Promise<T> {
    for (;;) {
      signal?.throwIfAborted()
      const value = found()
      if (value !== undefined) return value
      await once(news, 'news', { signal })
    }
  }

  function ring(): void {
    for (let timer = store.nextTimer(); timer && timer.at <= clock.now(); timer = store.nextTimer()) {
      const { id, from, draft } = timer
      atomically(() => {
        store.unschedule(id)
        append({ about: PUBLIC, ...draft, from })
      })
    }
    armTimer()
  }

  function armTimer(): void {
    cancelTimer?.()
    const timer = store.nextTimer()
    cancelTimer = timer && clock.wake(timer.at, ring)
  }

  function open(id: Id): Consumer {
    const positions = store.positions(id)

    function send(draft: Draft, asks?: 'itself'): Message {
      return atomically(() => {
        const sent = draft.key === undefined ? undefined : store.sentAs(id, draft.key)
        if (sent) return sent
        if (asks && draft.about === undefined) return append({ ...draft, about: nextToAnswer(id, draft, []), from: id, asks })
        mustSend(id, draft)
        return append({ ...draft, about: draft.about ?? PUBLIC, from: id, ...asks && { asks } })
      })
    }

    return {
      id,
      subscribe(topic, from = 'now') {
        atomically(() => {
          if (!gate.mayRead(identity(id), topicOf(topic))) {
            throw new RefusedError(id, { kind: 'subscribe', about: topic }, `${id} may not read ${topic}`)
          }
          if (positions.has(topic)) return
          positions.set(topic, from === 'start' ? 0 : store.last())
          store.subscribe(id, topic, positions.get(topic)!)
        })
      },
      next: signal => until(() => {
        const [message] = [...positions].flatMap(([topic, after]) => store.nextFor(id, topic, after) ?? [])
          .sort((one, other) => one.seq - other.seq)
        if (message) positions.set(message.about, message.seq)
        return message
      }, signal),
      commit(...messages) {
        atomically(() => { for (const { about, seq } of messages) store.keepPosition(id, about, seq) })
      },
      publish: draft => send(draft),
      later(at, draft) {
        atomically(() => {
          mustSend(id, draft)
          store.schedule(at, id, draft)
        })
        armTimer()
      },
      ask: draft => send(draft, 'itself'),
      ended: (seq, signal) => until(() => question(seq).ending, signal),
      answer(seq, body) {
        return atomically(() => {
          const { message, put } = openQuestion(seq)
          const draft = { kind: 'answer', about: message.from, body }
          const mayAnswer = put.some(({ about }) => about === id) || gate.mayRead(identity(id), topicOf(put.at(-1)!.about))
          if (!mayAnswer) throw new RefusedError(id, draft, `${id} was not asked ${seq}`)
          return append({ ...draft, from: id, ends: seq })
        })
      },
      pass(seq, body) {
        return atomically(() => {
          const { message, put } = openQuestion(seq)
          const about = nextToAnswer(message.from, message, put.map(one => one.about))
          return append({ kind: message.kind, about, body, from: id, asks: seq })
        })
      },
      withdraw(seq) {
        return atomically(() => {
          if (openQuestion(seq).message.from !== id) throw new Error(`${id} did not ask ${seq}`)
          return append({ kind: 'withdrawn', about: id, from: id, ends: seq })
        })
      },
    }
  }

  const kernel: Kernel = {
    register(attributes) {
      return atomically(() => {
        const id = ++lastId
        describe(id, attributes)
        store.subscribe(id, id, 0)
        return kernel.consumer(id)
      })
    },
    consumer(id) {
      let consumer = consumers.get(id)
      if (!consumer) consumers.set(id, consumer = open(identity(id).id))
      return consumer
    },
    identity,
    describe: (id, changes) => describe(id, { ...identity(id).attributes, ...changes }),
    find: attributes => [...identities.values()].filter(one =>
      Object.entries(attributes).every(([name, value]) => one.attributes[name] === value)),
    readersOf: topic => store.readersOf(topic).map(identity),
    messages: about => store.messages(about),
    question,
    questions: ({ from, to, after = 0, open = false } = {}) => store.questions(from, after, open).map(question)
      .filter(({ put }) => to === undefined || put.at(-1)!.about === to),
    watch(told) {
      news.on('news', told)
      return () => news.off('news', told)
    },
    atomically,
    close() {
      news.removeAllListeners('news')
      cancelTimer?.()
      if (news.listenerCount('error')) news.emit('error', new Error('the kernel closed'))
      store.close()
    },
  }
  return kernel
}
