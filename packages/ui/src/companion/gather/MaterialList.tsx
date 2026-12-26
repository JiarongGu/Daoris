import type { RootProps } from "../../foundation/utils.ts";
import { useState, type KeyboardEvent } from "react";
import { cx, FileGlyph, Icon, IconButton, inferKind, InlineMessage, Menu, Spinner, Timestamp, useActing, useRoving, type MenuEntry } from "../base.ts";
import { materialSize, sourceName } from "../core/material.ts";
import type { Handled, Material } from "../types.ts";
import { AppMark } from "../window/AppMark.tsx";
import { useCompanionWords } from "../words.tsx";
import { materialIcon } from "./GatherBar.tsx";
import "./gather.css";

export interface MaterialActs {
  onRemove?: (material: Material) => void;
  /** 从来源重新取一次。过期、失败时按钮直接露出来。 */
  onRefresh?: (material: Material) => Handled;
  /** 跟着来源更新，每次发送前重读。 */
  onFollowChange?: (material: Material, follow: boolean) => void;
  /** 回到来源窗口。 */
  onLocate?: (material: Material) => void;
  onOpen?: (material: Material) => void;
}

export interface MaterialCardProps extends MaterialActs, RootProps<HTMLLIElement> {
  material: Material;
}

/** 从桌面取来的一样东西：看得到内容、来源、范围，也看得到它是不是已经过期。 */
export function MaterialCard({ material, onRemove, onRefresh, onFollowChange, onLocate, onOpen, className, style, ref }: MaterialCardProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const { kind, name, from, text, preview, previewAlt, files, scope, state = "ready", error, progress, takenAt, follow, caution } = material;
  const reading = state === "reading" || acting.busy === "refresh";
  const old = state === "stale" || state === "failed";
  const refresh = onRefresh && (() => { void acting.run("refresh", () => onRefresh(material)); });
  const size = materialSize(material, words, words.locale);
  const facts = [words.gather.kinds[kind], scope, size].filter(Boolean).join(" · ");
  const trouble = acting.error ?? (state === "failed" ? error ?? words.gather.failed : state === "stale" ? words.gather.stale : undefined);
  const entries: (MenuEntry | false)[] = [
    !!refresh && { id: "refresh", label: words.gather.refresh, icon: <Icon name="refresh" />, disabled: reading, onSelect: refresh },
    !!onFollowChange && { id: "follow", label: words.gather.follow, description: words.gather.followed, checked: follow ?? false, onSelect: () => onFollowChange(material, !follow) },
    !!onLocate && !!from && { id: "locate", label: words.gather.locate, icon: <Icon name="arrowUpRight" />, disabled: from.state === "gone", onSelect: () => onLocate(material) },
  ];
  const menu = entries.filter((entry): entry is MenuEntry => entry !== false);
  const keys = (event: KeyboardEvent) => {
    if ((event.key !== "Delete" && event.key !== "Backspace") || !onRemove || !event.currentTarget.contains(event.target as Node)) return;
    event.preventDefault();
    // 卡片消失之前，焦点先去旁边那一张。
    const card = event.currentTarget;
    const beside = (card.nextElementSibling ?? card.previousElementSibling)?.querySelector<HTMLElement>("[data-material]");
    beside?.focus();
    onRemove(material);
  };
  const picture = preview
    ? <img src={preview} alt={previewAlt ?? ""} draggable={false} />
    : kind === "files" ? <FileGlyph kind={files?.length === 1 ? files[0]!.kind ?? inferKind(files[0]!.name) : "folder"} size={26} />
      : from && kind !== "clipboard" ? <AppMark app={from} size="sm" /> : <Icon name={materialIcon[kind]} size="lg" />;
  return (
    <li style={style} ref={ref} className={cx("du-companion-material", className)} data-state={reading ? "reading" : state} onKeyDown={keys}>
      <button type="button" data-material="" className="du-companion-material-main" aria-disabled={onOpen ? undefined : true} onClick={() => onOpen?.(material)}>
        <span className="du-companion-material-picture" data-picture={preview ? "" : undefined}>{reading ? <Spinner size="lg" /> : picture}</span>
        <span className="du-companion-material-words">
          <span className="du-companion-material-name">{text && kind === "selection" ? `“${text.replace(/\s+/gu, " ").slice(0, 80)}”` : name}</span>
          <span className="du-companion-material-facts">
            {reading ? `${words.gather.reading}${progress === undefined ? "" : ` ${Math.round(progress * 100)}%`}` : <>{from && <span>{from.title === name ? from.name : sourceName(from)}</span>}<span>{facts}</span>{follow && <span>{words.gather.follow}</span>}</>}
          </span>
          {trouble && !reading && <InlineMessage tone={state === "failed" || acting.error ? "danger" : "warning"} className="du-companion-material-note">
            {trouble}{state === "stale" && takenAt !== undefined && <> · <Timestamp at={takenAt} /></>}
          </InlineMessage>}
          {caution && !trouble && !reading && <InlineMessage tone="info" live={false} className="du-companion-material-note">{caution}</InlineMessage>}
        </span>
      </button>
      <span className="du-companion-material-acts">
        {old && refresh && <IconButton size="xs" icon="refresh" label={words.gather.refresh} busy={reading} onClick={refresh} />}
        {menu.length > 0 && <Menu entries={menu} label={name} trigger={<IconButton size="xs" icon="more" label={words.more} hint={false} />} />}
        {onRemove && <IconButton size="xs" icon="close" label={`${words.remove}“${name}”`} hint={words.remove} onClick={() => onRemove(material)} />}
      </span>
    </li>
  );
}

export interface MaterialListProps extends MaterialActs, RootProps {
  materials: readonly Material[];
  /** 先露几样，默认 3。 */
  limit?: number;
}

/**
 * 这一次从桌面取来的内容。要紧的是来源与新旧，所以和附件条分开。
 * 发送时用 materialAttachment 换成附件，交给已有的输入栏。
 */
export function MaterialList({ materials, limit = 3, className, style, ref, ...acts }: MaterialListProps) {
  const words = useCompanionWords();
  const [open, setOpen] = useState(false);
  const move = useRoving({ selector: "[data-material]", orientation: "vertical", loop: false });
  if (materials.length === 0) return null;
  // 只多出一样时直接列出来，不必再按一下。
  const folds = materials.length > limit + 1;
  const shown = folds && !open ? materials.slice(0, limit) : materials;
  return (
    <div style={style} ref={ref} className={cx("du-companion-materials", className)}>
      <ul aria-label={words.gather.list} onKeyDown={move}>{shown.map((material) => <MaterialCard key={material.id} material={material} {...acts} />)}</ul>
      {folds && (
        <button type="button" aria-expanded={open} className="du-companion-materials-more" onClick={() => setOpen(!open)}>
          {open ? words.gather.less : words.gather.more(materials.length - limit)}<Icon name={open ? "chevronUp" : "chevronDown"} size="sm" />
        </button>
      )}
    </div>
  );
}
