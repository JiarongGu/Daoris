// What Daoris relies on in ../src/deepseek-harness.ts, written by hand so a type check never reads refs/.
import type { Readable, Writable } from 'node:stream'

export declare class JsonRpcLineTransport {
  constructor(input: Readable, output: Writable)
  start(): void
  close(): void
  onRequest(handler: (method: string, params: Record<string, unknown>) => Promise<unknown>): void
  onNotification(handler: (method: string, params: Record<string, unknown>) => void): void
  request(method: string, params: object, signal?: AbortSignal): Promise<unknown>
  notify(method: string, params?: object): void
  flush(): Promise<void>
}
