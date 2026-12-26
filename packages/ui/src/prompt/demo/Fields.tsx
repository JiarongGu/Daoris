import { useState, type ReactNode } from "react";
import { Field } from "../../forms/index.ts";
import { ActivityWords, EffortField, ModelField, RecipientParts, RecipientPicker, RecipientSeats, RequestChoices, type Recipient } from "../index.ts";
import { efforts, models, people } from "./data.ts";

const candidates: Recipient[] = people.map((who, at) => ({ who, duty: ["写第一稿", "挑毛病", "跑一遍", "定样子"][at], ...(at === 2 ? { unavailable: "正在另一处忙" } : {}) }));
const parts: Recipient[] = ["主笔", "审阅", "测试"].map((name) => ({ who: { id: name, name } }));

function Piece({ title, children }: { title: string; children: ReactNode }) {
  return <section style={{ display: "grid", gap: "var(--du-space-2)", justifyItems: "start" }}><h3 style={{ margin: 0 }}>{title}</h3>{children}</section>;
}

/** 单独拿到表单和别的面板里用的那几件。 */
export function Fields() {
  const [to, setTo] = useState<string[]>(["moyan"]), [seats, setSeats] = useState<string[]>(["moyan", "qingshan"]), [roles, setRoles] = useState<Record<string, string>>({ moyan: "主笔", qingshan: "审阅" });
  const [model, setModel] = useState<string | undefined>("yuan-l"), [effort, setEffort] = useState<string | undefined>("high"), [answer, setAnswer] = useState<string>();
  return (
    <div style={{ display: "grid", gap: "var(--du-space-8)", maxWidth: 560 }}>
      <Piece title="发给谁"><RecipientPicker people={candidates} value={to} onChange={setTo} align="start" everyoneDetail="谁合适谁来答" /></Piece>
      <Piece title="坐成一排"><RecipientSeats label="和谁聊" people={candidates} value={seats} onChange={setSeats} more={{ label: "再添一位", onSelect: () => {} }} /></Piece>
      <Piece title="谁担哪一份"><RecipientParts people={people.slice(0, 2).map((who) => ({ who, part: roles[who.id] ?? "主笔" }))} parts={parts} onChange={(id, part) => setRoles({ ...roles, [id]: part })} /></Piece>
      <Piece title="表单里选模型">
        <div style={{ display: "grid", gap: "var(--du-space-4)", width: 320 }}>
          <Field label="模型"><ModelField models={models} efforts={efforts} value={model} effort={effort} onSelect={(next, choice) => { setModel(next.id); setEffort(choice.effort); }} onClear={() => setModel(undefined)} placeholder="跟着项目走" /></Field>
          <EffortField label="想多深" efforts={efforts} value={effort} model={models.find(({ id }) => id === model)} onChange={setEffort} />
        </div>
      </Piece>
      <Piece title="几个答复里挑一个">
        <RequestChoices label="展位怎么排" onSelect={setAnswer} choices={[{ id: "river", label: "沿河一排", description: "人流最顺", recommended: true }, { id: "ring", label: "围成一圈", description: "中间留出表演的地方" }]} />
        <small role="status">{answer ? `选了 ${answer}` : "还没选"}</small>
      </Piece>
      <Piece title="正在做什么">{(["running", "stopping", "offline"] as const).map((activity) => <ActivityWords key={activity} activity={activity} />)}</Piece>
    </div>
  );
}
