// Stands in for `node:os` in Orca's code for Codex. That code always takes the folder `.codex` in the home folder for the
// account of its own that every other one shares its conversations with, and offers no setting for it. The host says here
// which folder that is, so that the person's own Codex is left alone until they say it may be used.
import { homedir as home } from 'node:os'
export * from 'node:os'

export const homedir = (): string => process.env.DAORIS_CODEX_PARENT || home()
