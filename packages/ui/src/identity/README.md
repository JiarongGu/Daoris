# 账户与接入（identity）

从第一次打开，到登录、换身份、接连接器、管设备、断了重连，都在这一组。
组件不认识任何厂家、协议、钥匙串或宿主：只收普通数据，人做了什么从回调出去。登录、存密钥、授权和撤销都由宿主去做。

```tsx
import { Identity } from "@daoris/ui";
import "@daoris/ui/style.css";

<Identity.AccountList providers={providers} accounts={accounts} onAdd={host.add} onRename={host.rename} onRemove={host.remove} />
<Identity.SignInDialog open={open} onOpenChange={setOpen} provider={provider} attempt={attempt} {...host.signIn} />
```

示例（`Demo.tsx`）里的人、厂家和密钥都是编的，不登录、不联网、不打开网页。`demo/host.ts` 是一个假宿主，形状和真的一样，换成真的只换那一个文件。

## 和别的组怎么分

| 要做的事 | 用哪一组 |
| --- | --- |
| 连接器目录、安装、更新、全局偏好 | preferences |
| 发送前临时选账号、选模型 | prompt |
| 用量、额度进度、额度用完后转接 | operations |
| 身份、登录、密钥、授权、配对、单个连接器的配置 | 这一组 |

用量可以放进 `AccountList` 的 `children` 或 `AccountDetail` 里，由 operations 来画。

## 通用约定

- **一件事一个回调。** 先说是哪一个，再说改成什么：`onRename(account, name)`、`onEnable(account, on)`。组件不自己改数据，等宿主给新的。
- **没给的就不画。** 列表里不给 `onRemove`，菜单里就没有“移除”。登录和配对是一整套，少一个走不完，所以每个都要给。每组的回调写成一个类型，例如 `AccountHandlers`、`SignInHandlers`。
- **可以返回 Promise。** 完成前，按下的那一行显示进行中，不接受第二次；其他行不受影响。被拒绝时，把 `Error.message` 写在按下的地方，填过的都还在。所以这句话要写给人看，并且不能带密钥。
- **`managed`** 写明这一项由谁定，写了就锁住。账号由组织管理时，仍可登录和检查。
- **`can`** 列出这一条允许的操作，优先于 `managed`。不写就按上一条。写的是 `sign-out`，对应的回调是 `onSignOut`。
- **组件从不打开网页**，只叫 `onOpenLink(url)`。桌面应用可以交给系统浏览器。
- **宽窄**看组件自己有多宽，不看窗口。
- 颜色、字号和间距取自基础层变量，深浅色跟着 `data-theme`；类名都以 `du-identity-` 开头。`hue` 是基础层 `--du-hue-1` 到 `--du-hue-8` 的编号。

### AccessProvider

不包也能用：中文、不遮挡、本机的钟。

| 属性 | 说明 |
| --- | --- |
| `locale` | `zh` 开头用中文，其余用英文 |
| `words` | 逐组替换说法，没给的保持原样。`zh`、`en` 是两份完整的词表 |
| `conceal` | 遮住邮箱、手机号，按一下只露这一个。录屏时用 |
| `now` | 把所有的钟停在这一刻，用于截图和测试 |

日期和“几分钟前”由基础层来写。换语言时，外面还要包 Foundation 的 `WordsProvider`。

## 处境

账号、连接器和密钥共用十三种处境（`LinkState`）。`linkLook` 是记号和轻重，`nextStep` 是该给人的那一个操作，`usable` 是能不能拿来干活，`needsPerson` 是要不要打扰人。宿主可以直接用，两边就不会说两样话。

| 处境 | 说明 | 下一步 |
| --- | --- | --- |
| `ready` `renewing` | 可用；正在自动续期 | 不用做 |
| `expiring` | 还能用，快到期 | 重新登录 |
| `partial` | 连着，缺一部分权限 | 补上权限 |
| `limited` | 额度用完，写 `freeAt` | 等它恢复 |
| `expired` `revoked` | 过期；在厂家那边被收回 | 重新登录 |
| `unreachable` `failed` `unchecked` | 连不上；出错；没查过 | 检查 |
| `signed-out` `signing-in` `off` | 未登录；登录中；人自己停用 | 登录；等；启用 |

## 登录

`Provider` 是一家，`methods` 是它的登录方法。方法是数据，加一种不用改组件。

| `kind` | 流程 |
| --- | --- |
| `browser` | 去浏览器登录。`attempt.paste` 为真时，多一格贴回代码 |
| `device` | 设备码加二维码。过期后不自动换，免得正照着输时变了 |
| `secret` | 贴密钥。粘贴时去掉引号、变量名和空白 |
| `form` | 按 `fields` 填几格 |
| `command` | 在终端运行一条命令 |
| `import` | 沿用这台设备上已有的登录，列在 `found` |
| 其他名字 | 由 `renderers[kind]` 画开始前和等待中的画面，选工作区、成功与失败仍由这里画 |

登录走到哪由宿主推进，写在 `SignInAttempt.phase`：`starting` → `waiting` → `checking` → （`choosing`）→ `done`，或者 `failed`、`expired`、`cancelled`。

```tsx
const [attempt, setAttempt] = useState<Identity.SignInAttempt>();

const signIn: Identity.SignInHandlers = {
  onStart: (start) => host.begin(start, setAttempt), // 之后每走一步就 setAttempt
  onOpenLink: (url) => host.openInBrowser(url),
  onCode: (attempt, code) => host.submitCode(code),  // 拒绝时，原因写在格子旁边
  onChoose: (attempt, choice) => host.choose(choice),
  onRenew: () => host.again(),
  onCancel: () => setAttempt(undefined),
  onFinish: () => setAttempt(undefined),
};
```

