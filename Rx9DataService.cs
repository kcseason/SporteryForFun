using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace SporteryForFun
{
    // 任选9场（胜负彩）数据服务：请求官方 getFootBallMatchV1.qry(param=90,0) 接口，
    // 解析在售/预售期次与每期 14 场比赛。不接触任何 UI，可在后台线程直接调用。
    /// <summary>
    /// 任选9场数据访问层：拉取胜负彩期次与 14 场对阵、解析固定奖金与赛果。
    /// 任选9场与 14 场胜负彩共用同一期次与对阵，接口 param=90,0 即胜负游戏。
    /// </summary>
    public static class Rx9DataService
    {
        // 胜负彩（14场/任选9场）官方接口地址。
        private const string ApiUrl = "https://webapi.sporttery.cn/gateway/lottery/getFootBallMatchV1.qry";

        // 复用 HttpClient，避免频繁创建耗尽连接。
        private static readonly HttpClient _http = new HttpClient();

        // 拉取最近若干个期次（含在售与预售）。
        // termLimits：返回期次个数；lotteryDrawNum：指定期号（留空返回当前销售期）。
        /// <summary>
        /// 获取胜负彩期次列表（默认取最近 5 期，含当前在售与预售期）。
        /// </summary>
        /// <param name="termLimits">期望返回的期次数量。</param>
        /// <param name="lotteryDrawNum">指定期号；null 或空串表示当前销售期。</param>
        public static async Task<List<Rx9Term>> FetchTermsAsync(int termLimits = 5, string lotteryDrawNum = null)
        {
            _http.DefaultRequestHeaders.Clear();
            _http.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.sporttery.cn/");

            string url = $"{ApiUrl}?param=90,0&sellStatus=2&termLimits={termLimits}"
                       + $"&lotteryDrawNum={Uri.EscapeDataString(lotteryDrawNum ?? string.Empty)}";

            using var resp = await _http.GetAsync(url);
            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            bool success = root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True;
            if (!success)
            {
                string msg = root.TryGetProperty("errorMessage", out var em) ? em.GetString() : "接口返回失败";
                throw new InvalidOperationException(msg);
            }

            var result = new List<Rx9Term>();
            if (!root.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
                return result;

            // 当前/指定期的对阵在 value.sfcMatch 中。
            if (value.TryGetProperty("sfcMatch", out var sfc) && sfc.ValueKind == JsonValueKind.Object
                && sfc.TryGetProperty("lotteryDrawNum", out var dn) && dn.ValueKind == JsonValueKind.String)
            {
                var term = ParseTerm(sfc);
                if (term != null)
                {
                    // 胜负彩接口只给日期，开球时刻用竞彩接口按比赛 Id 补齐；取不到不影响选号。
                    await FillMatchTimesAsync(term);
                    result.Add(term);
                }
            }

            // value.sfclist 给出可选期号；当请求当前期时 sfcMatch 只有一期，
            // 若界面要切换其它期，可再用指定期号单独请求。
            return result;
        }

        // 仅拉取可选期号列表（value.sfclist），用于期号下拉；失败返回空列表。
        /// <summary>获取当前可选择的胜负彩期号列表（sfclist）。</summary>
        public static async Task<List<string>> FetchTermNumListAsync()
        {
            var result = new List<string>();
            try
            {
                _http.DefaultRequestHeaders.Clear();
                _http.DefaultRequestHeaders.TryAddWithoutValidation(
                    "User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
                _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.sporttery.cn/");

                string url = $"{ApiUrl}?param=90,0&sellStatus=2&termLimits=10&lotteryDrawNum=";
                using var resp = await _http.GetAsync(url);
                resp.EnsureSuccessStatusCode();
                string json = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("value", out var value)
                    && value.TryGetProperty("sfclist", out var list)
                    && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            string t = item.GetString();
                            if (!string.IsNullOrEmpty(t) && !result.Contains(t)) result.Add(t);
                        }
                    }
                }
            }
            catch
            {
                // 静默失败：至少当前销售期仍可由 FetchTermsAsync 正常使用
            }
            return result;
        }

        // 拉取指定期号的 14 场对阵。
        /// <summary>按指定期号获取单期数据（含 14 场对阵）。</summary>
        public static async Task<Rx9Term> FetchTermByNumAsync(string termNum)
        {
            var list = await FetchTermsAsync(1, termNum);
            return list.FirstOrDefault();
        }

        // 解析单个期次对象（sfcMatch 节点）。
        private static Rx9Term ParseTerm(JsonElement sfc)
        {
            var term = new Rx9Term
            {
                TermNum = sfc.TryGetProperty("lotteryDrawNum", out var dn) ? dn.GetString() : "",
                SaleBeginTime = sfc.TryGetProperty("lotterySaleBegintime", out var bt) ? bt.GetString() : "",
                SaleEndTime = sfc.TryGetProperty("lotterySaleEndtime", out var et) ? et.GetString() : ""
            };

            if (sfc.TryGetProperty("matchList", out var ml) && ml.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in ml.EnumerateArray())
                {
                    term.Matches.Add(ParseMatch(m, term.TermNum));
                }
            }
            // 接口按场次 1~14 返回，这里再做一次保险排序。
            term.Matches = term.Matches.OrderBy(x => x.MatchNum).ToList();
            return term;
        }

        // 解析单场比赛节点。
        private static Rx9MatchModel ParseMatch(JsonElement m, string termNum)
        {
            var model = new Rx9MatchModel
            {
                TermNum = termNum,
                MatchNum = m.TryGetProperty("matchNum", out var mn) && mn.ValueKind == JsonValueKind.Number ? mn.GetInt32() : 0,
                LeagueAbbName = GetString(m, "matchName"),
                HomeTeamName = GetString(m, "masterTeamAllName"),
                AwayTeamName = GetString(m, "guestTeamAllName"),
                HomeTeamAbbName = GetString(m, "masterTeamName"),
                AwayTeamAbbName = GetString(m, "guestTeamName"),
                MatchDate = GetString(m, "startTime"),
                InfohubMatchId = m.TryGetProperty("infohubMatchId", out var ih) && ih.ValueKind == JsonValueKind.Number ? ih.GetInt32() : 0,
                HadWin = NormalizeOdds(GetString(m, "h")),
                HadDraw = NormalizeOdds(GetString(m, "d")),
                HadLose = NormalizeOdds(GetString(m, "a")),
                ActualResult = NormalizeResult(GetString(m, "result"))
            };
            return model;
        }

        // 安全读取字符串属性；缺失或非字符串返回空串。
        private static string GetString(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String)
                return p.GetString() ?? "";
            return "";
        }

        // 未开售场次固定奖金为空串/横线，统一显示为 "-"。
        private static string NormalizeOdds(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s == "-") return "-";
            return s.Trim();
        }

        // 接口开奖赛果："3"=胜、"1"=平、"0"=负，统一映射为内部编码 h/d/a。
        private static string NormalizeResult(string s)
        {
            return (s ?? "").Trim() switch
            {
                "3" => "h",
                "1" => "d",
                "0" => "a",
                _ => ""
            };
        }

        // ===== 开球时刻补齐（数据源：竞彩“胜平负”接口） =====
        // 胜负彩接口的 startTime 只有日期、没有时刻；竞彩接口 getMatchCalculatorV1 的 matchId
        // 与胜负彩的 infohubMatchId 一一对应，其 matchTime 即开球时刻（形如 "22:00:00"）。
        // 先按 Id 取，取不到再按“日期+队名”兜底。全程失败静默，不打扰选号。
        private const string JcApiUrl = "https://webapi.sporttery.cn/gateway/jc/football/getMatchCalculatorV1.qry";

        // 竞彩比赛 Id -> 开球时刻（"HH:mm"）。
        private static readonly Dictionary<int, string> _jcTimeById = new Dictionary<int, string>();
        // “日期|主队|客队”（归一化） -> 开球时刻（"HH:mm"），用于 Id 缺失时兜底。
        private static readonly Dictionary<string, string> _jcTimeByName = new Dictionary<string, string>();
        private static DateTime _jcTimeCacheTime = DateTime.MinValue;
        // 缓存有效期：10 分钟内重复调用不再请求（开球时刻本身不会频繁变动）。
        private static readonly TimeSpan JcTimeCacheTtl = TimeSpan.FromMinutes(10);

        /// <summary>为某一期的 14 场比赛补齐开球时刻（写入 Rx9MatchModel.MatchTime）。</summary>
        public static async Task FillMatchTimesAsync(Rx9Term term)
        {
            if (term?.Matches == null || term.Matches.Count == 0) return;
            try
            {
                await EnsureJcTimeCacheAsync();
                foreach (var m in term.Matches)
                {
                    string t = null;
                    if (m.InfohubMatchId > 0) _jcTimeById.TryGetValue(m.InfohubMatchId, out t);
                    if (string.IsNullOrEmpty(t))
                    {
                        _jcTimeByName.TryGetValue(BuildNameKey(m.MatchDate, m.HomeTeamName, m.AwayTeamName), out t);
                        if (string.IsNullOrEmpty(t))
                            _jcTimeByName.TryGetValue(BuildNameKey(m.MatchDate, m.HomeTeamAbbName, m.AwayTeamAbbName), out t);
                    }
                    m.MatchTime = NormalizeClock(t);
                }
            }
            catch
            {
                // 取不到时刻时留空，卡片会自动隐藏该行。
            }
        }

        // 保证竞彩时刻缓存可用（按 TTL 决定是否重新请求）。
        private static async Task EnsureJcTimeCacheAsync()
        {
            if (_jcTimeById.Count > 0 && DateTime.Now - _jcTimeCacheTime < JcTimeCacheTtl) return;

            _http.DefaultRequestHeaders.Clear();
            _http.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.sporttery.cn/");

            string url = $"{JcApiUrl}?poolCode=hhad,had&channel=c";
            using var resp = await _http.GetAsync(url);
            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object) return;
            if (!value.TryGetProperty("matchInfoList", out var groups) || groups.ValueKind != JsonValueKind.Array) return;

            _jcTimeById.Clear();
            _jcTimeByName.Clear();
            foreach (var g in groups.EnumerateArray())
            {
                if (!g.TryGetProperty("subMatchList", out var subs) || subs.ValueKind != JsonValueKind.Array) continue;
                foreach (var m in subs.EnumerateArray())
                {
                    string time = NormalizeClock(GetString(m, "matchTime"));
                    if (string.IsNullOrEmpty(time)) continue;

                    if (m.TryGetProperty("matchId", out var mid) && mid.ValueKind == JsonValueKind.Number)
                        _jcTimeById[mid.GetInt32()] = time;

                    _jcTimeByName[BuildNameKey(GetString(m, "matchDate"),
                        GetString(m, "homeTeamAllName"), GetString(m, "awayTeamAllName"))] = time;
                }
            }
            _jcTimeCacheTime = DateTime.Now;
        }

        // “日期+主队+客队”归一化键：去掉空白并统一小写，避免“曼  联 / 曼联”这类空格差异匹配失败。
        private static string BuildNameKey(string date, string home, string away)
        {
            return $"{NormalizeKey(date)}|{NormalizeKey(home)}|{NormalizeKey(away)}";
        }

        private static string NormalizeKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return new string(s.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());
        }

        // "22:00:00" -> "22:00"；空值或非法值 -> ""。
        private static string NormalizeClock(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            return DateTime.TryParse(s, out var dt) ? dt.ToString("HH:mm") : "";
        }
    }
}
