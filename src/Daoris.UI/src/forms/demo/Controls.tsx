import { useState } from "react";
import { Button, TextButton } from "../../foundation/button.tsx";
import {
  Cascader, Checkbox, CheckboxGroup, Chips, ColorField, Combobox, ConditionEditor, emptyConditions, Field, InlineEdit, InputGroup, KeyValueEditor, ListEditor,
  MultiSelect, NumberField, PasswordField, PinField, RadioGroup, RangeSlider, SearchField, Segmented, Select, ShortcutField, Slider, Switch, TextArea, TextField,
  TokenField, TransferList, TreeSelect,
} from "../index.ts";
import type { ConditionGroup, KeyValue, Option } from "../index.ts";
import { branches, cities, conditionFields, folders, models, pause, people, regions } from "./data.ts";
import { Block, useSay } from "./parts.tsx";

export function InputsDemo() {
  const say = useSay();
  const [title, setTitle] = useState("表单规范第二稿");
  return (
    <div className="du-forms-demo-grid">
      <Block title="文字" about="字数按人眼看到的算，超出不截断。">
        <Field label="标题" hint="离开或按回车才算改完"><TextField defaultValue="把校验做得不烦人 🧑‍💻" limit={16} clearable onValueChange={(value, meta) => say("标题", value, meta)} onCommit={(value) => say("标题改完", value)} /></Field>
        <Field label="地址"><TextField prefix="https://" suffix=".example.com" defaultValue="forms" copyable /></Field>
        <Field label="说明"><TextArea minRows={2} maxRows={6} limit={120} placeholder="高度跟着内容长，到六行为止" onCommit={(value) => say("说明改完", value)} /></Field>
        <Field label="配置" hint="Tab 缩进；先按 Esc 再按 Tab 可以离开"><TextArea code minRows={3} defaultValue={'{\n  "size": "md",\n  "theme": "dark"\n}'} /></Field>
      </Block>
      <Block title="搜索与就地改字" about="停笔四分之一秒才发出查询；清空与回车立刻发出。">
        <Field label="搜索"><SearchField hotkey="k" placeholder="按 Ctrl K 到这里" onSearch={(query) => say("发出查询", query)} /></Field>
        <Field label="点标题就能改" group hint="F2 或点按开始，回车保存，Esc 放弃；改成空的会被拦下">
          <strong className="du-forms-demo-title">
            <InlineEdit name="标题" value={title} check={(value) => (value ? null : "标题不能空着")} onCommit={async (value) => {
              await pause(500);
              setTitle(value);
              say("标题已保存", value);
            }} />
          </strong>
        </Field>
        <Field label="密码"><PasswordField strength autoComplete="new-password" placeholder="开着大写锁定会提醒" /></Field>
        <Field label="验证码" group hint="可以整串粘贴，全角数字也认"><PinField group={3} aria-label="验证码" onComplete={(value) => say("验证码填满", value)} /></Field>
      </Block>
      <Block title="数字" about="上下键按步长走，Shift 十倍，Alt 十分之一。">
        <Field label="并行任务"><NumberField defaultValue={4} min={1} max={16} steppers="split" onValueChange={(value, meta) => say("并行任务", value, meta)} /></Field>
        <Field label="单价" hint="试试输入 12.5*3，或全角的 １２"><NumberField defaultValue={1280.5} step={0.5} precision={2} prefix="¥" onCommit={(value) => say("单价改完", value)} /></Field>
        <Field label="温度"><Slider min={0} max={2} step={0.1} defaultValue={0.7} format={(value) => value.toFixed(1)} onCommit={(value) => say("温度松手", value)} /></Field>
        <Field label="思考深度"><Slider min={0} max={100} snapToMarks defaultValue={40} marks={[{ value: 0, label: "不想" }, { value: 40, label: "平常" }, { value: 75, label: "深入" }, { value: 100, label: "尽力" }]} format={(value) => ({ 0: "不想", 40: "平常", 75: "深入", 100: "尽力" })[value] ?? String(value)} /></Field>
        <Field label="工作时段" group><RangeSlider min={0} max={24} gap={1} defaultValue={[9, 18]} format={(value) => `${value}:00`} aria-label="工作时段" onCommit={(value) => say("时段松手", value)} /></Field>
      </Block>
      <Block title="快捷键与颜色">
        <Field label="呼出窗口" hint="试试 Ctrl+S，会告诉你被谁占用"><ShortcutField defaultValue="Mod+Shift+K" check={(keys) => (keys === "Mod+S" ? "保存已经在用这个组合" : null)} onValueChange={(value, meta) => say("快捷键", value, meta)} /></Field>
        <Field label="标签颜色"><ColorField defaultValue="#ae4f2c" swatches={[{ value: "#ae4f2c", label: "陶土" }, { value: "#8a6212", label: "赭石" }, { value: "#5c7029", label: "苔绿" }, { value: "#2f7563", label: "松石" }, { value: "#2f6c8f", label: "湖蓝" }, { value: "#87508f", label: "藕紫" }]} onCommit={(value) => say("颜色", value)} /></Field>
      </Block>
    </div>
  );
}

