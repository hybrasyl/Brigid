#region
using Brigid.Controls.Components;
using Brigid.Controls.World.Hud.Main;
using Brigid.Controls.World.Hud.Main.Windows;
using Brigid.Controls.World.Popups;
using Brigid.Controls.World.Popups.Profile;
using Brigid.Controls.World.Popups.Social;
using Brigid.Rendering;
using Brigid.ViewModel;
using Microsoft.Xna.Framework;
using Xunit;
#endregion

namespace Brigid.Tests;

/// <summary>
///     The label that names a field is text to read, so it takes the text role. The disabled text role is too faint for it
///     on some themes.
/// </summary>
[Collection("FontEngine")]
public class FieldLabelTests
{
    public FieldLabelTests() => FontEngine.Initialize(0);

    public static TheoryData<string> Windows => ["details", "inspect", "recruitment", "family", "ability", "event", "castable"];

    private static UIPanel NewWindow(string window)
    {
        if (window != "details")
            return window switch
            {
                "inspect"     => new InspectWindowControl(),
                "recruitment" => new GroupRecruitmentWindowControl(new GroupState()),
                "family"      => new FamilyModal(),
                "ability"     => new AbilityMetadataDetailsControl(),
                "castable"    => new CastableDetailsPane(new Rectangle(0, 0, 300, 200)),
                _             => new EventMetadataDetailsControl()
            };

        var profile = new SelfProfile();
        var attributes = new PlayerAttributes();

        return new DetailsWindowControl(profile, attributes, new ActivityLog(attributes, profile, () => DateTime.UnixEpoch), new HudTooltip(), () => 0);
    }

    private static IEnumerable<UILabel> LabelsIn(UIPanel panel)
    {
        foreach (var child in panel.Children)
            if (child is UILabel label)
                yield return label;
            else if (child is UIPanel inner)
                foreach (var nested in LabelsIn(inner))
                    yield return nested;
    }

    private static bool NamesAField(UILabel label)
        => label.Name.EndsWith("_label", StringComparison.Ordinal)
           || label.Name.EndsWith("_caption", StringComparison.Ordinal)
           || (label.Name == "relation");

    [Theory]
    [MemberData(nameof(Windows))]
    public void TheLabelsOfTheFields_AreInTheTextRole(string window)
    {
        using var panel = NewWindow(window);
        var labels = LabelsIn(panel).Where(NamesAField).ToList();

        Assert.NotEmpty(labels);
        Assert.All(labels, label => Assert.Equal(DialogPalette.Text, label.ForegroundColor));
    }
}
