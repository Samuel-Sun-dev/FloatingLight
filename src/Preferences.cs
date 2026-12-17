using System;
using System.IO;

namespace TickerGlass
{
    internal sealed class Preferences
    {
        public string Stock;
        public bool Pinned = true;
        public const int DefaultSize = 70;
        public const int DefaultTransparency = 55;
        public int Size = DefaultSize, Transparency = DefaultTransparency;
        public double? Left, Top;
        readonly string file;

        public Preferences(string file)
        {
            this.file = file;
            if (file == null || !File.Exists(file)) return;
            try
            {
                string[] lines = File.ReadAllLines(file);
                if (lines.Length < 4) return;
                Stock = Market.Normalize(lines[0]);
                Pinned = lines[1] != "0";
                int x, y;
                if (int.TryParse(lines[2], out x) && int.TryParse(lines[3], out y))
                {
                    Left = x;
                    Top = y;
                }
                int n;
                if (lines.Length > 4 && int.TryParse(lines[4], out n) && n >= 55 && n <= 100) Size = n;
                if (lines.Length > 5 && int.TryParse(lines[5], out n) && n >= 15 && n <= 90) Transparency = n;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public bool Save(double left, double top)
        {
            if (file == null) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file + ".tmp", new string[] { Stock, Pinned ? "1" : "0",
                    Math.Round(left).ToString(Market.Fmt), Math.Round(top).ToString(Market.Fmt),
                    Size.ToString(Market.Fmt), Transparency.ToString(Market.Fmt) });
                if (File.Exists(file)) File.Replace(file + ".tmp", file, null);
                else File.Move(file + ".tmp", file);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
