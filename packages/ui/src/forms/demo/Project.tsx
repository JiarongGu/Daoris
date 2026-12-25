import { useState } from "react";
import { Button } from "../../foundation/button.tsx";
import {
  Checkbox, email, Form, FormBar, FormField, FormIssues, FormList, FieldGroup, KeyValueEditor, maxLength, minItems, NumberField, pattern, RadioGroup, required,
  RichEditor, Select, Slider, Switch, TextField, TokenField, useForm, useFormState, webAddress, when, advise, between, emptyDoc, mentionTrigger, minLength,
} from "../index.ts";
import type { Doc, KeyValue } from "../index.ts";
import { models, pause, people } from "./data.ts";

interface Project {
  name: string;
  slug: string;
  kind: "talk" | "repo";
  address: string;
  owner: string | null;
  invites: string[];
  model: string;
  budget: number | null;
  share: number;
  brief: Doc;
  stages: { title: string; days: number | null }[];
  variables: KeyValue[];
  notify: boolean;
  agree: boolean;
}

const initial: Project = {
  name: "", slug: "", kind: "talk", address: "", owner: null, invites: [], model: "deep", budget: 200, share: 30, brief: emptyDoc(),
  stages: [{ title: "梳理需求", days: 2 }], variables: [], notify: true, agree: false,
};

const emailShape = email();

