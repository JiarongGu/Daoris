import { Component, type ReactNode } from "react";
import { stoppedMessage } from "../core/silence.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Icon } from "../atoms/icon.tsx";
import "./boundary.css";

/// The page's last stand. A render that throws anywhere unmounts the whole tree and leaves the window blank, so the page catches it here, says so in the window's words and offers a
/// reload of the page alone: the host and its sessions keep running behind it. It stands outside every provider, so a fault in one of them is caught too, and it reads nothing
/// from the host.
export class Boundary extends Component<{ children: ReactNode }, { stopped: string | null }> {
  override state: { stopped: string | null } = { stopped: null };

  static getDerivedStateFromError(fault: unknown): { stopped: string } {
    return { stopped: stoppedMessage(fault) };
  }

  override render(): ReactNode {
    if (this.state.stopped === null) return this.props.children;
    return (
      <Box as="main" className="boundary" role="alert">
        <Icon name="failed" />
        <Heading level={1}>{ui("boundary.headline")}</Heading>
        {this.state.stopped ? <Text tone="mono">{this.state.stopped}</Text> : null}
        <Paragraph>{ui("boundary.behind")}</Paragraph>
        <Button variant="primary" onClick={() => location.reload()}>{ui("boundary.reload")}</Button>
      </Box>
    );
  }
}
