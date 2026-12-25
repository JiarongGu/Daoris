---
name: file-tools
description: Use when you are about to edit files through the shell, a script or a bulk replacement, or to run a destructive command
---
# Use the file tools, and wait for the approval a command asks for

Read, search and edit with the dedicated tools, never a script or a console redirection. When a command asks for
approval, wait for the answer instead of sending it through a channel that does not ask.

## Why

- **A scripted edit fails silently.** Its text passes through another language's escaping, and a pattern that stops
  matching changes nothing and reports nothing. The file tool refuses an edit it cannot place; the script exits zero.
- **A console redirection rewrites the text.** A console whose encoding is not UTF-8 turns every character outside its
  code page into something else, and the file looks right until a reader meets the damage.
- **A region found by offsets is a guess**: the offsets were true of the file you read, not of the file when the edit
  lands.
- **An approval prompt is a safety control.** Sending the same command through a channel that does not prompt
  circumvents the control instead of answering it.

## How to apply

- Keep the shell for builds, tests, version control and running programs.
- A bulk edit that must be scripted asserts how many places it changed and fails when the count differs.
- Delete only the text you matched, never a region found by offsets.
- Where a harness has no file tools, its shell's read-only commands read and a program's file API writes.
- A destructive command (a recursive delete, a hard reset, a force push, a skipped hook, a killed process) deserves a
  pause exactly where it no longer prompts.
- If a prompt is wrong, change the policy openly.
