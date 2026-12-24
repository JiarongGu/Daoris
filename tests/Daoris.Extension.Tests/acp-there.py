#!/usr/bin/python3
"""An ACP agent with no model behind it for a Linux beside Windows, where .NET need not be. Under the name `grok` it says what Grok Build says beside the
protocol. At any prompt it asks leave for one command, runs it if it may, and hands back through the tools it was given."""
import json, os, subprocess, sys

grok, session, model = os.path.basename(sys.argv[0]) == "grok", "ses_1", "hill"
options = [{"id": "model", "category": "model", "type": "select", "currentValue": model, "options": [{"value": model, "name": model}]}]


def say(**message):
    print(json.dumps({"jsonrpc": "2.0", **message}), flush=True)


def heard(lines):
    line = lines.readline()
    return json.loads(line) if line else sys.exit()


def ask(to, lines, number, method, params):
    print(json.dumps({"jsonrpc": "2.0", "id": number, "method": method, "params": params}), file=to, flush=True)
    while True:
        answer = heard(lines)
        if answer.get("id") == number and "method" not in answer:
            return answer["result"]


def server(named):
    # A program can start a server with none of its own variables.
    started = subprocess.Popen([named["command"], *named["args"]], stdin=subprocess.PIPE, stdout=subprocess.PIPE, env={}, text=True)
    call = lambda number, method, params: ask(started.stdin, started.stdout, number, method, params)
    call(1, "initialize", {"protocolVersion": "2025-11-25", "capabilities": {}, "clientInfo": {"name": "there", "version": "1"}})
    call(2, "tools/list", {})
    return call


tools = None
while True:
    request = heard(sys.stdin)
    number, given, result = request.get("id"), request.get("params", {}), {}
    match request["method"]:
        case "initialize":
            result = {"protocolVersion": 1, "agentCapabilities": {}, "authMethods": [{"id": "cached_token", "name": "Kept"}],
                      "_meta": {"modelState": {"availableModels": [{"modelId": model}]}}}
        case "authenticate":
            result = {"_meta": {"email": "agent@example.test"}}
        case "session/new":
            if not os.path.isdir(given["cwd"]):
                say(id=number, error={"code": -32602, "message": f"no folder {given['cwd']}"})
                continue
            for named in given["mcpServers"]:
                tools = server(named)
                if grok:
                    say(method="_x.ai/mcp/server_status", params={"name": named["name"], "status": "ready"})
            result = {"sessionId": session, "configOptions": options}
        case "session/set_config_option":   # the model asked for is set even where the session already names it
            result = {"configOptions": options}
        case "session/prompt":
            call = {"toolCallId": "call_1", "title": "touch made", "kind": "execute", "rawInput": {"command": "touch made"}}
            say(method="session/update", params={"sessionId": session, "update": {"sessionUpdate": "tool_call", "status": "pending", **call}})
            chosen = ask(sys.stdout, sys.stdin, 100, "session/request_permission", {"sessionId": session, "toolCall": call, "options": [
                {"optionId": "once", "kind": "allow_once", "name": "Once"}, {"optionId": "no", "kind": "reject_once", "name": "No"}]})["outcome"].get("optionId")
            if chosen == "once":
                open("made", "w").close()
            say(method="session/update", params={"sessionId": session, "update": {
                "sessionUpdate": "tool_call_update", "toolCallId": "call_1", "status": "completed" if chosen == "once" else "failed"}})
            tools(3, "tools/call", {"name": "hand_back", "arguments": {"result": f"{os.uname().sysname} 花园, command: {chosen}"}})
            result = {"stopReason": "end_turn"}
    say(id=number, result=result)
