/* 示例用的会话：一家快开张的民宿、一只对不准潮汐的钟，还有家里的事。人和事都是编的，换成宿主给的数据即可。 */
import type { ConversationChange, ConversationCheck, ConversationEntry, ConversationEnvironment, ConversationListItem, ConversationSection, ConversationWork, Participant } from "../../../src/conversation/index.ts";

export const me: Participant = { id: "me", name: "你", kind: "person" };
const manman: Participant = { id: "manman", name: "小满", role: "店务" }, che: Participant = { id: "che", name: "阿澈", role: "写程序" }, liu: Participant = { id: "liu", name: "石榴", role: "家里的事" };

/** 后台的一件事，和它打出来的字。 */
export interface Job extends ConversationWork {
  log: string[];
  /** 还会接着打出来的，轮着来。 */
  feed?: string[];
  look?: "tide";
  /** 对话在等它。它完了，这一轮才算完。 */
  holds?: boolean;
  /** 做完以后，对话里说的话。 */
  closing?: string;
}
/** 选了某一项之后，对方怎么接着说、改了什么。 */
export interface Outcome { text: string; change?: MadeChange; decided?: string; job?: string }
export interface MadeChange extends ConversationChange { entry: string }
export interface Talk extends ConversationListItem {
  helper: Participant;
  entries: ConversationEntry[];
  /** 更早的，打开时还没载入。列表的搜索和对话里的查找都找得到，要看时再取。 */
  past?: ConversationEntry[];
  loading?: boolean;
  /** 第一条没看过的。 */
  unreadFrom?: string;
  startedAt?: number;
  environment?: ConversationEnvironment;
  changes?: { files: MadeChange[]; since?: string; checks?: ConversationCheck[] };
  jobs: Job[];
  /** 缩小了的面板，按任务的编号记。`big` 是放大的那一个。 */
  panels: string[];
  big?: string;
  /** 定下来的事，各在哪一条里定的。 */
  decided?: { text: string; entry: string }[];
  outcomes?: Record<string, Outcome>;
  replies?: string[];
  /** 从哪一段分出来的。 */
  origin?: string;
}
export interface World { talks: Talk[]; sections: ConversationSection[] }

const minute = 60_000, hour = 60, day = 24 * 60;

