// A turn in a room, run in a conversation with an agent of the role's maker.
import { Stopped, type Answer as Settled, type EndSession, type Line, type Option, type Reply, type RunTurn, type Turn } from '@daoris/character'
import {
  agentJournalSubmissionKey,
  agentSessionSendBodyFingerprint,
  getStructuredAgentSessionHost,
  NATIVE_CHAT_USAGE_LIMIT_CONTINUE_MESSAGE,
  readAgentSessionFailureFact,
  structuredAgentSessionRefusalLine,
  structuredAgentSessionSendBody,
  structuredAgentSessionSendTurn,
  structuredAgentSessionTurnFailure,
  structuredAgentSessionTurnFailureLine,
  structuredAgentSessionTurnReply,
  toolFilePath,
  withdrawUnsettledQueuedMessages,
  type Approval,
  type ConversationEvent,
  type Item,
  type ChildWork,
  type PermissionMode,
  type PromptOption,
  type Question,
  type Submission,
  type TurnState
} from '@daoris/refs/orca'
import { mkdirSync } from 'node:fs'
import { basename, join } from 'node:path'
import { callOf, nameOf } from './commands.ts'
import type { Conversations } from './conversations.ts'
import { cameToNothing, didWork, isAsked, takeRows, type OwnTurns } from './own-turns.ts'
import { askedAbout, type Asked } from './questions.ts'
import { isOwnCall } from './own-tools.ts'
import { isAboutOwnTool, type openTools } from './tools.ts'

/** An agent told to stop gets this long to say that it has. */
const STOPPING = 10_000
/** The room's own tools make way for the person's words for no longer than this. */
const YIELDING = 5_000
/** Orca notes that it passes words on just before it does. By then they are there. */
const ARRIVING = 250
/** A colleague who decides is given texts of up to this many characters whole. */
const READABLE = 20_000

/** What a window gets with a question for the person: whether words of their own are an answer to it too, or what leave is asked for. */
export type Detail = { kind: 'choice'; open: boolean } | ({ kind: 'leave' } & Leave)
type Leave = Asked & {
  /** Which of the options do not allow it. */
  refusals: string[]
  /** The file it is about, where it is about one. */
  file?: string | undefined
  tool?: string | undefined
  /** Why the agent may not do it without asking. */
  reason?: string | undefined
  /** What the maker shows of it, where the call is not certain. */
  shown?: string | null | undefined
}

/** One message to the agent. `given` is called when Orca passes it on, `reached` once the agent has it, and `missed` if it never
 *  will. `root` is there for Orca's own words, which have the agent go on: the turn that a limit ended. `itself` is there for what
 *  nobody told it: the turn it began by itself. */
type Told = { clientMessageId: string; fingerprint: string; here: boolean; root?: string; itself?: string; given?: (() => void) | undefined; reached(): void; missed(error: Error): void }

type At = { room: number; seat: number; session: string }
export type Writing = At & { text: string }
/** The maker's accounts are used up. `until` says when one has room again, where that is known. */
export type Waiting = At & { waits: { maker: string; until: number | null } | null }

type Rooms = {
  data: string
  conversations: Pick<Conversations, 'create' | 'send' | 'respond' | 'cancel' | 'cancelOutside' | 'subscribe' | 'goesOn' | 'onStatus' | 'accountOf' | 'setOptions' | 'takesPictures'>
  tools: ReturnType<typeof openTools>
  own: Pick<OwnTurns, 'rowsOf' | 'untaken' | 'call' | 'take' | 'told' | 'attend'>
  writing(what: Writing): void
  waiting(what: Waiting): void
}

