using Godot;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace MLHExtraB;

[ModInitializer(nameof(Initialize))]
public static class FixtureEntry
{
    public static void Initialize() => GD.Print("[MLHFixture] MLHExtraB loaded; native ModelDb discovers content automatically.");
}

public sealed class ExtraContentModel : AbstractModel
{
    public override bool ShouldReceiveCombatHooks => false;
    [SavedProperty] public int ExtraCounter { get; set; }
}