export function ChoicesDemo() {
  const say = useSay();
  const [created, setCreated] = useState<Option<string>[]>([{ value: "bug", label: "缺陷" }, { value: "idea", label: "想法" }, { value: "doc", label: "文档" }]);
  return (
    <div className="du-forms-demo-grid">
      <Block title="下拉" about="打字就筛，拼音首字母也行：bj 找到北京。">
        <Field label="模型" hint="停用的会说明原因"><Select options={models} defaultValue="deep" onValueChange={(value, meta) => say("模型", value, meta)} footer={(close) => <TextButton onClick={close}>管理模型…</TextButton>} /></Field>
        <Field label="城市"><Select options={cities} clearable placeholder="选一个城市" onValueChange={(value, meta) => say("城市", value, meta)} /></Field>
        <Field label="成员" hint="从远处取，停笔才发请求；输入“失败”看看出错时"><Select
          load={async (query, { signal }) => {
            await pause(600, signal);
            if (query === "失败") throw new Error("offline");
            return people.filter((one) => one.label.includes(query) || !query);
          }}
          clearable
        /></Field>
      </Block>
      <Block title="多选" about="空着按退格先点中最后一个，再按才移除。">
        <Field label="关注的城市"><MultiSelect options={cities} defaultValue={["上海", "成都", "昆明"]} onValueChange={(value, meta) => say("关注的城市", value, meta)} /></Field>
        <Field label="审阅人" hint="最多三位"><MultiSelect options={people} max={3} /></Field>
        <Field label="分类" hint="没有的可以当场新建"><MultiSelect options={created} onCreate={async (text) => {
          await pause(300);
          const option = { value: text, label: text };
          setCreated((last) => [...last, option]);
          return option;
        }} /></Field>
      </Block>
      <Block title="可写可选与标签">
        <Field label="分支" hint="写新的名字也可以"><Combobox options={branches} defaultValue="main" clearable onCommit={(value) => say("分支", value)} /></Field>
        <Field label="文件规则" hint="逗号、顿号、换行都会断开；双击改字"><TokenField defaultValue={["src/**", "!**/*.test.ts"]} check={(text) => (/\s/.test(text) ? "规则里不能有空格" : null)} onValueChange={(value, meta) => say("文件规则", value, meta)} /></Field>
      </Block>
      <Block title="多级">
        <Field label="地区"><Cascader nodes={regions} clearable onValueChange={(value, meta) => say("地区", value, meta)} /></Field>
        <Field label="覆盖范围" hint="勾上级等于勾齐下级"><TreeSelect nodes={regions} multiple defaultValue={["pudong", "xuhui"]} onValueChange={(value, meta) => say("覆盖范围", value, meta)} /></Field>
        <Field label="文件夹" hint="vendor 展开时才读取，归档第一次会失败"><TreeSelect nodes={folders} loadChildren={loadFolder} onValueChange={(value, meta) => say("文件夹", value, meta)} /></Field>
      </Block>
      <Block title="勾选与开关" about="开关可以是异步的，没成功会自己拨回去。">
        <Field label="通知我" group><CheckboxGroup selectAll defaultValue={["ask"]} options={[{ value: "ask", label: "需要我决定" }, { value: "done", label: "做完了" }, { value: "fail", label: "出错了", description: "包括自动重试之后仍然失败的" }, { value: "mail", label: "同时发邮件", disabled: true }]} onValueChange={(value, meta) => say("通知我", value, meta)} /></Field>
        <Switch label="离开时继续工作" description="电脑睡眠时会暂停" defaultChecked onCheckedChange={(value) => say("继续工作", value)} />
        <Switch label="同步到云端" description="这一个会失败" onCheckedChange={async () => {
          await pause(900);
          say("同步", "没有连上");
          throw new Error("offline");
        }} />
        <Checkbox label="记住这次的选择" />
      </Block>
      <Block title="少量互斥">
        <Field label="语气"><Segmented aria-label="语气" options={[{ value: "plain", label: "平实" }, { value: "warm", label: "亲切" }, { value: "brief", label: "简短" }]} onValueChange={(value, meta) => say("语气", value, meta)} /></Field>
        <Field label="权限" group><RadioGroup defaultValue="ask" options={[{ value: "ask", label: "每次都问" }, { value: "edit", label: "可以改文件", description: "运行命令前仍然会问" }, { value: "all", label: "全部放行", disabled: true, description: "管理员没有开放" }]} /></Field>
        <Field label="话题" group><Chips aria-label="话题" options={["设计", "开发", "测试", "文案", "运营", "数据"].map((label) => ({ value: label, label }))} defaultValue={["设计"]} onValueChange={(value, meta) => say("话题", value, meta)} /></Field>
      </Block>
    </div>
  );
}

