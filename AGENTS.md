# 道衍（Daoris）

很多家的 AI agent 在这里替一个人干活，也互相协作。要做成什么在 `docs/purpose.md`，现在做哪几块在 `ROADMAP.md`，已经定下的在 `docs/decisions.md`。道衍正从 C# 改成 Electron 加 Node，旧版在标签 `archive/dotnet`（`docs/archive.md`）：窗口用它的那套页面，C# 只用来查，不往回搬。

## 主结构

- Electron 只是外壳。活都在一个单独的后台 `apps/host` 里干，两边走标准输入输出，窗口关了后台就退出。
- 别家的实现只经过 `packages/refs` 进来，别处不直接引用 `refs/` 里的文件。换一家的实现，只改那里和用到它的那一处。
- 自己写的只有组件库、内核、角色系统。

## 怎么做事

- **能引用的不自己写。** 先查 `packages/refs/systems.md`，看这个系统定了用哪一家，再查 `docs/orca.md`，看 Orca 在哪儿做过，然后是 DeepSeek harness 和现成的包。都没有才写，并在提交说明里说为什么。怎么引用、怎么换版本见 `packages/refs/README.md`。
- **写得越少越好。** 一件事只有一种做法，有了更好的，同一次改动里删掉旧的。测试只为会坏的行为写，不比代码涨得快。
- 改动让哪句文档不对了，同一次提交里改掉。拿不准的自己定并写明理由，只有这个人才能定的才问他。
- 只改这个仓库，也不改 `refs/` 里别人的代码。

## 目录

| 目录 | 是什么 |
| --- | --- |
| `apps/desktop` | Electron 窗口 |
| `packages/ui`、`packages/documents` | 组件库，和它用来读写 Word、Excel、PDF、Markdown 的包。样子、叫法和已经有的东西在 `packages/ui/DESIGN.md` |
| `tools` | 检查和工作树 |
| `apps/host` | 后台，一个普通的 Node 进程 |
| `refs`、`packages/refs` | 锁定版本的 Orca 和 DeepSeek harness（git 子模块），和唯一能引用它们的包 |
| `packages/kernel`、`packages/character` | 内核、角色系统，在后台里运行 |
| `local`、`_fixtures` | git 不带。前者是本机私有的，这个人直接打开的会话先读 `local/scratch/steward/start.md`，后者放临时文件 |

## 命令

用 Node 26，都在根目录运行。不往系统盘写：用环境变量 `npm_config_cache`、`electron_config_cache` 和 `ELECTRON_BUILDER_CACHE` 把缓存指到别的盘、仓库外面的目录。最后一个指到仓库里面打包会失败：根目录是 ES 模块，图标工具报 `require is not defined`。

```sh
npm run refs                           # 取回 refs/ 里锁定的版本
npm ci                                 # 主检出用这两条，工作树用 node tools/worktree-setup.mjs
npm run browser -w @daoris/ui          # 组件库的测试要的浏览器，装一次，各份工作树共用
npm run dev -w @daoris/ui              # 在 Storybook 里单独看组件
npm run dev -w @daoris/desktop         # 开窗，改了页面立即刷新
npm run package -w @daoris/desktop     # 打包到 apps/desktop/dist/win-unpacked
npm run check                          # 核对 refs/、类型检查、打包后台、测试、查私有名字
```

## 提交、派活和合入

- 仓库是公开的，文件和提交说明里不写机器路径、私有项目和雇主的名字、账号。`npm run check` 查文件、待提交的内容和还没推送的提交，名单不在时算没过。已经提交了的马上说出来，照 `.claude/skills/leak-repair/SKILL.md` 处理。
- 文件和提交说明用正式的说法写，不引聊天里的话。只有逐字确认过的 `docs/purpose.md` 例外。
- 提交说明结尾写做这件事的模型的 `Co-Authored-By`。
- 一件活一条分支、一份工作树：`git worktree add <目录> -b <分支>`，进去运行 `node tools/worktree-setup.mjs`。怎么交代见 `.claude/skills/subagents/SKILL.md`。
- 做完先变基到 `main`，`npm run check` 过了，在主检出里 `git merge --ff-only <分支>`。
- 收走工作树用 `node tools/worktree-remove.mjs <目录>`，不用 `git worktree remove`，它会顺着链接清空别处的 `node_modules`。里面还有改动、只有它的子模块才有的提交，或者另一份工作树时，它不收，也不动任何东西。
