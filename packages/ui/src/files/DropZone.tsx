import type { RootProps } from "../foundation/utils.ts";
import { useFileWords, type FileWords } from "./words.ts";
import { useId, useState } from "react";
import type { ClipboardEvent, ReactNode } from "react";
import { Spinner } from "../foundation/Spinner.tsx";
import { Icon } from "../foundation/Icon.tsx";
import { IconButton } from "../foundation/Button.tsx";
import "./base.css";
import "./assets.css";
import { ProgressBar } from "../foundation/Loading.tsx";
import { fileItems, isOutsideDrag, readOutsideFiles } from "./drag.ts";
import { useDropRegion } from "./drop.ts";
import { describeAccept, formatBytes, matchesAccept, refusalOf } from "./format.ts";
import { FileName } from "./Glyph.tsx";
import { cx } from "./hooks.ts";
import { useFilePick } from "./pick.tsx";

export type RejectReason = "type" | "size" | "empty" | "count" | "duplicate" | "folder" | "custom";

export interface FileRejection {
  name: string;
  reason: RejectReason;
  /** 给人看的一句话。 */
  message: string;
  file?: File;
}

export interface FileIntake {
  accepted: File[];
  /** 只在 allowFolders 时有。 */
  folders: string[];
  rejected: FileRejection[];
}

export interface FileRules {
  /** 与 input 的 accept 同一写法。 */
  accept?: string;
  /** 单个文件最大多少字节。 */
  maxSize?: number;
  /** 一共最多几个，连已有的一起算。 */
  maxFiles?: number;
  /** 已经有几个了。 */
  already?: number;
  /** 已有的名字。给了，同名的就不收，一起放进来的几个之间也算；同名也要的不给。 */
  taken?: readonly string[];
  allowFolders?: boolean;
  validate?: (file: File) => string | null;
}

/** 逐个检查，说清楚哪个为什么不收。只看名字、类型和大小，不读内容。 */
export function sortIntake(w: FileWords, files: readonly File[], folders: readonly string[], rules: FileRules): FileIntake {
  const intake: FileIntake = { accepted: [], folders: rules.allowFolders ? [...folders] : [], rejected: [] };
  const seen = rules.taken && new Set(rules.taken.map((name) => name.toLocaleLowerCase()));
  const refuse = (file: File, reason: RejectReason, message: string) => intake.rejected.push({ name: file.name, reason, message, file });
  if (!rules.allowFolders) for (const name of folders) intake.rejected.push({ name, reason: "folder", message: w.noFolders });
  for (const file of files) {
    const own = rules.validate?.(file);
    const why = refusalOf(file, rules);
    if (why === "type") refuse(file, why, w.onlyKinds(describeAccept(w, rules.accept)));
    else if (why === "empty") refuse(file, why, w.emptyFile);
    else if (why === "size") refuse(file, why, w.tooBig(formatBytes(file.size), formatBytes(rules.maxSize)));
    else if (seen?.has(file.name.toLocaleLowerCase())) refuse(file, "duplicate", w.nameTaken);
    else if (own) refuse(file, "custom", own);
    else if (rules.maxFiles !== undefined && (rules.already ?? 0) + intake.accepted.length >= rules.maxFiles) refuse(file, "count", w.atMostHere(rules.maxFiles));
    else {
      seen?.add(file.name.toLocaleLowerCase());
      intake.accepted.push(file);
    }
  }
  return intake;
}

export interface DropZoneProps extends FileRules, RootProps {
  /** panel 是一整块，strip 是一条，cover 包住内容、只在拖着文件时出现。 */
  variant?: "panel" | "strip" | "cover";
  onFiles: (intake: FileIntake) => void;
  /** 自己打开选择器。不写就用浏览器的文件选择框。 */
  onBrowse?: () => void;
  title?: ReactNode;
  description?: ReactNode;
  multiple?: boolean;
  disabled?: boolean;
  /** 不能用的原因，替换提示文字。 */
  disabledReason?: string;
  busy?: boolean;
  /** 在自己画拒收说明时关掉内置的。 */
  hideRejections?: boolean;
  children?: ReactNode;
}

