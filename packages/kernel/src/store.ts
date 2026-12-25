import { DatabaseSync, type SQLInputValue, type StatementSync } from 'node:sqlite'
import type { Attributes, Draft, Id, Identity, Message } from './types.ts'

const VERSION = 1

const SCHEMA = `
  CREATE TABLE messages (
    seq INTEGER PRIMARY KEY, at INTEGER NOT NULL, sender INTEGER NOT NULL, about INTEGER NOT NULL,
    kind TEXT NOT NULL, body TEXT NOT NULL, re INTEGER, key TEXT, asks INTEGER, ends INTEGER UNIQUE, refused TEXT,
    UNIQUE (sender, key)
  ) STRICT;
  CREATE INDEX messages_about ON messages (about, seq);
  CREATE INDEX messages_asks ON messages (asks) WHERE asks IS NOT NULL;
  CREATE TABLE identities (
    version INTEGER PRIMARY KEY, id INTEGER NOT NULL, at INTEGER NOT NULL, attributes TEXT NOT NULL
  ) STRICT;
  CREATE TRIGGER messages_kept BEFORE UPDATE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
  CREATE TRIGGER messages_stay BEFORE DELETE ON messages BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
  CREATE TRIGGER identities_kept BEFORE UPDATE ON identities BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;
  CREATE TRIGGER identities_stay BEFORE DELETE ON identities BEGIN SELECT RAISE(ABORT, 'the record is append-only'); END;

  CREATE TABLE subscriptions (
    consumer INTEGER NOT NULL, topic INTEGER NOT NULL, after INTEGER NOT NULL, PRIMARY KEY (consumer, topic)
  ) STRICT, WITHOUT ROWID;
  CREATE TABLE timers (id INTEGER PRIMARY KEY, at INTEGER NOT NULL, sender INTEGER NOT NULL, draft TEXT NOT NULL) STRICT;
`

export interface Entry extends Draft {
  at: number
  from: Id
  about: Id
  asks?: number | 'itself'
  ends?: number
  refused?: string
}

type Row = Record<string, string | number | null>

export class Store {
  readonly #db: DatabaseSync
  readonly #statements = new Map<string, StatementSync>()

  constructor(file: string) {
    this.#db = new DatabaseSync(file)
    try {
      this.#db.exec('PRAGMA locking_mode = EXCLUSIVE; PRAGMA journal_mode = WAL; PRAGMA synchronous = FULL;')
      const version = this.#db.prepare('PRAGMA user_version').get()?.user_version
      if (version === 0) this.#db.exec(`BEGIN; ${SCHEMA} PRAGMA user_version = ${VERSION}; COMMIT;`)
      else if (version !== VERSION) throw new Error(`${file} was written by another build (record ${version}, this one reads ${VERSION})`)
    } catch (error) {
      this.#db.close()
      throw error
    }
  }

