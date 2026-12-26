using System.Runtime.InteropServices;
using System.Runtime.Loader;

/// <summary>Finds the game's libraries where the game keeps them, then opens the curtain.</summary>
static class Program
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceEx(string file, uint flags, nint nothing);

    static int Main(string[] a)
    {
        string game = Environment.GetEnvironmentVariable("STAGE_GAME")!, mods = Environment.GetEnvironmentVariable("STAGE_MODS")!; var where = new[] { game, Path.Combine(game, "Lib"), Path.Combine(game, "Mods"), Path.Combine(mods, "AtlasCore"), Path.Combine(mods, "HorizonsHulls") };
        AssemblyLoadContext.Default.Resolving += (c, n) => where.Select(w => Path.Combine(w, n.Name + ".dll")).FirstOrDefault(File.Exists) is { } f ? c.LoadFromAssemblyPath(f) : null;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, n) => new[] { n, n + ".dll", n + "3.dll", "lib" + n + ".dll" }.Select(x => Path.Combine(game, "Lib", x)).FirstOrDefault(File.Exists) is { } f ? NativeLibrary.Load(f) : 0;
        foreach (string f in Directory.GetFiles(Path.Combine(game, "assets/game/fonts"), "*.ttf")) AddFontResourceEx(f, 0x10, 0);          // for this process only
        return Stage.Play.Run(a[0]);
    }
}
