// What Daoris relies on in ../src/orca-tools.ts, written by hand so a type check never reads refs/.

/** Null for a tool nobody has sorted yet. */
export declare function nativeChatToolCategory(name: string, server?: undefined, input?: unknown):
  | 'read' | 'search' | 'listFiles' | 'unknown' | 'fileChange' | 'webSearch' | 'browser' | 'mcpToolCall' | 'subAgentActivity' | 'todoList' | 'other' | null

export declare function isCommandToolName(name: string): boolean
export declare function isAskUserQuestionTool(name: string | undefined): boolean
export declare function isStructuredAgentSessionStopNote(itemId: string): boolean

export type EditLine = { kind: 'context' | 'add' | 'del' | 'gap'; text: string; oldLineNumber: number | null; newLineNumber: number | null }
export type EditFile = { path: string; changeKind: 'added' | 'deleted' | 'edited' | 'renamed'; lines: EditLine[]; added: number; removed: number; truncated: boolean }
/** Null for a call that changed no file, or has not yet. */
export declare function editFilesFromToolPair(call: {
  name: string
  input: unknown
  state?: 'running' | 'completed' | 'failed'
  result?: { output?: string; isError?: boolean; editPatch?: unknown }
}): EditFile[] | null
export declare function nativeChatEditFilePatchText(lines: readonly EditLine[]): string

/** Null for a tool that keeps no steps. */
export declare function nativeChatTaskListTool(name: string): string | null
export declare function normalizeNativeChatTaskList(name: string, input: unknown): { tasks: { content: string; activeForm?: string; status: 'pending' | 'in_progress' | 'completed' | 'skipped' | 'failed' }[] } | null

export declare function normalizeToolInput(input: unknown): unknown
export declare function toolFilePath(input: unknown): string | null
export declare function toolInputCommand(input: unknown): string | null
