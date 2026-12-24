# 201. Signing in another account

Somebody uses a maker's program on their computer and has a second subscription, for work or shared with a friend.
They want both in Daoris. They should press **Add account**, sign in on the page that opens and be done, and the
program they had before should still be signed in as it was. This serves goals 1, 4, 5, 6 and 8 of
[the purpose](../purpose.md).

An account with no home written down uses [the sign-in that is already there](197-independent-desktop.md). That is right for
the first one. For the second it was a trap: the form asked only for a name, and signing in on it changed the person's own
program to the other account. The way out was to know what an account home is and to choose an empty folder by hand.

## Whose sign-in it is

The form asks this in words, and the folder follows from the answer:

| Choice | What is written | Signing in changes the maker's own program |
| --- | --- | --- |
| **Use the sign-in on this computer** | No home | Yes, and the form and the button say so |
| **Sign in to another account** | A new folder of Daoris's own | No |
| A chosen folder, under **More options** | That folder | Only if it is the maker's own |

- The first account of a maker opens on the first choice, any later one on the second. Both stay open to change, and no
  number of accounts is refused. A name is filled in, so adding is one press.
- The folder is `accounts/<maker>/<8 characters>` in the home of Daoris. For an account
  [at another system](102-execution.md) it is beside the usual one there, such as `~/.codex-1f0c22ab`. The characters are new each
  time, so an account named like a removed one never opens what that one left behind.
- **Sign in again** on a shared sign-in first asks, names what changes outside Daoris, and offers a separate account there.
- Removing an account names the folder its sign-in stays in. Daoris deletes no credentials.
- Settings hold the same `name`, `env` and `site` as before. Nothing has to be converted.

## From the press to the account

**Add and sign in** saves the account and starts its sign-in. The account's card then shows one step at a time:

| Step | What the person sees | What they can do |
| --- | --- | --- |
| Starting | The sign-in is being opened | Cancel |
| Waiting | The page, the code if there is one, the time left | Open the page, copy its link, hand something back, ask for a new link, change to a code or back, cancel |
| Reading | The maker has accepted it and the account is being read | Cancel |
| Ready | Who is signed in, and what is left of the allowance | |
| Not finished | Why, in place | Try again, or sign in by a code |

- **A link for another browser window.** A browser that is signed in to the first account picks it again without asking.
  With a second account in the list, the card says to copy the link into a private window.
- **What the page hands back.** One page ends at [an address that may not open](102-execution.md#signing-in). Another shows a code to
  copy. Each has a field with a sentence saying when it is needed. The code is held only by that field and the program's
  input. It is one piece, so a copied sentence is refused at once and the sign-in goes on.
- **The wrong person.** If the same address is already signed in under an earlier account, the later one says so, because they may
  share one allowance. If signing in again brought another person, the account names both. An account that was signed out names
  who was there.
- **A program that is missing** offers **Check again**. Signing in would fail the same way.
- The keyboard goes to the button for the page when it appears, unless the person is busy elsewhere.

## The rules underneath

These are [AccountBook](../../src/Packages/Daoris.Accounts/AccountBook.Checks.cs)'s, so they hold in [any host](145-accounts.md):

- A new account is checked as soon as it is saved. Pressing `login` during that check used to be refused. It now ends the check
  and starts after it. The two never run in one folder together.
- `login` naming the `operation` of a waiting sign-in replaces it. That is how a new link and the change to a code work.
  Without the name it is refused, so a double press starts one. Once the maker has accepted a sign-in it can no longer
  be replaced.
- An operation that was replaced or cancelled writes nothing more to the account.
- A sign-in that ran out of time says that, and no longer that the provider did not answer.
- Only folders under the host's `PersonPrograms.Separate` and the usual ones are made. A folder a person chose has to exist.

## What a driver adds

`SignInPrompt.Pastes` says that the page may show a code. The driver then waits for `AccountProcess.PastedAsync` and writes each
code to its program's input. `Authenticated` marks the change from waiting to reading. A driver that does neither works as before
and shows no field.

## Taken from others

Orca at `3e8ba6e3bf3` keeps a home for each added account and separates the system's own sign-in from those it manages. Claude Code [documents](https://code.claude.com/docs/en/authentication) that its
page may show a code to paste where it cannot return by itself. In Daoris both kinds of account stay in one list, and the difference is a
sentence on the card.

## What ran

The gallery and test drivers completed a sign-in. The native Claude driver and the example ACP extension now
accept a code. [The desktop check](203-browser-sign-in.md) distinguishes the parts tested with real programs
from those still waiting for a person.
