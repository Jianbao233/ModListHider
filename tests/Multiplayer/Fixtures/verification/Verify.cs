using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using GameAssemblyInfo = MegaCrit.Sts2.Core.Modding.AssemblyInfo;

namespace MLHFixtureVerification;

public partial class Verify : Node
{
    private int _assertions;
    public override async void _Ready()
    {
        try
        {
            var fixtureRoot = Path.GetFullPath(ProjectSettings.GlobalizePath("res://../artifacts"));
            Check("isolated user directory", OS.GetUserDataDir().Contains("MLHFixtureVerifier", StringComparison.Ordinal));
            Check("native non-test loader mode", TestMode.IsOff);
            Check("no mocked type owners", GameAssemblyInfo.MockTypes == null);
            Check("native version parses", SemanticVersion.TryFromString("v0.113.0", out var version));
            var sdkFile = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/sts2.dll");
            using (var pe = new PEReader(File.OpenRead(sdkFile)))
            {
                var metadata = pe.GetMetadataReader();
                Check("native module matches SDK file", metadata.GetGuid(metadata.GetModuleDefinition().Mvid) == typeof(ModelDb).Module.ModuleVersionId);
            }
            await ModManager.Initialize(new ReadOnlyFixtureIo(fixtureRoot), new ModSettings { PlayerAgreedToModLoading = true }, version);
            Check("all three native manifests loaded", ModManager.Mods.Count == 3);
            foreach (var mod in ModManager.Mods)
            {
                Check("native loaded " + mod.manifest!.id, mod.state == ModLoadState.Loaded && mod.errors == null);
                Check("exactly one real fixture assembly " + mod.manifest.id, mod.assemblies.Count == 1);
                Check("native manifest gameplay flag " + mod.manifest.id, mod.manifest.hasDll && !mod.manifest.hasPck && mod.manifest.affectsGameplay);
            }
            GameAssemblyInfo.Init();
            var discovered = ReflectionHelper.GetSubtypesInMods<AbstractModel>().OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();
            Check("34 real automatically discovered content models", discovered.Length == 34);
            var models = new List<object>();
            foreach (var type in discovered)
            {
                var owner = GameAssemblyInfo.ModForType(type, out var isBaseGame);
                Check("real Mod owner " + type.FullName, !isBaseGame && owner?.manifest?.id == type.Assembly.GetName().Name);
                var properties = type.GetProperties().Where(p => Attribute.GetCustomAttribute(p, typeof(SavedPropertyAttribute)) != null).Select(p => p.Name).ToArray();
                Check("one SavedProperty " + type.FullName, properties.Length == 1);
                var id = ModelDb.GetId(type);
                models.Add(new { type = type.FullName, mod_id = owner!.manifest!.id, category = id.Category, entry = id.Entry, saved_properties = properties });
                GD.Print($"FIXTURE_MODEL mod={owner.manifest.id} type={type.FullName} id={id.Category}.{id.Entry} property={properties.Single()}");
            }
            var wide = discovered.Where(t => t.Assembly.GetName().Name == "MLHWideB").ToArray();
            Check("WideB has 32 independent native categories", wide.Length == 32 && wide.Select(t => ModelDb.GetId(t).Category).Distinct(StringComparer.Ordinal).Count() == 32);
            Check("native auto-registration inventory includes all fixture types", discovered.All(t => ModelDb.AllAbstractModelSubtypes.Contains(t)));
            // Full native construction, no injected type list or ownership mocks.
            ModelDb.Init();
            Check("native full ModelDb includes all fixture instances", discovered.All(ModelDb.Contains));
            foreach (var type in wide) ModelDb.Remove(type);
            ModelIdSerializationCache.Init();
            var baseline = new { category_bits = ModelIdSerializationCache.CategoryIdBitSize, entry_bits = ModelIdSerializationCache.EntryIdBitSize, property_bits = ModelIdSerializationCache.PropertyIdBitSize, epoch_bits = ModelIdSerializationCache.EpochIdBitSize, categories = ModelIdSerializationCache.MaxCategoryId + 1, hash = ModelIdSerializationCache.Hash };
            foreach (var type in wide) ModelDb.Inject(type);
            ModelIdSerializationCache.ResetForTest();
            ModelIdSerializationCache.Init();
            ModelDb.InitIds();
            var withWide = new { category_bits = ModelIdSerializationCache.CategoryIdBitSize, entry_bits = ModelIdSerializationCache.EntryIdBitSize, property_bits = ModelIdSerializationCache.PropertyIdBitSize, epoch_bits = ModelIdSerializationCache.EpochIdBitSize, categories = ModelIdSerializationCache.MaxCategoryId + 1, hash = ModelIdSerializationCache.Hash };
            Check("WideB changes category bit width", withWide.category_bits > baseline.category_bits);
            Check("WideB adds exactly 32 categories", withWide.categories == baseline.categories + 32);
            Check("WideB changes real native hash", withWide.hash != baseline.hash);
            Check("WideB leaves entry width unchanged", withWide.entry_bits == baseline.entry_bits);
            Check("WideB leaves property width unchanged", withWide.property_bits == baseline.property_bits);
            Check("WideB leaves epoch width unchanged", withWide.epoch_bits == baseline.epoch_bits);
            Check("all fixture models remain real canonical content", discovered.All(t => ModelDb.GetByIdOrNull<AbstractModel>(ModelDb.GetId(t))?.IsCanonical == true));
            GD.Print($"FIXTURE_WIDTH baseline={baseline.category_bits}/{baseline.categories} wide={withWide.category_bits}/{withWide.categories}");
            File.WriteAllText(Path.Combine(fixtureRoot, "validation.json"), JsonSerializer.Serialize(new { verified_at_utc = DateTime.UtcNow, assertions = _assertions, native_auto_loader = true, native_full_modeldb_init = true, mocked_type_owners = false, baseline, with_wide = withWide, models }, new JsonSerializerOptions { WriteIndented = true }));
            GD.Print("MLH_FIXTURE_VERIFY_PASS assertions=" + _assertions);
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("MLH_FIXTURE_VERIFY_FAIL " + error);
            GetTree().Quit(1);
        }
    }
    private void Check(string label, bool condition)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(label);
        GD.Print("PASS " + label);
    }
}

