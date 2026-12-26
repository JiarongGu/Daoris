import { useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { ProjectAccess, type ProjectMember } from "../projects/ProjectAccess.tsx";
import { ProjectConversations } from "../projects/ProjectConversations.tsx";
import { ProjectDialog, ProjectPicker } from "../projects/Create.tsx";
import { ProjectHeader, ProjectLibrary } from "../projects/Library.tsx";
import { RepositoryMap } from "../projects/Repositories.tsx";
import type { Project } from "../projects/types.ts";
import { conversations, he, me, projects, repositories, su } from "./data.ts";
import { Piece, useStand } from "./Kit.tsx";

export function ProjectsDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [list, setList] = useState(projects);
  const [threads, setThreads] = useState(conversations);
  const [repos, setRepos] = useState(repositories);
  const [members, setMembers] = useState<ProjectMember[]>([{ actor: me, role: "owner" }, { actor: su, role: "editor" }]);
  const [visibility, setVisibility] = useState<"private" | "team">("team");
  const [opened, setOpened] = useState<string>();
  const [dialog, setDialog] = useState<{ project?: Project; name?: string }>();
  const [picked, setPicked] = useState<string | undefined>("guide");
  const change = (id: string, next: Partial<Project>) => setList((old) => old.map((each) => (each.id === id ? { ...each, ...next } : each)));
  const blank = stage !== "ready";
  const now = list.find((each) => each.id === opened);
  const shared = {
    onPin: async (project: Project, pinned: boolean) => { await act(`onPin(${project.name}, ${pinned})`, 200); change(project.id, { pinned }); },
    onArchive: async (project: Project, archived: boolean) => { await act(`onArchive(${project.name}, ${archived})`); change(project.id, { archived }); },
    onDuplicate: async (project: Project) => { await act(`onDuplicate(${project.name})`); setList((old) => [{ ...project, id: crypto.randomUUID(), name: `${project.name}（副本）`, pinned: false, updatedAt: Date.now(), counts: { knowledge: project.counts?.knowledge } }, ...old]); },
    onDelete: async (project: Project) => { await act(`onDelete(${project.name})`); setList((old) => old.filter((each) => each.id !== project.id)); setOpened(undefined); },
  };
  return (
    <>
      <Piece wide name={now ? "ProjectHeader + ProjectConversations" : "ProjectLibrary"} note={now ? "名字和目标点一下就能改" : "点一张卡进入项目页；试试搜索、归档，以及只能使用、不能修改的那一个"}>
        {now ? (
          <div className="du-context-stack du-context-stack-loose">
            <ProjectHeader project={now} onBack={() => setOpened(undefined)} {...shared} onChange={async (next) => { await act(`onChange(${Object.keys(next)[0]})`, 300); change(now.id, next); }} onManageAccess={() => say("onManageAccess()")} />
            <ProjectConversations conversations={threads} onStart={() => say("onStart()")} onOpen={(each) => { say(`onOpen(${each.title})`); setThreads((old) => old.map((one) => (one.id === each.id ? { ...one, unread: false } : one))); }}
              onPin={async (each, pinned) => { await act(`onPin(${pinned})`, 200); setThreads((old) => old.map((one) => (one.id === each.id ? { ...one, pinned } : one))); }}
              onRename={async (each, title) => { await act(`onRename(${title})`, 300); setThreads((old) => old.map((one) => (one.id === each.id ? { ...one, title } : one))); }}
              onMove={(each) => say(`onMove(${each.title})`)} onMoveOut={async (each) => { await act("onMoveOut()"); setThreads((old) => old.filter((one) => one.id !== each.id)); }}
              onDelete={async (each) => { await act("onDelete()"); setThreads((old) => old.filter((one) => one.id !== each.id)); }} />
          </div>
        ) : (
          <ProjectLibrary projects={blank ? [] : list} loading={status === "loading"} error={status === "error" ? "网络断开了，恢复后会自动重试。" : undefined} onRetry={retry} currentId="guide" onOpen={(project) => { say(`onOpen(${project.name})`); setOpened(project.id); }} onCreate={() => setDialog({})} onEdit={(project) => setDialog({ project })} {...shared} />
        )}
      </Piece>
      <Piece name="ProjectPicker" note="放在输入框旁边，给一次对话选项目">
        <ProjectPicker id="demo-picker" projects={list} value={picked} onChange={async (id) => { await act(`onChange(${id ?? "不放进项目"})`, 300); setPicked(id); }} onCreate={(name) => setDialog({ name })} />
      </Piece>
      <Piece name="ProjectAccess" note="最后一位拥有者不能降级">
        <ProjectAccess visibility={visibility} members={members} selfId="me" candidates={[he, su, { id: "wen", name: "温书屏", role: "平面设计", hue: 8 }, { id: "ji", name: "季长川", role: "志愿者", hue: 1 }]}
          onVisibilityChange={async (next) => { await act(`onVisibilityChange(${next})`, 200); setVisibility(next); }} onAdd={async (actor, role) => { await act(`onAdd(${actor.name})`, 300); setMembers((old) => [...old, { actor, role }]); }}
          onRoleChange={async (member, role) => { await act(`onRoleChange(${member.actor.name}, ${role})`, 200); setMembers((old) => old.map((each) => (each.actor.id === member.actor.id ? { ...each, role } : each))); }} onRemove={async (member) => { await act(`onRemove(${member.actor.name})`, 300); setMembers((old) => old.filter((each) => each.actor.id !== member.actor.id)); }} />
      </Piece>
      <Piece wide name="RepositoryMap" note="指着 specimen-data 看影响范围；在菜单里改依赖，会成环的选项已经挡住">
        <RepositoryMap repositories={stage === "empty" ? [] : repos} onAdd={() => say("onAdd()")} onOpen={(each) => say(`onOpen(${each.name})`)}
          onUsesChange={async (each, uses) => { await act(`onUsesChange(${each.name})`, 200); setRepos((old) => old.map((one) => (one.id === each.id ? { ...one, uses } : one))); }}
          onIncludedChange={async (each, included) => { await act(`onIncludedChange(${each.name}, ${included})`, 200); setRepos((old) => old.map((one) => (one.id === each.id ? { ...one, included } : one))); }}
          onRemove={async (each) => { await act(`onRemove(${each.name})`); setRepos((old) => old.filter((one) => one.id !== each.id)); }} />
      </Piece>
      {dialog && (
        <ProjectDialog project={dialog.project} isNameFree={(name) => !list.some((each) => each.name === name)} onClose={() => setDialog(undefined)}
          starts={[{ id: "blank", label: "空白", description: "自己写指令，自己放资料", icon: "plus" }, { id: "folder", label: "一个文件夹", description: "把里面的文件当作知识", icon: "folder" }, { id: "repo", label: "代码仓库", description: "可以加几个，写清依赖", icon: "branch" }, { id: "template", label: "从模板", description: "还没有保存过模板", icon: "copy", blocked: "还没有保存过模板" }]}
          onSubmit={async (draft) => {
            await act(`onSubmit(${draft.name})`, 700);
            if (dialog.project) change(dialog.project.id, { name: draft.name, description: draft.description, hue: draft.hue });
            else setList((old) => [{ id: crypto.randomUUID(), name: draft.name, description: draft.description, hue: draft.hue, updatedAt: Date.now(), createdAt: Date.now() }, ...old]);
          }} />
      )}
      <Piece name="ProjectDialog" note="新建与编辑共用，关掉前会问未保存的修改"><Button icon="plus" onClick={() => setDialog({})}>打开新建项目</Button></Piece>
    </>
  );
}
