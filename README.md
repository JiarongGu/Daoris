# ![logo](docs/assets/daoris-logo.svg) 道衍（Daoris）

道衍是一个桌面程序：很多家的 AI agent 在这里替一个人干活，也互相协作，做这个人的任何项目。人用平常话说要什么，agent 自己分工、互相检查，只有人才能定的事才来问他。完整的目的在 [docs/purpose.md](docs/purpose.md)。

> **In English.** Daoris is where AI agents from many makers work for one person, and work together, on any of that person's projects
> ([purpose](docs/purpose.md)). It has just been rebuilt on Electron and Node, and signing in from its window has yet to be tried with real accounts. The earlier C# version is at the tag `archive/dotnet`.

## 现在做到哪

**差真账号的一遍。** 道衍刚从 C# 改成 Electron 加 Node。打开[窗口](apps/desktop/README.md)，登录账号，用自己的话交代一件事：一家的 agent 做，另一家的检查，只有人才能定的问一次，做出来的文件在窗口里看。中间关掉再打开，接着做。这一遍在打包好的窗口里用替身程序走通了。用真账号只走过前一版，两位都是 Claude，登录没有在窗口里做，所以先不当日常工具用。[后台](apps/host/README.md)用真账号也只跑过 Claude。接下来做什么、怎么算做完，见[路线](ROADMAP.md)。

## 构建

需要 Node 26 和 git。目前只在 Windows 上打包，后台第一次打包还要 Visual Studio 的 C++ 工具和 Python。

```sh
npm run refs                           # 取回引用的两个仓库，约 180 MB
npm ci
npm run dev -w @daoris/desktop         # 打开窗口
npm run package -w @daoris/desktop     # 打包成 apps/desktop/dist/win-unpacked/Daoris.exe
npm run typecheck
npm run browser -w @daoris/ui          # 组件库的测试要的浏览器，装一次
npm test
```

维护者提交前运行 `npm run check`。它比 `typecheck` 和 `test` 多查一遍私有名字，要用一份不公开的名单，没有名单就过不了。

## 用了谁的代码

底子引用 [Orca](https://github.com/stablyai/orca) 和 [DeepSeek harness](https://github.com/deepseek-ai/deepseek-harness)，都是 MIT，按锁定的版本以子模块带进来，不复制也不改。[哪个系统用哪一家的](packages/refs/systems.md)有一张表。现有的桌面照着这两家的做法搭，见[桌面的说明](apps/desktop/README.md)。声明在 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 文档

- [目的](docs/purpose.md)：道衍为什么做，十一条目标
- [路线](ROADMAP.md)：手上几块，怎么算做完
- [决定](docs/decisions.md)：现在成立的
- [Orca 索引](docs/orca.md)：要做的事，Orca 在哪儿做过
- [归档](docs/archive.md)：旧的 C# 版在标签 `archive/dotnet`，怎么查
- [AGENTS.md](AGENTS.md)：在这个仓库里干活要知道的

道衍用 [MIT 许可](LICENSE)。
