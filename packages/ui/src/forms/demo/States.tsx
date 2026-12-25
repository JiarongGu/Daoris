import { useState } from "react";
import { WordsProvider } from "../../foundation/words.tsx";
import {
  Checkbox, Chips, Combobox, Field, FieldGroup, FormsProvider, MultiSelect, NumberField, PinField, RadioGroup, Segmented, Select, Slider, Switch, TextArea, TextField, TokenField,
} from "../index.ts";
import type { FieldProps, Size } from "../index.ts";
import { cities, thousands } from "./data.ts";
import { Block } from "./parts.tsx";

const long = "一个特别特别长的名字，长到任何一格都放不下，用来看它会不会把旁边的东西挤走 with-an-unbroken-word-that-never-ends-0123456789";

const cases: { title: string; props: Partial<FieldProps> }[] = [
  { title: "平常", props: { hint: "一句提示" } },
  { title: "出错", props: { error: "这里需要改一下" } },
  { title: "提醒", props: { warning: "可以这样，但要想清楚" } },
  { title: "通过", props: { success: "可以使用" } },
  { title: "检查中", props: { busy: true } },
  { title: "只读", props: { readOnly: true } },
  { title: "停用", props: { disabled: true } },
];

export function StatesDemo() {
  const [size, setSize] = useState<Size>("md");
  return (
    <div className="du-forms-demo-grid">
      <Block title="同一套控件的七种状态" wide>
        <Segmented aria-label="尺寸" size="sm" value={size} onChange={setSize} options={[{ value: "sm", label: "小" }, { value: "md", label: "中" }, { value: "lg", label: "大" }]} />
        <FormsProvider size={size}>
          <div className="du-forms-demo-matrix">
            {cases.map(({ title, props }) => (
              <div key={title}>
                <Field label={title} {...props}><TextField defaultValue="文字" clearable /></Field>
                <Field {...props} hint={undefined} error={undefined} warning={undefined} success={undefined} busy={false}><Select aria-label={`${title}：下拉`} invalid={Boolean(props.error)} options={cities} defaultValue="上海" /></Field>
                <NumberField aria-label={`${title}：数字`} defaultValue={12} disabled={props.disabled} readOnly={props.readOnly} invalid={Boolean(props.error)} suffix="天" />
                <Slider aria-label={`${title}：滑块`} defaultValue={40} disabled={props.disabled} readOnly={props.readOnly} />
                <Checkbox label="勾选" defaultChecked disabled={props.disabled} invalid={Boolean(props.error)} />
                <Switch label="开关" defaultChecked disabled={props.disabled} />
              </div>
            ))}
          </div>
        </FormsProvider>
      </Block>
      <Block title="很长的内容">
        <Field label={long} description={long} error={long}><TextField defaultValue={long} /></Field>
        <Select aria-label="长选项" options={[{ value: "a", label: long, description: long }, { value: "b", label: "短的" }]} defaultValue="a" />
        <MultiSelect aria-label="长标签" options={[{ value: "a", label: long }, ...cities]} defaultValue={["a", "北京", "上海", "广州", "深圳", "杭州", "南京", "苏州", "成都"]} />
        <RadioGroup aria-label="长说明" defaultValue="a" layout="cards" options={[{ value: "a", label: long, description: long }, { value: "b", label: "短的" }]} />
      </Block>
      <Block title="没有、很多、取不到">
        <Field label="没有选项"><Select options={[]} searchable={false} empty="还没有项目，先建一个" /></Field>
        <Field label="六千个选项" hint="只画看得见的"><MultiSelect options={thousands} /></Field>
        <Field label="取不到"><Select load={() => Promise.reject(new Error("offline"))} /></Field>
        <Field label="至少两个字才搜"><Combobox minQuery={2} load={async (query) => cities.filter((city) => city.label.includes(query))} placeholder="输入城市" /></Field>
        <Field label="超出范围" error="最多 100"><NumberField defaultValue={128} /></Field>
        <Field label="空的多行"><TextArea minRows={2} placeholder="什么也没写" /></Field>
      </Block>
      <Block title="整组停用">
        <FieldGroup title="高级设置" description="升级之后可以修改" disabled>
          <Field label="并行"><NumberField defaultValue={2} /></Field>
          <Field label="标签"><TokenField defaultValue={["一", "二"]} /></Field>
          <Field label="验证码" group><PinField defaultValue="482" aria-label="验证码" /></Field>
          <Chips aria-label="话题" options={[{ value: "a", label: "设计" }, { value: "b", label: "开发" }]} defaultValue={["a"]} />
        </FieldGroup>
      </Block>
      <Block title="English">
        <WordsProvider locale="en-US">
          <Field label="City" optional><Select options={[{ value: "a", label: "Shanghai" }, { value: "b", label: "Lisbon" }]} clearable searchable /></Field>
          <Field label="Budget"><NumberField defaultValue={1234567.5} step={0.5} prefix="$" /></Field>
          <Field label="Tags"><TokenField /></Field>
        </WordsProvider>
      </Block>
    </div>
  );
}