export function runTurns({ data, conversations, tools, own, writing, waiting }: Rooms): RunTurn {
  return async (turn, hands) => {
    const itself = turn.resumed ? undefined : turn.begun
    // Whoever was at work there before has told of it with their own answer.
    if (itself !== undefined && (turn.session === undefined || !own.take(itself))) return {}
    const sessionId = turn.session ?? (await open(turn))
    // What an agent goes into by itself runs on what the conversation runs on.
    if (turn.session !== undefined && turn.begun === undefined) await conversations.setOptions(sessionId, { model: turn.model, effort: turn.effort, permission: turn.permissions as PermissionMode | undefined })
    /** Those that the agent is shown. The rest it is told where to find. */
    const picturesIn = (lines: readonly Line[]) => (conversations.takesPictures(turn.maker) ? lines.flatMap(({ files = [] }) => files.filter((file) => PICTURE.test(file))) : [])
    const spoken = (lines: readonly Line[]): string => {
      const shown = new Set(picturesIn(lines))
      return lines
        .map(({ from, to, text, files = [] }) => [`${from}${to ? ` (to ${to.join(', ')})` : ''}: ${text}`, ...files.map((file) => (shown.has(file) ? `[Shown with this: ${basename(file)}]` : `[A file that came with this: ${file}]`))].join('\n'))
        .join('\n\n')
    }
    const items = new Map<string, Item>()
    const submissions = new Map<string, Submission>()
    const asking = new Map<string, AbortController>()
    /** What it was told and has not answered yet, in order. */
    const told: Told[] = []
    /** What its answer comes to so far, by the turns of its own it took. */
    const answer = new Map<string, string>()
    let soFar = ''
    /** Those of them that it began by itself. */
    const itsOwn = new Set<string>()
    /** What it does outside every turn ends without a word. */
    let lookAgain: NodeJS.Timeout | undefined
    /** The turn that a limit ended, where the agent goes on by itself. `itemId` is the last that came of it: the same turn, or a
     *  later one on an account that was not signed in. `judge` asks whether it still goes on, and `leave` stops looking for when. */
    let limited: { root: string; itemId: string; judge(): void; leave(): void } | undefined
    /** What is told only once the agent is done with what a limit had kept it from. */
    let later: readonly Line[] = []
    /** What waits in Orca's queue and will not go out by itself, by its id. */
    let held: ReadonlySet<string> = new Set()
    /** While a message is being handed to Orca, or taken back from it, nothing can be said of where the turn stands. */
    let busy = 0
    let ended = false
    /** Settles when the agent is to wait for a colleague no longer, since the person has something to say to it. */
    let spokenTo = Promise.withResolvers<void>()
    /** Lets in what the person said, if nothing keeps it any more. */
    let letIn: ((late?: boolean) => void) | undefined
    const { promise: shown, resolve: show } = Promise.withResolvers<void>()
    const { promise: over, resolve, reject } = Promise.withResolvers<Reply>()
    // It may be over before anything waits for it.
    over.catch(() => {})
    const end = (how: Reply | Error) => {
      ended = true
      if (how instanceof Error) reject(how)
      else resolve(how)
    }

    const unsubscribe = await conversations.subscribe(sessionId, take)
    const release = tools.lend(sessionId, { turn, hands, spokenTo: () => spokenTo.promise })
    const onAbort = () => {
      if (!(turn.signal.reason instanceof Stopped)) return end(turn.signal.reason)
      const outside = lookAgain && told[0]?.itself
      const stopped = outside ? conversations.cancelOutside(sessionId, outside, [...asking.keys()].map((itemId) => items.get(itemId)!).filter(isAsked)) : conversations.cancel({ sessionId })
      stopped
        .then(() => (limited || outside) && end({ text: soFar }))
        .catch((error) => console.error('stopping an agent failed', error))
      setTimeout(() => end({ text: soFar }), STOPPING).unref()
    }
    const leave = own.attend(sessionId)
    try {
      // What Orca still holds of these words, since the agent was stopped or cut off before it had them, is told now and only
      // now. What somebody typed into the conversation itself stays where it is.
      const words = [...turn.lines.map((line) => spoken([line])), ...(turn.question ? [asked(turn.question)] : [])]
      if (turn.session !== undefined) await takeBack(({ body }) => words.some((one) => body.blocks.map(({ text }) => text).join('').includes(one)))
      turn.signal.throwIfAborted()
      turn.signal.addEventListener('abort', onAbort, { once: true })
      if (turn.unheard || itself !== undefined) await Promise.race([shown, over])
      if (itself !== undefined) {
        told.push(byItself(itself))
        listen()
        settle()
      } else if (!turn.unheard || !takeUp(turn.unheard)) tell(wordsFor(turn, spoken(turn.lines)), picturesIn(turn.lines), reached, missed)
      return await over
    } finally {
      ended = true
      clearTimeout(lookAgain)
      turn.signal.removeEventListener('abort', onAbort)
      for (const question of asking.values()) question.abort()
      letIn?.()
      for (const one of told) if (!one.here) one.missed(new Error('the turn was over before the agent had this'))
      limited?.leave()
      unsubscribe()
      release()
      leave(items)
    }

    function reached(): void {
      hands.session(sessionId)
      listen()
    }

    function listen(): void {
      hands.listen((lines) => new Promise((reached, missed) => speakInto(spoken(lines), picturesIn(lines), reached, missed)))
    }

    function missed(error: Error): void {
      if (!turn.signal.aborted) end(error)
    }

    /** After a restart Orca goes on by itself with what a limit had ended. Then the agent has the words and is told none of
     *  them again. */
    function takeUp(unheard: readonly Line[]): boolean {
      const rows = [...items.values()]
      const begin = rows.findLastIndex(({ body }) => body.kind === 'message' && body.role === 'user' && !isGoingOn(body))
      const turns = rows.slice(begin + 1).filter(({ body }) => body.kind === 'turn' && body.state !== 'running')
      const last = turns.at(-1)
      const root = turns.findLast(({ itemId }) => failureOf(rows, itemId) === LIMITED)
      if (!last || !root || (last !== root && failureOf(rows, last.itemId) !== SIGNED_OUT)) return false
      // Daoris was closed as Orca had just said so to it.
      const on = goneOn(last.itemId, root.itemId)
      if (on && !turnOf(placed(on))) return false
      for (const { itemId } of turns) answer.set(itemId, structuredAgentSessionTurnReply(rows, itemId).prose)
      soFar = wholeOf(answer)
      later = unheard
      if (!later.length) reached()
      hold(root.itemId, last.itemId, structuredAgentSessionTurnFailureLine(rows, last.itemId) ?? `${turn.maker} could not finish`, failureOf(rows, last.itemId))
      settle()
      return true
    }

    function takeBack(matches: Parameters<typeof withdrawUnsettledQueuedMessages>[2]['matches']) {
      return withdrawUnsettledQueuedMessages(getStructuredAgentSessionHost()!, sessionId, { matches })
    }

    function tell(text: string, pictures: readonly string[], reached: () => void, missed: (error: Error) => void, given?: () => void): void {
      if (ended || turn.signal.aborted) return missed(new Error('the turn is over'))
      busy++
      conversations
        .send({ sessionId, text, pictures })
        .then(({ clientMessageId }) => {
          const fingerprint = agentSessionSendBodyFingerprint(sessionId, structuredAgentSessionSendBody(text, pictures.map((path) => ({ path }))))
          told.push({ clientMessageId, fingerprint, here: false, given, reached, missed })
        })
        .catch(missed)
        .finally(() => {
          busy--
          limited?.judge()
          settle()
        })
    }

    function placed(one: Told): ReturnType<typeof structuredAgentSessionSendTurn> {
      const turnRow = (rows: readonly Item[], which: (row: Item, turn: TurnState) => boolean) => rows.flatMap((row) => (row.body.kind === 'turn' && which(row, row.body) ? { itemId: row.itemId, turn: row.body as TurnState } : [])).at(-1)
      if (one.itself !== undefined) {
        const found = turnRow(own.rowsOf(items), ({ itemId }) => itemId === one.itself)
        return found ? { kind: 'turn', ...found } : { kind: 'none' }
      }
      const rows = [...items.values()]
      const at = structuredAgentSessionSendTurn({ items: rows, submissions: [...submissions.values()] }, one)
      if (at.kind !== 'shared' || at.turn) return at
      // Orca meant it for the turn that was running, and says no more than that. The agent may have taken it up in the next, which
      // is named after what the agent calls it.
      const sent = [...submissions.values()]
      const { providerItemId } = sent.findLast(({ queuedMessageId }) => queuedMessageId === one.clientMessageId) ?? submissions.get(one.clientMessageId) ?? {}
      return { ...at, turn: providerItemId ? turnRow(rows, (_, { userItemId }) => userItemId === providerItemId) : undefined }
    }

    function byItself(itself: string): Told {
      itsOwn.add(itself)
      return { clientMessageId: '', fingerprint: '', here: true, itself, reached() {}, missed() {} }
    }

    /** An agent does one thing after another, so what it goes into by itself meanwhile comes before the words it has not taken yet.
     *  A colleague gets the answer to their question and nothing else: for the rest the seat takes a turn after this one. */
    function takeOwn(): void {
      if (limited || !(turn.question || told.length)) return
      for (const itself of own.untaken(own.rowsOf(items))) {
        if (turn.question) {
          own.call(turn.seat, sessionId, itself)
          continue
        }
        own.take(itself)
        const at = told.findIndex(({ here }) => !here)
        told.splice(at < 0 ? told.length : at, 0, byItself(itself))
      }
    }

    function turnOf(at: ReturnType<typeof placed>) {
      return at.kind === 'turn' ? at : at.kind === 'shared' ? at.turn : undefined
    }

    /** What Orca said to the agent to have it go on after that turn, once something came of it. */
    function goneOn(itemId: string, root: string): Told | undefined {
      const rows = [...items.values()]
      const since = rows.slice(rows.findIndex((row) => row.itemId === itemId) + 1 || rows.length)
      const words = new Set(since.flatMap(({ itemId, body }) => (isGoingOn(body) ? itemId : [])))
      return [...submissions.values()]
        .filter(({ clientMessageId }) => words.has(agentJournalSubmissionKey(clientMessageId)))
        .map(({ clientMessageId, payloadFingerprint }): Told => ({ clientMessageId, fingerprint: payloadFingerprint, here: true, root, reached() {}, missed() {} }))
        .find((one) => turnOf(placed(one)) || ['refused', 'none'].includes(placed(one).kind))
    }

    /** Whether the agent drops what it is doing to hear the person. Orca declares it of those it can only cancel. Claude it
     *  declares to be as Codex, whose words join the turn, yet it sends them to end the running step, and says so nowhere but
     *  where it sends them (`priority: 'now'` in its claude-structured-dispatch.ts). So Claude is named here. */
    function dropsItsWork(): boolean {
      const { adapter, agents } = getStructuredAgentSessionHost()!.deps
      return turn.maker === 'claude' || (adapter.steeringMode?.(sessionId) ?? agents.capabilities(turn.maker)?.steering) === 'queue'
    }

    /** The agent waits for no colleague until what this gives back is called. */
    function letOff(): () => void {
      const now = spokenTo
      now.resolve()
      return () => {
        if (spokenTo === now) spokenTo = Promise.withResolvers()
      }
    }

    /** An agent that goes on with its work reads the words at its next step. They have to be there by then, so it is let off
     *  waiting for a colleague only once it has been given them, and until it has read them. One that drops its work takes what
     *  it dropped for refused, so there the room's own tools come to an end first. */
    function speakInto(text: string, pictures: readonly string[], reached: () => void, missed: (error: Error) => void): void {
      let waitAgain = () => {}
      if (!dropsItsWork()) {
        let timer: NodeJS.Timeout | undefined
        const then = <How extends unknown[]>(tell: (...how: How) => void) => (...how: How) => {
          clearTimeout(timer)
          waitAgain()
          tell(...how)
        }
        return tell(text, pictures, then(reached), then(missed), () => {
          timer = setTimeout(() => {
            waitAgain = letOff()
            timer = setTimeout(waitAgain, YIELDING)
          }, ARRIVING)
        })
      }
      let forLeave = false
      const timer = setTimeout(() => letIn?.(true), YIELDING)
      letIn = (late = false) => {
        const rows = [...items.values()].map(({ body }) => body)
        const atWork = !ended && rows.some((body) => body.kind === 'tool-call' && body.state === 'running' && isOwnCall(body.name, body.input))
        if (atWork) {
          // Orca lets nothing in while the agent waits for leave, so that time does not count.
          const waited = forLeave
          forLeave = [...items.values()].some(isAsked)
          if (waited || forLeave) timer.refresh()
          if (forLeave || !late) return
        }
        clearTimeout(timer)
        letIn = undefined
        waitAgain()
        const cut = 'If this cuts off a question to a colleague or something you were remembering, nobody has refused it. Do it again.'
        tell(atWork ? `${cut}\n\n${text}` : text, pictures, reached, missed)
      }
      waitAgain = letOff()
      letIn()
    }

    /** The agent is done with all it had. What has not reached it is taken back and gets a turn of its own, unless Orca has let
     *  it go by now. So does what went into its turn too late to be read there. */
    async function pass(error?: Error): Promise<void> {
      if (!error && later.length && !turn.signal.aborted) {
        const lines = later
        later = []
        return tell(spoken(lines), picturesIn(lines), reached, missed)
      }
      if (told.length) {
        busy++
        const back = await takeBack(({ messageId }) => told.some((one) => one.clientMessageId === messageId))
        busy--
        if (ended) return
        const gone = new Set([...held, ...back.map(({ messageId }) => messageId)])
        for (const one of [...told]) {
          if (one.here || !(gone.has(one.clientMessageId) || turn.signal.aborted || placed(one).kind === 'none')) continue
          told.splice(told.indexOf(one), 1)
          one.missed(error ?? new Error('the turn was over before the agent had this'))
        }
      }
      // An agent that only took note of something by itself has nothing to tell.
      const isNothing = answer.size > 0 && [...answer].every(([itemId, words]) => !words && itsOwn.has(itemId) && !didWork(own.rowsOf(items), itemId))
      const text = isNothing ? undefined : wholeOf(answer)
      if (!told.length && !busy) return end(error ?? { text, choice: chosen([...answer.values()].at(-1) ?? '', turn.question?.options) })
      hands.answered(error?.message ?? text, error && true)
      answer.clear()
      soFar = ''
      settle()
    }

    /** Why the agent could not go on, and where it was not signed in, as whom the person has to sign in again. */
    function reasonOf(kind: string | undefined, line: string): string {
      const account = kind === SIGNED_OUT ? conversations.accountOf(sessionId) : undefined
      return account ? `Sign in to ${account} again: ${line}` : line
    }

    /** A limit ended the agent's turn, `root`. Orca goes on with it on the next account that has room, or when one has again, so
     *  it is not over, unless Orca says that it will not. The next account may not be signed in, and then Orca looks further:
     *  `itemId` is what came of that. */
    function hold(root: string, itemId: string, why: string, kind?: string): void {
      let said: number | null | undefined
      const say = (until: number | null) => {
        if (until !== said) waiting({ room: turn.room, seat: turn.seat, session: sessionId, waits: { maker: turn.maker, until: (said = until) } })
      }
      let unfollow = () => {}
      const here = (limited = {
        root,
        itemId,
        judge: () => void judge().catch(end),
        leave() {
          limited = undefined
          unfollow()
          if (said !== undefined) waiting({ room: turn.room, seat: turn.seat, session: sessionId, waits: null })
        }
      })
      async function judge(): Promise<void> {
        const goesOn = await conversations.goesOn(sessionId, root)
        if (limited !== here || ended || turn.signal.aborted || goesOn === 'now') return
        if (goesOn === 'later') return say(said ?? null)
        // Orca does not go on with it where the agent was told something since, and that stands for what the limit left
        // unanswered. While it is on its way nothing can be said yet: this is asked again once it is there.
        if (busy) return
        here.leave()
        if (told.length) return settle()
        const reason = reasonOf(kind, why)
        // Once this is told, nobody listens any more. Signed in to again, the account would have Orca go on all the same.
        await conversations.cancel({ sessionId }).catch((error) => console.error('an agent may go on by itself', error))
        if (turn.signal.aborted) return end({ text: soFar })
        await pass(new Error(reason))
      }
      unfollow = conversations.onStatus(({ sessionId: of, status, usageLimitContinue: wait }) => {
        if (of !== sessionId || limited !== here) return
        if (wait?.turnItemId !== root) {
          if (status !== 'idle') return
          if (said) say(null)
          return here.judge()
        }
        if (wait.state === 'scheduled') say(Math.min(wait.switchResetAt ?? Infinity, wait.continueAt ?? wait.resetsAt))
        else here.judge()
      })
      hands.sign(true)
      here.judge()
    }

    function take(event: ConversationEvent): void {
      if (event.type === 'end') return end(new Error('the conversation was closed'))
      takeRows(items, event)
      if ('page' in event) {
        submissions.clear()
        // Read once all of it is in.
        show()
      }
      const news = 'page' in event ? event.page : event.batch
      for (const submission of news.submissions) submissions.set(submission.clientMessageId, submission)
      if (event.queuedMessages !== undefined) {
        held = new Set(event.queuedMessages?.flatMap(({ messageId, state, paused, queuePaused }) => (state === 'returned' || paused || queuePaused ? messageId : [])))
      }
      hands.sign(limited !== undefined || [...items.values()].some(({ body }) => body.kind === 'tool-call' && body.state === 'running'))
      for (const item of news.items) {
        if (item.body.kind === 'approval' || item.body.kind === 'question') prompted(item, item.body)
      }
      // Somebody took the conversation back to before it, or it is only too long ago to be among the rows.
      if (limited && !items.has(limited.itemId)) limited.judge()
      letIn?.()
      settle()
    }

    /** Looks at the first of what the agent was told and has not dealt with: whether it has it, and what came of it. */
    function settle(): void {
      if (ended) return
      takeOwn()
      const given = new Set([...submissions.values()].flatMap(({ clientMessageId, queuedMessageId, handedOverAt }) => (handedOverAt ? [clientMessageId, queuedMessageId] : [])))
      for (const one of told) {
        if (!given.has(one.clientMessageId)) continue
        one.given?.()
        one.given = undefined
      }
      const rows = own.rowsOf(items)
      const running = [...items.values()].some(({ body }) => body.kind === 'turn' && body.state === 'running')
      if (limited) {
        // The agent goes on with Orca's own words to it, or with something it was told meanwhile. Those stand for what the limit
        // left unanswered.
        const on = goneOn(limited.itemId, limited.root)
        if (!on && !told.some((one) => turnOf(placed(one)))) return
        if (on) told.unshift(on)
        limited.leave()
      }
      const first = told[0]
      if (busy || !first) return
      const at = placed(first)
      const its = turnOf(at)
      const waits = at.kind === 'pending' || (at.kind === 'unsent' && !held.has(first.clientMessageId) && !turn.signal.aborted)
      const open = its ? its.turn.state === 'running' : waits || (at.kind === 'shared' && running)
      // What went into the same turn of the agent's. Once that is over, what is in its next has to wait until this answer is in
      // the room, or it would count as answered too.
      const together = its ? told.filter((one) => turnOf(placed(one))?.itemId === its.itemId) : at.kind === 'shared' ? [first] : []
      for (const one of open ? told.filter((one) => ['turn', 'shared'].includes(placed(one).kind)) : together) {
        if (!one.here) one.reached()
        one.here = true
      }
      if (its) answer.set(its.itemId, structuredAgentSessionTurnReply(rows, its.itemId).prose)
      const text = wholeOf(answer)
      if (text && text !== soFar) writing({ room: turn.room, seat: turn.seat, session: sessionId, text: (soFar = text) })
      clearTimeout(lookAgain)
      lookAgain = open && its && !items.has(its.itemId) ? setTimeout(settle, 500) : undefined
      if (open) return

      let why: string | undefined
      let kind: string | undefined
      told.splice(0, together.length)
      if (its) {
        own.told(its.itemId)
        // Ended only to take the words that come next, it is not over yet. Nor is it while what it was called on for is to come:
        // that is told together with what the agent did by itself before.
        if (told.length && (its.turn.steered || told.some((one) => one.reached === reached))) return settle()
        const cut = its.turn.state !== 'completed' && !its.turn.steered
        if (cut || its.turn.outcome === 'failure') {
          why = structuredAgentSessionTurnFailureLine(rows, its.itemId) ?? `${turn.maker} ${cut ? 'was cut short' : 'could not finish'}`
          kind = failureOf(rows, its.itemId)
          if (!turn.signal.aborted && kind === LIMITED) return hold(its.itemId, its.itemId, why)
          if (!turn.signal.aborted && kind === SIGNED_OUT && first.root) return hold(first.root, its.itemId, why, kind)
        }
      } else if (at.kind !== 'shared') {
        why = (at.kind === 'refused' && structuredAgentSessionRefusalLine(at.rejection, turn.maker)) || `${turn.maker} did not take the message`
        kind = at.kind === 'refused' ? readAgentSessionFailureFact(at.rejection)?.kind : undefined
        if (at.kind !== 'unsent') told.shift()!.missed(new Error(why))
        if (!turn.signal.aborted && kind === SIGNED_OUT && first.root) return hold(first.root, agentJournalSubmissionKey(first.clientMessageId), why, kind)
      }
      pass(why === undefined || turn.signal.aborted ? undefined : new Error(reasonOf(kind, why))).catch(end)
    }

    function prompted(item: Item, body: Approval | Question): void {
      if (body.resolution.state !== 'pending') return asking.get(item.itemId)?.abort()
      if (asking.has(item.itemId)) return
      const withdrawn = new AbortController()
      asking.set(item.itemId, withdrawn)
      const settled = body.kind === 'approval' ? approve({ ...item, body }, withdrawn.signal) : choose(body, withdrawn.signal)
      settled
        .then((fields) => conversations.respond(body.kind, { sessionId, itemId: item.itemId, expectedRevision: items.get(item.itemId)!.revision, ...fields }))
        .catch((error) => {
          if (!withdrawn.signal.aborted && !turn.signal.aborted) console.error('an answer did not reach the agent', error)
        })
    }

    async function approve(item: Item & { body: Approval }, signal: AbortSignal) {
      const { title, toolName, description, decisionReason: reason, detail: shown, options, personOnly, declineFeedback } = item.body
      const once = (intent: PromptOption['intent']) => options.find((option) => option.intent === intent)?.id
      // What these tools may do is decided where they are carried out.
      if (!personOnly && isAboutOwnTool(item, items.values())) return { optionId: once('allow_once') }
      const call = askedAbout(item, items.values())
      const what = call.command ?? description
      const refusals = options.filter(({ intent }) => !intent?.startsWith('allow')).map(({ id }) => id)
      const only = call.certain ? call.calls[0] : undefined
      const leave: Detail = { kind: 'leave', tool: toolName ?? only?.name, reason, ...call, file: toolFilePath(only?.input) ?? undefined, ...(call.certain ? {} : { shown }), refusals }
      const { choice, text } = await hands.raise(
        {
          text: what === undefined || what === title ? title : `${title} ${what}`,
          detail: leave,
          mark: item.itemId,
          options: options.map(({ id, label, intent }) => ({ id, label, ...(intent === 'allow_once' || intent === 'reject_once' ? {} : { lasting: true as const }) })),
          personOnly
        },
        signal
      )
      // Words instead of a choice are no permission.
      const optionId = choice ?? once('reject_once')
      return { optionId, ...(text && declineFeedback && optionId === once('reject_once') ? { feedback: text } : {}) }
    }

    async function choose({ question, questions, options, freeTextQuestionId }: Question, signal: AbortSignal) {
      const asked = questions ?? [{ id: 'q1', question, options, freeTextQuestionId }]
      const answers = []
      for (const one of asked) {
        const detail: Detail = { kind: 'choice', open: Boolean(one.freeTextQuestionId) }
        const wanted = { text: one.question, detail, ...(one.options.length ? { options: one.options.map(({ id, label }) => ({ id, label })) } : {}) }
        let settled: Settled
        // Where the agent takes only what it offered, words of one's own are no answer to it.
        do settled = await hands.raise(wanted, signal)
        while (settled.choice === undefined && !(settled.text && one.freeTextQuestionId))
        answers.push({ questionId: one.id, ...(settled.choice === undefined ? { optionIds: [], other: settled.text } : { optionIds: [settled.choice] }) })
      }
      return { answers }
    }
  }

  async function open({ maker, model, effort, folder, room, permissions }: Turn): Promise<string> {
    const workspace = folder ?? roomFolder(data, room)
    mkdirSync(workspace, { recursive: true })
    const { sessionId } = await conversations.create({ agent: maker, workspace, model, effort, ...(permissions === undefined ? {} : { permission: permissions as PermissionMode }) }, tools.tools)
    return sessionId
  }
}

