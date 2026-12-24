using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

static class OwnRulesJudged
{
    extension(OwnRules)
    {
        internal static OwnRules Judged(Func<string, PermissionDecision> judge) =>
            new(OwnRules.Classes.ToImmutableSortedDictionary(of => of, of => judge(RuntimeProtocol.Own(of)).Verdict));
    }
}
