using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

// A private user profile, including preferences and caches. Load the standard
// data tree under a separate, selectable core. Never patch the installation.
internal static class MultiplayerProfile
{
    internal static string Root(string settings)
    {
        return Path.Combine(Path.GetDirectoryName(settings),"Multiplayer118");
    }

    internal static string Folder(string root)
    {
        return Path.Combine(root,"data","add-ons","WesnothSolver");
    }

    internal static string Prepare(string root)
    {
        string folder=Directory.CreateDirectory(Folder(root)).FullName;
        string cache=Directory.CreateDirectory(Path.Combine(root,"cache")).FullName;
        File.Delete(Path.Combine(folder,"request.txt"));
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("player.lua")))
            File.WriteAllText(Path.Combine(folder,"player.lua"),reader.ReadToEnd());
        File.WriteAllText(Path.Combine(folder,"cores.cfg"),
@"[core]
    id=wesnoth_solver
    name=""Wesnoth Solver""
    path=""~add-ons/WesnothSolver/game.cfg""
    image=icons/icon-game.png
    description=""Wesnoth with the Solver multiplayer client.""
[/core]
");
        File.WriteAllText(Path.Combine(folder,"game.cfg"),
@"{_main.cfg}
#ifdef MULTIPLAYER
[lua]
    code=<<wesnoth.dofile '~add-ons/WesnothSolver/player.lua'>>
[/lua]
#endif
");
        return "--core wesnoth_solver --userdata-dir \""+root+"\" --userconfig-dir \""+root+
            "\" --usercache-dir \""+cache+"\"";
    }

    internal static Process Launch(string exe,string root)
    {
        return Process.Start(new ProcessStartInfo(exe,Prepare(root)) {
            UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
        });
    }
}
