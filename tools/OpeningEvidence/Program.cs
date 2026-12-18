using System.IO.Enumeration;
using System.Text;
using System.Text.Json;
using helengine.demake.unreal3;

namespace OpeningEvidence;

public sealed record Rules(string[] PackagePatterns,string[] ConfigFiles,string[] ConfigTerms,ushort Version,ushort Licensee);
public sealed record ConfigHit(string File,string Sha256,int Line,string Section,string Text);
public sealed record ObjectEvidence(int Id,string Class,string Name,string ObjectPath,string Sha256,int Offset,int Bytes);
public sealed record PackageEvidence(string File,string Sha256,string Version,int Imports,int Exports,string[] ImportedPackages,ObjectEvidence[] EventCandidates,Dictionary<string,int> Classes);

public static class Evidence {
    public static bool Matches(string file,string[] patterns)=>patterns.Any(p=>FileSystemName.MatchesSimpleExpression(p,file,true));
    public static bool IsEventCandidate(string kind)=>kind.Contains("SeqAct",StringComparison.OrdinalIgnoreCase)||kind.Contains("SeqEvent",StringComparison.OrdinalIgnoreCase)||kind=="Sequence";
    public static string Resolve(string root,string relative) {
        if(!PackageFiles.IsRelative(relative))throw new InvalidDataException("Unsafe relative path: "+relative);
        return Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar));
    }
    public static ConfigHit[] Config(string file,string relative,string[] terms) {
        var bytes=File.ReadAllBytes(file);var text=new UTF8Encoding(false,true).GetString(bytes);var hash=PackageTable.Hash(bytes);
        string section="";var result=new List<ConfigHit>();int line=0;
        foreach(var raw in text.Split('\n')) {line++;var value=raw.Trim();if(value.StartsWith('['))section=value;
            if(!value.StartsWith(';')&&terms.Any(t=>value.Contains(t,StringComparison.OrdinalIgnoreCase)))result.Add(new(relative,hash,line,section,raw.TrimEnd('\r')));
        }
        return result.ToArray();
    }
    public static void ValidateReceipt(JsonElement row,byte[] bytes,Rules rules) {
        var version=PackageVersion.Read(bytes);
        if(version!=new PackageVersion(rules.Version,rules.Licensee,false))throw new InvalidDataException("Unexpected package variant "+version);
        if(row.GetProperty("bytes").GetInt64()!=bytes.LongLength ||
            !row.TryGetProperty("proof",out var proof)||proof.ValueKind!=JsonValueKind.Object||
            proof.GetProperty("Sha256").GetString()!=PackageTable.Hash(bytes))throw new InvalidDataException("Source does not match verified receipt.");
        if(row.GetProperty("tablesRead").GetInt32()!=1)throw new InvalidDataException("Receipt has no table proof.");
    }
    public static PackageEvidence Describe(PackageTable table,PackageVersion version) {
        var imported=table.Imports.Where(i=>i.Parent==0&&i.Kind=="Package").Select(i=>i.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();
        var events=table.Exports.Where(e=>IsEventCandidate(e.Kind)).Select(e=>new ObjectEvidence(e.Id,e.Kind,e.Name,table.ObjectPath(e.Id),e.Sha256,e.Offset,e.Bytes)).ToArray();
        return new(table.File,table.Sha256,version.ToString(),table.Imports.Length,table.Exports.Length,imported,events,table.Exports.GroupBy(e=>e.Kind).OrderBy(g=>g.Key,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count()));
    }
    public static int Run(string root,string receipt,string config,string output) {
        if(File.Exists(output))throw new IOException("Output already exists.");
        var rules=JsonSerializer.Deserialize<Rules>(File.ReadAllText(config),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Empty rules.");
        var hits=new List<ConfigHit>();var packages=new List<PackageEvidence>();var failures=new List<object>();
        foreach(var file in rules.ConfigFiles)try{hits.AddRange(Config(Resolve(root,file),file,rules.ConfigTerms));}catch(Exception e)when(e is IOException or DecoderFallbackException){failures.Add(new{file,error=e.Message});}
        int selected=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in File.ReadLines(receipt)) {
            using var doc=JsonDocument.Parse(line);var row=doc.RootElement;string file=row.GetProperty("file").GetString()!;
            if(!Matches(file,rules.PackagePatterns))continue;selected++;
            try {
                if(!seen.Add(file))throw new InvalidDataException("Duplicate receipt path.");
                var bytes=PackageFiles.Read(Resolve(root,file));ValidateReceipt(row,bytes,rules);
                var table=PackageTable.Open(file,bytes);var proof=row.GetProperty("proof");
                if(proof.GetProperty("ExpandedSha256").GetString()!=table.ExpandedSha256||proof.GetProperty("Imports").GetInt32()!=table.Imports.Length||proof.GetProperty("Exports").GetInt32()!=table.Exports.Length)throw new InvalidDataException("Table proof mismatch.");
                packages.Add(Describe(table,PackageVersion.Read(bytes)));
            }catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or InvalidOperationException){failures.Add(new{file,error=e.Message});}
        }
        var missingPatterns=rules.PackagePatterns.Where(p=>!seen.Any(f=>Matches(f,[p]))).ToArray();
        var result=new{schema="dishonored-opening-evidence-v1",root,receipt,receiptSha256=PackageFiles.Digest(receipt),rulesSha256=PackageFiles.Digest(config),selected,read=packages.Count,missingPatterns,configHits=hits,packages,failures,
            coverage=new{installationReceiptReused=true,verifiedSelectedPackages=packages.Count,allSelectedPackagesVerified=selected>0&&selected==packages.Count,eventSemanticsDecoded=false,streamingGraphDecoded=false,gameExecuted=false,measuredGameplaySeconds=0,tenMinuteBoundaryValidated=false},
            limits=new[]{"Config line order and mission numbers are declarations, not execution or timestamps.","Imported package names are direct table references, not confirmed streaming dependencies or load order.","Event candidates are selected by class name; their behavior, links and timing remain unverified.","Candidate Tower, Prison and Sewers families may exceed ten minutes; no chronological boundary is asserted.","Package coverage is restricted to configured masks within the supplied receipt; other files are not searched."}};
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        using(var stream=new FileStream(output,FileMode.CreateNew))JsonSerializer.Serialize(stream,result,new JsonSerializerOptions{WriteIndented=true});
        Console.WriteLine($"selected={selected} read={packages.Count} eventCandidates={packages.Sum(p=>p.EventCandidates.Length)} failures={failures.Count} missingPatterns={missingPatterns.Length} report={Path.GetFullPath(output)}");
        return failures.Count>0?1:selected==0?3:2;
    }
}

public static class Program {
    public static int Main(string[] args) {
        try {if(args.Length!=4)throw new ArgumentException("Usage: OpeningEvidence <installation> <verified-files.jsonl> <rules.json> <new-private-report.json>");return Evidence.Run(args[0],args[1],args[2],args[3]);}
        catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}
