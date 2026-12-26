using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace HullsRobot
{
    /// <summary>The course in the handbook, as far as a server knows it: its words are loaded from a language file of their own, the game's reader takes every page without a complaint, and every link leads to a page. What it looks like is checked by tests/Course.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> CourseText()
        {
            yield return .1; var list = sapi.Assets.GetMany<Listed>(sapi.Logger, "config/course.json", "horizonshulls").Values.First().Pages; string Key(string n) => "horizonshulls:course" + (n == "0" ? "" : "-" + n.Replace('.', '-')); string Code(string n) => "horizonshulls-course" + (n == "0" ? "" : "-" + n.Replace('.', '-'));
            var codes = list.Select(Code).ToHashSet(); int words = 0, links = 0, pictures = 0; var bad = new List<string>(); var log = new Listener(bad);
            foreach (string n in list)
            {
                string title = Lang.Get(Key(n) + "-title"), text = Lang.Get(Key(n) + "-text"); if (title.StartsWith("horizonshulls:") || text.StartsWith("horizonshulls:")) { bad.Add($"{n} has no text"); continue; } int before = bad.Count; words += Regex.Replace(text, "<[^>]*>", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                void Walk(IEnumerable<VtmlToken> all) { foreach (var t in all.OfType<VtmlTagToken>()) { if (t.Name == "a") { links++; string to = t.Attributes.GetValueOrDefault("href") ?? ""; if (!to.StartsWith("handbook://") || !codes.Contains(to["handbook://".Length..])) bad.Add($"{n} links to {to}"); } else if (t.Name == "airpicture") { pictures++; if (!t.Attributes.ContainsKey("name")) bad.Add($"{n}: a picture without a name"); } else if (t.Name is not ("br" or "i" or "strong" or "font")) bad.Add($"{n}: unknown tag {t.Name}"); Walk(t.ChildElements); } }
                Walk(VtmlParser.Tokenize(log, text)); for (int i = before; i < bad.Count; i++) if (!bad[i].StartsWith(n)) bad[i] = n + ": " + bad[i];
            }
            Check("the game reads every page of the course", bad.Count == 0 && list.Length > 100, $"{list.Length} pages, {words} words, {links} links, {pictures} pictures and strips. {string.Join("; ", bad.Take(5))}");
            string tab = Lang.Get("handbook-category-horizonshulls-course"); Check("its tab has a name, and the mod's other words are still there", tab == "Air and flight" && !Lang.Get("horizonshulls:handbook-building-title").StartsWith("horizonshulls:"), $"{tab}, {Lang.Get("horizonshulls:handbook-building-title")}"); yield return .1;
        }
        sealed class Listed { public string[] Pages = Array.Empty<string>(); }
        sealed class Listener : LoggerBase { readonly List<string> to; public Listener(List<string> to) => this.to = to; protected override void LogImpl(EnumLogType type, string message, params object[] args) { if (type is EnumLogType.Error or EnumLogType.Warning) to.Add(message); } }
    }
}
