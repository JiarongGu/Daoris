import { useEffect, useRef, useState } from "react";
import { newId } from "../../foundation/utils.ts";
import type { Annotation, AnnotationDraft, Comment, CommentHandlers, Person } from "../index.ts";

/** 批注的存取。送达要七百毫秒，断网时会失败，字都留着。 */
export function useNotes(initial: Annotation[], me: Person, offline: boolean) {
  const [annotations, setAnnotations] = useState(initial);
  const broken = useRef(offline);
  useEffect(() => { broken.current = offline; }, [offline]);

  const arrive = () => new Promise<void>((resolve, reject) => { setTimeout(() => (broken.current ? reject(new Error("没有网络")) : resolve()), 700); });
  const change = (id: string, next: (annotation: Annotation) => Annotation) => setAnnotations((old) => old.map((annotation) => (annotation.id === id ? next(annotation) : annotation)));
  const changeComment = (id: string, commentId: string, next: (comment: Comment) => Comment) =>
    change(id, (annotation) => ({ ...annotation, comments: (annotation.comments ?? []).map((comment) => (comment.id === commentId ? next(comment) : comment)) }));
  const written = (text: string): Comment => ({ id: newId("comment"), author: me, at: Date.now(), text });
  const deliver = (id: string, commentId: string) => {
    changeComment(id, commentId, (comment) => ({ ...comment, state: "sending" }));
    arrive().then(
      () => changeComment(id, commentId, ({ state: _, ...comment }) => comment),
      () => changeComment(id, commentId, (comment) => ({ ...comment, state: "failed" })),
    );
  };

  /** 新批注等送达了才出现；没送到就抛出去，输入框会把字留住。划线马上就有。 */
  const annotate = async ({ anchor, tone, text }: AnnotationDraft): Promise<string> => {
    if (text) await arrive();
    const id = newId("note");
    setAnnotations((old) => [...old, { id, anchor, author: me, at: Date.now(), ...(tone ? { tone } : {}), ...(text ? { comments: [written(text)] } : {}) }]);
    return id;
  };

  const handlers: CommentHandlers = {
    onReply: (id, text) => {
      const comment = written(text);
      change(id, (annotation) => ({ ...annotation, comments: [...(annotation.comments ?? []), comment] }));
      deliver(id, comment.id);
    },
    onRetry: deliver,
    onEdit: async (id, commentId, text) => {
      await arrive();
      changeComment(id, commentId, (comment) => ({ ...comment, text, edited: true }));
    },
    onDelete: (id, commentId) => setAnnotations((old) => old.flatMap((annotation) => {
      if (annotation.id !== id) return [annotation];
      const comments = (annotation.comments ?? []).filter((comment) => comment.id !== commentId);
      return annotation.comments?.[0]?.id === commentId ? [] : [{ ...annotation, comments }];
    })),
    onResolve: (id, resolved) => change(id, ({ resolved: _, ...annotation }) => (resolved ? { ...annotation, resolved: { by: me, at: Date.now() } } : annotation)),
    onTone: (id, tone) => change(id, (annotation) => ({ ...annotation, tone })),
    onRemove: (id) => setAnnotations((old) => old.filter((annotation) => annotation.id !== id)),
  };
  return { annotations, annotate, handlers };
}
