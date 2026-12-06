using Mono.Cecil;

string references = args[0];
string output = args[1];
string input = Path.Combine(references, "SpaceCore.dll");

using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(references);
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
var parameters = new ReaderParameters { AssemblyResolver = resolver };
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(references, "StardewValley.dll"), parameters);
using var spaceCore = AssemblyDefinition.ReadAssembly(input, parameters);

if (game.Name.Name != "StardewValley" || game.Name.Version != new Version(1, 6, 15, 3) ||
    spaceCore.Name.Name != "SpaceCore" || spaceCore.Name.Version != new Version(1, 28, 4, 0))
    throw new InvalidDataException("Expected Stardew Valley Android 1.6.15.3 and SpaceCore 1.28.4.");

var gameReference = spaceCore.MainModule.AssemblyReferences
    .Single(reference => reference.Name is "Stardew Valley" or "StardewValley");
if (gameReference.Name == game.Name.Name && gameReference.Version == game.Name.Version)
{
    File.Copy(input, output);
}
else
{
    // This copy lets Roslyn read SpaceCore's API signatures against the real
    // Android game. It must never be packaged or installed on the device.
    gameReference.Name = game.Name.Name;
    gameReference.Version = game.Name.Version;
    spaceCore.Write(output);
}
