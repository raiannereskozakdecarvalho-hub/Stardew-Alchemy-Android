using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Mono.Cecil;

const string Folder = "ManaBarAPI/ManaBarAPI";
const string Dll = Folder + "/ManaBarAPI.dll";
const string Cloner = Folder + "/DeepCloner.dll";
string refs = Path.GetFullPath(args[0]);
using var archive = ZipFile.OpenRead(args[1]);
using var originalArchive = ZipFile.OpenRead(args[2]);

static byte[] ReadEntry(ZipArchive zip, string path)
{
    using var input = zip.GetEntry(path)?.Open() ?? throw new InvalidDataException(path);
    using var buffer = new MemoryStream();
    input.CopyTo(buffer);
    return buffer.ToArray();
}

static void Assert(bool ok, string name)
{
    if (!ok)
        throw new InvalidDataException(name);
    Console.WriteLine($"PASS {name}");
}

using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(refs);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
var settings = new ReaderParameters { AssemblyResolver = resolver };
byte[] candidateBytes = ReadEntry(archive, Dll);
byte[] clonerBytes = ReadEntry(archive, Cloner);
using var original = AssemblyDefinition.ReadAssembly(new MemoryStream(ReadEntry(originalArchive, Dll)), settings);
using var candidate = AssemblyDefinition.ReadAssembly(new MemoryStream(candidateBytes), settings);
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(refs, "StardewValley.dll"), settings);
using var spaceCore = AssemblyDefinition.ReadAssembly(Path.Combine(refs, "SpaceCore.dll"), settings);

static string Signature(MethodDefinition method) =>
    $"{method.ReturnType.FullName} {method.Name}({string.Join(",", method.Parameters.Select(p => p.ParameterType.FullName))})";

static IEnumerable<string> PublicMembers(ModuleDefinition module) =>
    module.Types.Where(type => type.IsPublic && type.Namespace == "WizardryManaBar.Core")
        .SelectMany(type => type.Methods.Where(method => method.IsPublic).Select(method => $"{type.Name}: {Signature(method)}")
            .Concat(type.Fields.Where(field => field.IsPublic).Select(field => $"{type.Name}: {field.FieldType.FullName} {field.Name}"))
            .Prepend(type.FullName));

Assert(PublicMembers(original.MainModule).ToHashSet().SetEquals(PublicMembers(candidate.MainModule)),
    "public Mana types, fields, methods and property accessors preserve the Nexus release contract");
var apiMetadata = candidate.MainModule.GetType("WizardryManaBar.Core.Api");
var arsContract = spaceCore.MainModule.GetType("SpaceShared.APIs.IManaBarApi");
Assert(arsContract.Methods.All(m => apiMetadata.Methods.Any(n => Signature(n) == Signature(m))),
    "all SpaceCore mana API signatures consumed by Ars are present");
Assert(candidate.CustomAttributes.Any(a => a.AttributeType.Name == "TargetFrameworkAttribute" &&
    (string)a.ConstructorArguments[0].Value == ".NETCoreApp,Version=v9.0"), "release targets .NET 9");
Assert(candidate.MainModule.AssemblyReferences.All(a => a.Name != "Stardew Valley") &&
    candidate.MainModule.AssemblyReferences.Single(a => a.Name == "StardewValley").Version == game.Name.Version &&
    candidate.MainModule.AssemblyReferences.Single(a => a.Name == "StardewModdingAPI").Version == new Version(4, 3, 2, 0),
    "Android game and SMAPI assembly identities");
Assert(candidate.MainModule.GetTypeReferences().Single(t => t.FullName == "Force.DeepCloner.DeepClonerExtensions").Scope.Name == "DeepCloner",
    "DeepCloner resolves from the included library");
Assert(!game.MainModule.Types.Any(t => t.FullName == "Force.DeepCloner.DeepClonerExtensions") &&
    original.MainModule.GetTypeReferences().Any(t => t.FullName == "Force.DeepCloner.DeepClonerExtensions" && t.Scope.Name == "Stardew Valley"),
    "original DeepCloner reference is absent from the Android game");

