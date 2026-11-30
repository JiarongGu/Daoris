import type { ExitCode } from './errors.ts';

/** Everything a command is handed; each command's own signature narrows to what it reads. */
export interface CommandArgs {
  root: string;
  argv: string[];
  write: (line: string) => void;
  packageRoot: string;
}

/** One row of the dispatcher's table: its verb, its usage line and its handler. */
export interface CliCommand {
  readonly name: string;
  readonly usage: string;
  readonly run: (args: CommandArgs) => ExitCode | Promise<ExitCode>;
}
