import { useEffect, useId, useMemo, useRef, useState, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { ControlList, controlDefault, missingControls, type Control, type ControlValue, type ControlValues } from "../core/Controls.tsx";
import { formatBytes, safeFileName } from "../core/format.ts";
import { Button, cx, Icon, isComposing, renderIcon, useSharedWords, type IconSource } from "../core/foundation.ts";
import { useArtifactWords } from "../words.tsx";
import "../core/controls.css";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { NativeSelect, Input } from "../../foundation/Input.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import "./export.css";

export interface ExportFormat {
  id: string;
  label: string;
  /** 扩展名，不带点。 */
  extension: string;
  description?: string;
  icon?: IconSource;
  /** 这种格式自己的选项：纸张、清晰度、要不要带备注。 */
  options?: readonly Control[];
  disabledReason?: string;
}

export interface ExportPlace {
  id: string;
  label: string;
  icon?: IconSource;
  description?: string;
  disabledReason?: string;
}

export interface ExportRequest {
  format: string;
  place: string | undefined;
  /** 完整的文件名，扩展名已经带上。 */
  name: string;
  options: ControlValues;
}

/** 导出进行到哪里。由应用掌管，对话框只负责画。 */
export type ExportJob =
  | { status: "running"; label?: string; value?: number }
  | { status: "done"; file: string; bytes?: number; note?: string }
  | { status: "failed"; error: string };

export interface ExportDialogProps {
  open: boolean;
  onClose: () => void;
  /** 默认文件名，不带扩展名。 */
  name: string;
  formats: readonly ExportFormat[];
  /** 存到哪里：下载、项目文件夹、已连接的网盘。只有一处时不显示。 */
  places?: readonly ExportPlace[] | undefined;
  defaultFormat?: string | undefined;
  job?: ExportJob | undefined;
  onExport: (request: ExportRequest) => unknown;
  onCancel?: (() => unknown) | undefined;
  /** 做完之后能做的事，例如打开、在文件夹里显示。 */
  doneActions?: ReactNode;
  /** 做完之后再导出一份。 */
  onReset?: (() => void) | undefined;
}

/** 导出：选格式、调选项、看进度。做完留在原处，告诉你文件在哪。 */
export function ExportDialog({ open, onClose, name, formats, places = [], defaultFormat, job, onExport, onCancel, doneActions, onReset }: ExportDialogProps) {
  const t = useArtifactWords();
  const shared = useSharedWords();
  const nameId = useId();
  const usable = formats.find((format) => format.id === defaultFormat && !format.disabledReason) ?? formats.find((format) => !format.disabledReason);
  const [formatId, setFormat] = useState(usable?.id);
  const [placeId, setPlace] = useState(places.find((place) => !place.disabledReason)?.id);
  const [file, setFile] = useState(name);
  const [chosen, setChosen] = useState<Record<string, ControlValues>>({});
  const [checked, setChecked] = useState(false);
  const act = useAct(onExport);
  useEffect(() => { if (open) { setFile(name); setChecked(false); } }, [open, name]);

  const format = formats.find((item) => item.id === formatId);
  const options = useMemo<ControlValues>(() => ({
    ...Object.fromEntries((format?.options ?? []).map((control) => [control.id, controlDefault(control)])),
    ...(format ? chosen[format.id] : {}),
  }), [format, chosen]);
  const running = job?.status === "running" || act.busy;
  const clean = safeFileName(file);
  const problem = act.error ?? (job?.status === "failed" ? job.error : undefined);

  const start = () => {
    if (!format) return;
    setChecked(true);
    if (!clean || missingControls(format.options ?? [], options).length > 0) return;
    void act.run({ format: format.id, place: placeId, name: `${clean}.${format.extension}`, options });
  };

  if (job?.status === "done") {
    return (
      <Dialog open={open} onOpenChange={onClose} width="sm" title={t.export.done} footer={<>{onReset && <Button variant="ghost" onClick={onReset}>{t.export.again}</Button>}{doneActions}<Button variant="solid" onClick={onClose}>{t.common.done}</Button></>}>
        <div className="du-artifacts-export-done">
          <span><Icon name="check" size="xl" /></span>
          <div><strong>{job.file}</strong><small>{[job.bytes === undefined ? undefined : formatBytes(job.bytes, shared.locale), job.note].filter(Boolean).join(" · ")}</small></div>
        </div>
      </Dialog>
    );
  }
  return (
    <Dialog open={open} onOpenChange={onClose} busy={running && !onCancel} beforeClose={(why) => why !== "outside" || !running} width={format?.options?.length ? "lg" : "md"} title={t.export.title} className="du-artifacts-export"
      footer={running
        ? <>{onCancel && <Button onClick={() => void onCancel()}>{t.export.cancel}</Button>}<Button variant="solid" busy busyLabel={t.export.running}>{t.export.start}</Button></>
        : <><Button variant="ghost" onClick={onClose}>{t.common.cancel}</Button><Button variant="solid" icon="download" disabled={!format} onClick={start}>{problem ? t.export.retry : t.export.start}</Button></>}
      footerStart={running && <ProgressBar size="sm" max={1} label={t.export.running} value={job?.status === "running" ? job.value : undefined} />}>
      <div className="du-artifacts-export-grid" data-options={Boolean(format?.options?.length) || undefined}>
        <div>
          {problem && <Callout size="sm" tone="danger">{problem}</Callout>}
          <RadioGroup layout="cards" size="sm" aria-label={t.export.format} value={formatId} disabled={running} onChange={(id) => { setFormat(id); setChecked(false); }}
            options={formats.map((item) => ({ value: item.id, label: item.label, description: item.description ?? `.${item.extension}`, icon: item.icon ?? "file", disabledReason: item.disabledReason }))} />
        </div>
        <div>
          <div className="du-artifacts-control">
            <label htmlFor={nameId}>{t.export.name}</label>
            <span className="du-artifacts-suffix">
              <Input id={nameId} value={file} disabled={running} aria-invalid={(checked && !clean) || undefined} onChange={setFile}
                onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); start(); } }} />
              {format && <span>.{format.extension}</span>}
            </span>
            {checked && !clean && <p role="alert" className="du-artifacts-control-problem">{t.common.required}</p>}
          </div>
          {places.length > 1 && (
            <div className="du-artifacts-control">
              <span>{t.export.place}</span>
              <NativeSelect block label={t.export.place} value={placeId ?? ""} disabled={running} options={places.filter((place) => !place.disabledReason).map((place) => ({ value: place.id, label: place.label }))} onChange={setPlace} />
              {places.find((place) => place.id === placeId)?.description && <p className="du-artifacts-control-help">{places.find((place) => place.id === placeId)?.description}</p>}
            </div>
          )}
          {format?.options && <ControlList controls={format.options} values={options} disabled={running} showMissing={checked}
            onChange={(id: string, value: ControlValue) => setChosen((old) => ({ ...old, [format.id]: { ...old[format.id], [id]: value } }))} />}
        </div>
      </div>
      {job?.status === "running" && job.label && <p role="status" className="du-artifacts-export-step">{job.label}</p>}
    </Dialog>
  );
}