internal sealed class ReadOnlyFixtureIo(string root) : IModManagerFileIo
{
    private readonly string _virtualMods = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath())!, "mods"));
    private bool IsVirtual(string path) => string.Equals(Path.GetFullPath(path), _virtualMods, StringComparison.OrdinalIgnoreCase);
    private bool IsFixture(string path) => Path.GetFullPath(path).StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public string[] GetFilesAt(string path) => IsVirtual(path) ? [] : IsFixture(path) ? Directory.GetFiles(path, "mod_manifest.json").Select(p => Path.GetFileName(p)!).ToArray() : [];
    public string[] GetDirectoriesAt(string path) => IsVirtual(path) ? new[] { "MLHSharedA", "MLHExtraB", "MLHWideB" }.Select(id => Path.Combine(root, id)).ToArray() : [];
    public bool FileExists(string path) => IsFixture(path) && File.Exists(path);
    public bool DirectoryExists(string path) => IsVirtual(path) || (IsFixture(path) && Directory.Exists(path));
    public Stream OpenStream(string path, Godot.FileAccess.ModeFlags mode) => IsFixture(path) && mode == Godot.FileAccess.ModeFlags.Read ? File.OpenRead(path) : throw new InvalidOperationException("Fixture loader only permits read access inside artifact directories.");
    public void MakeDirRecursive(string path) => throw new InvalidOperationException("Fixture loader is read-only.");
    public Error CopyFile(string sourcePath, string destinationPath) => throw new InvalidOperationException("Fixture loader is read-only.");
}
