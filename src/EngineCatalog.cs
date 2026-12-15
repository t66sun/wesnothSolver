using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal sealed class EngineInfo
{
    internal string Id,Name,Version,Author,Executable;
    internal string[] Models=new string[0];
    internal bool BuiltIn { get { return Executable==null; } }
    public override string ToString() { return Name; }
}

internal sealed class EngineCatalog
{
    internal static readonly string Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engines");
    internal readonly List<EngineInfo> Items=new List<EngineInfo>{
        new EngineInfo{Id="classic",Name="Wesnoth Classic"},
        new EngineInfo{Id="rollout",Name="Rollout"},
        new EngineInfo{Id="baseline",Name="Baseline"}
    };
    internal readonly List<string> Errors=new List<string>();
    static bool Linked(string path) {
        return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
    }
    static string Text(Dictionary<string,object> data,string key,string fallback=null) {
        object value;
        if(!data.TryGetValue(key,out value)) return fallback;
        var s=value as string;
        if(string.IsNullOrWhiteSpace(s) || s.Length>120 || s.Any(char.IsControl)) throw new InvalidDataException(key);
        return s;
    }
    void Read(string dir) {
        string path=Path.Combine(dir,"engine.json"),id=Path.GetFileName(dir);
        if(Linked(dir) || !File.Exists(path)) return;
        if(!Regex.IsMatch(id,@"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,47}\z") || Find(id)!=null ||
           Linked(path) || new FileInfo(path).Length>16384) throw new InvalidDataException("package");
        var data=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=8}.DeserializeObject(
            File.ReadAllText(path)) as Dictionary<string,object>;
        object version;
        if(data==null || !data.TryGetValue("protocol",out version) || !object.Equals(version,1))
            throw new InvalidDataException("protocol");
        string command=Text(data,"command");
        if(command==null || command.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            !command.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("command");
        string exe=Path.Combine(dir,command);
        if(!File.Exists(exe) || Linked(exe)) throw new InvalidDataException("executable");
        var item=new EngineInfo{Id=id,Name=Text(data,"name",id),Version=Text(data,"version",""),
            Author=Text(data,"author",""),Executable=exe};
        string models=Path.Combine(dir,"models");
        if(Directory.Exists(models) && !Linked(models))
            item.Models=Directory.EnumerateFiles(models).Where(f=>!Linked(f)).Select(f=>Path.GetFileName(f))
                .Where(n=>!n.Any(char.IsControl)).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
        Items.Add(item);
    }
    internal EngineCatalog() {
        try {
            if(!Directory.Exists(Folder) || Linked(Folder)) return;
            foreach(string dir in Directory.GetDirectories(Folder).OrderBy(s=>s,StringComparer.OrdinalIgnoreCase)) {
                try { Read(dir); }
                catch(Exception e) { Errors.Add(Path.GetFileName(dir)+" ("+e.GetType().Name+")"); }
            }
        } catch(IOException) { Errors.Add(Folder); }
        catch(UnauthorizedAccessException) { Errors.Add(Folder); }
    }
    internal EngineInfo Find(string id) {
        return Items.FirstOrDefault(e=>string.Equals(e.Id,id,StringComparison.OrdinalIgnoreCase));
    }
    internal static void List() {
        var catalog=new EngineCatalog();
        foreach(var e in catalog.Items)
            Console.WriteLine("{0}\t{1}\t{2}\t{3}",e.Id,e.Name,e.BuiltIn?"built-in":"v1 "+e.Version,string.Join(", ",e.Models));
        foreach(string error in catalog.Errors) Console.Error.WriteLine("Ignored package: "+error);
    }
}
