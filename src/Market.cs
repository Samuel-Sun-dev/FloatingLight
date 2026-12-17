using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TickerGlass
{
    internal sealed class Quote
    {
        public string Symbol, Name;
        public DateTime Stamp;
        public decimal Price, Previous, Change, Percent;
        public bool HasChange;
        public string Code { get { return Symbol.Substring(2); } }
        public string Exchange { get { return Symbol.Substring(0, 2).ToUpperInvariant(); } }

        public string Status(DateTime now, bool failed)
        {
            string time = Stamp.ToString(Stamp.Date == now.Date ? "HH:mm" : "MM/dd", Market.Fmt);
            if (failed) return "断连 " + time;
            if (Stamp.Date != now.Date) return Stamp.ToString("MM/dd HH:mm", Market.Fmt);
            if (Price <= 0) return "暂无成交";
            int hm = Market.Hm(now);
            if (hm >= 1500 && Market.Hm(Stamp) >= 1500) return "收盘 " + time;
            if (hm >= 1130 && hm < 1300 && Market.Hm(Stamp) >= 1129) return "午休 " + time;
            if (hm >= 925 && hm < 930) return "盘前 " + time;
            if ((now - Stamp).TotalSeconds > 60) return "未更新 " + time;
            return Stamp.ToString("HH:mm:ss", Market.Fmt);
        }
    }

    internal sealed class MatchItem
    {
        public string Symbol, Name;
    }

    internal sealed class Trend
    {
        public DateTime Day;
        public SortedDictionary<int, decimal> Values = new SortedDictionary<int, decimal>();

        // Positions on the trading-day axis, omitting the midday recess.
        public static int Minute(DateTime t)
        {
            int min = t.Hour * 60 + t.Minute;
            if (min >= 570 && min <= 690) return min - 570;
            if (min >= 780 && min <= 900) return min - 780 + 121;
            return -1;
        }
    }

    internal static class Market
    {
        public const string Index = "sh000001";
        public static readonly CultureInfo Fmt = CultureInfo.InvariantCulture;
        public static DateTime Now { get { return DateTime.UtcNow.AddHours(8); } }
        public static int Hm(DateTime t) { return t.Hour * 100 + t.Minute; }

        public static bool Active(DateTime t)
        {
            if (t.DayOfWeek == DayOfWeek.Sunday || t.DayOfWeek == DayOfWeek.Saturday) return false;
            int hm = Hm(t);
            return (hm >= 915 && hm <= 1131) || (hm >= 1259 && hm <= 1501);
        }

        public static string Normalize(string input)
        {
            string s = (input ?? "").Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            Match m = Regex.Match(s, @"^(sh|sz|bj)?([0-9]{6})(?:\.(sh|sz|bj))?$");
            if (!m.Success) return null;
            string code = m.Groups[2].Value;
            string exchange = null;
            if (Regex.IsMatch(code, @"^6(0|8)")) exchange = "sh";
            else if (Regex.IsMatch(code, @"^(00|30)")) exchange = "sz";
            else if (Regex.IsMatch(code, @"^(92|8|4)")) exchange = "bj";
            if (exchange == null) return null;
            foreach (int i in new int[] { 1, 3 })
                if (m.Groups[i].Success && m.Groups[i].Value != exchange) return null;
            return exchange + code;
        }

        private static bool Number(string s, out decimal value)
        {
            return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Fmt, out value);
        }

        public static Dictionary<string, Quote> ParseQuotes(string raw)
        {
            var result = new Dictionary<string, Quote>();
            foreach (Match m in Regex.Matches(raw, "v_((?:sh|sz|bj)[0-9]{6})=\"([^\"]+)\""))
            {
                string symbol = m.Groups[1].Value;
                string[] f = m.Groups[2].Value.Split('~');
                DateTime stamp;
                decimal price, previous, diff, percent;
                if (f.Length < 33 || f[2] != symbol.Substring(2) || String.IsNullOrWhiteSpace(f[1])
                    || !Number(f[3], out price) || price < 0 || !Number(f[4], out previous)
                    || !DateTime.TryParseExact(f[30], "yyyyMMddHHmmss", Fmt, DateTimeStyles.None, out stamp))
                    continue;
                if (symbol != Index)
                {
                    if (Normalize(symbol) != symbol) continue;
                    if (f.Length > 61 && f[61].Length != 0 && !f[61].StartsWith("GP", StringComparison.Ordinal)) continue;
                }
                var q = new Quote { Symbol = symbol, Name = f[1].Trim(), Stamp = stamp, Price = price, Previous = previous };
                if (price > 0 && Number(f[31], out diff) && Number(f[32], out percent))
                {
                    q.HasChange = true;
                    q.Change = diff;
                    q.Percent = percent;
                }
                result[symbol] = q;
            }
            return result;
        }

        public static List<MatchItem> ParseHints(string raw)
        {
            var rows = new List<MatchItem>();
            foreach (string record in raw.Replace("v_hint=\"", "").TrimEnd(';', '"', '\r', '\n').Split('^'))
            {
                var f = record.Split('~');
                if (f.Length < 5 || !f[4].StartsWith("GP", StringComparison.Ordinal)) continue;
                string key = Normalize(f[0] + f[1]);
                if (key == null || rows.Exists(x => x.Symbol == key)) continue;
                string name = Regex.Replace(f[2], @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
                rows.Add(new MatchItem { Symbol = key, Name = name });
                if (rows.Count == 5) break;
            }
            return rows;
        }

        public static Trend ParseTrend(string json, string symbol)
        {
            var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            var map = (Dictionary<string, object>)root["data"];
            var stock = (Dictionary<string, object>)map[symbol];
            var data = (Dictionary<string, object>)stock["data"];
            var trend = new Trend();
            if (!DateTime.TryParseExact((string)data["date"], "yyyyMMdd", Fmt, DateTimeStyles.None, out trend.Day))
                throw new InvalidDataException();
            foreach (string row in (object[])data["data"])
            {
                DateTime t;
                decimal price;
                string[] f = row.Split(' ');
                if (f.Length < 2 || !Number(f[1], out price) || price <= 0 ||
                    !DateTime.TryParseExact(f[0], "HHmm", Fmt, DateTimeStyles.None, out t)) continue;
                int min = Trend.Minute(t);
                if (min >= 0) trend.Values[min] = price;
            }
            return trend;
        }

        private static string Fetch(string url, Encoding encoding)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 5400;
            req.ReadWriteTimeout = 5400;
            req.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
            req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            req.UserAgent = "TickerGlass/1.0 (Windows)";
            using (var response = req.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), encoding))
                return reader.ReadToEnd();
        }

        public static Task<Dictionary<string, Quote>> Quotes(string symbol)
        {
            if (symbol == null || Normalize(symbol) != symbol) throw new ArgumentException();
            return Task.Run(() => ParseQuotes(Fetch("https://qt.gtimg.cn/q=" + symbol + "," + Index, Encoding.GetEncoding(936))));
        }

        public static Task<List<MatchItem>> Search(string term)
        {
            return Task.Run(() => ParseHints(Fetch("https://smartbox.gtimg.cn/s3/?v=2&q=" +
                Uri.EscapeDataString(term) + "&t=all", Encoding.GetEncoding(936))));
        }

        public static Task<Trend> Minutes(string symbol)
        {
            if (symbol == null || (symbol != Index && Normalize(symbol) != symbol)) throw new ArgumentException();
            return Task.Run(() => ParseTrend(Fetch("https://web.ifzq.gtimg.cn/appstock/app/minute/query?code=" +
                symbol, Encoding.UTF8), symbol));
        }
    }
}
