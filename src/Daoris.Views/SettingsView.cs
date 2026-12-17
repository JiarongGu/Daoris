using Daoris.Configuration;

namespace Daoris.Views;

public sealed record SettingsView : ScopeReading
{
    public IReadOnlyList<SettingValue> Excluded { get; }
    public bool RepairAtSource { get; }

    SettingsView(ScopeReading read) : base(read)
    {
        (Text, Excluded, RepairAtSource) = SettingsEditor.Read(read.Selected.File, read.Text);
        // The effective value already shows the winning declaration.
        Settings = [.. read.Settings.Select(s => s with
        {
            Declarations = [.. s.Declarations.Where(d => d.Effect != Contribution.Sets)],
        })];
    }

    public static SettingsView Read(string body) => new(ScopeReading.FromBody(body));
}