/** Whoever comes next has a conversation of their own. In the one before nobody would see what the agent went into, or could stop it. */
export function endSessions({ conversations, own }: { conversations: Pick<Conversations, 'has' | 'end' | 'subscribe' | 'history'>; own: Pick<OwnTurns, 'isAtWork' | 'rowsOf' | 'untaken' | 'take' | 'attend'> }): EndSession {
  return async (sessionId) => {
    if (!conversations.has(sessionId)) return {}
    // The seat is not called on for it from here on.
    const giveBack = own.attend(sessionId)
    const items = new Map<string, Item>()
    let going: ChildWork[] = []
    const { promise: shown, resolve } = Promise.withResolvers<void>()
    let unsubscribe = () => {}
    try {
      unsubscribe = await conversations.subscribe(sessionId, (event) => {
        if (event.type !== 'end') {
          takeRows(items, event)
          if (event.backgroundTasks !== undefined) going = event.backgroundTasks?.children?.filter(({ state, settledAt }) => settledAt === undefined && state !== 'done' && state !== 'idle') ?? []
        }
        resolve()
      })
      await shown
      const cut = going.map((child) => nameOf(child, callOf(child, [...items.values()])))
      const wasAtWork = own.isAtWork(sessionId)
      await conversations.end(sessionId)
      const { items: all } = await conversations.history({ sessionId })
      const rows = own.rowsOf(new Map(all.map((item) => [item.itemId, item])))
      const its = own.untaken(rows).filter(own.take)
      // How the turn ended is not to be told from it: a stop can leave it as if it had been done.
      const isCut = wasAtWork || rows.some(({ itemId, body }) => its.includes(itemId) && body.kind === 'turn' && (body.state === 'running' || cameToNothing(body)))
      for (const { turnScope, body } of rows) {
        if (body.kind === 'tool-call' && body.state !== 'completed' && its.includes(turnScope?.turnItemId ?? '')) cut.push(String((body.input as { command?: string } | undefined)?.command ?? body.name))
      }
      return { text: its.map((itemId) => structuredAgentSessionTurnReply(rows, itemId).prose).filter(Boolean).join('\n\n'), ended: isCut || cut.length ? [...new Set(cut)] : undefined }
    } catch (error) {
      giveBack(items)
      throw error
    } finally {
      unsubscribe()
    }
  }
}

