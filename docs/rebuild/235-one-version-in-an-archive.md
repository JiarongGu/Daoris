# 235. One Shenora version in an archive

Somebody who opens [the archive](232-desktop-distribution.md) gets a desktop and a page that were made for each other. Both
stand on Shenora, one through NuGet and one through npm, and each can be replaced without the other. A trial of a Shenora
candidate ended with a newer page on the old desktop. The command had reported success, and the window opened.

## What is compared

`src/Rebuild.props` declares the version (`ShenoraVersion`), for a release and for a trial alike. Everything else is
found and must equal it. [One function](../../tools/shenora-version.ts) compares, and says every place that differs.

|Found in|What it tells|Who asks|
|---|---|---|
|`package-lock.json` of the page|The `@shenora/react` an install brings, also when `package.json` names a file|The checks and the archive command|
|`node_modules/@shenora/react`|The package that goes into the page|The archive command|
|`Daoris.deps.json` of the unpacked archive|Each Shenora package the publish resolved|The archive command|

The checks stay with tracked files, since [a green verdict is kept](00-loop-kit.md) for the content it read. They also
want the lock to be made for the `package.json` beside it.

[The archive command](../../tools/desktop.ts) compares the page before it builds and everything once it has unpacked
its own archive. A difference ends it with the versions named and nothing in the output folder. Nothing was added
to the desktop's start.

## What could still have passed

- **A page built earlier.** The built page carries no version, so it is judged by the install it came from. The
  [desktop's build](../../src/Daoris.Desktop/Daoris.Desktop.csproj) kept a finished page as long as the tracked files stood still, and
  `npm install --no-save` changes none of them. After going back to the right package the page of the other one would have shipped. The
  build now also follows the lock npm writes inside `node_modules` at each install.
- **A commit that is not this tree's.** The trial's tree was unpacked inside an ignored folder of a checkout. Git answered
  for that checkout and the assemblies were stamped with its commit. The stamp now needs the tree to be the top of its own checkout.
- **A version written by hand.** The [dependency list](../desktop-notices.md) in the archive points to `Daoris.deps.json` for Shenora,
  as it does to another file for the .NET runtime.

## Try a candidate

Work in a tree of its own and do not commit these changes. The repository pins published packages.

1. Set `ShenoraVersion` in `src/Rebuild.props` to the candidate and give NuGet its folder in a `nuget.config`.
2. In `src/Daoris.Page`, run `npm install <the candidate's shenora-react .tgz>`.
3. Run `node tools/desktop.ts <version> <output folder>` as for any archive.

A `ShenoraVersion` passed only on a command line or in a response file is not a declaration, and the archive is refused.
A release changes the props and the page's package together, as before.

`node tools/shenora-version.ts <tree> <unpacked archive>` judges an archive that already exists against the tree it came
from, with that tree's packages still installed.

## What was run

The two archives of the trial went through the whole command again, with a stand-in for `dotnet publish` that laid down
their files. In a tree that declares the candidate the right one was written, with its host opened from the unpacked
copy. The other was refused for its three packages at 0.25.0. [The tests](../../tools/rebuild/shenora-version.test.ts) keep the same two
cases on small files. No client was built for this and no window was opened.

The comparison goes by version. Two builds of a candidate under one version look the same to it. Unpacking over a
desktop that is still open can also mix two versions, and [the start guide](../Start.md) asks for a new folder.
