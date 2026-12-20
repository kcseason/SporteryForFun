namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading.Tasks;

    /// <summary>
    /// 球小策「扩展数据」访问层：球队近期战绩（form）、两队历史交锋（h2h）、单场官方阵容（lineups）。
    /// 接口基址：https://www.qiuxiaoce.com/wp-json/abv2-creator/v1
    /// 鉴权：请求头 X-API-Key，密钥形如 qxz_xxxx（注册即赠体验点数：https://www.qiuxiaoce.com/data-account/ ）。
    /// 计费：form 5 点 / h2h 5 点 / lineups 5 点 / 球队赛程 3 点；球队搜索与积分榜免密钥。
    /// 设计原则：
    ///   · 全静态、带 30 分钟进程缓存——同一场反复点击不重复请求、不重复扣点；
    ///   · 任何网络 / 鉴权 / 解析失败一律返回 null 或空集合，由界面层给友好提示，绝不抛崩进程；
    ///   · JSON 大小写不敏感解析，并对服务端字段增删做容错。
    /// </summary>
    public static class QiuXiaoCeExService
    {
        // ======= 把这里替换成你在球小策「数据账号」页复制的 qxz_ 开头密钥 =======
        public const string ApiKey = "qxz_aps3BzXJ44uptuvzIS2KGQ5K";

        private const string BaseUrl = "https://www.qiuxiaoce.com/wp-json/abv2-creator/v1";

        /// <summary>缓存有效期（分钟）。</summary>
        private const int CacheMinutes = 30;

        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        private static readonly JsonSerializerOptions _json = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            // 容错：season 之类字段可能为数字或字符串、布尔字段可能为字符串，统一转成目标类型。
            Converters = { new FlexibleStringConverter(), new FlexibleBoolConverter() }
        };

        // —— 进程内缓存：键自带数据类型与参数 ——
        private sealed class CachedValue<T>
        {
            public T Value;
            public DateTime Time;
            public bool IsFresh(int minutes) { return (DateTime.Now - Time).TotalMinutes < minutes; }
        }

        /// <summary>
        /// 战绩缓存项：键只按球队，额外记录「本条缓存是请求多少场得到的」。
        /// 这样先看过「近10场」再切「近5场」时，可直接从缓存截取前 5 场，不再重复调接口、不重复扣点。
        /// </summary>
        private sealed class FormCacheItem
        {
            public QiuXiaoCeFormData Data;
            public int Last;
            public DateTime Time;
            public bool IsFresh(int minutes) { return (DateTime.Now - Time).TotalMinutes < minutes; }
        }

        private static readonly Dictionary<string, CachedValue<int?>> _teamIdCache = new Dictionary<string, CachedValue<int?>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, FormCacheItem> _formCache = new Dictionary<string, FormCacheItem>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CachedValue<QiuXiaoCeH2HData>> _h2hCache = new Dictionary<string, CachedValue<QiuXiaoCeH2HData>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CachedValue<QiuXiaoCeLineupData>> _lineupCache = new Dictionary<string, CachedValue<QiuXiaoCeLineupData>>(StringComparer.Ordinal);

        /// <summary>是否已配置有效密钥：必须是以 qxz_ 开头且非占位文本。</summary>
        public static bool HasApiKey
        {
            get
            {
                var k = ApiKey;
                return !string.IsNullOrWhiteSpace(k)
                    && k.StartsWith("qxz_", StringComparison.OrdinalIgnoreCase)
                    && !k.Contains("粘贴");
            }
        }

        /// <summary>清空全部缓存（需要强制刷新时调用）。</summary>
        public static void ClearCache()
        {
            _formCache.Clear();
            _h2hCache.Clear();
            _lineupCache.Clear();
        }

        // ======================= 一、球队解析 =======================

        /// <summary>
        /// 把竞彩里的球队名（简称 / 全称 / 别名）解析成球小策 team_id。
        /// 依次尝试传入的各名称；命中即返回，失败返回 null（由界面显示“暂无数据”）。
        /// </summary>
        public static async Task<int?> ResolveTeamIdAsync(string[] names)
        {
            if (names == null) return null;

            foreach (var raw in names)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string key = raw.Trim();

                if (_teamIdCache.TryGetValue(key, out var cached))
                {
                    // 已有结果：命中直接返回；已确认无匹配则跳过该名称，避免重复请求
                    if (cached.Value.HasValue) return cached.Value;
                    continue;
                }

                int? hit = null;
                try
                {
                    string url = BaseUrl + "/teams?q=" + Uri.EscapeDataString(key) + "&limit=20";
                    var resp = await GetAsync<QiuXiaoCeTeamSearchResponse>(url);
                    hit = PickTeamId(resp, key);
                }
                catch
                {
                    // 忽略，返回 null
                }

                _teamIdCache[key] = new CachedValue<int?> { Value = hit, Time = DateTime.Now };
                if (hit.HasValue) return hit;
            }
            return null;
        }

        /// <summary>在候选列表里挑出最匹配的一项。优先完全匹配，其次包含匹配，最后退到 match_type=exact 或首条。</summary>
        private static int? PickTeamId(QiuXiaoCeTeamSearchResponse resp, string query)
        {
            if (resp?.data == null || resp.data.Count == 0) return null;

            string target = NormalizeKey(query);

            // 1) 完全匹配（忽略大小写与空白）
            foreach (var t in resp.data)
            {
                foreach (var cand in EnumerateTeamNames(t))
                {
                    if (NormalizeKey(cand) == target && NormalizeKey(cand).Length > 0) return t.team_id;
                }
            }

            // 2) 包含匹配（如“纽卡斯尔喷气机”-“纽喷气机”、“阿德莱德联”-“阿德莱德”）
            foreach (var t in resp.data)
            {
                foreach (var cand in EnumerateTeamNames(t))
                {
                    string c = NormalizeKey(cand);
                    if (c.Length == 0) continue;
                    if (c.Contains(target) || target.Contains(c)) return t.team_id;
                }
            }

            // 3) 退到官方标记为 exact 的第一条
            foreach (var t in resp.data)
            {
                if (string.Equals(t.match_type, "exact", StringComparison.OrdinalIgnoreCase)) return t.team_id;
            }

            return resp.data[0].team_id;
        }

        /// <summary>枚举一支候选球队的所有可匹配名称（中文名 / 首选名 / 英文名 / 别名）。</summary>
        private static IEnumerable<string> EnumerateTeamNames(QiuXiaoCeTeamBrief t)
        {
            if (t == null) yield break;
            // 展示名与首选名冲突时以首选名为准
            string zh = t.name_zh_conflict && !string.IsNullOrWhiteSpace(t.name_zh_primary) ? t.name_zh_primary : t.name_zh;
            if (!string.IsNullOrWhiteSpace(zh)) yield return zh;
            if (!string.IsNullOrWhiteSpace(t.name_zh_primary) && t.name_zh_primary != zh) yield return t.name_zh_primary;
            if (!string.IsNullOrWhiteSpace(t.name_en)) yield return t.name_en;
            if (t.aliases != null)
            {
                foreach (var a in t.aliases)
                {
                    if (!string.IsNullOrWhiteSpace(a)) yield return a;
                }
            }
        }

        /// <summary>去掉所有空白字符并转小写，用于名称比较。</summary>
        private static string NormalizeKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var ch in s)
            {
                if (!char.IsWhiteSpace(ch)) sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        // ======================= 二、近期战绩 =======================

        /// <summary>取球队近 10 场战绩。</summary>
        public static Task<QiuXiaoCeFormData> GetTeamFormAsync(int teamId)
        {
            return GetTeamFormAsync(teamId, 10);
        }

        /// <summary>
        /// 取球队近 N 场战绩（官方 last 取值 1-20，默认 10）。
        /// GET /teams/{id}/form?last=N → data.summary{W,D,L} + data.matches[]
        /// 视角约定：matches 每行以「被查询球队」为主体，is_home=该队是否主场；
        ///           本方法统一换算成「本场主队 / 客队」的客观读法写入视图模型。
        /// </summary>
        public static async Task<QiuXiaoCeFormData> GetTeamFormAsync(int teamId, int last)
        {
            if (teamId <= 0) return null;
            if (last < 1) last = 1;
            if (last > 20) last = 20;

            string key = "form:" + teamId;

            // 缓存里已取到的场数不少于本次所需时，直接从缓存截取前若干场复用，不再调接口、不重复扣点。
            // 典型场景：先看过「近10场」，再切「近5场」→ 直接取前 5 场。
            if (_formCache.TryGetValue(key, out var ce) && ce.IsFresh(CacheMinutes) && ce.Last >= last)
            {
                return TruncateForm(ce.Data, last);
            }

            QiuXiaoCeFormData result = null;
            try
            {
                string url = BaseUrl + "/teams/" + teamId + "/form?last=" + last;
                var raw = await GetAsync<QiuXiaoCeFormResponse>(url);
                if (raw != null && raw.success && raw.data != null)
                {
                    result = MapForm(raw.data);
                }
            }
            catch
            {
                // 忽略
            }

            // 只保留「取到更多场数」的那份缓存：先 5 后 10 会覆盖为 10（有利于后续切 5 复用），
            // 先 10 后 5 时若旧缓存仍新鲜则不被 5 顶掉；旧缓存已过期则按本次结果刷新。
            if (!(_formCache.TryGetValue(key, out var prev) && prev.IsFresh(CacheMinutes) && prev.Last > last))
            {
                _formCache[key] = new FormCacheItem { Data = result, Last = last, Time = DateTime.Now };
            }
            return result;
        }

        /// <summary>
        /// 把已有战绩数据截取到前 N 场，并按保留的场次重算胜 / 平 / 负汇总。
        /// 用于「近10场」缓存直接复用为「近5场」时，保证汇总数字与列表显示的场数一致。
        /// </summary>
        private static QiuXiaoCeFormData TruncateForm(QiuXiaoCeFormData src, int last)
        {
            if (src == null) return null;
            var ms = src.matches ?? new List<QiuXiaoCeFormMatch>();
            if (ms.Count <= last) return src;

            var d = new QiuXiaoCeFormData { matches = ms.Take(last).ToList() };
            d.summary = SummarizeForm(d.matches);
            return d;
        }

        /// <summary>按逐场 result（W / D / L）重算胜负平汇总。</summary>
        private static QiuXiaoCeFormSummary SummarizeForm(List<QiuXiaoCeFormMatch> matches)
        {
            var s = new QiuXiaoCeFormSummary();
            if (matches == null) return s;
            foreach (var m in matches)
            {
                switch ((m?.result ?? "").Trim().ToUpperInvariant())
                {
                    case "W": s.wins++; break;
                    case "D": s.draws++; break;
                    case "L": s.losses++; break;
                }
            }
            s.played = s.wins + s.draws + s.losses;
            return s;
        }

        private static QiuXiaoCeFormData MapForm(QiuXiaoCeFormRaw raw)
        {
            var data = new QiuXiaoCeFormData();
            var s = raw.summary;
            if (s != null)
            {
                data.summary = new QiuXiaoCeFormSummary
                {
                    wins = s.W,
                    draws = s.D,
                    losses = s.L,
                    played = s.W + s.D + s.L,
                    goals_for = 0,
                    goals_against = 0
                };
            }

            var list = raw.matches ?? new List<QiuXiaoCeFormMatchRaw>();
            foreach (var m in list)
            {
                if (m == null) continue;
                data.matches.Add(MapFormMatch(m));
            }
            return data;
        }

        private static QiuXiaoCeFormMatch MapFormMatch(QiuXiaoCeFormMatchRaw m)
        {
            int gf = m.goals_for;
            int ga = m.goals_against;

            // 客观比分：该队为主队时 主比分=本队进球；否则对调
            string homeScore = (m.is_home ? gf : ga).ToString();
            string awayScore = (m.is_home ? ga : gf).ToString();

            // 客观队名：官方已给出本场主 / 客队，缺任一侧时用「对手」兜底
            string home = m.home_team;
            string away = m.away_team;
            if (string.IsNullOrEmpty(home) || string.IsNullOrEmpty(away))
            {
                if (!string.IsNullOrEmpty(m.opponent))
                {
                    home = m.is_home ? home : m.opponent;
                    away = m.is_home ? m.opponent : away;
                }
            }

            return new QiuXiaoCeFormMatch
            {
                date = m.date,
                league = m.league_name,
                home_team = home,
                away_team = away,
                home_score = homeScore,
                away_score = awayScore,
                is_home = m.is_home,
                result = m.result,
                opponent = m.opponent
            };
        }

        // ======================= 三、历史交锋 =======================

        /// <summary>
        /// 两队历史交锋（近 10 次）。
        /// GET /h2h?home_id=&away_id=&limit=10 → data.summary{...} + data.matches[] 逐场。
        /// </summary>
        public static async Task<QiuXiaoCeH2HData> GetH2HAsync(int homeId, int awayId)
        {
            if (homeId <= 0 || awayId <= 0) return null;

            string key = "h2h:" + homeId + ":" + awayId;
            if (_h2hCache.TryGetValue(key, out var ce) && ce.IsFresh(CacheMinutes)) return ce.Value;

            QiuXiaoCeH2HData result = null;
            try
            {
                string url = BaseUrl + "/h2h?home_id=" + homeId + "&away_id=" + awayId + "&limit=10";
                var raw = await GetAsync<QiuXiaoCeH2HResponse>(url);
                if (raw != null && raw.success && raw.data != null)
                {
                    var d = new QiuXiaoCeH2HData();
                    var s = raw.data.summary;
                    if (s != null)
                    {
                        d.summary = new QiuXiaoCeH2HSummary
                        {
                            games = s.games != 0 ? s.games : s.total,
                            total = s.total != 0 ? s.total : s.games,
                            home_wins = s.home_wins,
                            draws = s.draws,
                            away_wins = s.away_wins
                        };
                    }
                    var list = raw.data.matches ?? new List<JsonElement>();
                    foreach (var e in list)
                    {
                        var mm = MapH2HMatch(e);
                        if (mm != null) d.matches.Add(mm);
                    }
                    result = d;
                }
            }
            catch
            {
                // 忽略
            }

            _h2hCache[key] = new CachedValue<QiuXiaoCeH2HData> { Value = result, Time = DateTime.Now };
            return result;
        }

        /// <summary>
        /// 把交锋逐场记录映射为视图行。
        /// 说明：官方文档仅标注 matches[] 为“逐场”，未固定字段名，故此处按多种常见键名宽松读取，
        ///       任一键名变更都不会导致解析失败。
        /// </summary>
        private static QiuXiaoCeFormMatch MapH2HMatch(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;

            string date = EStr(e, "date", "match_date", "fixture_date", "kickoff_date", "kickoff");
            string league = EStr(e, "league_name", "league", "competition", "league_zh");
            string home = EStr(e, "home_team", "home_name", "home", "home_team_name");
            string away = EStr(e, "away_team", "away_name", "away", "away_team_name");
            string hs = EStr(e, "home_goals", "home_score", "score_home", "goals_home", "home_goals_count");
            string as_ = EStr(e, "away_goals", "away_score", "score_away", "goals_away", "away_goals_count");

            if (string.IsNullOrEmpty(hs) && string.IsNullOrEmpty(as_))
            {
                string sc = EStr(e, "score", "result_score", "final_score");
                if (!string.IsNullOrEmpty(sc) && sc.IndexOf('-') > 0)
                {
                    var parts = sc.Split('-');
                    if (parts.Length >= 2)
                    {
                        hs = parts[0].Trim();
                        as_ = parts[1].Trim();
                    }
                }
            }

            // 完全没有可识别字段的行直接跳过，避免生成空白行
            if (string.IsNullOrEmpty(date) && string.IsNullOrEmpty(home) && string.IsNullOrEmpty(away)) return null;

            return new QiuXiaoCeFormMatch
            {
                date = date,
                league = league,
                home_team = home,
                away_team = away,
                home_score = hs,
                away_score = as_
            };
        }

        // ======================= 四、上一场首发阵容 =======================

        /// <summary>
        /// 取某队「最近一场已完赛比赛」的官方首发阵容。
        /// 步骤：GET /teams/{id}/fixtures?status=finished&amp;limit=1 找到最近完赛场次 →
        ///       GET /fixtures/{fixture_id}/lineups 取该场阵容（data[] 按队）。
        /// </summary>
        public static async Task<QiuXiaoCeLineupData> GetLastLineupAsync(int teamId)
        {
            if (teamId <= 0) return null;

            string key = "lineup:" + teamId;
            if (_lineupCache.TryGetValue(key, out var ce) && ce.IsFresh(CacheMinutes)) return ce.Value;

            QiuXiaoCeLineupData result = null;
            try
            {
                // 1) 最近一场已完赛比赛
                string furl = BaseUrl + "/teams/" + teamId + "/fixtures?status=finished&limit=1";
                var fx = await GetAsync<QiuXiaoCeTeamFixturesResponse>(furl);
                long fixtureId = 0;
                // 实测该接口的逐场记录**直接位于 data 数组**（不是 data.matches），
                // 之前按 data.matches 读取恒为 null，导致永远取不到 fixture_id、阵容页始终无数据。
                if (fx != null && fx.success && fx.data != null && fx.data.Count > 0)
                {
                    var first = fx.data[0];
                    if (first != null) fixtureId = first.fixture_id;
                }

                // 2) 该场阵容
                if (fixtureId > 0)
                {
                    string lurl = BaseUrl + "/fixtures/" + fixtureId + "/lineups";
                    var lu = await GetAsync<QiuXiaoCeLineupResponse>(lurl);
                    if (lu != null && lu.success)
                    {
                        result = MapLineup(lu, teamId);
                    }
                }
            }
            catch
            {
                // 忽略
            }

            _lineupCache[key] = new CachedValue<QiuXiaoCeLineupData> { Value = result, Time = DateTime.Now };
            return result;
        }

        private static QiuXiaoCeLineupData MapLineup(QiuXiaoCeLineupResponse lu, int focusTeamId)
        {
            var data = new QiuXiaoCeLineupData();

            // 外层比赛信息块：字段名在不同子端点略有差异，按候选键宽松读取
            string fHome = EStr(lu.fixture, "home_team_name", "home_team", "home_name", "home");
            string fAway = EStr(lu.fixture, "away_team_name", "away_team", "away_name", "away");
            string fDate = EStr(lu.fixture, "date", "match_date");
            int fHomeId = EInt(lu.fixture, "home_team_id", "home_id");
            int fAwayId = EInt(lu.fixture, "away_team_id", "away_id");

            data.match_info = new QiuXiaoCeLineupInfo
            {
                home_team_name = fHome,
                away_team_name = fAway,
                date = fDate
            };

            var teams = lu.data ?? new List<QiuXiaoCeTeamLineupRaw>();
            QiuXiaoCeTeamLineupRaw homeRaw = null;
            QiuXiaoCeTeamLineupRaw awayRaw = null;

            if (fHomeId > 0 || fAwayId > 0)
            {
                if (fHomeId > 0) homeRaw = teams.FirstOrDefault(t => t != null && t.team_id == fHomeId);
                if (fAwayId > 0) awayRaw = teams.FirstOrDefault(t => t != null && t.team_id == fAwayId);
            }

            if (homeRaw == null && awayRaw == null)
            {
                // 无法按 ID 区分时按返回顺序：第 1 项为主队，第 2 项为客队
                if (teams.Count > 0) homeRaw = teams[0];
                if (teams.Count > 1) awayRaw = teams[1];
            }
            else
            {
                if (homeRaw == null && teams.Count > 0) homeRaw = teams[0];
                if (awayRaw == null && teams.Count > 1) awayRaw = teams[1];
            }

            // 第 2 个参数为队名兜底：lineups 的 data[] 里不一定带队名，缺省时用外层比赛信息的队名
            data.home = MapTeamLineup(homeRaw, fHome);
            data.away = MapTeamLineup(awayRaw, fAway);

            // 补全对阵名称
            if (string.IsNullOrEmpty(data.match_info.home_team_name)) data.match_info.home_team_name = data.home?.team_name;
            if (string.IsNullOrEmpty(data.match_info.away_team_name)) data.match_info.away_team_name = data.away?.team_name;
            string h = data.match_info.home_team_name ?? "?";
            string a = data.match_info.away_team_name ?? "?";
            if (string.IsNullOrEmpty(data.match_info.match_name))
            {
                data.match_info.match_name = h + " VS " + a;
            }
            return data;
        }

        private static QiuXiaoCeTeamLineup MapTeamLineup(QiuXiaoCeTeamLineupRaw raw, string fallbackName)
        {
            if (raw == null) return null;

            var t = new QiuXiaoCeTeamLineup
            {
                // 阵容 data[] 里不一定带队名，缺省时用外层比赛信息里的队名兜底
                team_name = string.IsNullOrEmpty(raw.team_name) ? fallbackName : raw.team_name,
                formation = raw.formation,
                coach = raw.coach_name
            };

            var starters = raw.starters ?? new List<QiuXiaoCeLineupPlayerRaw>();
            foreach (var p in starters)
            {
                if (p == null) continue;
                string num = EToStr(p.number);
                t.starters.Add(new QiuXiaoCeLineupPlayer
                {
                    name = p.player_name,
                    number = num,
                    shirt_number = num,
                    position = p.position
                });
            }

            var bench = raw.bench ?? new List<QiuXiaoCeLineupPlayerRaw>();
            foreach (var p in bench)
            {
                if (p == null) continue;
                string num = EToStr(p.number);
                t.bench.Add(new QiuXiaoCeLineupPlayer
                {
                    name = p.player_name,
                    number = num,
                    shirt_number = num,
                    position = p.position
                });
            }
            return t;
        }

        // ======================= 五、通用请求与 JsonElement 读取 =======================

        /// <summary>带鉴权头的统一 GET + 反序列化；任何失败返回 null。</summary>
        private static async Task<T> GetAsync<T>(string url) where T : class
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "SporteryForFun/1.0");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                if (HasApiKey) req.Headers.TryAddWithoutValidation("X-API-Key", ApiKey);

                using var resp = await _http.SendAsync(req);
                string body = await resp.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(body)) return null;
                return JsonSerializer.Deserialize<T>(body, _json);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>按候选键名（忽略大小写）从 JSON 对象里取字符串值。</summary>
        private static string EStr(JsonElement obj, params string[] keys)
        {
            if (obj.ValueKind != JsonValueKind.Object) return null;
            foreach (var k in keys)
            {
                if (TryGetProp(obj, k, out var v))
                {
                    if (v.ValueKind == JsonValueKind.String) return v.GetString();
                    if (v.ValueKind == JsonValueKind.Number) return v.ToString();
                }
            }
            return null;
        }

        /// <summary>按候选键名（忽略大小写）从 JSON 对象里取整数值，取不到返回 0。</summary>
        private static int EInt(JsonElement obj, params string[] keys)
        {
            if (obj.ValueKind != JsonValueKind.Object) return 0;
            foreach (var k in keys)
            {
                if (TryGetProp(obj, k, out var v))
                {
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i)) return i;
                    if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int j)) return j;
                }
            }
            return 0;
        }

        /// <summary>忽略大小写查找属性。</summary>
        private static bool TryGetProp(JsonElement obj, string key, out JsonElement value)
        {
            value = default;
            if (obj.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
            return false;
        }

        /// <summary>JsonElement → 字符串（数字 / 字符串都能转）。</summary>
        private static string EToStr(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.String: return e.GetString();
                case JsonValueKind.Number: return e.ToString();
                case JsonValueKind.Undefined:
                case JsonValueKind.Null: return null;
                default: return e.ToString();
            }
        }
    }
}