/** What an agent can be shown. Anything else it opens itself. */
const PICTURE = /\.(png|jpe?g|gif|webp)$/i

/** Where the work of a room goes that belongs to no project, or to one without a folder. */
export const roomFolder = (data: string, room: number): string => join(data, 'rooms', String(room))

/** The two reasons why Orca goes on with an agent on another account. */
const LIMITED = 'usageLimitReached'
const SIGNED_OUT = 'notSignedIn'
const failureOf = (rows: readonly Item[], turnItemId: string): string | undefined => structuredAgentSessionTurnFailure(rows, turnItemId)?.kind
/** Whether it is what Orca says to an agent to have it go on after that. */
const isGoingOn = (body: Item['body']): boolean => body.kind === 'message' && body.blocks[0]?.text === NATIVE_CHAT_USAGE_LIMIT_CONTINUE_MESSAGE

const wholeOf = (answer: Iterable<readonly [unknown, string]>): string => [...answer].map(([, words]) => words).filter(Boolean).join('\n\n')

function wordsFor({ session, instructions, remembered, resumed, begun, question }: Turn, spoken: string): string {
  return [
    session === undefined && instructions,
    resumed && `Daoris was closed in the middle of ${begun === undefined ? 'what follows' : 'what you were doing by yourself'}. Go on where you stopped, and do nothing again that is done.`,
    remembered.length > 0 && `What you remember, each with its number:\n${remembered.map(({ id, text }) => `[${id}] ${text}`).join('\n')}`,
    spoken,
    question && asked(question)
  ].filter(Boolean).join('\n\n')
}