- 关掉 `SignInDialog` 不等于取消，登录还在后台走。要取消就在 `onOpenChange` 里自己取消。
- `onRenew` 是“再试一次”或“换一个代码”。密钥和表单填过的值没有留下，请清掉 `attempt`，让人重新填。

| 组件 | 用处 |
| --- | --- |
| `SignIn` `SignInDialog` | 登录一家，从选方法到完成。给了 `account` 就是重新登录 |
| `ConnectAccount` `ConnectDialog` | 先挑厂家再登录 |
| `ProviderPicker` `MethodPicker` | 单独拿出来用的两步 |
| `DeviceCode` `BrowserWait` `CodeDisplay` `QrCode` | 等待时的几块。二维码在本机生成 |

## 填写配置

`FieldSpec` 描述一格，登录、连接器、新建组织都用它。种类有 `text` `url` `secret` `number` `choice` `switch` `area` `lines` `pairs`，其他名字交给 `renderers`。

- `when` 让一格在另一格等于某个值时才出现。没出现的不检查，也不交出去。
- `advanced` 收进“更多设置”。里面有错会自己打开。
- `check` 是宿主自己的检查，返回一句话就是不合格。
- `saved` 是已存密钥的提示，例如 `····9f2c`。人没动过它，交出去的值里就没有这一项，表示保留；`pairs` 里隐藏的值没动过时，`value` 是 `undefined`。

`useConfigForm` 加 `ConfigFields` 可以拼自己的表单，`FormDialog` 是只问几格的小窗口。

### 密钥

原文只在人输入时存在，随回调交给宿主一次；连接器配置保存成功后，草稿里也会抹掉。列表和配置只收结尾几位。`SecretOnce` 用来显示只出现一次的新密钥，复制过或勾了“已经保存好”才能关。

## 账号、身份与成员

| 组件 | 用处 |
| --- | --- |
| `AccountList` | 按厂家分组。启用、改名、排先后（拖动，或在把手上按上下键）、退出、移除 |
| `AccountDetail` | 单个账号的资料与操作 |
| `AccountRules` | 个人、组织、项目分别用哪个账号；没定的沿用上一级，并写出沿用的结果 |
| `CredentialList` | 自带的密钥：添加、更换、检查、删除，写明谁在用 |
| `IdentitySwitcher` | 窗口角上切换身份，提醒别处的未读和邀请。`children` 可以加菜单项 |
| `IdentityList` | 切换、设为默认、离开、邀请、邀请码、新建组织 |
| `MemberList` | 邀请、改角色、停用、移出。自己不能改别人时，就不给这几个回调。最后一位所有者降不了级，也移不走 |
| `ProfileCard` `LinkedMethods` `DangerZone` | 名片；登录自己的办法（最后一种移不掉）；要再问一次的重事 |

## 连接器与授权

| 组件 | 用处 |
| --- | --- |
| `ConnectorSettings` | 已接好的：账号、配置、权限、工具、可用范围、检查。改过的要按保存；改回原样就不算改过 |
| `ConnectorSetup` | 接新的：填配置 → 选权限 → 登录 → 检查。没有的步骤自己跳过 |
| `ConsentPanel` | 别人来要权限：谁、要什么、用哪个账号、在哪里、多久 |
| `ScopePicker` `ScopeSummary` | 选权限；一行话的摘要 |
| `ToolAccess` | 每个工具直接用、先问、不许用。没定的，只看的直接用，会改动的先问 |
| `ConnectionCheck` `AllowedPlaces` | 一步步检查；选可用范围 |

- 选一项权限会带上它依赖的（`requires`），去掉一项会带走依赖它的。算法在 `settleScopes` `addScopes` `dropScopes` `compareScopes`，宿主也能用。
- `ConsentPanel` 里权限只能减，不能加。范围和期限默认取第一项，请把最窄的排最前。每次提问换一个 `key`，免得沿用上一次的勾选。
- 保存时新增的权限，要宿主再走一次登录才真正生效。界面只提醒，不会当作已经有了。

## 设备与配对

`DeviceList` 列出登录着的设备：放行或拒绝新来的、信任、改名、退出一台或其他全部。很久没用的收起来。

`Pairing` 把另一台接进来。走法写在 `PairAttempt.phase`：`waiting` → `matching` → `granting` → `done`。两边显示同一组数字，人确认一致之后才选权限；说“不一样”时，宿主应立刻中断。代码的对错、期限和次数限制都要由宿主检查，界面不当作安全边界。

## 重连与记录

| 组件 | 用处 |
| --- | --- |
| `ReconnectNotice` | 就地提醒，`variant` 有 `banner` `callout` `line`。给了 `onLater` 才有“先放着”。连好后自己消失 |
| `ReconnectList` | 几条一起断时，等它的工作多的排前面；会自己恢复的不催人 |
| `AccessHistory` | 登录、授权、换密钥的记录。`unusual` 的那条会问“是我／不是我”，回答从 `onAnswer(record, mine)` 出去 |

## 首次开始

`StartPage` 是欢迎页，`SetupFlow` 是一步步的向导，`SetupChecklist` 是用起来之后还差的几件事。走到哪由宿主记着，关掉再开还在那一步。一步里已有主按钮（例如登录）时写 `ownNext`，就不会出现两个“下一步”。

## 键盘与读屏

- 登录和配对换到下一步时会念出来。焦点原来在里面，就接着放到新的主按钮上；在别处就不抢。
- 倒数不逐秒念；代码一个字一个字念。
- 表单没填对时，焦点去第一处。
- 处境都有各自的图形和文字，不只靠颜色。
