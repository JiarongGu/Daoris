using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>What an account of a described program is, asked of the program itself: whether it opens a session on it, and the models it then offers.
/// The program keeps its sign-in as it always has. Nothing is prompted, so no model is used.</summary>
sealed class AcpAccounts(AcpProgram program, TimeProvider clock)
{
    /// <summary>How long a check goes on asking for the efforts of one model after another. Those it did not come to stay open.</summary>
    static readonly TimeSpan Enough = TimeSpan.FromSeconds(20);

    public async Task<AccountReport> ReadAsync(AccountProcess process, bool login, Action<SignInPrompt> show, CancellationToken ct)
    {
        var byLink = login && !program.SignIn.IsEmpty;
        if (byLink) await SignIn.ViaLink(process, [.. program.SignIn], show, ct, program.SignInBrowser, program.SignInPaste).ConfigureAwait(false);
        return process.Identified(await process.ProtocolAsync([.. program.Command], async (input, output, until) =>
        {
            var acp = new AcpExchange(input, output);
            var hello = Result(await acp.AskAsync("initialize", AcpExchange.Hello, until).ConfigureAwait(false));
            if (!AcpExchange.Speaks(hello)) throw new IOException("It speaks another ACP version, and no run would open.");
            if (login && !byLink)
            {
                await AuthenticateAsync(acp, hello, until).ConfigureAwait(false);
                process.Authenticated();
            }
            return await InspectAsync(acp, hello, process, until).ConfigureAwait(false);
        }, ct).ConfigureAwait(false));
    }

    // The protocol's own sign-in: the program opens the page itself. A method of another type needs a terminal, which is not here.
    async Task AuthenticateAsync(AcpExchange acp, JsonElement hello, CancellationToken ct)
    {
        var methods = Methods(hello).Where(m => m.Optional("type") is null or "agent").Select(m => m.Name("id")).ToArray();
        if (methods.Length == 0) throw new IOException("It signs in at a terminal only.");
        var method = program.SignInMethod ?? methods[0];
        if (!methods.Contains(method)) throw new IOException($"It has no sign-in {method}, only {string.Join(", ", methods)}.");
        Result(await acp.AskAsync("authenticate", new { methodId = method }, ct).ConfigureAwait(false));
    }

    async Task<AccountReport> InspectAsync(AcpExchange acp, JsonElement hello, AccountProcess process, CancellationToken ct)
    {
        var can = hello.Field("agentCapabilities");
        var account = await StatusAsync(acp, can, ct).ConfigureAwait(false);
        if (account is not null) process.Identified(account);
        if (account is { Phase: AccountPhase.SignedOut } || account is not null && process.StatusOnly) return account;
        var opened = await acp.AskAsync("session/new", new { cwd = process.Folder, mcpServers = Array.Empty<object>() }, ct).ConfigureAwait(false);
        if (AcpExchange.NeedsSignIn(opened)) return new(AccountPhase.SignedOut);
        var session = Result(opened);
        // What the program says goes before what its description says.
        var models = AcpOptions.Catalog(session, program.Dialect(), program.Only)?.Select(Completed).ToArray();
        // It can read its sign-in while the session opens. One that never says is signed in if it has a way to be: it opened a session.
        account ??= await StatusAsync(acp, can, ct).ConfigureAwait(false) ?? new(Methods(hello).Length == 0 ? AccountPhase.NoSignIn : AccountPhase.SignedIn);
        var report = process.Identified(account.Phase == AccountPhase.SignedOut ? account : account with { Catalog = models });
        if (program.EachModel && !process.StatusOnly && report.Catalog is not null)
            report = report with { Catalog = await EachAsync(acp, session, models!, ct).ConfigureAwait(false) };
        // The session was opened only to be asked, so it should not stay in the person's own list.
        if (can.Field("sessionCapabilities").Has("delete"))
            await acp.AskAsync("session/delete", new { sessionId = session.Name("sessionId") }, ct).ConfigureAwait(false);
        return report;
    }

    // What the program itself says of its account, none where it has no word for that or does not know yet.
    static async Task<AccountReport?> StatusAsync(AcpExchange acp, JsonElement can, CancellationToken ct)
    {
        if (!can.Field("auth").Has("status")) return null;
        var status = (await acp.AskAsync("auth/status", new { }, ct).ConfigureAwait(false)).Field("result");
        return status.Said("state") switch
        {
            "authenticated" => new(AccountPhase.SignedIn, AcpOptions.Items(status.Field("accounts"))
                .OrderByDescending(a => a.Field("active").ValueKind == JsonValueKind.True).FirstOrDefault().Said("email", "label")),
            "unauthenticated" => new(AccountPhase.SignedOut),
            "not_required" => new(AccountPhase.NoSignIn),
            _ => null,
        };
    }

    Model Completed(Model told)
    {
        if (program.Models.FirstOrDefault(m => m.Name == told.Name) is not { } written) return told;
        var model = told with
        {
            Window = told.Window ?? written.Window, DisplayName = told.DisplayName ?? written.DisplayName, Description = told.Description ?? written.Description,
            Inputs = told.Inputs ?? written.Inputs,
        };
        return told.Efforts is null ? model with { Efforts = written.Efforts, DefaultEffort = written.DefaultEffort } : model;
    }

    // The same session is put on each model whose efforts are open still. What it is at after that can come from the model before, so it is no default.
    async Task<Model[]> EachAsync(AcpExchange acp, JsonElement session, Model[] models, CancellationToken ct)
    {
        if (AcpOptions.Find(session.Field("configOptions"), AcpOptions.Models) is not { } choice) return models;
        var began = clock.GetTimestamp();
        var asked = models.ToArray();
        for (var i = 0; i < asked.Length && clock.GetElapsedTime(began) < Enough; i++)
        {
            if (asked[i].Efforts is not null) continue;
            var reply = await acp.AskAsync("session/set_config_option",
                new { sessionId = session.Name("sessionId"), configId = choice.Name("id"), value = asked[i].Name }, ct).ConfigureAwait(false);
            var options = reply.Field("result").Field("configOptions");
            // Refused, or still on another model: these efforts are not this one's.
            if (AcpOptions.Find(options, AcpOptions.Models)?.Said("currentValue") == asked[i].Name)
                asked[i] = AcpOptions.Running(asked[i], options) with { DefaultEffort = null };
        }
        return asked;
    }

    static JsonElement[] Methods(JsonElement hello) =>
        hello.Field("authMethods") is { ValueKind: JsonValueKind.Array } methods ? [.. methods.EnumerateArray()] : [];

    static JsonElement Result(JsonElement reply) => reply.Has("result") ? reply.GetProperty("result")
        : throw new IOException(reply.Field("error").Said("message") ?? "It answered with no result.");
}
