import { useCallback, useMemo, useReducer } from "react";
import type { CanvasDocument } from "./types.ts";

export interface HistoryStep<T> {
  value: T;
  /** 离开这一步的那个动作。 */
  label: string;
}

export interface HistoryState<T> {
  past: readonly HistoryStep<T>[];
  value: T;
  future: readonly HistoryStep<T>[];
  merge: { key: string; at: number } | null;
}

export type HistoryAction<T> =
  | { type: "change"; value: T; label: string; merge?: string; within?: number; at: number; limit: number }
  | { type: "undo" }
  | { type: "redo" }
  | { type: "reset"; value: T };

const mergeWithin = 900;

export const startHistory = <T,>(value: T): HistoryState<T> => ({ past: [], value, future: [], merge: null });

export function historyReducer<T>(state: HistoryState<T>, action: HistoryAction<T>): HistoryState<T> {
  switch (action.type) {
    case "change": {
      if (Object.is(action.value, state.value)) return state;
      const merge = action.merge === undefined ? null : { key: action.merge, at: action.at };
      const joins = merge !== null && state.merge !== null && state.past.length > 0
        && state.merge.key === merge.key && merge.at - state.merge.at <= (action.within ?? mergeWithin);
      // Coming back to where the step began leaves no step behind.
      if (joins && Object.is(state.past.at(-1)!.value, action.value)) {
        return { past: state.past.slice(0, -1), value: action.value, future: [], merge: null };
      }
      if (joins) return { ...state, value: action.value, future: [], merge };
      const past = [...state.past, { value: state.value, label: action.label }];
      return { past: past.slice(-action.limit), value: action.value, future: [], merge };
    }
    case "undo": {
      const step = state.past.at(-1);
      if (!step) return state;
      return {
        past: state.past.slice(0, -1),
        value: step.value,
        future: [{ value: state.value, label: step.label }, ...state.future],
        merge: null,
      };
    }
    case "redo": {
      const step = state.future[0];
      if (!step) return state;
      return {
        past: [...state.past, { value: state.value, label: step.label }],
        value: step.value,
        future: state.future.slice(1),
        merge: null,
      };
    }
    case "reset":
      return startHistory(action.value);
  }
}

export interface HistoryControls {
  undo: () => void;
  redo: () => void;
  canUndo: boolean;
  canRedo: boolean;
  undoLabel?: string;
  redoLabel?: string;
}

export interface History<T> extends HistoryControls {
  value: T;
  /** 可以直接交给 Canvas 或 MindMap 的 onChange。 */
  change: (value: T, change: { label: string; merge?: string; within?: number }) => void;
  /** 换成另一份内容，历史清空。 */
  reset: (value: T) => void;
}

export function useHistory<T>(initial: T | (() => T), { limit = 100 }: { limit?: number } = {}): History<T> {
  const [state, dispatch] = useReducer(
    historyReducer<T>,
    initial,
    (first) => startHistory(typeof first === "function" ? (first as () => T)() : first as T),
  );
  const change = useCallback((value: T, { label, merge, within }: { label: string; merge?: string; within?: number }) => {
    dispatch({ type: "change", value, label, merge, within, at: Date.now(), limit });
  }, [limit]);
  const undo = useCallback(() => dispatch({ type: "undo" }), []);
  const redo = useCallback(() => dispatch({ type: "redo" }), []);
  const reset = useCallback((value: T) => dispatch({ type: "reset", value }), []);
  return useMemo(() => ({
    value: state.value,
    change,
    undo,
    redo,
    reset,
    canUndo: state.past.length > 0,
    canRedo: state.future.length > 0,
    undoLabel: state.past.at(-1)?.label,
    redoLabel: state.future[0]?.label,
  }), [state, change, undo, redo, reset]);
}

export const useCanvasHistory = (
  initial: CanvasDocument | (() => CanvasDocument), options?: { limit?: number },
): History<CanvasDocument> => useHistory<CanvasDocument>(initial, options);