/** 收文件的地方：拖、贴、点都行。途中就说收不收，不收的逐个说明原因。 */
export function DropZone(props: DropZoneProps) {
  const w = useFileWords();
  const { variant = "panel", onFiles, onBrowse, accept, maxSize, maxFiles, already = 0, multiple = true, disabled, disabledReason, busy, hideRejections, children, className } = props;
  const [refused, setRefused] = useState<FileRejection[]>([]);
  const id = useId();
  const full = maxFiles !== undefined && already >= maxFiles;
  const closed = Boolean(disabled) || full || Boolean(busy);

  const take = (files: readonly File[], folders: readonly string[]) => {
    if (files.length + folders.length === 0) return;
    const intake = sortIntake(w, files, folders, { ...props, maxFiles: multiple ? maxFiles : 1, already: multiple ? already : 0 });
    setRefused(intake.rejected);
    onFiles(intake);
  };

  /* 途中只知道有几个、各是什么类型。扩展名要放下才看得到，所以拿不准时按收处理。 */
  const glance = (data: DataTransfer) => {
    const items = fileItems(data);
    const rules = (accept ?? "").split(",").map((rule) => rule.trim()).filter(Boolean);
    const sure = rules.length > 0 && rules.every((rule) => rule.includes("/")) && items.length > 0 && items.every((item) => item.type !== "");
    return { count: items.length, ok: !closed && (!sure || items.some((item) => matchesAccept({ name: "", type: item.type }, accept))) };
  };

  const { over, props: region } = useDropRegion({
    glance: ({ dataTransfer }) => (isOutsideDrag(dataTransfer) ? glance(dataTransfer) : null),
    onDrop: (data) => {
      if (closed) return;
      const { files, folders } = readOutsideFiles(data);
      take(files, folders);
    },
    effect: ({ ok }) => (ok ? "copy" : "none"),
  });
  const pick = useFilePick((files) => take(files, []));
  const dropProps = {
    ...region,
    onPaste: (event: ClipboardEvent) => {
      const { files, folders } = readOutsideFiles(event.clipboardData);
      if (closed || files.length + folders.length === 0) return;
      event.preventDefault();
      event.stopPropagation();
      take(files, folders);
    },
  };

  const limits = [accept && describeAccept(w, accept), maxSize !== undefined && w.eachUpTo(formatBytes(maxSize)), maxFiles !== undefined && multiple && w.atMost(maxFiles)].filter(Boolean).join(" · ");
  const status = over ? (over.ok ? w.dropToAdd(over.count > 1 ? w.fileCount(over.count) : "") : full ? w.fullNow : disabled ? (disabledReason ?? w.cannotAdd) : busy ? w.busyBefore : w.onlyHere(describeAccept(w, accept))) : null;
  const hint = disabled && disabledReason ? disabledReason : full ? w.fullWith(maxFiles) : (props.description ?? limits);

  const refusals = !hideRejections && refused.length > 0 && (
    <div role="alert" className="du-files-drop-refused">
      <header>
        <Icon name="warning" />
        <span>{refused.length === 1 ? w.oneRefused : w.someRefused(refused.length)}</span>
        <IconButton icon="close" label={w.gotIt} size="xs" onClick={() => setRefused([])} />
      </header>
      <ul>
        {refused.slice(0, 5).map((one, index) => (
          <li key={`${one.name}-${index}`}>
            <FileName name={one.name} />
            <span>{one.message}</span>
          </li>
        ))}
        {refused.length > 5 && <li>{w.andMore}{" "}{refused.length - 5}{" "}{w.more}</li>}
      </ul>
    </div>
  );

  if (variant === "cover") {
    return (
      <div style={props.style} ref={props.ref} className={cx("du-files-root du-files-drop", className)} data-variant="cover" {...dropProps}>
        {children}
        {over && (
          <div className="du-files-drop-cover" data-tone={over.ok ? "accent" : "danger"}>
            <span className="du-files-drop-mark">
              <Icon name={over.ok ? "download" : "warning"} size="lg" />
            </span>
            <p className="du-files-drop-title">{status}</p>
            {over.ok && hint && <p className="du-files-drop-hint">{hint}</p>}
          </div>
        )}
        {refusals}
      </div>
    );
  }

  const browse = () => {
    if (closed) return;
    if (onBrowse) onBrowse();
    else pick.open({ accept, multiple });
  };

  return (
    <div style={props.style} ref={props.ref} className={cx("du-files-root du-files-drop", className)} data-variant={variant} data-over={over ? (over.ok ? "yes" : "no") : undefined} {...dropProps}>
      <button type="button" aria-disabled={closed || undefined} aria-busy={busy || undefined} aria-describedby={hint ? id : undefined} className="du-files-drop-area" onClick={browse}>
        <span className="du-files-drop-mark" aria-hidden="true">
          {busy ? <Spinner size="sm" /> : <Icon name={over && !over.ok ? "warning" : over ? "download" : "upload"} size={variant === "strip" ? "md" : "lg"} />}
        </span>
        <span className="du-files-drop-title">
          {status ??
            props.title ?? (
              <>
                {w.dropPasteOr}<u>{w.chooseFiles}</u>
              </>
            )}
        </span>
        {hint && (
          <span id={id} className="du-files-drop-hint">
            {hint}
          </span>
        )}
        {children}
      </button>
      {!onBrowse && pick.input}
      {busy && <ProgressBar size="sm" label={w.working} />}
      {refusals}
    </div>
  );
}
