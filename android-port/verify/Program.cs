using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Mono.Cecil;

string refs = args[0];
string originalMana = args[1];
string newMana = args[2];
string ars = args[3];
string originalAlchemy = args[4];
string experimentalAlchemy = args[5];

static void Assert(bool ok, string name)
{
    if (!ok)
        throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

using var original = AssemblyDefinition.ReadAssembly(originalMana);
using var candidate = AssemblyDefinition.ReadAssembly(newMana);
using var consumer = AssemblyDefinition.ReadAssembly(ars);
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(refs, "StardewValley.dll"));
using var alchemyOld = AssemblyDefinition.ReadAssembly(originalAlchemy);
using var alchemyNew = AssemblyDefinition.ReadAssembly(experimentalAlchemy);

static string Signature(MethodDefinition method) =>
    $"{method.ReturnType.FullName} {method.Name}({string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName))})";

var originalApi = original.MainModule.GetType("WizardryManaBar.Core.Api");
var candidateApi = candidate.MainModule.GetType("WizardryManaBar.Core.Api");
Assert(originalApi.Methods.Where(m => m.IsPublic).Select(Signature).ToHashSet()
    .SetEquals(candidateApi.Methods.Where(m => m.IsPublic).Select(Signature)), "Mana public method signatures");
static IEnumerable<TypeDefinition> Flatten(IEnumerable<TypeDefinition> types)
{
    foreach (var type in types)
    {
        yield return type;
        foreach (var nested in Flatten(type.NestedTypes))
            yield return nested;
    }
}
using var spaceCore = AssemblyDefinition.ReadAssembly(Path.Combine(refs, "SpaceCore.dll"));
var requiredApi = spaceCore.MainModule.GetType("SpaceShared.APIs.IManaBarApi");
Assert(consumer.MainModule.GetTypeReferences().Any(t => t.FullName == requiredApi.FullName), "Ars consumes SpaceCore mana contract");
Assert(requiredApi.Methods.All(m => candidateApi.Methods.Any(n => Signature(n) == Signature(m))), "Ars Mana API signatures");
Assert(!candidate.MainModule.AssemblyReferences.Any(a => a.Name == "Stardew Valley"), "Mana targets Android game assembly");
Assert(!consumer.MainModule.AssemblyReferences.Any(a => a.Name == "Stardew Valley"), "Ars targets Android game assembly");
Assert(candidate.MainModule.GetTypeReferences().Single(t => t.FullName == "Force.DeepCloner.DeepClonerExtensions").Scope.Name == "DeepCloner", "DeepCloner resolves outside game assembly");
var crafting = game.MainModule.GetType("StardewValley.Menus.CraftingPage").Methods.Single(m => m.Name == "clickCraftingRecipe");
var oldPrefix = Flatten(alchemyOld.MainModule.Types).SelectMany(t => t.Methods).Single(m => m.Name == "RecipeCraftPrefix");
var newPrefix = Flatten(alchemyNew.MainModule.Types).SelectMany(t => t.Methods).Single(m => m.Name == "RecipeCraftPrefix");
Assert(crafting.Parameters[0].Name == "itemToTween" &&
    oldPrefix.Parameters[1].Name == "c" && newPrefix.Parameters[1].Name == "__0" &&
    crafting.Parameters[0].ParameterType.FullName == newPrefix.Parameters[1].ParameterType.FullName, "Alchemy Harmony positional binding");
Assert(oldPrefix.Body.Instructions.Select(i => i.ToString()).SequenceEqual(newPrefix.Body.Instructions.Select(i => i.ToString())), "Alchemy prefix original IL preserved");

AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    foreach (string dir in new[] { refs, Path.GetDirectoryName(newMana)! })
    {
        string file = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(file))
            return AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
    }
    return null;
};
var manaAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(newMana);
var gameAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(refs, "StardewValley.dll"));
var farmerType = gameAssembly.GetType("StardewValley.Farmer", throwOnError: true)!;
var modDataType = gameAssembly.GetType("StardewValley.Mods.ModDataDictionary", throwOnError: true)!;
var farmer = RuntimeHelpers.GetUninitializedObject(farmerType);
var modDataField = farmerType.GetProperty("modData")!.DeclaringType!.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    .Single(f => f.FieldType == modDataType);
var modData = Activator.CreateInstance(modDataType)!;
modDataField.SetValue(farmer, modData);
var apiType = manaAssembly.GetType("WizardryManaBar.Core.Api", throwOnError: true)!;
var api = Activator.CreateInstance(apiType)!;
int Get(string method) => (int)apiType.GetMethod(method)!.Invoke(api, [farmer])!;
void Call(string method, int amount) => apiType.GetMethod(method)!.Invoke(api, [farmer, amount]);
var modDataIndex = modDataType.GetProperty("Item", [typeof(string)])!;
modDataIndex.SetValue(modData, "100", ["moonSlime.ManaBar/MaxMana"]);
modDataIndex.SetValue(modData, "45", ["moonSlime.ManaBar/CurrentMana"]);
Assert(Get("GetMaxMana") == 100 && Get("GetMana") == 45, "existing save keys read");
Call("AddMana", 10);
Assert(Get("GetMana") == 55, "mana recovery");
Call("AddMana", -20);
Assert(Get("GetMana") == 35, "mana cost");
Call("AddMana", int.MinValue);
Assert(Get("GetMana") == 0, "mana lower clamp");
Call("AddMana", int.MaxValue);
Assert(Get("GetMana") == 100, "mana upper clamp");
Call("AddMana", int.MaxValue);
Assert(Get("GetMana") == 100, "mana addition does not overflow");
Call("SetMaxMana", 20);
Assert(Get("GetMaxMana") == 20 && Get("GetMana") == 20, "cap decrease clamps current mana");
Call("AddToMaxMana", int.MaxValue);
Assert(Get("GetMaxMana") == int.MaxValue, "maximum increase does not overflow");
Call("SetMaxMana", -5);
Assert(Get("GetMaxMana") == 0 && Get("GetMana") == 0, "negative cap clamps");

Assert(candidate.MainModule.GetType("WizardryManaBar.Core.ModEntry")!.BaseType.FullName == "StardewModdingAPI.Mod", "Mana entry metadata");
var cloner = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(Path.GetDirectoryName(newMana)!, "DeepCloner.dll"));
var clone = cloner.GetType("Force.DeepCloner.DeepClonerExtensions")!.GetMethods()
    .Single(m => m.Name == "ShallowCloneTo").MakeGenericMethod(typeof(ShallowCopyFixture), typeof(ShallowCopyFixture));
var from = new ShallowCopyFixture { Value = 23, Shared = new object() };
var to = new ShallowCopyFixture();
clone.Invoke(null, [from, to]);
Assert(to.Value == from.Value && ReferenceEquals(to.Shared, from.Shared), "replacement DeepCloner preserves shallow reference semantics");

var farmerMetadata = game.MainModule.GetType("StardewValley.Farmer");
var buffPatches = spaceCore.MainModule.GetType("SpaceCore.Patches.SkillBuffPatcher");
Assert(farmerMetadata.Methods.Any(m => m.Name == "updateCommon") &&
    new[] { "GetWidthAdjustment", "GetHeightAdjustment", "DrawAdditionalBuffEffects" }
        .All(name => buffPatches.Methods.Any(m => m.Name == name)), "Mana Harmony targets exist in provided references");
var inventory = game.MainModule.GetType("StardewValley.Menus.InventoryPage");
Assert(inventory.Methods.Any(m => m.Name == "receiveRightClick" &&
    m.Parameters.Select(p => p.Name).SequenceEqual(new[] { "x", "y", "playSound" })), "Alchemy inventory patch target");
Assert(game.MainModule.GetType("StardewValley.Game1").Methods.Any(m =>
    m.Name == "pressUseToolButton" && m.ReturnType.FullName == "System.Boolean"), "Alchemy toolbar patch target");

internal sealed class ShallowCopyFixture
{
    public int Value;
    public object Shared = null!;
}