var platformReferences = new HashSet<string>(StringComparer.Ordinal)
{
    "StardewValley", "StardewValley.GameData", "StardewModdingAPI", "SMAPI.Toolkit.CoreInterfaces",
    "SpaceCore", "0Harmony", "MonoGame.Framework", "xTile",
};
var unresolved = candidate.MainModule.GetMemberReferences()
    .Where(member => platformReferences.Contains(member.DeclaringType.GetElementType().Scope.Name))
    .Where(member => member switch
    {
        MethodReference method => method.Resolve() == null,
        FieldReference field => field.Resolve() == null,
        _ => true,
    })
    .Select(member => member.FullName).Distinct().ToArray();
Assert(unresolved.Length == 0, "referenced Android members resolve by metadata" +
    (unresolved.Length == 0 ? "" : ": " + string.Join(", ", unresolved)));

var patchTypes = candidate.MainModule.Types.Where(type =>
    type.CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch")).ToArray();
Assert(patchTypes.Length == 4, "all four Mana Harmony patch classes are present");
var skillBuff = spaceCore.MainModule.GetType("SpaceCore.Patches.SkillBuffPatcher");

foreach (var patch in patchTypes.Where(type => type.Name != "FarmerUpdateCommon_SwimRegenPatch"))
{
    var attribute = patch.CustomAttributes.Single(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch");
    string targetType = (string)attribute.ConstructorArguments[0].Value;
    string targetMethod = (string)attribute.ConstructorArguments[1].Value;
    Assert(targetType == skillBuff.FullName, $"{patch.Name} targets SpaceCore SkillBuffPatcher");
    var target = skillBuff.Methods.Single(m => m.Name == targetMethod);
    var postfix = patch.Methods.Single(method => method.CustomAttributes.Any(a =>
        a.AttributeType.FullName == "HarmonyLib.HarmonyPostfix"));
    Assert(postfix.Parameters.All(p => p.Name == "__result"
        ? p.ParameterType.FullName == target.ReturnType.FullName + "&"
        : target.Parameters.Any(q => p.Name == q.Name && p.ParameterType.FullName == q.ParameterType.FullName)),
        $"{targetMethod} binds every postfix argument");
}

var farmerMetadata = game.MainModule.GetType("StardewValley.Farmer");
var swim = farmerMetadata.Methods.Single(m => m.Name == "updateCommon");
var swimPatch = patchTypes.Single(t => t.Name == "FarmerUpdateCommon_SwimRegenPatch");
var swimTarget = swimPatch.CustomAttributes.Single(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch").ConstructorArguments;
Assert(((TypeReference)swimTarget[0].Value).FullName == farmerMetadata.FullName &&
    (string)swimTarget[1].Value == swim.Name &&
    swimPatch.Methods.Any(m => m.CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyTranspiler")),
    "swimming transpiler selects Farmer.updateCommon");
var instructions = swim.Body.Instructions;
int anchors = 0;
for (int i = 2; i < instructions.Count; i++)
{
    if (instructions[i].OpCode == Mono.Cecil.Cil.OpCodes.Stfld &&
        instructions[i].Operand is FieldReference { Name: "swimTimer" } field &&
        field.DeclaringType.FullName == farmerMetadata.FullName &&
        instructions[i - 1].OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_S &&
        Convert.ToInt32(instructions[i - 1].Operand) == 100 &&
        instructions[i - 2].OpCode == Mono.Cecil.Cil.OpCodes.Ldarg_0)
        anchors++;
}
Assert(anchors == 1, "Android updateCommon contains exactly one 100 ms regeneration anchor");

var entry = candidate.MainModule.GetType("WizardryManaBar.Core.ModEntry");
var queryHandlers = entry.NestedTypes.SelectMany(t => t.Methods)
    .Where(m => m.Name.Contains("<RegisterManaQueries>b__") && m.Parameters.Count == 2 &&
        m.Parameters[0].ParameterType.FullName == "System.String[]").ToArray();
Assert(queryHandlers.Length == 4 && queryHandlers.All(m => m.Body.Instructions.Count(i =>
    i.Operand is MethodReference { Name: "ElementAtOrDefault", DeclaringType.FullName: "System.Linq.Enumerable" }) >= 2) &&
    queryHandlers.Count(m => m.Body.Instructions.Count(i =>
        i.Operand is MethodReference { Name: "ElementAtOrDefault", DeclaringType.FullName: "System.Linq.Enumerable" }) == 3) == 2,
    "all four compiled GSQs use safe required arguments and both range queries handle the optional maximum");
var maximumTrigger = entry.Methods.Single(m => m.Name == "AddToMaxMana");
Assert(maximumTrigger.Body.Instructions.Any(i => i.Operand is MethodReference
    { Name: "AddToMaxMana", DeclaringType.FullName: "WizardryManaBar.Core.Extensions" }),
    "maximum mana trigger calls the overflow-safe implementation");

AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    if (name.Name == "DeepCloner")
        return AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(clonerBytes));

    string path = Path.Combine(refs, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
var manaAssembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(candidateBytes));
var gameAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(refs, "StardewValley.dll"));
var farmerType = gameAssembly.GetType("StardewValley.Farmer", throwOnError: true)!;
var modDataType = gameAssembly.GetType("StardewValley.Mods.ModDataDictionary", throwOnError: true)!;
var farmer = RuntimeHelpers.GetUninitializedObject(farmerType);
var modDataField = farmerType.GetProperty("modData")!.DeclaringType!.GetFields(
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single(f => f.FieldType == modDataType);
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
Assert(Get("GetMaxMana") == 20 && Get("GetMana") == 20, "reducing capacity clamps current mana");
Call("AddToMaxMana", int.MaxValue);
Assert(Get("GetMaxMana") == int.MaxValue, "maximum increase does not overflow");
Call("AddToMaxMana", int.MinValue);
Assert(Get("GetMaxMana") == 0 && Get("GetMana") == 0, "maximum decrease saturates at zero");
Call("SetMaxMana", 100);
apiType.GetMethod("SetManaToMax")!.Invoke(api, [farmer]);
Assert((string)modDataIndex.GetValue(modData, ["moonSlime.ManaBar/CurrentMana"])! == "100", "writes the existing save key");

var swimType = manaAssembly.GetType("WizardryManaBar.Core.FarmerUpdateCommon_SwimRegenPatch", true)!;
var regen = swimType.GetMethod("OnSwimRegen")!;
regen.Invoke(null, [farmer]);
Assert(Get("GetMana") == 100, "swim hook stays capped at full mana");
Call("AddMana", -2);
regen.Invoke(null, [farmer]);
Assert(Get("GetMana") == 99, "swim hook restores one mana");

var harmony = Assembly.Load("0Harmony");
var instructionType = harmony.GetType("HarmonyLib.CodeInstruction", true)!;
var codeInstruction = instructionType.GetConstructor([typeof(OpCode), typeof(object)])!;
var timer = farmerType.GetField("swimTimer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
var snippet = Array.CreateInstance(instructionType, 4);
snippet.SetValue(codeInstruction.Invoke([OpCodes.Ldarg_0, null]), 0);
snippet.SetValue(codeInstruction.Invoke([OpCodes.Ldc_I4_S, (sbyte)100]), 1);
snippet.SetValue(codeInstruction.Invoke([OpCodes.Stfld, timer]), 2);
snippet.SetValue(codeInstruction.Invoke([OpCodes.Ret, null]), 3);
var transpiled = ((System.Collections.IEnumerable)swimType.GetMethod("Transpiler")!.Invoke(null, [snippet])!)
    .Cast<object>().ToArray();
var opcodeField = instructionType.GetField("opcode")!;
var operandField = instructionType.GetField("operand")!;
Assert(transpiled.Length == 6 && (OpCode)opcodeField.GetValue(transpiled[3])! == OpCodes.Ldarg_0 &&
    (OpCode)opcodeField.GetValue(transpiled[4])! == OpCodes.Call &&
    Equals(operandField.GetValue(transpiled[4]), regen), "Harmony transpiler injects the regeneration hook immediately after the Android anchor");

var cloner = Assembly.Load("DeepCloner");
var clone = cloner.GetType("Force.DeepCloner.DeepClonerExtensions")!.GetMethods()
    .Single(m => m.Name == "ShallowCloneTo").MakeGenericMethod(typeof(ShallowCopyFixture), typeof(ShallowCopyFixture));
var from = new ShallowCopyFixture { Value = 23, Shared = new object() };
var to = new ShallowCopyFixture();
clone.Invoke(null, [from, to]);
Assert(to.Value == from.Value && ReferenceEquals(to.Shared, from.Shared), "bundled clone preserves shallow reference semantics");

internal sealed class ShallowCopyFixture
{
    public int Value;
    public object Shared = null!;
}
