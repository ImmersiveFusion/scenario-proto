using System;
using System.IO;
using IF.Scenario.Proto;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: scenario-demo <file.json | file.yaml | file.binpb>");
    return 2;
}

string path = args[0];
PayloadFormat format = Path.GetExtension(path).ToLowerInvariant() switch
{
    ".json" => PayloadFormat.Json,
    ".yaml" or ".yml" => PayloadFormat.Yaml,
    _ => PayloadFormat.Binary,
};

PayloadDecodeResult result = PayloadDecoder.DecodeStrict(File.ReadAllBytes(path), format);
if (result.IsRefused)
{
    Console.Error.WriteLine($"refused: {result.Code}: {result.Reason}");
    return 1;
}

var payload = result.Payload!;
var graph = payload.Baseline;
Console.WriteLine($"accepted: {graph.Name}");
Console.WriteLine($"services: {graph.Services.Count}, calls: {graph.Calls.Count}, faults: {payload.Chaos?.Faults.Count ?? 0}");
Console.WriteLine($"graph digest: {GraphDigest.Compute(graph)}");
return 0;