let tried = false;
const loadFolder = async (node: { value: string }) => {
  await pause(700);
  if (node.value === "locked" && !tried) {
    tried = true;
    throw new Error("locked");
  }
  return [`${node.value}/readme.md`, `${node.value}/list.json`].map((path) => ({ value: path, label: path.split("/").pop()! }));
};

export function CombinedDemo() {
  const say = useSay();
  const [steps, setSteps] = useState<{ text: string; owner: string | null }[]>([{ text: "读需求，列出不清楚的地方", owner: "lin" }, { text: "写第一版", owner: "zhou" }, { text: "真机走一遍", owner: null }]);
  const [headers, setHeaders] = useState<KeyValue[]>([{ key: "API_TOKEN", value: "sk-demo-000", secret: true }, { key: "LOG_LEVEL", value: "info" }, { key: "LOG_LEVEL", value: "debug" }]);
  const [filter, setFilter] = useState<ConditionGroup>(() => ({ ...emptyConditions(), items: [
    { id: "a", field: "state", operator: "is", value: "wait" },
    { id: "b", match: "any", items: [{ id: "c", field: "owner", operator: "any", value: ["lin", "zhou"] }, { id: "d", field: "hours", operator: "gt", value: 4 }] },
  ] }));
  return (
    <div className="du-forms-demo-grid">
      <Block title="并成一格" about="几个控件一条边线，焦点落在哪格亮哪格。">
        <Field label="代理服务器" group>
          <InputGroup>
            <Select aria-label="协议" searchable={false} defaultValue="http" options={["http", "https", "socks5"].map((value) => ({ value, label: value }))} />
            <TextField aria-label="主机" placeholder="127.0.0.1" />
            <NumberField aria-label="端口" steppers="none" placeholder="端口" min={1} max={65535} format={String} className="du-forms-demo-port" />
          </InputGroup>
        </Field>
        <Field label="提醒间隔" group>
          <InputGroup>
            <NumberField aria-label="数量" defaultValue={30} min={1} />
            <Select aria-label="单位" searchable={false} defaultValue="m" options={[{ value: "m", label: "分钟" }, { value: "h", label: "小时" }, { value: "d", label: "天" }]} />
          </InputGroup>
        </Field>
        <Field label="邀请" group>
          <InputGroup>
            <TextField aria-label="邮箱" placeholder="name@example.com" />
            <Button onClick={() => say("邀请", "已发出")}>发送</Button>
          </InputGroup>
        </Field>
      </Block>
      <Block title="名称与值" about="粘贴多行会自动拆开，同名的更新而不是重复。">
        <KeyValueEditor aria-label="环境变量" value={headers} onValueChange={(value, meta) => {
          setHeaders(value);
          say("环境变量", value.length, meta);
        }} />
      </Block>
      <Block title="步骤" about="拖手柄，或在手柄上按上下键。移除之后可以撤销。" wide>
        <ListEditor
          aria-label="步骤"
          value={steps}
          onValueChange={(value, meta) => {
            setSteps(value);
            say("步骤", value.map((step) => step.text), meta);
          }}
          create={() => ({ text: "", owner: null })}
          nameOf={(step, at) => step.text || `第 ${at + 1} 步`}
          addLabel="添加步骤"
          renderItem={(step, change, { index }) => (
            <>
              <TextField aria-label={`第 ${index + 1} 步`} value={step.text} placeholder="这一步做什么" onValueChange={(text) => change({ ...step, text })} />
              <Select aria-label={`第 ${index + 1} 步由谁做`} value={step.owner} options={people} clearable placeholder="由谁做" onValueChange={(owner) => change({ ...step, owner })} />
            </>
          )}
        />
      </Block>
      <Block title="筛选条件" about="换字段时，关系和值跟着换成合适的。" wide>
        <ConditionEditor aria-label="筛选条件" fields={conditionFields} value={filter} onValueChange={(value, meta) => {
          setFilter(value);
          say("筛选条件", value, meta);
        }} />
      </Block>
      <Block title="两栏挪动" about="Ctrl 加减、Shift 连选，双击直接挪过去。" wide>
        <TransferList aria-label="值班" options={people} defaultValue={["chen"]} titles={["全部成员", "本周值班"]} onValueChange={(value, meta) => say("本周值班", value, meta)} />
      </Block>
    </div>
  );
}
