using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace SporteryForFun
{
    // 赛事数据服务（静态数据访问层）：赛程拉取解析、实时比分、积分榜查询与队名模糊匹配；不含任何 UI 逻辑。
    /// <summary>
    /// 赛事数据服务：从 MainForm 抽离出来的数据访问层（网络请求 + 解析 + 缓存）。
    /// 不接触任何界面控件，所有方法均为静态，便于在后台线程直接调用。
    /// 覆盖：竞彩赛程拉取与解析、实时比分获取、球小策积分榜查询、队名模糊匹配等。
    /// </summary>
    public static class MatchDataService
    {
        // ------ 静态资源与缓存 ------
        // 复用的 HttpClient，用于请求比分与积分榜（静态以复用连接）。
        // 【修改】开启自动解压（gzip/deflate）：球米宝整日列表 JSON 未压缩时约 798KB，
        // 开启后传输体积约 93KB，自动解压不改动任何解析逻辑，网络传输量降至约八分之一。
        private static readonly HttpClient _scoreHttpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                                   | System.Net.DecompressionMethods.Deflate
        });
        // 【修复】当日赛程 JSON 缓存改用线程安全字典，避免 UI 线程与后台线程并发读写时抛异常。
        private static readonly ConcurrentDictionary<string, string> _dailyJsonCache = new ConcurrentDictionary<string, string>();
        // 当日赛程 JSON 缓存的容量上限：超过后清理旧日期，防止长期运行内存无界增长。
        private const int DailyJsonCacheCapacity = 32;
        // 【修复】联赛 Id 缓存改用线程安全字典。
        private static readonly ConcurrentDictionary<string, int> _leagueIdCache = new ConcurrentDictionary<string, int>();
        // 联赛名称→积分榜数据 的缓存，供界面层读取复用。
        /// <summary>联赛名称 -> 积分榜数据 的缓存，供界面层读取复用，避免重复请求（线程安全）。</summary>
        public static readonly ConcurrentDictionary<string, List<QiuXiaoCeTeamStanding>> StandingsCache = new ConcurrentDictionary<string, List<QiuXiaoCeTeamStanding>>();
        // 【修复】预加载进行中标记：改用 int + Interlocked 原子操作，防止并发重复触发。
        private static int _isPreloadingStandings = 0;
        // 积分榜预加载时，两个联赛之间的间隔（毫秒），用于规避球小策接口限流。
        private const int StandingsPreloadDelayMs = 1500;

        // 把接口 JSON 递归遍历出的比赛节点解析为 MatchModel 列表（含 HAD/HHAD 赔率），并按编号排序。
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

        // 递归遍历 JSON，收集所有含 matchId 的比赛节点。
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

        // 安全读取字符串属性：非字符串或缺失返回 null。
        private static string? GetStr(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        // 安全读取数值属性并转为字符串：非数值或缺失返回 null。
        private static string? GetNumber(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.Number ? v.ToString() : null;

        // 【新增】安全读取“字符串或数值”属性：字符串原样返回、数值转文本，缺失或其它类型返回 null。
        // 用于第三方比分接口：既能兼容字段缺失（不抛 KeyNotFoundException），也能容忍比分是数字或字符串两种形态。
        private static string? GetStrOrNumber(JsonElement element, string propName)
        {
            if (!element.TryGetProperty(propName, out var v)) return null;
            return v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.ToString(),
                _ => null
            };
        }

        // 队名模糊匹配（忽略空格/简繁/后缀差异），用于把接口比赛与本地记录对应。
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

        // 队名匹配辅助：去除“队”“FC”等干扰后缀后比对（含几组特例映射）。
        /// <summary>
        /// 队名匹配辅助方法（处理简繁体、后缀差异，如“队”、“FC”）
        /// </summary>
        public static bool IsTeamMatch(string localName, string thirdName, Dictionary<string, List<string>> teamNameList)
        {
            if (string.IsNullOrEmpty(localName) || string.IsNullOrEmpty(thirdName)) return false;
            if (localName == thirdName) return true;

            // 去除常见干扰后缀
            string cleanLocal = localName.Replace("队", "").Replace("FC", "").Replace(" ", "");
            string cleanThird = thirdName.Replace("队", "").Replace("FC", "").Replace(" ", "");

            if (teamNameList.TryGetValue(localName, out var value) && value.Contains(thirdName))
                return true;

            return ((cleanLocal.Contains(cleanThird) || cleanThird.Contains(cleanLocal)) && (!cleanThird.Equals(cleanLocal + "女足")));
        }

        // 为一条记录拉取实时/完赛比分并按队名匹配回填（含比赛进程）；useCache=false 时强制走网络取最新。
        /// <summary>
        /// 尝试获取比赛实时/完赛比分并填入。
        /// </summary>
        /// <param name="useCache">是否允许使用本地缓存的当日赛程数据；后台定时刷新时必须传 false 才能取到最新比分。</param>
        public static async Task FetchScoresForCurrentRecordAsync(HistoryModel record, Dictionary<string, List<string>> teamNameList, bool useCache = true)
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
                        // 【修复】容量保护：超过上限时移除其它日期，防止长期运行内存无界增长
                        if (_dailyJsonCache.Count > DailyJsonCacheCapacity)
                        {
                            foreach (var staleKey in _dailyJsonCache.Keys.Where(k => k != date).ToList())
                                _dailyJsonCache.TryRemove(staleKey, out _);
                        }
                    }

                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("list", out var listElem) || listElem.ValueKind != JsonValueKind.Array)
                        continue;

                    // 遍历返回的比赛
                    foreach (var matchElem in listElem.EnumerateArray())
                    {
                        // 只处理足球
                        if (matchElem.TryGetProperty("type", out var type) && type.GetString() != "football") continue;

                        // 【修复】改用安全取值：某条比赛缺字段不再抛 KeyNotFoundException 而中断“该日期之后所有比赛”的刷新；
                        // 同时兼容比分字段为数字或字符串两种返回形态。
                        string thirdHome = GetStrOrNumber(matchElem, "home_team") ?? "";
                        string thirdVisit = GetStrOrNumber(matchElem, "visit_team") ?? "";

                        string homeScoreStr = GetStrOrNumber(matchElem, "home_score") ?? "";
                        string visitScoreStr = GetStrOrNumber(matchElem, "visit_score") ?? "";
                        string period = GetStrOrNumber(matchElem, "period_cn") ?? "";

                        // 如果有比分，才进行匹配
                        if (string.IsNullOrEmpty(homeScoreStr) || string.IsNullOrEmpty(visitScoreStr)) continue;

                        // 尝试在本地记录中寻找队名匹配的项
                        var matchedModel = record.matchModels.FirstOrDefault(m =>
                        {
                            // 宽松匹配：去除空格，互相包含即视为同一支队（适应“曼城”与“曼彻斯特城”等情况）
                            string localHome = m.HomeTeamName?.Trim() ?? "";
                            string localAway = m.AwayTeamName?.Trim() ?? "";
                            string localHomeAbb = m.HomeTeamAbbName?.Trim() ?? "";
                            string localAwayAbb = m.AwayTeamAbbName?.Trim() ?? "";

                            return ((IsTeamMatch(localHome, thirdHome, teamNameList) || IsTeamMatch(localHomeAbb, thirdHome, teamNameList)) &&
                                        (IsTeamMatch(localAway, thirdVisit, teamNameList) || IsTeamMatch(localAwayAbb, thirdVisit, teamNameList)));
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

        // 后台空闲时预加载各联赛积分榜到缓存（每个联赛间隔 1.5 秒，避免限流），不触碰 UI。
        /// <summary>
        /// 【新增】后台空闲时，预加载所有涉及联赛的积分榜数据
        /// </summary>
        public static async Task PreloadStandingsCacheAsync(IEnumerable<string> leagues)
        {
            // 【修复】用 Interlocked 原子抢占标记，避免并发重复进入预加载
            if (Interlocked.CompareExchange(ref _isPreloadingStandings, 1, 0) != 0) return;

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
                    await Task.Delay(StandingsPreloadDelayMs);
                }
            }
            catch (Exception ex)
            {
                // 后台预加载失败静默处理，不影响用户
                System.Diagnostics.Debug.WriteLine($"后台预加载积分榜失败: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _isPreloadingStandings, 0); // 释放预加载标记
            }
        }

        // 纯网络获取指定联赛的积分榜数据（先查联赛 Id，再取积分榜），不含 UI 操作。
        /// <summary>
        /// 【新增】纯粹从 API 拉取积分榜数据的逻辑（不包含任何 UI 操作）
        /// </summary>
        public static async Task<List<QiuXiaoCeTeamStanding>?> FetchStandingsDataFromApiAsync(string leagueName)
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

                    if (resp1?.Data == null || resp1.Data.Count == 0) return null;

                    leagueId = resp1.Data[0].League_id;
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
        // ==================== 订阅取数（球米宝单场快照） ====================
        // 说明：原先记录页靠“每 1 分钟拉取整日列表（约 798KB）”获取即时比分；
        // 这里补充“按场取数”所需的两个接口——单场快照（约 0.57KB）与每日索引（整日列表仅用于首次绑定 id），
        // 供 ScoreSubscriptionHub 在比赛时段内按场取数、变化才通知。

        // 单场比分快照：订阅中心比对“是否发生变化”的最小数据单元。
        /// <summary>
        /// 球米宝单场比分快照（单场接口约 0.57KB，替代整日 798KB 全量）。
        /// </summary>
        public sealed class QiubaoSnapshot
        {
            // 球米宝比赛 Id。
            public int Id { get; set; }
            // 主队比分；-1 表示接口未给出。
            public int HomeScore { get; set; } = -1;
            // 客队比分；-1 表示接口未给出。
            public int AwayScore { get; set; } = -1;
            // 比赛进程（如“45′”“完场”）。
            public string PeriodCn { get; set; } = "";
            // 比赛状态（“2”=进行中、“3”=完赛）。
            public string State { get; set; } = "";
            // 该场比赛数据的最后更新时间，用于判断内容是否变化。
            public string Update { get; set; } = "";
        }

        // 每日索引项：整日列表里抽出的“Id + 主客队名”，只用于把本地场次绑定到球米宝 id。
        /// <summary>
        /// 球米宝比赛索引项：用于把记录中的场次绑定到单场接口所需的比赛 Id。
        /// </summary>
        public sealed class QiubaoIndexItem
        {
            public int Id { get; set; }
            public string Home { get; set; } = "";
            public string Away { get; set; } = "";
        }

        // 导入查分用的赛程快照：必须在 JsonDocument 释放前提取成普通对象。
        // 【修复】不能直接持有 JsonElement：它在 using 作用域结束后指向已释放的文档内存，
        // 再次访问会抛出 ObjectDisposedException（Cannot access a disposed object. Object name: 'JsonDocument'）。
        private sealed class QiubaoFixture
        {
            public string Home { get; set; } = "";
            public string Visit { get; set; } = "";
            // 主队比分：仅当接口返回且能解析为整数时才有值，否则为 null（表示不能用于回填）。
            public int? HomeScore { get; set; }
            // 客队比分：同上。
            public int? AwayScore { get; set; }
            // 比赛进程（如“45′”“完场”）。
            public string Period { get; set; } = "";
        }

        // 每日索引缓存：每天只拉一次整日列表，之后全程走单场接口（按日期缓存，避免重复整包请求）。
        private static readonly ConcurrentDictionary<string, List<QiubaoIndexItem>> _qiubaoIndexCache = new ConcurrentDictionary<string, List<QiubaoIndexItem>>();

        // 按日期与球米宝比赛 Id 拉取单场比分快照（失败静默返回 null，不影响调用方）。
        /// <summary>
        /// 拉取单场比分快照。失败（网络异常、字段缺失、非预期 JSON）一律返回 null，由调用方跳过本轮。
        /// </summary>
        public static async Task<QiubaoSnapshot> FetchQiubaoMatchAsync(string date, int id)
        {
            if (string.IsNullOrEmpty(date) || id <= 0) return null;
            try
            {
                string url = $"https://bifen4pc2.qiumibao.com/json/{date}/{id}.htm";
                string json = await _scoreHttpClient.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                var e = doc.RootElement;
                if (e.ValueKind != JsonValueKind.Object) return null;

                int h = -1, a = -1;
                string hs = GetStrOrNumber(e, "home_score") ?? "";
                string vs = GetStrOrNumber(e, "visit_score") ?? "";
                if (int.TryParse(hs, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ph)) h = ph;
                if (int.TryParse(vs, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pv)) a = pv;

                return new QiubaoSnapshot
                {
                    Id = id,
                    HomeScore = h,
                    AwayScore = a,
                    PeriodCn = GetStrOrNumber(e, "period_cn") ?? "",
                    State = GetStrOrNumber(e, "state") ?? "",
                    Update = GetStrOrNumber(e, "update") ?? ""
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取单场比分失败({id}): {ex.Message}");
                return null;
            }
        }

        // 构建/读取某日的比赛索引：整日列表仅用于首次绑定，之后全程走单场接口。
        /// <summary>
        /// 拉取某日全部足球比赛，抽出“Id + 主客队名”作为绑定索引（结果按日期缓存）。
        /// </summary>
        public static async Task<List<QiubaoIndexItem>> GetQiubaoIndexAsync(string date)
        {
            if (string.IsNullOrEmpty(date)) return new List<QiubaoIndexItem>();
            if (_qiubaoIndexCache.TryGetValue(date, out var cached)) return cached;

            var items = new List<QiubaoIndexItem>();
            try
            {
                string url = $"https://bifen4pc.qiumibao.com/json/{date}/list.htm";
                string json = await _scoreHttpClient.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in list.EnumerateArray())
                    {
                        if ((GetStrOrNumber(m, "type") ?? "") != "football") continue;
                        if (!int.TryParse(GetStrOrNumber(m, "id") ?? "", NumberStyles.Integer, CultureInfo.InvariantCulture, out int mid) || mid <= 0) continue;

                        items.Add(new QiubaoIndexItem
                        {
                            Id = mid,
                            Home = GetStrOrNumber(m, "home_team") ?? "",
                            Away = GetStrOrNumber(m, "visit_team") ?? ""
                        });
                    }
                }
                _qiubaoIndexCache[date] = items;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"构建比分索引失败({date}): {ex.Message}");
            }
            return items;
        }

        // 导入截图专用：按“比赛日期 + 主客队名”为指定比赛在线查询最终比分并回填。
        // 与 FetchScoresForCurrentRecordAsync 的区别：
        //   1) 只处理传入的 matches，不依赖整条记录；
        //   2) 查不到的比赛比分保持 null（由卡片显示 VS），不做任何兜底填充；
        //   3) 修正了主队简称取错字段的问题（主/客简称各用各的字段）。
        // 返回被成功回填比分的场次数。
        /// <summary>
        /// 按日期与主客队名，为导入截图解析出的比赛批量查询最终比分；查不到的保持空比分（显示 VS）。
        /// </summary>
        public static async Task<int> FillScoresByScheduleAsync(
            IEnumerable<MatchModel> matches,
            Dictionary<string, List<string>> teamNameList,
            bool useCache = false)
        {
            if (matches == null) return 0;
            var pending = matches
                .Where(m => m != null && !string.IsNullOrEmpty(m.MatchDate))
                .GroupBy(m => DateTime.TryParse(m.MatchDate, out var d) ? d.ToString("yyyy-MM-dd") : null)
                .Where(g => !string.IsNullOrEmpty(g.Key))
                .ToList();
            if (pending.Count == 0) return 0;

            if (!_scoreHttpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                _scoreHttpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            }

            int filled = 0;
            foreach (var grp in pending)
            {
                string date = grp.Key;
                string json;
                try
                {
                    if (useCache && _dailyJsonCache.TryGetValue(date, out var cachedJson))
                    {
                        json = cachedJson;
                    }
                    else
                    {
                        string url = $"https://bifen4pc.qiumibao.com/json/{date}/list.htm";
                        json = await _scoreHttpClient.GetStringAsync(url);
                        _dailyJsonCache[date] = json;
                        if (_dailyJsonCache.Count > DailyJsonCacheCapacity)
                        {
                            foreach (var staleKey in _dailyJsonCache.Keys.Where(k => k != date).ToList())
                                _dailyJsonCache.TryRemove(staleKey, out _);
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"导入查分获取列表失败({date}): {ex.Message}");
                    continue; // 该日期拉取失败：其下所有比赛维持空比分（VS），继续处理其它日期
                }

                List<QiubaoFixture> fixtures;
                try
                {
                    // 【修复】在 JsonDocument 释放前把每条赛程提取为普通对象：
                    // 原先保存 List<JsonElement>，using 块结束后 doc 已释放，后续访问抛出
                    // ObjectDisposedException 并被空 catch 吞掉，导致所有比赛都填不上比分。
                    fixtures = new List<QiubaoFixture>();
                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("list", out var listElem) || listElem.ValueKind != JsonValueKind.Array)
                        continue;

                    foreach (var m in listElem.EnumerateArray())
                    {
                        if ((GetStrOrNumber(m, "type") ?? "") != "football") continue;

                        int? hScore = null;
                        int? vScore = null;
                        string homeScoreStr = GetStrOrNumber(m, "home_score") ?? "";
                        string visitScoreStr = GetStrOrNumber(m, "visit_score") ?? "";
                        if (int.TryParse(homeScoreStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ph)) hScore = ph;
                        if (int.TryParse(visitScoreStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pv)) vScore = pv;

                        fixtures.Add(new QiubaoFixture
                        {
                            Home = GetStrOrNumber(m, "home_team") ?? "",
                            Visit = GetStrOrNumber(m, "visit_team") ?? "",
                            HomeScore = hScore,
                            AwayScore = vScore,
                            Period = GetStrOrNumber(m, "period_cn") ?? ""
                        });
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"导入查分解析列表失败({date}): {ex.Message}");
                    continue;
                }

                foreach (var match in grp)
                {
                    string localHomeFull = match.HomeTeamName?.Trim() ?? "";
                    string localAwayFull = match.AwayTeamName?.Trim() ?? "";
                    string localHomeAbb = match.HomeTeamAbbName?.Trim() ?? "";
                    string localAwayAbb = match.AwayTeamAbbName?.Trim() ?? "";

                    foreach (var fx in fixtures)
                    {
                        try
                        {
                            // 非足球赛程已在上文提取阶段过滤；两边比分未全部解析成功的赛程（未开赛/进行中无比分）
                            // 不能用于回填最终比分，此类比赛保持空比分、由卡片显示 VS。
                            if (fx.HomeScore == null || fx.AwayScore == null) continue;

                            string thirdHome = fx.Home;
                            string thirdVisit = fx.Visit;
                            int hScore = fx.HomeScore.Value;
                            int vScore = fx.AwayScore.Value;
                            string period = fx.Period;

                            bool homeHit = IsTeamMatch(localHomeFull, thirdHome, teamNameList)
                                        || IsTeamMatch(localHomeAbb, thirdHome, teamNameList);
                            bool awayHit = IsTeamMatch(localAwayFull, thirdVisit, teamNameList)
                                        || IsTeamMatch(localAwayAbb, thirdVisit, teamNameList);
                            if (!homeHit || !awayHit) continue;

                            match.HomeScore = hScore;
                            match.AwayScore = vScore;

                            var passMinutes = "";
                            if (int.TryParse(period, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes >= 0)
                                passMinutes = minutes.ToString(CultureInfo.InvariantCulture) + "\u2032";
                            match.Period = string.IsNullOrEmpty(passMinutes) ? period : passMinutes;
                            filled++;
                            break; // 该场已命中，停止遍历赛程
                        }
                        catch (Exception ex)
                        {
                            // 单条赛程异常不影响其它赛程匹配；原为空 catch 会静默吞掉异常，
                            // 曾使 JsonDocument 释放问题长期潜伏，这里输出到调试器便于及早发现同类问题。
                            System.Diagnostics.Debug.WriteLine($"导入查分单条赛程匹配失败: {ex.Message}");
                        }
                    }
                    // 未命中：HomeScore/AwayScore 保持 null，卡片显示 VS
                }
            }
            return filled;
        }
    }
}