function asked({ from, text, options, detail }: NonNullable<Turn['question']>): string {
  const words = `${from} asks you: ${text}`
  if (!options) return words
  const open = options.filter(({ lasting }) => !lasting).map(({ label }) => label)
  const decide = `This is yours to decide. Begin with a line that is nothing but one of these: ${open.join(' / ')}. Then say why. If the person should decide it, say why without such a line.`
  const about = detail as Detail | undefined
  return [words, ...(about?.kind === 'leave' ? inFull(about) : []), decide].join('\n\n')
}

/** All that leave is asked for, in words. A text too long to read is cut where it stands, and says so. */
function inFull({ reason, certain, calls, shown }: Leave): string[] {
  const readable = (_: string, value: unknown) =>
    typeof value === 'string' && value.length > READABLE
      ? `${value.slice(0, READABLE)}\n[Cut here, after ${READABLE} of ${value.length} characters. The person is shown all of it: if the rest matters, leave it to them.]`
      : value
  return [
    reason && `Why it has to ask: ${reason}`,
    shown && String(readable('', shown)),
    !certain && calls.length > 0 && 'Its maker does not say which call this is about. These are under way:',
    ...calls.map(({ name, input }) => `${name} ${JSON.stringify(input, readable, 2)}`)
  ].filter((part): part is string => Boolean(part))
}

/** The option the first line names, and only if it says nothing else. */
function chosen(text: string, options: readonly Option[] | undefined): string | undefined {
  const plain = (words: string) => words.replace(/[*_`"'.。:：]/g, '').trim().toLowerCase()
  const first = plain(text.trim().split('\n', 1)[0]!)
  return options?.find(({ id, label }) => plain(label) === first || plain(id) === first)?.id
}