/** 一张完整的表单：同步、异步、联动、列表、服务器退回，都在里面。 */
export function ProjectDemo() {
  const [refuse, setRefuse] = useState(false);
  const [saved, setSaved] = useState("");
  const form = useForm<Project>({
    initial,
    rules: {
      name: [required("给项目起个名字"), minLength(2), maxLength(24), async (value: string, { signal }) => {
        await pause(700, signal);
        return value.trim() === "道衍" ? "这个名字已经有人用了" : null;
      }],
      slug: [required(), pattern(/^[a-z][a-z\d-]*$/, "小写字母开头，只用小写字母、数字和连字符")],
      address: when((values: Project) => values.kind === "repo", required("填写仓库地址")),
      owner: required("选一位负责人"),
      budget: [required("填写预算"), between(10, 5000), advise((value: number | null) => ((value ?? 0) > 1000 ? "超过一千，开始前会再问你一次" : null))],
      invites: advise(minItems(1, "还没有邀请任何人，之后也可以加")),
      "stages.*.title": required("这一步叫什么"),
      "stages.*.days": [required("几天"), between(1, 60)],
      brief: required("写两句要做什么"),
      agree: required("需要你确认之后才会开始"),
    },
    check: (values) => ({
      address: values.kind === "repo" && values.address ? (webAddress()(values.address, { values, path: "address", signal: new AbortController().signal }) as string | null) : null,
      share: (values.budget ?? 0) > 1000 && values.share > 60 ? "预算超过一千时，单日占比不能超过 60%" : null,
      stages: values.stages.length === 0 ? "至少要有一个阶段" : null,
    }),
    submit: async (values) => {
      await pause(1100);
      if (refuse) return { message: "服务器没有接受", issues: { slug: `“${values.slug}”刚刚被别人占用` } };
      return undefined;
    },
  });
  const kind = useFormState(form, (state) => state.values.kind);
  const total = useFormState(form, (state) => state.values.stages.reduce((sum, stage) => sum + (stage.days ?? 0), 0));

  return (
    <Form form={form} saveKey aria-label="新建项目" className="du-forms-demo-form" onSaved={(values) => setSaved(`已建立“${values.name}”，共 ${values.stages.length} 个阶段`)}>
      <FormIssues form={form} />
      <FieldGroup title="基本情况" description="名字填“道衍”可以看到异步检查的结果。" columns={2}>
        <FormField form={form} name="name" label="项目名称" required success="可以使用">
          {(field) => <TextField {...field.bind} limit={24} placeholder="例如：秋季改版" />}
        </FormField>
        <FormField form={form} name="slug" label="标识" required hint="用在地址里，建好后不能改">
          {(field) => <TextField {...field.bind} prefix="work/" spellCheck={false} />}
        </FormField>
        <FormField form={form} name="owner" label="负责人" required>
          {(field) => <Select {...field.bind} options={people} searchable placeholder="输入姓名或拼音首字母" />}
        </FormField>
        <FormField form={form} name="invites" label="邀请成员" optional>
          {(field) => <TokenField {...field.bind} placeholder="邮箱，可一次粘贴多个" tidy={(text) => text.trim().toLowerCase()} check={(text) => emailShape(text, { values: null, path: "", signal: new AbortController().signal }) as string | null} />}
        </FormField>
      </FieldGroup>

      <FormField form={form} name="kind" label="从哪里开始" group>
        {(field) => (
          <RadioGroup
            {...field.bind}
            look="cards"
            options={[
              { value: "talk", label: "一段对话", description: "说清楚要做什么，再决定要不要建仓库", note: "推荐" },
              { value: "repo", label: "已有仓库", description: "读取代码与文档，在分支上工作" },
            ]}
          />
        )}
      </FormField>
      {kind === "repo" ? (
        <FormField form={form} name="address" label="仓库地址" required>
          {(field) => <TextField {...field.bind} type="url" placeholder="https://" clearable />}
        </FormField>
      ) : null}

      <FormField form={form} name="brief" label="要做什么" required description="支持 Markdown 记号；@ 可以提到人。">
        {(field) => <RichEditor {...field.bind} minRows={3} placeholder="目标、范围、什么算做完" triggers={mentions} />}
      </FormField>

      <FieldGroup title="投入" columns={3}>
        <FormField form={form} name="model" label="默认模型">
          {(field) => <Select {...field.bind} onValueChange={(value) => value && field.set(value)} options={models} />}
        </FormField>
        <FormField form={form} name="budget" label="预算上限" hint="可以直接写 80*12">
          {(field) => <NumberField {...field.bind} prefix="¥" suffix="/ 月" step={10} min={0} />}
        </FormField>
        <FormField form={form} name="share" label="单日最多用掉">
          {(field) => <Slider {...field.bind} step={5} format={(value) => `${value}%`} />}
        </FormField>
      </FieldGroup>

      <FormField form={form} name="stages" label={`阶段（共 ${total} 天）`} group>
        {() => (
          <FormList form={form} name="stages">
            {({ items, add, remove, move }) => (
              <div className="du-forms-demo-stages">
                {items.map(({ key, index }) => (
                  <div key={key} className="du-forms-demo-stage">
                    <FormField form={form} name={`stages.${index}.title`}>
                      {(field) => <TextField {...field.bind} aria-label={`第 ${index + 1} 个阶段的名称`} placeholder="阶段名称" />}
                    </FormField>
                    <FormField form={form} name={`stages.${index}.days`}>
                      {(field) => <NumberField {...field.bind} aria-label={`第 ${index + 1} 个阶段的天数`} suffix="天" min={0} />}
                    </FormField>
                    <Button variant="ghost" disabled={index === 0} onClick={() => move(index, index - 1)}>上移</Button>
                    <Button variant="ghost" onClick={() => remove(index)}>移除</Button>
                  </div>
                ))}
                <Button size="sm" onClick={() => add({ title: "", days: null })}>添加阶段</Button>
              </div>
            )}
          </FormList>
        )}
      </FormField>

      <FormField form={form} name="variables" label="环境变量" optional group description="可以直接粘贴整个 .env 文件。">
        {(field) => <KeyValueEditor {...field.bind} keyPlaceholder="NAME" checkKey={(key) => (/^[A-Za-z_]\w*$/.test(key) ? null : "只用字母、数字和下划线，不能以数字开头")} />}
      </FormField>

      <FormField form={form} name="notify" group>
        {(field) => <Switch {...field.check} trailing label="需要我处理时提醒" description="只在等你决定的时候出声，完成的事安静地记下来。" />}
      </FormField>
      <FormField form={form} name="agree" group>
        {(field) => <Checkbox {...field.check} label="我知道它会用我的账号开始工作" />}
      </FormField>

      <div className="du-forms-demo-line">
        <Switch size="sm" checked={refuse} onCheckedChange={setRefuse} label="让服务器退回这一次提交" />
        <span role="status">{saved}</span>
      </div>
      <FormBar form={form} submitLabel="建立项目" discardLabel="全部重填" always sticky />
    </Form>
  );
}

const mentions = [mentionTrigger({ kind: "person", options: people, label: "成员" })];
