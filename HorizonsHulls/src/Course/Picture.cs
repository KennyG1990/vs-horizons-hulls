using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// A picture of the course: what stands still, what moves, and what the reader can change. It knows nothing of the game's drawing, so it can be painted without the game as well.
    /// Whatever it shows is worked out from the formula on its page (see <see cref="Nature"/>). What is only drawn says so.
    /// </summary>
    abstract class Picture
    {
        /// <summary>Text in the handbook is 500 wide.</summary>
        public const double Wide = 492; internal const double Row = 24;
        internal sealed class Slider { public string Name; public double From, To, Value; public System.Func<double, string> Show; public double Part { get => (Value - From) / (To - From); set => Value = From + (To - From) * Math.Clamp(value, 0, 1); } }

        public Dictionary<string, string> Set { get; private set; } = new();
        /// <summary>Height of the picture itself, without what is below it to be moved.</summary>
        protected double High = 200;
        protected readonly List<Slider> Sliders = new(); protected string[] Choices = Array.Empty<string>(); protected int Chosen;
        public double Tall => High + (Choices.Length > 0 ? Row + 4 : 0) + Sliders.Count * Row + (Choices.Length + Sliders.Count > 0 ? 6 : 0);
        public bool Moves { get; protected set; } = true;

        // ------------------------------------------------------------ what each picture does

        /// <summary>Reads its settings.</summary>
        protected virtual void Begin() { }
        /// <summary>Something was moved: works out everything anew.</summary>
        protected virtual void Change() { }
        /// <summary>A button was pressed. Where buttons only start something, none of them stays chosen.</summary>
        protected virtual void Hit(int i) { }
        protected bool Hits;
        /// <summary>All that stays until something is changed.</summary>
        protected abstract void Still(Brush b);
        public virtual void Step(double dt) { }
        /// <summary>What is somewhere else in every frame.</summary>
        public virtual void Moving(Stage s) { }

        // ------------------------------------------------------------ settings

        protected static string L(string key, params object[] with) { string s = Lang.Get("horizonshulls:coursepic-" + key, with); if (s.StartsWith("horizonshulls:")) Unknown.Add(key); return s; }
        /// <summary>For checks: words that have no text.</summary>
        internal static readonly HashSet<string> Unknown = new();
        protected string Get(string key, string otherwise = "") => Set.TryGetValue(key, out var v) && v != null ? v : otherwise;
        protected double Number(string key, double otherwise) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : otherwise;
        /// <summary>A figure as people write it: 9,810 and 1.23.</summary>
        internal static string N(double v, int digits = 0) { string s = v.ToString("N" + digits, CultureInfo.InvariantCulture); return s.Trim('-', '0', '.', ',') == "" ? s.TrimStart('-') : s; }
        protected Slider Slide(string name, double from, double to, double start, System.Func<double, string> show) { double a = Number("from", from), b = Number("to", to); var s = new Slider { Name = name, From = Math.Min(a, b), To = Math.Max(a, b), Show = show }; s.Value = Math.Clamp(Number("start", start), s.From, s.To); Sliders.Add(s); return s; }
        protected Slider SlideOf(string name, double from, double to, double start, System.Func<double, string> show) { var s = new Slider { Name = name, From = from, To = to, Value = start, Show = show }; Sliders.Add(s); return s; }

        // ------------------------------------------------------------ painting and moving it

        const double TrackFrom = 150, TrackTo = 372;
        double ControlsAt => High + 4;
        public void Paint(Brush b)
        {
            b.Box(Ink.Back, 0, 0, Wide, Tall, 5); b.C.Save(); Still(b); b.C.Restore(); b.BoxLine(Ink.Faint, 1, .5, .5, Wide - 1, Tall - 1, 5);
            double y = ControlsAt;
            if (Choices.Length > 0)
            {
                foreach (var (x, w, i) in Buttons(b)) { bool on = i == Chosen && !Hits; b.Box(on ? Ink.Pale.With(.55) : Ink.Hole, x, y, w, Row - 3, 4); b.BoxLine(on ? Ink.Gold : Ink.Faint, 1, x, y, w, Row - 3, 4); b.Say(Choices[i], x + w / 2, y + 15, 13, on ? Ink.Text : Ink.Dim, .5); }
                y += Row + 4;
            }
            foreach (var s in Sliders)
            {
                double m = y + Row / 2, at = TrackFrom + (TrackTo - TrackFrom) * s.Part; b.Say(s.Name, TrackFrom - 14, m + 4.5, 13, Ink.Text, 1);
                b.Line(Ink.Black.With(.5), 5, TrackFrom, m, TrackTo, m); b.Line(Ink.Pale, 3, TrackFrom, m, at, m); b.Dot(Ink.Black.With(.4), at, m + 1, 8); b.Dot(Ink.Gold, at, m, 7); b.Dot(Ink.White.With(.35), at - 2, m - 2, 2.2);
                b.Say(s.Show(s.Value), TrackTo + 14, m + 4.5, 13, Ink.Gold, 0, true); y += Row;
            }
        }
        double[] wide;
        IEnumerable<(double X, double W, int I)> Buttons(Brush b)
        {
            if (b != null) wide = Choices.Select(c => b.Wide(c, 13) + 22).ToArray(); if (wide == null) yield break;
            double x = (Wide - wide.Sum() - 8 * (wide.Length - 1)) / 2; for (int i = 0; i < wide.Length; i++) { yield return (x, wide[i], i); x += wide[i] + 8; }
        }

        int held = -1;
        /// <summary>The mouse goes down on the picture, with x and y in its own measure. True if there was something to take hold of.</summary>
        public bool Press(double x, double y)
        {
            double from = ControlsAt;
            if (Choices.Length > 0)
            {
                foreach (var (bx, w, i) in Buttons(null)) if (x >= bx && x <= bx + w && y >= from && y < from + Row) { if (!Hits) Chosen = i; Change(); Hit(i); return true; }
                from += Row + 4;
            }
            for (int i = 0; i < Sliders.Count; i++, from += Row) if (y >= from && y < from + Row && x > TrackFrom - 12 && x < TrackTo + 12) { held = i; Drag(x); return true; }
            return false;
        }
        public bool Drag(double x) { if (held < 0) return false; Sliders[held].Part = (x - TrackFrom) / (TrackTo - TrackFrom); Change(); return true; }
        public bool Release() { bool was = held >= 0; held = -1; return was; }
        /// <summary>For checks: puts a slider somewhere, or chooses a button.</summary>
        internal void Put(int slider, double value) { Sliders[slider].Value = value; Change(); }
        internal void Choose(int i) { if (Choices.Length == 0) return; Chosen = i; Change(); Hit(i); }
        internal int Hands => Sliders.Count;
        internal double Part(int slider) => Sliders[slider].Part;

        // ------------------------------------------------------------ which there are

        /// <summary>Every kind that a page may ask for. A kind gives nothing for a setting that nobody has drawn yet.</summary>
        static readonly Dictionary<string, System.Func<Dictionary<string, string>, Picture>> Kinds = new()
        {
            ["double"] = _ => new Strip(),
            ["table"] = _ => new Table(),
            ["gas"] = Gas.For,
            ["float"] = Floats.For,
            ["column"] = Column.For,
            ["pipe"] = _ => new Pipe(),
            ["flow"] = Wing.For,
            ["graph"] = Graph.For,
            ["forces"] = Forces.For,
            ["disc"] = Disc.For,
            ["build"] = RotorGuide.For,
        };

        internal static Picture Make(Dictionary<string, string> set, string words = "")
        {
            set = new Dictionary<string, string>(set) { ["words"] = words };
            var p = set.TryGetValue("name", out var name) && Kinds.TryGetValue(name, out var kind) ? kind(set) : null; p ??= new NotYet();
            p.Set = set; p.Begin(); p.Change(); return p;
        }
        /// <summary>What the game calls for the tag. Whatever is wrong with a picture, the page has to open.</summary>
        internal static RichTextComponentBase FromTag(ICoreClientAPI capi, VtmlTagToken tag, Stack<CairoFont> fonts, Action<LinkTextComponent> click)
        {
            try { return new MovingPicture(capi, Make(tag.Attributes, tag.ContentText)); }
            catch (Exception e) { capi.Logger.Warning("[horizonshulls] a picture in the course cannot be made: " + e); return new MovingPicture(capi, Make(new())); }
        }
    }

    /// <summary>A picture that is planned and not drawn yet: a quiet line, and below it the page says in words what will be seen there.</summary>
    sealed class NotYet : Picture
    {
        protected override void Begin() => (High, Moves) = (22, false);
        protected override void Still(Brush b)
        {
            string s = L("notyet"); double w = b.Wide(s, 12) / 2 + 10; b.Line(Ink.Faint, 1, 12, 11, Wide / 2 - w, 11); b.Line(Ink.Faint, 1, Wide / 2 + w, 11, Wide - 12, 11); b.Say(s, Wide / 2, 15, 12, Ink.Dim, .5);
        }
    }
}
