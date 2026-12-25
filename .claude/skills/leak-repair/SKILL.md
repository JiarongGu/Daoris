---
name: leak-repair
description: Use when a credential, machine path or private name is already committed, or a repository is about to be made public
---
# Repairing a leak that is already committed

Editing the file fixes the checkout and nothing else: the value is in every commit that carried it, in every path the
file ever had, and possibly in a commit message. A pushed leak has copies you no longer control. Report it at once; a
history rewrite is the owner's call.

## Before you start

- **Rotate first if it is a credential.** A scrubbed history does not un-disclose a token; revoke it, then clean up.
- **Take a backup you can restore from**: a bundle of every ref, kept outside the working tree. It contains the leak, so
  delete it, and any scratch file holding the old value, once the rewrite is verified.
- **Rewriting shared history breaks every clone.** Agree that before you start; anyone who merges instead of re-cloning
  brings the old objects back.
- **Decide: remove a path, or replace content.** Different operations, different commands. Replace when the file must
  still exist.
- A dirty working tree blocks the rewrite: commit or discard first, and remember that reverting a file throws away
  the uncommitted work it carried.

## Scrub all three surfaces

- **Blob contents**: the value itself.
- **Paths**: a file named after a private project leaks it whatever its bytes say, and a later rename leaves the old name.
- **Commit messages**: history too, and the half nobody reviews. Content and message replacement are usually separate
  options of the same tool; running one is easy to mistake for both.

Then expire the reflog and collect garbage. Until then the old objects are reachable and a scan keeps finding them.

## Prove it, then prove the proof

A scan that has never produced a hit is indistinguishable from one searching nothing. Plant a pattern you know is in
history and confirm the scan reports it from a blob and from a message. Then search every reachable object and message
for the token and require zero results: two independent checks, because the one you wrote may be wrong.

## After the rewrite, before the push

- The tool usually removes the remote. Re-add it deliberately; that makes an accidental push impossible until you looked.
- Tags were rewritten too and need pushing.
- Push the one branch you cleaned: a push of everything republishes a local branch still holding the old objects.
- The force push is the outward, irreversible step. Until it, the remote holds the original history. It is not one to
  take on someone's behalf.

## Traps

- An abbreviation survives a scrub of the full name: sweep for short forms and add each to `local/sensitive-patterns.txt`,
  which `node tools/names.ts` reads.
- A forge keeps its own copies (pull requests, forks, cached views). Assume disclosure and rotate.
- A full-history scan costs more as history grows: run it at moments (before going public, after a scrub), not per commit.
