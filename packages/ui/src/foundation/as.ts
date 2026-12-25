import type { ComponentPropsWithRef, ElementType } from "react";

/** 可以换标签的组件：as 决定实际元素，其余属性跟着那个元素走。 */
export type As<T extends ElementType, Own> = Own & { as?: T | undefined } & Omit<ComponentPropsWithRef<T>, keyof Own | "as">;
