import { createContext } from "react";

/// The words typed in the board's filter box (a long section of Settings carries it): each entry reads them to know whether it stands. `set` is the box's own.
export const BoardFilter = createContext<{ query: string; set: (query: string) => void }>({ query: "", set: () => {} });
