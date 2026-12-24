import { Segments as Choices, type SegmentsProps as ChoiceProps } from "../../foundation/segments.tsx";
import { cx } from "../../foundation/utils.ts";
import "./segments.css";

export type SegmentsProps<T extends string> = Pick<ChoiceProps<T>, "label" | "value" | "options" | "onChange"> & { className?: string };

/** 几个里选一个，并排放得下时用。 */
export const Segments = <T extends string>({ className, ...rest }: SegmentsProps<T>) => <Choices {...rest} className={cx("du-documents-segments", className)} />;