export function firstWorld(): World {
  const now = Date.now(), ago = (minutes: number) => now - minutes * minute;
  /** 一段对话，按 [几分钟前, 谁, 说了什么] 写。编号就是第几条。 */
  const spoken = (id: string, helper: Participant, lines: [number, "me" | "it", string][]): ConversationEntry[] =>
    lines.map(([minutes, who, text], n) => ({ id: `${id}-${n}`, kind: "message", at: ago(minutes), message: { id: `${id}-${n}`, from: who === "me" ? me : helper, text } }));
  const inn = (folder: string): ConversationEnvironment => ({ name: "这台电脑", icon: "monitor", facts: [
    { id: "project", label: "项目", value: "山茶民宿", icon: "folder" }, { id: "folder", label: "文件夹", value: `D:\\民宿\\开张\\${folder}`, copy: `D:\\民宿\\开张\\${folder}` }, { id: "who", label: "谁在做", value: "小满" }, { id: "allow", label: "许可", value: "改文件前先问" },
  ] });
  const clock = (branch: string, rest?: Partial<ConversationEnvironment>): ConversationEnvironment => ({ name: "书房的主机", icon: "cpu", facts: [
    { id: "project", label: "项目", value: "潮汐钟", icon: "folder" }, { id: "folder", label: "文件夹", value: "/desk/work/tide-clock/firmware", copy: "/desk/work/tide-clock/firmware" }, { id: "branch", label: "分支", value: branch, icon: "branch", copy: branch }, { id: "who", label: "谁在做", value: "阿澈" },
  ], ...rest });
  const talk = (id: string, title: string, minutes: number, helper: Participant, entries: ConversationEntry[], rest: Partial<Talk> = {}): Talk => ({ id, title, at: ago(minutes), state: "done", helper, entries, jobs: [], panels: [], ...rest });

  const price = spoken("price", manman, [
    [190, "me", "五月的房价帮我理一遍。六间房，平日、周末和假期分开写，先别算早餐。"],
    [186, "it", "先把去年四家邻居的价钱排了一下，平日大多在 380 到 460 之间，假期翻到 1.6 倍左右。\n\n| 房型 | 间数 | 平日 | 周末 | 假期 |\n|---|---|---|---|---|\n| 院景大床 | 2 | 420 | 520 | 680 |\n| 山景大床 | 2 | 460 | 580 | 760 |\n| 阁楼双床 | 1 | 390 | 480 | 640 |\n| 整层套间 | 1 | 880 | 1080 | 1380 |\n\n阁楼的窗子小，我把它压在最低一档。"],
    [170, "me", "套间假期太贵了，去年 1280 都有人嫌。"],
    [168, "it", "那套间假期改成 1260，其余不动。\n\n少的 120 块一间，五月假期一共五晚，满打满算差 600 块。换来的是能早几天订满，值得。"],
    [150, "me", "可以。连住三晚打九折，这条写进去。"],
    [147, "it", "写好了。连住三晚起，全程九折，假期不参加。\n\n我在表里单独留了一列“连住价”，前台不用自己算。"],
    [96, "me", "早餐还是写上吧，每位 28，孩子一米二以下不收。"],
    [94, "it", "加在备注里了，没有并进房价，这样只住不吃的客人看着也清楚。\n\n房价这张表到这里就齐了，剩下退订的规矩。"],
  ]);
  price.push({ id: "price-ask", kind: "question", at: ago(12), question: { id: "price-ask", from: manman, title: "临时退订，退多少？", detail: "去年有 7 单在入住前一天取消，其中 5 单后来没能再卖出去。下面三种，邻居们都有人在用。", state: "waiting", open: true, delegable: true, options: [
    { id: "two", label: "提前两天全退，之后退一半", detail: "客人容易接受，前一天取消的损失能补回一半", recommended: true }, { id: "seven", label: "提前七天全退，之后不退", detail: "最省心，但假期前会有人为这个打电话来" }, { id: "always", label: "随时全退", detail: "订的人会多一些，空房的风险自己担" },
  ] } });

  const tide = spoken("tide", che, [
    [64, "me", "钟面上的高潮比码头公告晚了快两个小时，前天还是准的。先别改，查清楚再说。"],
    [61, "it", "先看了两处：表里的调和常数没变，时钟芯片也没有走慢，差的是换算那一步。\n\n公告用的是当地时间，我们的表按世界时存。前天更新时区数据之后，换算被做了两遍。"],
  ]);
  tide.push({ id: "tide-work", kind: "work", at: ago(58), work: { id: "tide-work", from: che, calls: [
    { id: "tide-c1", kind: "search", target: "utc_offset", state: "done", startedAt: ago(58), endedAt: ago(58) + 900, output: { type: "matches", total: 3, matches: [{ path: "src/tide/clock.c", line: 88, text: "t += utc_offset(now);" }, { path: "src/tide/table.c", line: 41, text: "row.at = at + utc_offset(at);" }, { path: "test/clock_test.c", line: 12, text: "set_utc_offset(0);" }] } },
    { id: "tide-c2", kind: "edit", target: "src/tide/table.c", state: "done", startedAt: ago(57), endedAt: ago(57) + 1400, delta: { added: 6, removed: 9 }, output: { type: "diff", path: "src/tide/table.c", before: "row.at = at + utc_offset(at);\nrow.level = level(at);\n", after: "row.at = at; // stored in UTC, shown in local time by clock.c\nrow.level = level(at);\n" } },
    { id: "tide-c3", kind: "command", target: "make test", state: "done", startedAt: ago(56), endedAt: ago(56) + 21000, exitCode: 0, output: { type: "terminal", text: "$ make test\nclock_test ........ ok\ntable_test ........ ok\n2 suites, 31 checks, 0 failed" } },
  ] } }, ...spoken("tide-b", che, [
    [55, "it", "改好了：表里只存世界时，显示的时候才换成当地时间。原来的测试把时差设成 0，所以一直没发现，我补了一条东八区的。\n\n只看测试不放心，我想拿三月的实测水位从头推一遍，看每天差多少。"],
    [52, "me", "推吧。差五分钟以内就算准，超过的列给我。"],
    [51, "it", "好，三月一共 31 天，一天一天推。右边的曲线能看到：虚线是推算，实线是码头的实测，对齐了就会叠在一起。\n\n跑的时候你可以先去忙别的，完了我在这里说。"],
  ]));

  const flash = spoken("flash", che, [
    [46, "me", "样机那块板子换成今天的版本，晚上我带去码头看。"],
    [44, "it", "版本打好了，比样机上的新 14 次改动，主要是时差那处和省电。\n\n样机现在连着书房的主机，电量 82%。写入大约要 40 秒，中间不能断电。"],
  ]);
  flash.push({ id: "flash-ask", kind: "permission", at: ago(43), permission: { id: "flash-ask", from: che, title: "把新固件写进样机", reason: "写完会自动重启，并对一次时间。", risk: "high", warning: "样机里现有的校准记录会被盖掉。我已经先存了一份在 backup/ 里。", state: "waiting", call: { kind: "command", target: "flash --port /dev/ttyUSB0 build/tide-clock.bin" } } });

  const trip = spoken("trip", liu, [
    [9 * day + 300, "me", "外婆二十八号八十岁，全家十四个人，想在老家过。帮我把那天排一下，别太赶。"],
    [9 * day + 296, "it", "先按“早上不赶、中午吃好、下午拍照”来排：\n\n1. 十点前到齐，外婆习惯十点喝茶\n2. 十一点半开席，两桌，长辈那桌离门远一点\n3. 下午两点拍全家福，院子里那时候背光最少\n4. 四点切蛋糕，五点送要赶车的人\n\n最容易乱的是上午，三家人从三个方向来。"],
    [9 * day + 280, "me", "二舅他们坐高铁，九点四十才到站，过来还要半小时。"],
    [9 * day + 276, "it", "那喝茶往后挪一刻钟，十点一刻。二舅一家打车过来刚好赶上，不用谁专门去接。\n\n如果当天下雨，车会难叫一些，我把表哥的电话记在备用里，他的车还能坐两个人。"],
    [8 * day + 100, "me", "菜单呢，外婆牙不好，也不能太咸。"],
    [8 * day + 95, "it", "十道菜，软的放在她手边：\n\n- 清蒸鲈鱼，挑好刺再端过去\n- 山药排骨汤，炖到能用勺子压开\n- 蛋羹、豆腐、焖南瓜各一份\n- 给孩子的糖醋里脊放另一桌\n\n厨房那边我写了一句“主桌少盐”，点菜时提醒他们再说一遍。"],
    [8 * day + 60, "me", "她爱吃腌笃鲜，能不能加？"],
    [8 * day + 56, "it", "能。咸肉先焯两遍水，再把汤里的盐全省掉，咸味就刚好够。\n\n加了它，山药排骨汤就重了，我换成一道清炒豌豆尖，桌上也多点绿。"],
    [6 * day + 40, "me", "拍照找人还是自己来？"],
    [6 * day + 35, "it", "建议请人，两个小时就够。自己拍总有一个人不在照片里，而那天最想要的就是人齐。\n\n镇上照相馆的师傅可以上门，800 块，送一张装好框的。表妹会用相机，让她在旁边随手拍些平常的样子。"],
    [6 * day + 20, "me", "就请他。外婆要坐中间，别让她站着等。"],
    [6 * day + 16, "it", "跟师傅说好了：先把所有人站好，再请外婆过来坐下，她前后只要坐五分钟。\n\n椅子用堂屋那把带扶手的，垫一个薄垫子，坐着高一点，脸不会被前排挡住。"],
    [2 * day + 90, "me", "礼物大家凑了钱，还没想好买什么。"],
    [2 * day + 84, "it", "想了三样，都是她用得上的：\n\n1. 一台大字的收音机，提前存好她爱听的戏\n2. 把老照片扫出来做一本册子，每页写上是谁、哪一年\n3. 给她的藤椅换一副新坐垫和靠背\n\n我偏向第二样。她常说记不清人名，册子可以天天翻，字印大一点就好。"],
    [2 * day + 70, "me", "册子好。照片在大姨那里，我周末去拿。"],
    [2 * day + 66, "it", "好。扫描加排版大约三天，印一本要四天，所以最晚这周日要拿到照片。\n\n拿的时候顺便问问大姨照片背后有没有写字，年份多半在那里。"],
  ]);

  // 两周前的那一截。打开时不载入，搜得到，翻上去或者点了命中才取。
  const people = ["称呼,人数,怎么来,要留意的", "外婆,1,在家,牙不好，少盐", "大姨家,3,自己开车,大姨夫不喝酒", "二舅家,4,高铁,九点四十到站", "表哥家,3,自己开车,后座还能坐两个人", "我们家,2,前一天到,负责签收蛋糕", "三姨,1,大巴,花生过敏，蛋糕别放坚果"].join("\n");
  const past: ConversationEntry[] = [
    ...spoken("trip-old", liu, [[23 * day + 50, "me", "外婆今年八十，想好好过一次。先别定，帮我看看怎么办合适。"], [23 * day + 44, "it", "先定三件事，别的都好说：在哪里过、来多少人、谁来掌勺。\n\n外婆最近出门多吗？要是坐车超过一小时会累，就在老家办，菜请人上门做。"]]),
    { id: "trip-old-list", kind: "message", at: ago(22 * day + 30), message: { id: "trip-old-list", from: me, text: "在老家。要来的人我列了一张表，过敏和忌口都写在里面。", attachments: [{ id: "people", name: "要来的人.csv", kind: "text", size: 212, text: people }] } },
    { id: "trip-old-think", kind: "reasoning", at: ago(22 * day + 28), reasoning: { id: "trip-old-think", from: liu, state: "done", startedAt: ago(22 * day + 28), endedAt: ago(22 * day + 28) + 9000, text: "十四个人，一桌坐不下，分两桌。二舅一家坐高铁，到得最晚，开席时间要照他们来定。\n\n三姨对花生过敏，这件事比座位要紧，点菜和订蛋糕时都得说。" } },
    { id: "trip-old-work", kind: "work", at: ago(22 * day + 27), work: { id: "trip-old-work", from: liu, calls: [
      { id: "trip-read", kind: "read", target: "要来的人.csv", state: "done", startedAt: ago(22 * day + 27), endedAt: ago(22 * day + 27) + 400, output: { type: "text", language: "csv", text: people } },
      { id: "trip-train", kind: "web", target: "二十八号到县城的高铁", state: "done", startedAt: ago(22 * day + 27) + 500, endedAt: ago(22 * day + 27) + 2600, output: { type: "matches", total: 2, matches: [{ path: "车次", line: 1, text: "G7349  08:12 → 09:40  二等座有票" }, { path: "车次", line: 2, text: "D3107  08:55 → 10:52  只剩站票" }] } },
      { id: "trip-cook", kind: "tool", name: "通讯录", target: "上门做菜的师傅", state: "done", startedAt: ago(22 * day + 26), endedAt: ago(22 * day + 26) + 900, input: { 镇: "清溪", 桌数: 2 }, output: { type: "text", text: "梅师傅  两桌起做，自带炉灶和碗筷，提前三天定菜\n周婶    只做午饭，不接十人以上" } },
    ] } },
    ...spoken("trip-older", liu, [[22 * day + 20, "it", "十四个人，分两桌坐。上门做菜的问到两位，**梅师傅**合适：两桌起做，炉灶和碗筷都自己带，提前三天定菜就行。\n\n三姨对花生过敏，我记在最前面了，订蛋糕时会先说这一句。"], [22 * day + 12, "me", "就梅师傅。日子近了再细排。"]]),
  ];

  const leak = spoken("leak", liu, [
    [day + 260, "me", "阳台顶上滴水，雨停了还在滴。楼上说不是他们家的问题。"],
    [day + 255, "it", "雨停了还滴，多半是积在楼板里的水慢慢渗出来，不一定是楼上的水管。\n\n先做一个小检查：楼上今晚不用阳台的水，你在滴水的地方贴一张纸巾，明早看湿的圈有没有变大。变小，就是雨水；没变，就是管子。"],
    [day + 90, "me", "早上看了，小了一圈。"],
    [day + 86, "it", "那就是外墙进的雨水，找物业最合适，外墙归他们修，不用你出钱。\n\n说的时候带上三样：滴水的照片、纸巾两次的照片、哪天下的雨。我写了一段话，可以直接发过去：\n\n> 您好，12 栋 602 阳台顶部在雨后持续渗水，已排除楼上用水。请安排查看外墙与窗框的接缝，照片附后。"],
    [day + 40, "me", "发了，他们说周四下午来。"],
    [day + 38, "it", "周四下午家里要有人。记得请他们在下雨前补好，不然这次的水没干，补了也粘不牢。\n\n来之前先把阳台顶那块吊顶拆一片，他们能直接看到楼板，少跑一趟。"],
  ]);

  const talks: Talk[] = [
    talk("price", "五月的房价怎么定", 12, manman, price, {
      project: "山茶民宿", pinned: true, rank: 0, state: "needs-you", now: "临时退订退多少，等你定", environment: inn("定价"), participants: [manman],
      changes: { since: "和今天早上比", files: [{ path: "定价/五月房价.xlsx", kind: "created", note: "第 4 版", entry: "price-1" }, { path: "定价/早餐与连住.md", kind: "created", added: 18, entry: "price-5" }, { path: "定价/去年邻居价.xlsx", kind: "edited", note: "补了一家", entry: "price-1" }] },
      decided: [{ text: "套间假期 1260", entry: "price-3" }, { text: "连住三晚九折，假期除外", entry: "price-5" }, { text: "早餐每位 28，单独写", entry: "price-7" }],
      outcomes: {
        two: { text: "按这个写好了：提前两天全退，之后退一半。\n\n订房页和前台的话术用同一句，客人问起来不会有两种说法。五月的定价就全了，要不要我顺手排一版能贴在前台的？", decided: "提前两天全退，之后退一半", change: { path: "定价/退订规则.md", kind: "created", added: 12, entry: "" } },
        seven: { text: "写好了：提前七天全退，之后不退。\n\n我在订房页把这句放到付款按钮上面，免得有人付完才看到。", decided: "提前七天全退，之后不退", change: { path: "定价/退订规则.md", kind: "created", added: 9, entry: "" } },
        always: { text: "写好了：随时全退。\n\n假期那几天我会每天早上看一次取消的房间，有空出来的马上重新放出去。", decided: "随时全退", change: { path: "定价/退订规则.md", kind: "created", added: 7, entry: "" } },
        "": { text: "照你说的写进规则了。语气放软了一点，意思没变。", decided: "退订规则按你写的来", change: { path: "定价/退订规则.md", kind: "created", added: 10, entry: "" } },
      },
      replies: ["可以，排成一张竖的，字大一点，房价在上，规矩在下。印之前给你看一眼。"],
    }),
    talk("trip", "外婆八十岁那天", 2 * day + 66, liu, trip, {
      past, pinned: true, rank: 1, decided: [{ text: "十点一刻喝茶，不接站", entry: "trip-3" }, { text: "主桌少盐，加腌笃鲜", entry: "trip-7" }, { text: "请照相馆上门，下午两点", entry: "trip-11" }, { text: "礼物做一本老照片册子", entry: "trip-15" }],
      replies: ["记下了。周日晚上我再提醒你一次照片的事。"],
    }),
    talk("tide", "潮汐表差了两小时", 51, che, tide, {
      project: "潮汐钟", state: "running", now: "拿三月的实测水位核对", startedAt: ago(51), environment: clock("fix/utc-twice"), participants: [che],
      changes: { since: "和 main 比", files: [{ path: "src/tide/table.c", added: 6, removed: 9, entry: "tide-work" }, { path: "src/tide/clock.c", added: 3, removed: 1, entry: "tide-work" }, { path: "test/clock_test.c", added: 24, removed: 2, entry: "tide-b-0" }, { path: "test/data/march.csv", kind: "created", added: 744, entry: "tide-b-2" }],
        checks: [{ id: "unit", label: "单元测试", state: "done", detail: "31 项" }, { id: "march", label: "三月实测", state: "running", detail: "差 5 分钟以内算准" }] },
      jobs: [
        { id: "march", kind: "command", title: "用三月实测推算", phase: "running", startedAt: ago(4), progress: { done: 17, total: 31 }, look: "tide", holds: true, log: ["03-15  高潮 09:12  实测 09:10  差 2 分", "03-16  高潮 09:51  实测 09:54  差 3 分", "03-17  高潮 10:33  实测 10:32  差 1 分"], feed: ["高潮推算完成，差 2 分", "低潮推算完成，差 1 分", "高潮推算完成，差 4 分"],
          closing: "三月 31 天推完了，**全部在 5 分钟以内**，最大的一天差 4 分钟，是 3 月 21 日，那天刮大风，水位本来就偏高。\n\n可以合进去了。样机那边也用的是这一版。" },
        { id: "serial", kind: "watch", title: "盯着样机的串口", phase: "running", startedAt: ago(130), log: ["[boot] tide-clock 0.9.3", "[rtc] drift +0.4s/day", "[tide] next high 18:42", "[power] 3.92V 82%"], feed: ["[tide] level 212cm rising", "[power] 3.92V 82%", "[rtc] sync ok", "[ui] hand moved +1", "[tide] level 214cm rising"] },
        { id: "docs", kind: "agent", title: "把换算规则写进说明", phase: "done", now: "写了一页", startedAt: ago(50), endedAt: ago(43), log: ["读 src/tide/clock.c", "读 docs/time.md", "写 docs/time.md，+32 −4"] },
      ],
      panels: ["march"], replies: ["可以。推算不停，这件事我排在它后面。"],
    }),
    talk("flash", "把新固件写进样机", 43, che, flash, {
      project: "潮汐钟", state: "needs-you", now: "写入样机前要你点头", environment: clock("main"), participants: [che],
      jobs: [], outcomes: { allow: { text: "开始写了，40 秒左右，先别拔线。", job: "write" }, refuse: { text: "好，先不写。版本留在 build/ 里，备份也在，什么时候要写说一声就行。" } },
      replies: ["样机还连着，电量够。"],
    }),
    talk("guide", "入住须知重写一遍", 85, manman, spoken("guide", manman, [
      [160, "me", "入住须知现在两页半，没人看。压到半页，语气别像告示。"],
      [152, "it", "压到九句了，按客人会遇到的先后排：\n\n1. 三点以后随时来，到村口打个电话，我们下去接行李\n2. 门锁是密码的，密码当天早上发给你\n3. 热水要等半分钟，山上的水凉\n4. 院子的灯十点关，屋檐下那盏留着\n\n……后面五句在文件里。“禁止”“严禁”一个都没留。"],
      [90, "me", "狗的事写了吗？隔壁那只会过来。"],
      [86, "it", "加了一句：“傍晚来串门的黄狗叫豆子，是邻居家的，不咬人，也请别喂它。”"],
      [85, "it", "还有一件事想提醒你：须知里写了三点入住，订房页上写的是两点。我没有动订房页，你看以哪个为准。"],
    ]), { project: "山茶民宿", section: "opening", rank: 0, unread: 2, unreadFrom: "guide-3", environment: inn("前台"), changes: { since: "和上周那版比", files: [{ path: "前台/入住须知.docx", note: "第 3 版", entry: "guide-1" }, { path: "前台/须知-旧版.docx", kind: "moved", note: "移到存档", entry: "guide-1" }] },
      decided: [{ text: "须知只留半页", entry: "guide-0" }], replies: ["那就统一成三点，订房页我改好了。"] }),
    talk("linen", "布草三家比价", 5 * hour, manman, spoken("linen", manman, [
      [7 * hour, "me", "床单被套毛巾，六间房备三套，找三家问价。"],
      [6 * hour, "it", "三家都回了：\n\n| | 总价 | 多久到 | 坏了怎么办 |\n|---|---|---|---|\n| 镇上布行 | 9,400 | 三天 | 拿去换 |\n| 市里酒店用品 | 8,150 | 一周 | 半年内补 |\n| 网上那家 | 7,200 | 十天 | 自己寄 |\n\n网上那家最便宜，但毛巾只有 450 克，洗二十次就薄了。"],
      [5 * hour + 12, "me", "市里那家的样品摸着怎么样？"],
      [5 * hour, "it", "样品明天到。他们也肯把毛巾换成 600 克的，每条加 4 块，总价 8,390，还是比镇上的少一千。"],
    ]), { project: "山茶民宿", section: "opening", rank: 1, environment: inn("采购"), changes: { files: [{ path: "采购/布草比价.xlsx", kind: "created", note: "三家", entry: "linen-1" }] }, replies: ["好，我照这句去问，回了就告诉你。"] }),
    talk("sign", "村口的指路牌", 26 * hour, manman, spoken("sign", manman, [
      [27 * hour, "me", "村口那个岔路，客人老是往左走。做块牌子，写什么好？"],
      [26 * hour, "it", "越短越好，开车的人只有两秒：\n\n**山茶 →  再走 300 米**\n\n不写“民宿”两个字，村里还有两家，写了反而要多看一眼。底色用墙上那种暗红，夜里车灯一照就看得见。"],
    ]), { project: "山茶民宿", section: "opening", rank: 2, environment: inn("门面") }),
    talk("enclosure", "外壳接缝防水", 3 * hour, che, spoken("enclosure", che, [
      [5 * hour, "me", "外壳接缝进潮气，加一圈胶条的槽，今天打一个出来试。"],
      [4 * hour, "it", "槽开好了，宽 2.2、深 1.6 毫米，正好放 2 毫米的胶条。壁厚还剩 1.8，够用。\n\n已经送去打印，大约三个半小时。"],
      [3 * hour, "it", "打到第 118 层停了：书房的主机没有回应，打印机跟着断了线。模型是好的，连上以后可以从这一层接着打。"],
    ]), { project: "潮汐钟", state: "failed", now: "打印断在第 118 层", environment: clock("case/gasket", { state: "lost", problem: "三小时前断开，可能是休眠了。" }), changes: { since: "和 main 比", files: [{ path: "case/shell.scad", added: 31, removed: 12, entry: "enclosure-1" }, { path: "case/gasket.scad", kind: "created", added: 44, entry: "enclosure-1" }] },
      jobs: [{ id: "print", kind: "program", title: "打印外壳上半", phase: "failed", problem: "主机没有回应，停在第 118 层", startedAt: ago(4 * hour), endedAt: ago(3 * hour), progress: { done: 118, total: 140 }, log: ["layer 116/140", "layer 117/140", "layer 118/140", "error: host not responding"], feed: ["外壁完成", "填充完成"], closing: "外壳上半打完了，接缝的槽很干净。胶条压进去之后，明天可以泡水试一晚。" }] }),
    talk("leak", "阳台漏水找谁修", day + 38, liu, leak, { decided: [{ text: "外墙进水，找物业", entry: "leak-3" }], replies: ["好，周四中午我提醒你拆吊顶。"] }),
    talk("battery", "一节电池能撑多久", day + 3 * hour, che, spoken("battery", che, [
      [2 * day, "me", "说明书上写能用一年，心里没底。真测一次。"],
      [day + 3 * hour, "it", "短测做完了，按现在的走法能撑 **13 个月**。最费电的不是指针，是每小时对时那一下，占了四成。\n\n我留了一个长测在后台跑，每十分钟记一次电压，跑满一周再看这个数字站不站得住。"],
    ]), { project: "潮汐钟", environment: clock("main"), jobs: [{ id: "drain", kind: "watch", title: "电压长测，跑满一周", phase: "running", startedAt: ago(day + 3 * hour), log: ["3.981V", "3.981V", "3.980V"], feed: ["3.980V", "3.980V", "3.979V", "3.979V"] }] }),
    talk("train", "上海回来的车票", 3 * day, liu, spoken("train", liu, [
      [3 * day + 30, "me", "周日晚上从上海回来，要靠窗，别太晚到。"],
      [3 * day, "it", "找到两班，正看余票的时候你让我停下了。19:06 那班 21:40 到，20:15 那班 22:52 到，都还有靠窗的。"],
    ]), { state: "stopped" }),
    talk("photos", "客房照片挑二十张", 8 * day, manman, spoken("photos", manman, [
      [8 * day + hour, "me", "摄影师给了三百多张，挑二十张放订房页。"],
      [8 * day, "it", "挑好了。每间房三张：进门看到的、床边看窗外的、浴室。剩下两张给院子，一张清晨，一张点灯以后。\n\n有几张很好看，但拍得比实际大，我没有选，免得客人到了失望。"],
    ]), { project: "山茶民宿", environment: inn("照片"), changes: { files: [{ path: "照片/订房页", kind: "created", note: "20 张", entry: "photos-1" }] } }),
    talk("name", "给钟起个名字", 12 * day, che, spoken("name", che, [
      [12 * day + 20, "me", "别叫潮汐钟了，太直。"],
      [12 * day, "it", "三个方向：**候潮**，等潮水的意思，也像在等人；**半日**，两次高潮之间差不多就是半日；**码头时间**，最口语，外婆也听得懂。"],
    ]), { project: "潮汐钟", section: "someday", rank: 0 }),
    talk("soup", "菌子汤的方子", 26 * day, liu, spoken("soup", liu, [
      [26 * day + 30, "me", "上次在山上喝的菌子汤，凭印象帮我还原一下。"],
      [26 * day, "it", "照你说的“汤是清的、有点甜”，多半是老母鸡吊的底，菌子最后二十分钟才下。\n\n菌子一定要煮透，水开以后至少再煮二十分钟，中间不要尝。"],
    ]), { section: "someday", rank: 1 }),
    talk("permit", "消防验收的材料", 48 * day, manman, spoken("permit", manman, [[48 * day, "it", "六份材料都交上去了，回执在文件夹里。灭火器的年检要在九月前再做一次。"]]), { project: "山茶民宿", archived: true, environment: inn("证照") }),
    talk("bench", "第一块板子的测试", 70 * day, che, spoken("bench", che, [[70 * day, "it", "第一块板子能走了，每天快 11 秒，换一颗晶振就好。"]]), { project: "潮汐钟", archived: true }),
  ];
  return { talks, sections: [{ id: "opening", title: "五月开张前" }, { id: "someday", title: "有空再说" }] };
}

export const firstDrafts: Record<string, string> = {
  linen: "再问一句，600 克的毛巾能不能绣“山茶”两个字，加多少钱",
  leak: "周四要是下雨怎么办？",
};
