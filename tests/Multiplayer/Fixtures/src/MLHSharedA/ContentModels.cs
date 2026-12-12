using Godot;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace MLHSharedA;

[ModInitializer(nameof(Initialize))]
public static class FixtureEntry
{
    public static void Initialize() => GD.Print("[MLHFixture] MLHSharedA loaded; native ModelDb discovers content automatically.");
}

public sealed class SharedContentModel : AbstractModel
{
    public override bool ShouldReceiveCombatHooks => false;
    [SavedProperty] public int SharedCounter { get; set; }
}
