# 232. Carrying the desktop to another machine

A person should be able to open Daoris without a development checkout and continue work after
changing the program. They may start with a question and two companions, with no registered project.
This rehearsal covers a Windows x64 zip. The [start guide](../Start.md) travels with it.

## Make the archive

On Windows with the .NET 10 SDK and Node 26, run these from the root of the checkout.

```powershell
npm ci --prefix src/Daoris.Page
node tools/desktop.ts 0.0.1-preview.1
```

The version is supplied by the caller. The build stamps the revision in the assemblies for a clean
checkout. Uncommitted work, a copy inside another checkout or an unavailable Git gives the usual development stamp. Use a separate
output folder to keep another build with the same version. The command
leaves a zip and a SHA-256 checksum in `publish/` or in the folder given as a second argument. It
does not change the version of any published library or create a release tag.

The development build copies the page after compilation. The first self-contained publish contained
both executables and the runtime but left the page behind. The [desktop project](../../src/Daoris.Desktop/Daoris.Desktop.csproj)
now gives the SDK the files under the target directory's `page` as publish items. This works with a
fresh build and when publishing an existing build. It avoids running Vite a second time. The web view
serves those files from its own origin. There is no development server in the distribution.

The page and the desktop must hold the Shenora version the tree declares. The command
[compares what was installed and what it unpacked](235-one-version-in-an-archive.md) and writes no archive when they differ.

[The command](../../tools/desktop.ts) stages a new folder each time so that files from a previous
version cannot get into a smaller replacement. It uses Windows tar to archive and unpack. It checks
the extracted page and the files it references, the runtime, the start guide and notices, then opens
a separate data folder with the command-line host from the extracted copy. The desktop needs the
WebView2 Runtime. An agent that uses a separate program still needs that program.
[A first start](233-first-start.md) says what the person meets when the runtime or a file is missing.

The [dependency list](../desktop-notices.md) belongs to the desktop. The WSL package continues
to carry its own [Orca attribution](../../THIRD-PARTY-NOTICES.md). The runtime and libgit2 notices
come from the packages the build resolved.

## Open existing work

The desktop can ask about an earlier record before creating the browser profile. A version read must
leave both the record and its lock alone. The ordinary start still handles a current, busy or damaged
record. The desktop asks before copying an earlier one and calls the same [import](227-bringing-an-earlier-home.md)
as the console. The import dialog and the following window share the UI thread. The window must still
be able to receive a posted callback after the dialog closes.

The default destination is beside the original, with the new record number appended. If the name
is taken the import uses another number as well. The report in `imported.txt` starts with the source
folders, one per line, then a blank line and the summary. Keep that file with the record. For an
earlier or missing original, both entry points look for the newest completed copy whose report
names the original. A similarly named folder alone tells us nothing. Removing an unrelated older
folder must not hide the copy. The ordinary start does not scan the parent of a current record.

## Rehearse the changeover

1. Unpack in a new folder whose name includes spaces and non-ASCII text. Open `Daoris.exe` with
   a fresh data folder. Check the page without any development server and close the window.
2. Close the previous program. On a copy of a home of the same record format, open the new program.
   Check the conversation, its participants and their answers. No new request should be sent.
3. For an earlier record format, keep the source and [import into a fresh home](227-bringing-an-earlier-home.md).
   Check what came along and read any omissions before using it. Retain the matching previous program
   and data while evaluating the new copy.

This covers the local distribution. Signing, public delivery, an installer, the person's own
adoption and the remaining [window runs](../../ROADMAP.md) are separate work.
