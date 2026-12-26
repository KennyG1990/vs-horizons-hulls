using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HorizonsHulls.Course
{
    /// <summary>One line: this twice as large, that half as large, and what has to stay the same meanwhile.</summary>
    sealed class Strip : Picture
    {
        (string Name, string Times)[] first, then; string held = "";
        /// <summary>"speed given to it 1/2, power 2" into names and factors.</summary>
        static (string, string)[] Parts(string s) => Regex.Split(s, ", | or ").Where(p => p.Contains(' ')).Select(p => (p[..p.LastIndexOf(' ')], p[(p.LastIndexOf(' ') + 1)..])).ToArray();
        protected override void Begin() { (first, then, held) = (Parts(Get("if")), Parts(Get("then")), Get("held")); (High, Moves) = (46, false); }

        static string Times(string f) => f switch { "up" => "", "1/2" => "×½", "1/4" => "×¼", _ => "×" + f };
        static double Part((string Name, string Times) q, Brush b, double size) => b.Wide(q.Name, size) + 6 + 13 + b.Wide(Times(q.Times), size + 2, true);
        static double Draw((string Name, string Times) q, Brush b, double x, double y, double size)
        {
            bool less = q.Times.StartsWith("1/"); var k = less ? Ink.Blue : Ink.Gold; b.Say(q.Name, x, y, size); x += b.Wide(q.Name, size) + 6;
            if (less) b.Fill(k, x, y - 9, x + 9, y - 9, x + 4.5, y - 1); else b.Fill(k, x, y - 1, x + 9, y - 1, x + 4.5, y - 9); x += 13;
            b.Say(Times(q.Times), x, y, size + 2, k, 0, true); return x + b.Wide(Times(q.Times), size + 2, true);
        }

        protected override void Still(Brush b)
        {
            const double gap = 14, arrow = 30; double size = 14; string or = L("or");
            double Whole() => first.Sum(q => Part(q, b, size)) + (first.Length - 1) * (b.Wide(or, size) + 2 * gap) + arrow + 2 * gap + then.Sum(q => Part(q, b, size)) + (then.Length - 1) * gap * 1.6;
            while (Whole() > Wide - 24 && size > 10) size -= .5;
            double x = 14; for (int i = 0; i < first.Length; i++) { if (i > 0) { x += gap; b.Say(or, x, 20, size, Ink.Dim); x += b.Wide(or, size) + gap; } x = Draw(first[i], b, x, 20, size); }
            x += gap; b.Arrow(Ink.Dim, 2.4, x, 15.5, x + arrow, 15.5); x += arrow + gap;
            foreach (var q in then) x = Draw(q, b, x, 20, size) + gap * 1.6;
            b.Say(L("held") + " " + held, 14, 38, 12, Ink.Dim);
        }
    }

    /// <summary>A table, which the handbook's own text cannot do. Columns are as wide as they need to be, and long cells go on in the next line.</summary>
    sealed class Table : Picture
    {
        const double Size = 13.5, Line = 17, Pad = 7; string[][] rows; bool head; double[] wide; double[] high; List<string>[][] cells;
        protected override void Begin()
        {
            rows = Get("words").Split('\n').Select(r => r.Split('|').Select(c => c.Trim()).ToArray()).ToArray(); head = Get("head") == "yes"; Moves = false;
            using var s = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1); using var c = new Cairo.Context(s); Lay(new Brush(c));
        }

        static (string Text, bool Bold) Read(string c) => c.StartsWith('*') ? (c[1..], true) : (c, false);
        void Lay(Brush b)
        {
            int n = rows.Max(r => r.Length); double room = Wide - 2; double[] most = new double[n], least = new double[n];
            for (int r = 0; r < rows.Length; r++) for (int i = 0; i < rows[r].Length; i++) { var (t, bold) = Read(rows[r][i]); bold |= head && r == 0; most[i] = Math.Max(most[i], b.Wide(t, Size, bold) + 2 * Pad + 1); foreach (string w in t.Split(' ')) least[i] = Math.Max(least[i], b.Wide(w, Size, bold) + 2 * Pad + 1); }
            // First what every column needs for its longest word, then the rest by how much each would like to have.
            double over = most.Sum() - least.Sum(), left = room - least.Sum(), part = over <= 0 ? 0 : Math.Min(1, left / over); wide = most.Select((m, i) => least[i] + (m - least[i]) * part).ToArray();
            double spare = room - wide.Sum(); if (spare > 0) for (int i = 0; i < n; i++) wide[i] += spare * most[i] / most.Sum();
            cells = rows.Select((row, r) => row.Select((c, i) => Break(b, Read(c).Text, wide[i] - 2 * Pad, Read(c).Bold || head && r == 0)).ToArray()).ToArray(); high = cells.Select(r => r.Max(c => c.Count) * Line + 7).ToArray(); High = high.Sum() + 2;
        }
        static List<string> Break(Brush b, string s, double room, bool bold) { var l = new List<string>(); string at = ""; foreach (string w in s.Split(' ')) { string t = at == "" ? w : at + " " + w; if (at != "" && b.Wide(t, Size, bold) > room) { l.Add(at); at = w; } else at = t; } l.Add(at); return l; }
        /// <summary>For checks: does every word have room?</summary>
        internal bool Fits => wide.Sum() <= Wide - 1.9;

        protected override void Still(Brush b)
        {
            double y = 1;
            for (int r = 0; r < cells.Length; r++)
            {
                bool top = head && r == 0; double x = 1; if (top) b.Box(Ink.Pale.With(.3), 1, y, Wide - 2, high[r], 4); else if ((r - (head ? 1 : 0)) % 2 == 1) b.Rect(Ink.White.With(.035), 1, y, Wide - 2, high[r]);
                for (int i = 0; i < cells[r].Length; i++) { bool bold = top || Read(rows[r][i]).Bold; for (int k = 0; k < cells[r][i].Count; k++) b.Say(cells[r][i][k], x + Pad, y + Line * (k + 1) - 1, Size, top ? Ink.Gold : Ink.Text, 0, bold); x += wide[i]; }
                y += high[r]; if (r < cells.Length - 1) b.Line(Ink.Hair, 1, 6, y, Wide - 6, y);
            }
        }
    }
}
