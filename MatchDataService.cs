using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace SporteryForFun
{
    /// <summary>
    /// 赛事数据服务：从 MainForm 抽离出来的数据访问层（网络请求 + 解析 + 缓存）。
    /// 不接触任何界面控件，所有方法均为静态，便于在后台线程直接调用。
    /// 覆盖：竞彩赛程拉取与解析、实时比分获取、球小策积分榜查询、队名模糊匹配等。
    /// </summary>
    public static class MatchDataService
    {
        // ------ 静态资源与缓存 ------
        private static readonly HttpClient _scoreHttpClient = new HttpClient();
        private static readonly Dictionary<string, string> _dailyJsonCache = new Dictionary<string, string>();
        private static readonly Dictionary<string, int> _leagueIdCache = new Dictionary<string, int>();
        /// <summary>联赛名称 -> 积分榜数据 的缓存，供界面层读取复用，避免重复请求。</summary>
        public static readonly Dictionary<string, List<QiuXiaoCeTeamStanding>> StandingsCache = new Dictionary<string, List<QiuXiaoCeTeamStanding>>();
        private static bool _isPreloadingStandings = false;

        public static List<MatchModel> ParseMatches(JsonElement element)
        {
            var results = new List<JsonElement>();
            Walk(element, results);
            var matches = new List<MatchModel>();
            foreach (var m in results)
            {
                var model = new MatchModel
                {
                    MatchId = GetStr(m, "matchNumStr") ?? "",
                    MatchNum = GetNumber(m, "matchNum") ?? "",
                    LeagueAbbName = GetStr(m, "leagueAbbName") ?? "未知联赛",
                    LeagueAllName = GetStr(m, "leagueAllName") ?? "未知联赛",
                    BackColor = GetStr(m, "backColor") ?? "FF3333",
                    HomeTeamName = GetStr(m, "homeTeamAllName") ?? "主队",
                    AwayTeamName = GetStr(m, "awayTeamAllName") ?? "客队",
                    HomeTeamAbbName = GetStr(m, "homeTeamAbbName") ?? "主队",
                    AwayTeamAbbName = GetStr(m, "awayTeamAbbName") ?? "客队",
                    HomeRank = GetStr(m, "homeRank") ?? "",
                    AwayRank = GetStr(m, "awayRank") ?? "",
                    MatchDate = GetStr(m, "matchDate") ?? "",
                    MatchTime = GetStr(m, "matchTime") ?? ""
                };
                if (m.TryGetProperty("had", out var had))
                {
                    model.HadWin = GetStr(had, "h") ?? "-"; model.HadDraw = GetStr(had, "d") ?? "-"; model.HadLose = GetStr(had, "a") ?? "-";
                }
                if (m.TryGetProperty("hhad", out var hhad))
                {
                    model.GoalLine = GetStr(hhad, "goalLine") ?? "0"; model.HhadWin = GetStr(hhad, "h") ?? "-"; model.HhadDraw = GetStr(hhad, "d") ?? "-"; model.HhadLose = GetStr(hhad, "a") ?? "-";
                }
                if (m.TryGetProperty("poolList", out var poolList) && poolList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pool in poolList.EnumerateArray())
                    {
                        string poolCode = GetStr(pool, "poolCode");
                        bool isSingle = (pool.TryGetProperty("bettingSingle", out var bs) && ((bs.ValueKind == JsonValueKind.Number && bs.GetInt32() == 1) || (bs.ValueKind == JsonValueKind.True))) ||
                                        (pool.TryGetProperty("single", out var s) && ((s.ValueKind == JsonValueKind.Number && s.GetInt32() == 1) || (s.ValueKind == JsonValueKind.True)));
                        if (poolCode == "HAD") model.HadIsSingle = isSingle;
                        else if (poolCode == "HHAD") model.HhadIsSingle = isSingle;
                    }
                }
                if (m.TryGetProperty("crs", out var crs)) // 假设比分数据在 crs 节点下
                {
                    // 具体字段名请用抓包工具（F12）查看实际返回的 JSON 结构
                    // 这里假设字段为 homeScore / awayScore，也可能是最终的 crs 赔率键名
                    if (crs.TryGetProperty("homeScore", out var hs) && hs.ValueKind == JsonValueKind.Number)
                        model.HomeScore = hs.GetInt32();
                    if (crs.TryGetProperty("awayScore", out var aws) && aws.ValueKind == JsonValueKind.Number)
                        model.AwayScore = aws.GetInt32();
                }
                matches.Add(model);
            }
            return matches.OrderBy(x => x.MatchNum).ToList();
        }

        private static void Walk(JsonElement element, List<JsonElement> results)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var hasMatchNum = element.TryGetProperty("matchNum", out _);
                var hasTeam = element.TryGetProperty("homeTeamAllName", out _) || element.TryGetProperty("awayTeamAllName", out _);
                if (hasMatchNum && hasTeam) { results.Add(element.Clone()); return; }
                foreach (var prop in element.EnumerateObject()) Walk(prop.Value, results);
            }
            else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) Walk(item, results);
        }

        private static string GetStr(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        private static string GetNumber(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.Number ? v.ToString() : null;

        /// <summary>
        /// 【新增】改进的队名模糊匹配
        /// </summary>
        public static bool IsTeamNameMatch(string apiTeamName, string userTeamName)
        {
            if (string.IsNullOrWhiteSpace(apiTeamName) || string.IsNullOrWhiteSpace(userTeamName)) return false;

            apiTeamName = apiTeamName.Trim().Replace(" ", "").Replace("俱乐部", "").Replace("队", "");
            userTeamName = userTeamName.Trim().Replace(" ", "");

            if (apiTeamName.Equals(userTeamName, StringComparison.OrdinalIgnoreCase)) return true;
            if (apiTeamName.Contains(userTeamName) || userTeamName.Contains(apiTeamName)) return true;

            string shorter = userTeamName.Length <= apiTeamName.Length ? userTeamName : apiTeamName;
            string longer = userTeamName.Length > apiTeamName.Length ? userTeamName : apiTeamName;

            if (shorter.Length >= 2 && shorter.Length <= 4)
            {
                bool allCharsMatch = true;
                foreach (char c in shorter)
                {
                    if (!longer.Contains(c)) { allCharsMatch = false; break; }
                }
                if (allCharsMatch) return true;
            }
            return false;
        }

        /// <summary>
        /// 队名匹配辅助方法（处理简繁体、后缀差异，如“队”、“FC”）
        /// </summary>
        public static bool IsTeamMatch(string localName, string thirdName)
        {
            if (string.IsNullOrEmpty(localName) || string.IsNullOrEmpty(thirdName)) return false;
            if (localName == thirdName) return true;

            // 去除常见干扰后缀
            string cleanLocal = localName.Replace("队", "").Replace("FC", "").Replace(" ", "").Replace("日尔曼", "日耳曼");
            string cleanThird = thirdName.Replace("队", "").Replace("FC", "").Replace(" ", "").Replace("日尔曼", "日耳曼");

            if (cleanLocal.Equals("莱比锡红牛") || cleanThird.Equals("RB莱比锡") && cleanThird.Equals("莱比锡红牛") || cleanThird.Equals("RB莱比锡"))
                return true;
            if (cleanLocal.Equals("曼彻斯特联") || cleanThird.Equals("曼联") && cleanThird.Equals("曼彻斯特联") || cleanThird.Equals("曼联"))
                return true;

            return cleanLocal.Contains(cleanThird) || cleanThird.Contains(cleanLocal);
        }

        /// <summary>
        /// 尝试获取比赛实时/完赛比分并填入。
        /// </summary>
        /// <param name="useCache">是否允许使用本地缓存的当日赛程数据；后台定时刷新时必须传 false 才能取到最新比分。</param>
        public static async Task FetchScoresForCurrentRecordAsync(HistoryModel record, bool useCache = true)
        {
            if (record?.matchModels == null || record.matchModels.Count == 0) return;

            // 增加 User-Agent，防止被接口拦截
            if (!_scoreHttpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                _scoreHttpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            }

            try
            {
                // 提取所有需要的比赛日期 (yyyy-MM-dd)
                var dates = record.matchModels
                    .Where(m => !string.IsNullOrEmpty(m.MatchDate) && DateTime.TryParse(m.MatchDate, out _))
                    .Select(m => DateTime.Parse(m.MatchDate).ToString("yyyy-MM-dd"))
                    .Distinct()
                    .ToList();

                foreach (var date in dates)
                {
                    string json;
                    // 先查缓存
                    if (useCache && _dailyJsonCache.TryGetValue(date, out var cachedJson))
                    {
                        json = cachedJson;
                    }
                    else
                    {
                        string url = $"https://bifen4pc.qiumibao.com/json/{date}/list.htm";
                        json = await _scoreHttpClient.GetStringAsync(url);
                        _dailyJsonCache[date] = json; // 写入缓存（自动刷新时不会命中，保证每次都取最新）
                    }

                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("list", out var listElem) || listElem.ValueKind != JsonValueKind.Array)
                        continue;

                    // 遍历返回的比赛
                    foreach (var matchElem in listElem.EnumerateArray())
                    {
                        // 只处理足球
                        if (matchElem.TryGetProperty("type", out var type) && type.GetString() != "football") continue;

                        string thirdHome = matchElem.GetProperty("home_team").GetString() ?? "";
                        string thirdVisit = matchElem.GetProperty("visit_team").GetString() ?? "";

                        string homeScoreStr = matchElem.GetProperty("home_score").GetString() ?? "";
                        string visitScoreStr = matchElem.GetProperty("visit_score").GetString() ?? "";
                        string period = matchElem.GetProperty("period_cn").GetString() ?? "";

                        // 如果有比分，才进行匹配
                        if (string.IsNullOrEmpty(homeScoreStr) || string.IsNullOrEmpty(visitScoreStr)) continue;

                        // 尝试在本地记录中寻找队名匹配的项
                        var matchedModel = record.matchModels.FirstOrDefault(m =>
                        {
                            // 宽松匹配：去除空格，互相包含即视为同一支队（适应“曼城”与“曼彻斯特城”等情况）
                            string localHome = m.HomeTeamName?.Trim() ?? "";
                            string localAway = m.AwayTeamName?.Trim() ?? "";

                            return IsTeamMatch(localHome, thirdHome) && IsTeamMatch(localAway, thirdVisit);
                        });

                        if (matchedModel != null)
                        {
                            //  覆盖本地比分
                            if (int.TryParse(homeScoreStr, out int hScore) && int.TryParse(visitScoreStr, out int vScore))
                            {
                                matchedModel.HomeScore = hScore;
                                matchedModel.AwayScore = vScore;

                                var passMinutes = "";
                                // 3) 只有纯数字才接受
                                if (int.TryParse(period, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
                                    && minutes >= 0)
                                {
                                    passMinutes = minutes.ToString(CultureInfo.InvariantCulture) + "\u2032";
                                }
                                matchedModel.Period = string.IsNullOrEmpty(passMinutes) ? period : passMinutes;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取比分失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 【新增】后台空闲时，预加载所有涉及联赛的积分榜数据
        /// </summary>
        public static async Task PreloadStandingsCacheAsync(IEnumerable<string> leagues)
        {
            if (_isPreloadingStandings) return;
            _isPreloadingStandings = true;

            try
            {
                // 联赛名称由调用方（MainForm）传入，服务只负责拉取与缓存
                leagues = leagues.Where(l => !string.IsNullOrEmpty(l)).Distinct().ToList();

                foreach (var league in leagues)
                {
                    // 如果缓存里已经有这个联赛的数据，说明已经加载过（或刚刚点过），直接跳过
                    if (StandingsCache.ContainsKey(league)) continue;

                    // 纯网络拉取，不碰 UI
                    var standingsData = await FetchStandingsDataFromApiAsync(league);
                    if (standingsData != null && standingsData.Count > 0)
                    {
                        StandingsCache[league] = standingsData;
                    }

                    // 【关键】每次请求后停顿 1.5 秒，防止频繁请求被球小策 API 限流，也避免瞬间占用大量网络带宽
                    await Task.Delay(1500);
                }
            }
            catch (Exception ex)
            {
                // 后台预加载失败静默处理，不影响用户
                System.Diagnostics.Debug.WriteLine($"后台预加载积分榜失败: {ex.Message}");
            }
            finally
            {
                _isPreloadingStandings = false;
            }
        }

        /// <summary>
        /// 【新增】纯粹从 API 拉取积分榜数据的逻辑（不包含任何 UI 操作）
        /// </summary>
        public static async Task<List<QiuXiaoCeTeamStanding>> FetchStandingsDataFromApiAsync(string leagueName)
        {
            try
            {
                // 1. 查联赛ID
                int leagueId;
                if (_leagueIdCache.TryGetValue(leagueName, out int cachedId))
                {
                    leagueId = cachedId;
                }
                else
                {
                    string url1 = $"https://www.qiuxiaoce.com/wp-json/abv2-creator/v1/leagues?q={Uri.EscapeDataString(leagueName)}";
                    string json1 = await _scoreHttpClient.GetStringAsync(url1);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var resp1 = JsonSerializer.Deserialize<QiuXiaoCeLeagueResponse>(json1, options);

                    if (resp1?.data == null || resp1.data.Count == 0) return null;

                    leagueId = resp1.data[0].league_id;
                    _leagueIdCache[leagueName] = leagueId;
                }

                // 2. 获取积分榜
                string url2 = $"https://www.qiuxiaoce.com/wp-json/abv2-creator/v1/standings?league_id={leagueId}";
                string json2 = await _scoreHttpClient.GetStringAsync(url2);
                var options2 = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var resp2 = JsonSerializer.Deserialize<QiuXiaoCeStandingsResponse>(json2, options2);

                return resp2?.data;
            }
            catch
            {
                return null; // 网络失败静默返回 null
            }
        }
    }
}

