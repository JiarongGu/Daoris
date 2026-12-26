import { extendIcons } from "../foundation/Icon.tsx";

// The marks only a canvas needs. Every shared icon name works here too, drawn with the same pen.
export const CanvasIcon = extendIcons({
  select: "M4.5 3.6 15.8 8.5l-4.7 1.9-1.9 4.9Z",
  hand: "M7 10.5V5.3a1.1 1.1 0 0 1 2.2 0V9M9.2 8.8V4.2a1.1 1.1 0 0 1 2.2 0V9M11.4 9V5.2a1.1 1.1 0 0 1 2.2 0v4.6M13.6 7.9a1.1 1.1 0 0 1 2.2 0v4.2c0 2.9-1.8 4.9-4.6 4.9-2.1 0-3.4-.9-4.5-2.6L4.5 11.2a1.1 1.1 0 0 1 1.9-1.2L7 10.9",
  connect: "M7 14.5a2 2 0 1 1-4 0 2 2 0 0 1 4 0ZM17 5.5a2 2 0 1 1-4 0 2 2 0 0 1 4 0ZM6.5 13.1l7-6.2",
  card: "M4.5 5h11A1.5 1.5 0 0 1 17 6.5v7a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 3 13.5v-7A1.5 1.5 0 0 1 4.5 5ZM6 8.5h8M6 11.5h5",
  note: "M4.5 3.5h11A1.5 1.5 0 0 1 17 5v6.5L11.5 17h-7A1.5 1.5 0 0 1 3 15.5V5a1.5 1.5 0 0 1 1.5-1.5ZM17 11.5h-4a1.5 1.5 0 0 0-1.5 1.5v4",
  rectangle: "M4.5 5h11A1.5 1.5 0 0 1 17 6.5v7a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 3 13.5v-7A1.5 1.5 0 0 1 4.5 5Z",
  ellipse: "M17 10c0 3.1-3.1 5.3-7 5.3S3 13.1 3 10s3.1-5.3 7-5.3 7 2.2 7 5.3Z",
  diamond: "M10.7 3.3l6 6a1 1 0 0 1 0 1.4l-6 6a1 1 0 0 1-1.4 0l-6-6a1 1 0 0 1 0-1.4l6-6a1 1 0 0 1 1.4 0Z",
  frame: "M6 3v14M14 3v14M3 6h14M3 14h14",
  pen: "M3.5 15.5c2.6-6.5 4.6-9.6 6-8.6 1.7 1.2-3.2 6.6-1.4 7.6 1.6.9 3.4-3.9 5-3.3 1.2.5-.2 2.8 1 3.2.7.2 1.5-.2 2.4-.9",
  alignLeft: "M3.5 3v14M6.5 5.5h10v3h-10ZM6.5 11.5h6v3h-6Z",
  alignCenter: "M10 3v2.5M10 8.5v3M10 14.5V17M5 5.5h10v3H5ZM7 11.5h6v3H7Z",
  alignRight: "M16.5 3v14M3.5 5.5h10v3h-10ZM7.5 11.5h6v3h-6Z",
  alignTop: "M3 3.5h14M5.5 6.5v10h3v-10ZM11.5 6.5v6h3v-6Z",
  alignMiddle: "M3 10h2.5M8.5 10h3M14.5 10H17M5.5 5v10h3V5ZM11.5 7v6h3V7Z",
  alignBottom: "M3 16.5h14M5.5 3.5v10h3v-10ZM11.5 7.5v6h3v-6Z",
  distributeX: "M3.5 3v14M16.5 3v14M8 6h4v8H8Z",
  distributeY: "M3 3.5h14M3 16.5h14M6 8h8v4H6Z",
  front: { line: "M7.5 3.5h9v9h-9ZM12.5 15v1.5h-9v-9H5", wash: "M7.5 3.5h9v9h-9Z" },
  back: { line: "M3.5 7.5h9v9h-9ZM15 12.5h1.5v-9h-9V5", wash: "M7.5 3.5h9v9h-4v-5h-5Z" },
  curve: "M3.5 15C10.5 15 9.5 5 16.5 5",
  step: "M3.5 15H9a1 1 0 0 0 1-1V6a1 1 0 0 1 1-1h5.5",
  straight: "M3.5 15 16.5 5",
  dashed: "M3 10h3M8.5 10h3M14 10h3",
});

export type CanvasIconName = Parameters<typeof CanvasIcon>[0]["name"];