export interface SavePlace {
  id: string;
  label: string;
  description?: string;
  icon?: IconSource;
  /** 层级，画成缩进。 */
  depth?: number;
  disabledReason?: string;
}

export interface SaveAsRequest {
  /** 完整的文件名，扩展名已经带上。 */
  name: string;
  place: string;
  /** 同名时怎么办：都留着，或者把原来的换掉。没有同名就没有这一项。 */
  conflict?: "keep-both" | "replace";
}

export interface SaveAsDialogProps {
  open: boolean;
  onClose: () => void;
  name: string;
  extension?: string | undefined;
  places: readonly SavePlace[];
  defaultPlace?: string | undefined;
  /** 查有没有同名的。返回那个文件的说明就是有，undefined 就是没有。 */
  onCheck?: ((file: string, place: string) => string | undefined | Promise<string | undefined>) | undefined;
  onSave: (request: SaveAsRequest) => unknown;
  /** 用应用自己的文件夹选择器代替默认的列表。 */
  renderPlaces?: ((value: string, onChange: (place: string) => void) => ReactNode) | undefined;
  title?: string | undefined;
}

/** 另存：起名字、选位置，遇到同名先说清楚再动手。 */
export function SaveAsDialog({ open, onClose, name, extension, places, defaultPlace, onCheck, onSave, renderPlaces, title }: SaveAsDialogProps) {
  const t = useArtifactWords();
  const id = useId();
  const [file, setFile] = useState(name);
  const [place, setPlace] = useState(defaultPlace ?? places.find((item) => !item.disabledReason)?.id ?? "");
  const [existing, setExisting] = useState<string>();
  const [answer, setAnswer] = useState<"keep-both" | "replace">("keep-both");
  const act = useAct(onSave);
  const list = useRef<HTMLDivElement>(null);
  useEffect(() => { if (open) { setFile(name); setExisting(undefined); setAnswer("keep-both"); act.clear(); } }, [open, name, act.clear]);

  const clean = safeFileName(file);
  const full = extension ? `${clean}.${extension}` : clean;
  // 停下来才去查，查到旧结果就扔掉。
  useEffect(() => {
    setExisting(undefined);
    if (!open || !onCheck || !clean || !place) return;
    let stale = false;
    const timer = setTimeout(() => {
      void Promise.resolve(onCheck(full, place)).then((found) => { if (!stale) setExisting(found); }, () => undefined);
    }, 220);
    return () => { stale = true; clearTimeout(timer); };
  }, [open, onCheck, clean, full, place]);

  const save = async () => {
    if (!clean || !place) return;
    if (await act.run({ name: full, place, ...(existing === undefined ? {} : { conflict: answer }) })) onClose();
  };
  return (
    <Dialog open={open} onOpenChange={onClose} busy={act.busy} title={title ?? t.saveAs.title}
      footer={<><Button variant="ghost" disabled={act.busy} onClick={onClose}>{t.common.cancel}</Button>
        <Button variant="solid" tone={existing !== undefined && answer === "replace" ? "danger" : "accent"} busy={act.busy} disabled={!clean || !place} onClick={() => void save()}>{existing !== undefined && answer === "replace" ? t.saveAs.replace : t.common.save}</Button></>}>
      <div className="du-artifacts-controls">
        {act.error && <Callout size="sm" tone="danger">{act.error}</Callout>}
        <div className="du-artifacts-control">
          <label htmlFor={id}>{t.export.name}</label>
          <span className="du-artifacts-suffix">
            <Input id={id} value={file} disabled={act.busy} aria-invalid={!clean || undefined} data-autofocus onFocus={(event) => event.currentTarget.select()} onChange={setFile}
              onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); void save(); } }} />
            {extension && <span>.{extension}</span>}
          </span>
          {file.trim() !== "" && clean !== file.trim() && <p className="du-artifacts-control-help">{t.saveAs.cleaned(full)}</p>}
        </div>
        <div className="du-artifacts-control">
          <span>{t.saveAs.place}</span>
          {renderPlaces ? renderPlaces(place, setPlace) : (
            <div ref={list} role="radiogroup" aria-label={t.saveAs.place} className="du-artifacts-places"
              onKeyDown={(event) => {
                const step = event.key === "ArrowDown" ? 1 : event.key === "ArrowUp" ? -1 : 0;
                if (!step) return;
                event.preventDefault();
                const open = places.filter((item) => !item.disabledReason);
                const next = open[(open.findIndex((item) => item.id === place) + step + open.length) % open.length];
                if (next) { setPlace(next.id); list.current?.querySelector<HTMLElement>(`[data-place="${CSS.escape(next.id)}"]`)?.focus(); }
              }}>
              {places.map((item) => (
                <button key={item.id} type="button" role="radio" data-place={item.id} aria-checked={item.id === place} disabled={act.busy || Boolean(item.disabledReason)} tabIndex={item.id === place ? 0 : -1} title={item.disabledReason}
                  style={{ paddingInlineStart: 8 + (item.depth ?? 0) * 16 }} onClick={() => setPlace(item.id)}>
                  {renderIcon(item.icon ?? (item.id === place ? "folderOpen" : "folder"), "md")}<span>{item.label}</span>{(item.disabledReason ?? item.description) && <small>{item.disabledReason ?? item.description}</small>}
                </button>
              ))}
            </div>
          )}
        </div>
        {existing !== undefined && (
          <div role="group" aria-label={t.saveAs.conflict} className={cx("du-artifacts-conflict")}>
            <Callout size="sm" tone="warning"><p>{t.saveAs.exists(full)}</p>{existing && <small>{existing}</small>}</Callout>
            <RadioGroup layout="cards" size="sm" aria-label={t.saveAs.conflict} value={answer} onChange={(value) => setAnswer(value as "keep-both" | "replace")}
              options={[{ value: "keep-both", label: t.saveAs.keepBoth, description: t.saveAs.keepBothAbout }, { value: "replace", label: t.saveAs.replace, description: t.saveAs.replaceAbout }]} />
          </div>
        )}
      </div>
    </Dialog>
  );
}
