using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>One sign-in with a provider. It lives in one system: the one Daoris runs on, or the <see cref="Site"/> beside it that is named, whose programs,
/// folders and sign-in it then uses (note 102). Choosing an account so chooses where the work runs.</summary>
public sealed record Account(string Name, ImmutableSortedDictionary<string, string> Env, bool Enabled)
{
    public string? Site { get; init; }

    /// <summary>The fingerprint a record keeps, so its form never changes. The same home in two systems is two sign-ins.</summary>
    public static string Id(string home, string? identity, string? site = null) => Convert.ToHexStringLower(SHA256.HashData(
        site is null ? JsonSerializer.SerializeToUtf8Bytes(new { home, identity }) : JsonSerializer.SerializeToUtf8Bytes(new { site, home, identity })));
}

/// <summary>Whose allowance a run spends. A configured home carries its fingerprint across replay and renames.
/// A provider can also report an independent account outside the configured list.</summary>
public readonly record struct AccountScope(string Provider, string? Reported, string? Id = null)
{
    public static AccountScope Of(string provider, string? account, string? id) => new(provider, id is null ? account : null, id);
}

/// <summary>A provider's accounts and what its driver declares: the variable holding each home, if it keeps one,
/// and the problem of a provider no installed driver serves.</summary>
public sealed record ProviderReading(string Provider, string? HomeVariable, IReadOnlyList<AccountReading> Accounts,
    bool ReportsPercent = false)
{
    public string? Problem { get; init; }
    public string[] Variables { get; init; } = [];
    public bool IgnoreCase { get; init; }
    /// <summary>The systems its accounts can live in: the one Daoris runs on first, with no id, then each site beside it. Empty where the driver's program
    /// runs only here, or there is no other.</summary>
    public IReadOnlyList<ProgramSite> Sites { get; init; } = [];
    public IReadOnlyList<Model>? Catalog { get; init; }
    /// <summary>Its accounts can also sign in by a code (<see cref="AccountAccess.ByCode"/>).</summary>
    public bool ByCode { get; init; }
    /// <summary>The home an account at a site has when it names none.</summary>
    public string? SiteHome { get; init; }
    /// <summary>The folder that holds the homes of its separate sign-ins on the system Daoris runs on (<see cref="PersonPrograms.Separate"/>).</summary>
    public string? Homes { get; init; }
}

/// <summary>An account's latest evidence. Home is the folder its login lives in where the driver keeps one; an
/// account without one is identified by name. An account whose driver has no sign-in is never read: it is ready
/// while enabled and not limited. A problem is one of <see cref="AccountProblem"/>.</summary>
public sealed record AccountReading(string Name, bool Enabled, AccountReport Report, string? Operation = null,
    SignInPrompt? Prompt = null, string? Problem = null, DateTimeOffset? ReadAt = null, string? Home = null)
{
    /// <summary>Where it lives, beside the system Daoris runs on.</summary>
    public string? Site { get; init; }
    /// <summary>What the system said of the problem, in its own words.</summary>
    public string? Detail { get; init; }
    public string? AccountId => Home is null ? null : Account.Id(Home, Report.Identity, Site);
    /// <summary>The fingerprint it has while nobody has read who is signed in there. What was started then is recorded under it.</summary>
    public string? UnreadId => Home is null ? null : Account.Id(Home, null, Site);
    /// <summary>Whose allowance it is. An account with no home is known by its name alone, as its runs record it.</summary>
    public AccountScope Scope(string provider) => AccountScope.Of(provider, Name, AccountId);
    public IReadOnlyList<string>? Models => Report.Models?.Distinct().ToArray();
    /// <summary>The driver can read and sign in to this account now.</summary>
    public bool CanConnect { get; init; }
    /// <summary>How far the sign-in under way is, none while there is none.</summary>
    public SignInStep? Step { get; init; }
    /// <summary>It is the sign-in the provider's own program has on that system. Signing in here changes it there too.</summary>
    public bool Local { get; init; }
    /// <summary>Who was signed in before, where that is not who is signed in now.</summary>
    public string? Was { get; init; }
    /// <summary>The settings of one place give it another home than its own, and this is what was read there.</summary>
    public bool Apart { get; init; }
    public bool Ready(AccountPhase phase) => Enabled && Report.Incomplete is null && phase is AccountPhase.SignedIn or AccountPhase.NoSignIn;
}

/// <summary>Why an account cannot be used or an operation on it did not finish, as a key for the host's own words.</summary>
public static class AccountProblem
{
    /// <summary>What its settings say cannot work, whoever signs in.</summary>
    public const string NoDriver = "accounts.noDriver", NoHome = "accounts.noHome", SiteUnsupported = "accounts.siteUnsupported", SiteHome = "accounts.siteHome";
    /// <summary>The system it lives at, or the provider's program there, could not be reached.</summary>
    public const string NoSite = "accounts.noSite", SiteUnread = "accounts.siteUnread", NoProgram = "accounts.noProgram";
    /// <summary>A check or a sign-in ended with no word of the account.</summary>
    public const string Timeout = "accounts.timeout", ReadFailed = "accounts.readFailed", Failed = "accounts.failed", PageFailed = "accounts.pageFailed",
        CodeFailed = "accounts.codeFailed", SignInTimeout = "accounts.signInTimeout";
    /// <summary>It is signed in, and what it offers was not read to the end.</summary>
    public const string DiscoveryTimeout = "accounts.discoveryTimeout", DiscoveryCancelled = "accounts.discoveryCancelled", DiscoveryFailed = "accounts.discoveryFailed";
    /// <summary>What became of an address (<see cref="SignInReturn"/>) or a code handed over.</summary>
    public const string ReturnWrong = "accounts.returnWrong", ReturnFailed = "accounts.returnFailed", PasteWrong = "accounts.pasteWrong";

    /// <summary>What it runs on is not there. Nothing can run on it until that is installed or its settings name another.</summary>
    public static bool IsAbsent(string? problem) => problem is NoSite or NoProgram;

    /// <summary>Only a change of its settings helps.</summary>
    public static bool IsSettled(string? problem) => problem is NoHome or SiteUnsupported or SiteHome;
}
