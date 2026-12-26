# 引用 Orca 和 DeepSeek harness

两个 MIT 项目以 git 子模块的形式放在仓库根目录的 `refs/` 下，各锁定在一个提交上。道衍直接使用它们的源码：不复制，不 fork，也不改。

整个仓库里只有这个包能伸手进 `refs/`。别的代码从这里拿，写 `import … from '@daoris/refs/orca'`。换一家的实现，也只改这里和用到它的那一处。

| 在哪 | 是什么 |
| --- | --- |
| `src/orca.ts`、`src/deepseek-harness.ts` | 引用文件，一家一个：开头是它的许可声明，接着一样一行，写明是什么、来自它的哪个文件 |
| `types/` | 道衍依赖的那一小部分类型，手写。类型检查只看这里，不读 `refs/` |
| `deps/orca`、`deps/deepseek-harness` | 它们的代码要用的第三方包，版本范围照它们的 `package.json` 写。两家要的版本不同，所以各一份 |
| `tools/refs.ts`、`tools/restore.ts` | 下面的几条命令，和按锁定的提交取回子模块 |
| `tools/build.ts` | 打包：照引用文件去它们的源码里取，用它们自己的别名和 Orca 自己的打包配方 |
| `tools/native.ts` | 编 Orca 要用的两个 Windows 原生模块：一个用它的补丁和步骤，证明进程的启动时间；一个用它自己的源码，说出盘符指到哪，退回文件前要问 |
| `src/codex-home.ts` | 打包时在 Orca 管 Codex 的代码里顶替 `node:os`，见下面 |
| [`systems.md`](systems.md) | 对照表：道衍的每个系统用哪一家的 |

## 取回

```sh
npm run refs                # 取回锁定的那一版，再核对
npm run refs -- check       # 只核对：提交对不对、有没有被改过、第三方版本跟没跟上
```

`npm run check` 和打包都会先核对，不对就说出该运行哪条命令。

共约 180 MB，只取锁定的那一个提交。本机别处已经有这个提交时从那里拷，不下载：先看主检出的 `refs/`，再看主检出的 `local/refs/orca` 和 `local/refs/deepseek-harness`（可以放完整的副本）。

## 引用一样新东西

1. 在引用文件里加一行 `export`，路径写到对方仓库里的那个文件，上面一行写它是什么。
2. 在 `types/` 里写上道衍会用到的那部分类型。
3. 运行 `npm run build -w @daoris/host`。缺第三方包时，构建会说出包名和它要的版本，照着加进 `deps/`，再运行 `npm install`。

只引用产品代码，不引用它们的测试代码：那部分随时会被清理掉。

每引用一个新项目，在 `src/` 里加一个这样的文件，声明照现有的写：项目名、仓库地址、版权人、哪种许可、许可全文在哪、按 `refs/` 锁定的提交引用，不复制也不改。用 `/*!` 开头，打包后会留在成品的末尾。提交号不写在这里，只在子模块一处。然后加上子模块（`.gitmodules`）、`tools/repos.ts` 里的一行和 `deps/` 里的一份。

引用文件里只有一处不是原样转出：`giveSessionTools`。Orca 只在打开会话主机时问由谁给工具，打开它的 `conversations.ts` 又不管工具，所以在这里补进去。`conversations.ts` 能收下工具以后，这一处就删掉。

类型是手写的，所以对方改了形状，类型检查看不出来，要靠 `apps/host` 的测试。名字没了或挪了地方，构建会直接指到引用文件的那一行。

## 换版本

```sh
npm run refs -- use orca <完整的提交号>
```

依次做完：取那一版，把 `deps/` 里的版本改成它现在要的，安装，打包，跑测试。哪一步不过就停在哪一步。都过了再提交。

## 换掉它们的某个文件

默认照它们的来。理由充分时，可以在打包时用道衍自己的文件顶替那一个，`refs/` 里的仍然不改。先确认换设置、换接法都解决不了。替换写在 `tools/build.ts`，理由写进提交说明和 [`systems.md`](systems.md) 的那一行。

换掉的文件收不到对方以后的更新，每次换版本都要重新对一遍，这个代价也要算进理由里。它们的文件现在一个都没有换。

换掉的只有一个 Node 自带的模块：Orca 管 Codex 的代码（`tools/build.ts` 里的 `CODEX_CODE` 列出是哪几个目录）里，`node:os` 换成 `src/codex-home.ts`，只改 `homedir` 的答案。那些代码把所有账号共用的对话记录放在 `主目录/.codex`，写死了，没有设置可改。不换，就会在人没有同意时写进这个人自己的 Codex。换 Orca 的版本以后，看一眼它有没有把这类代码挪到别的目录；`apps/host/test/accounts.test.ts` 会查这个人的目录里有没有多出文件。

## 不带进来的

`posthog-node` 只管上报数据，打包时换成一个一加载就报错的空壳。名单是 `tools/build.ts` 里的 `LEFT_OUT`。
