#:property AssemblyName=MoleWorld.Client.Tests
#:project ../../src/MoleWorld.Client/MoleWorld.Client.csproj

using System.Buffers.Binary;
using System.Text.Json.Nodes;
using MoleWorld.Client;
using MoleWorld.Simulation;

if (args.Length != 2) throw new ArgumentException("Expected the original home map JSON and a manor/home.bin.");
var map = ManorScene.Load(File.ReadAllBytes(args[0])).Map;
var bytes = File.ReadAllBytes(args[1]);
if (bytes.Length < 13) throw new InvalidDataException("Truncated manor header.");
var savedAt = DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(5)));
if (!FarmGame.TryLoad(map, bytes, savedAt, out var farm))
    throw new InvalidDataException("FarmGame rejected the player save.");
var snapshot = new JsonObject
{
    ["Version"] = bytes[4], ["Level"] = farm.Level, ["Coins"] = farm.Coins,
    ["Potatoes"] = farm.BonusCurrency, ["Experience"] = farm.Experience,
    ["Island"] = farm.GoldenIslandSave == null ? null : JsonNode.Parse(farm.GoldenIslandSave)
};
Console.WriteLine(snapshot.ToJsonString());