  begin(): void { this.#db.exec('BEGIN IMMEDIATE') }
  commit(): void { this.#db.exec('COMMIT') }
  rollback(): void { if (this.#db.isTransaction) this.#db.exec('ROLLBACK') }
  close(): void { this.#db.close() }

  append({ at, from, about, kind, body, re, key, asks, ends, refused }: Entry): Message {
    const seq = this.last() + 1
    this.#run('INSERT INTO messages VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)', seq, at, from, about, kind,
      JSON.stringify(body ?? null), re ?? null, key ?? null, asks === 'itself' ? seq : asks ?? null, ends ?? null, refused ?? null)
    return this.message(seq)!
  }

  message(seq: number): Message | undefined {
    return this.#messages('SELECT * FROM messages WHERE seq = ?', seq)[0]
  }

  sentAs(from: Id, key: string): Message | undefined {
    return this.#messages('SELECT * FROM messages WHERE sender = ? AND key = ?', from, key)[0]
  }

  messages(about?: Id): Message[] {
    return about === undefined
      ? this.#messages('SELECT * FROM messages ORDER BY seq')
      : this.#messages('SELECT * FROM messages WHERE about = ? ORDER BY seq', about)
  }

  asked(question: number): Message[] {
    return this.#messages('SELECT * FROM messages WHERE asks = ? ORDER BY seq', question)
  }

  ending(question: number): Message | undefined {
    return this.#messages('SELECT * FROM messages WHERE ends = ?', question)[0]
  }

  questions(from: Id | undefined, after: number, open: boolean): number[] {
    return this.#all(`SELECT seq FROM messages AS q INDEXED BY messages_asks WHERE asks = seq AND seq > ? AND (? IS NULL OR sender = ?)
      AND (? = 0 OR NOT EXISTS (SELECT 1 FROM messages WHERE ends = q.seq)) ORDER BY seq`,
    after, from ?? null, from ?? null, Number(open)).map(row => row.seq as number)
  }

  identities(): Identity[] {
    return this.#all('SELECT id, attributes, max(version) FROM identities GROUP BY id ORDER BY id')
      .map(row => ({ id: row.id as Id, attributes: JSON.parse(row.attributes as string) as Attributes }))
  }

  describe(id: Id, at: number, attributes: Attributes): void {
    this.#run('INSERT INTO identities (id, at, attributes) VALUES (?, ?, ?)', id, at, JSON.stringify(attributes))
  }

  last(): number {
    return this.#one('SELECT coalesce(max(seq), 0) AS seq FROM messages')!.seq as number
  }

  subscribe(consumer: Id, topic: Id, after: number): void {
    this.#run('INSERT INTO subscriptions VALUES (?, ?, ?)', consumer, topic, after)
  }

  keepPosition(consumer: Id, topic: Id, after: number): void {
    this.#run('UPDATE subscriptions SET after = max(after, ?) WHERE consumer = ? AND topic = ?', after, consumer, topic)
  }

  positions(consumer: Id): Map<Id, number> {
    return new Map(this.#all('SELECT topic, after FROM subscriptions WHERE consumer = ?', consumer).map(row => [row.topic as Id, row.after as number]))
  }

  readersOf(topic: Id): Id[] {
    return this.#all('SELECT consumer FROM subscriptions WHERE topic = ? ORDER BY consumer', topic).map(row => row.consumer as Id)
  }

  nextFor(consumer: Id, topic: Id, after: number): Message | undefined {
    return this.#messages(`SELECT * FROM messages INDEXED BY messages_about WHERE about = ? AND seq > ? AND refused IS NULL AND ends IS NULL
      AND (sender <> ? OR about = ?) ORDER BY seq LIMIT 1`, topic, after, consumer, consumer)[0]
  }

  schedule(at: number, from: Id, draft: Draft): void {
    this.#run('INSERT INTO timers (at, sender, draft) VALUES (?, ?, ?)', at, from, JSON.stringify(draft))
  }

  nextTimer(): { id: number; at: number; from: Id; draft: Draft } | undefined {
    const row = this.#one('SELECT * FROM timers ORDER BY at, id LIMIT 1')
    return row && { id: row.id as number, at: row.at as number, from: row.sender as Id, draft: JSON.parse(row.draft as string) as Draft }
  }

  unschedule(id: number): void {
    this.#run('DELETE FROM timers WHERE id = ?', id)
  }

  #prepared(sql: string): StatementSync {
    let statement = this.#statements.get(sql)
    if (!statement) this.#statements.set(sql, statement = this.#db.prepare(sql))
    return statement
  }

  #run(sql: string, ...values: SQLInputValue[]): void { this.#prepared(sql).run(...values) }
  #all(sql: string, ...values: SQLInputValue[]): Row[] { return this.#prepared(sql).all(...values) as Row[] }
  #one(sql: string, ...values: SQLInputValue[]): Row | undefined { return this.#prepared(sql).get(...values) as Row | undefined }
  #messages(sql: string, ...values: SQLInputValue[]): Message[] { return this.#all(sql, ...values).map(toMessage) }
}

function toMessage({ sender, body, ...row }: Row): Message {
  const present = Object.entries(row).filter(([, value]) => value !== null)
  return { ...Object.fromEntries(present), from: sender, body: JSON.parse(body as string) as unknown } as unknown as Message
}
