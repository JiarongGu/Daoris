/*!
 * Orca, https://github.com/stablyai/orca
 * Copyright (c) 2026 Lovecast Inc.
 * MIT License, in full in refs/orca/LICENSE, and in licenses/orca.txt of every build.
 * Used by reference at the commit pinned in refs/: nothing of it is copied or changed.
 */

// Only what runs in a page: it asks nothing of Node or Electron.

/** What kind of thing a tool call does, whichever maker names it. */
export { nativeChatToolCategory } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-icon'
/** Whether a tool of this name runs commands, whichever maker names it. */
export { isCommandToolName } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-activity'
/** Whether a call only puts a question to the person, which stands for itself in the conversation. */
export { isAskUserQuestionTool } from '../../../refs/orca/src/shared/agent-status/lifecycle/agent-question-answered-intent'
/** Whether a row only says that somebody asked for a stop. */
export { isStructuredAgentSessionStopNote } from '../../../refs/orca/src/shared/agent-session/view/structured-agent-session-stop-note-identity'
/** The files a finished call changed, line by line. */
export { editFilesFromToolPair } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-edit-normalize'
export { nativeChatEditFilePatchText } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-edit-cards'
/** The steps an agent keeps for itself, from a call that tells all of them. */
export { nativeChatTaskListTool, normalizeNativeChatTaskList } from '../../../refs/orca/src/shared/native-chat/input/task-lists/native-chat-task-list'
/** The file or the command a call is about, and what it was given out of the text some makers wrap it in. */
export { normalizeToolInput, toolFilePath, toolInputCommand } from '../../../refs/orca/src/shared/native-chat/tools/native-chat-tool-summary'
