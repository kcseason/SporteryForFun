using System.Text;
using System.Text.RegularExpressions;

namespace SporteryForFun
{
    /// <summary>
    /// OCR 记录解析器：把从图片识别出的杂乱文本，解析为标准的选号记录（HistoryModel）。
    /// 从 MainForm 抽离；奖金计算委托给 BetCalculator，不依赖界面控件。
    /// 本版重点：先把 OCR 畸形的球队行（缺括号、时间粘连、中英括号混用）统一归一化为
    /// “（主） 主队 中缀 客队 （客）”标准形态，再做解析与在线比分替换。
    /// </summary>
    public static class OcrRecordParser
    {
        // 统一的“球队行”容错正则：主/客标记的右括号可有可无，中缀支持 开赛时间 / 比分 / VS。
        // 形态示例（OCR 可能缺括号、去空格、时间粘连）：
        //   （主） 苏格兰 9/30 02:45 瑞士 （客）
        //   (主苏格兰 9/3002:45瑞士（客）
        //   （主） 苏格兰 0:3 瑞士 （客）
        //   （主） 苏格兰 VS 瑞士 （客）
        private const string TeamLinePattern =
            @"[（(]\s*主\s*[）)]?\s*(?<home>\S+?)\s*" +
            @"(?:" +
                // 开赛时间（允许 9/3002:45 粘连）；其后可再带一个比分（注入比分后保留月日的形态：9/30 02:45 0:3）
                @"(?<mon>\d{1,2})/(?<day>\d{1,2})\s*(?<hh>\d{1,2})\s*[:：]\s*(?<mm>\d{2})" +
                @"(?:\s+(?<ths>\d{1,3})\s*[:：]\s*(?<tas>\d{1,3}))?" +
                @"|(?<hs>\d+)\s*[:：]\s*(?<as>\d+)" +                                            // 仅比分（半/全角冒号）
                @"|(?<vs>VS)" +                                                                   // VS 占位
            @")\s*" +
            @"(?<away>\S+?)\s*[（(]\s*客\s*[）)]?";

        private static readonly Regex TeamLineRx = new Regex(TeamLinePattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// 解析 OCR 文本生成 HistoryModel
        /// </summary>
        public static HistoryModel ParseOcrText(string text)
        {
            var history = new HistoryModel { SavedTime = DateTime.Now, IsFinal = false };

            // 解析前先统一球队行形态（括号、空格、粘连时间、中缀），其余行原样保留。
            text = NormalizeOcrText(text);

            // ================= 1. 解析全局信息 =================
            // 倍数：如 "10倍"
            var matchMult = Regex.Match(text, @"(\d+)\s*倍");
            if (matchMult.Success) history.CurrentMultiplier = int.Parse(matchMult.Groups[1].Value);

            // 金额：如 "共80元" 或 "花费80元"
            var matchCost = Regex.Match(text, @"(?:共|花费)\s*(\d+(?:\.\d+)?)\s*元");
            if (matchCost.Success) history.CostMoney = decimal.Parse(matchCost.Groups[1].Value);

            // 过关方式：如 "4串1"
            var matchPass = Regex.Match(text, @"(\d+串\d+)");
            if (matchPass.Success) history.CurrentPassType = matchPass.Groups[1].Value;

            // 开奖/保存时间：一律以截图里识别到的开奖时间为准，而不是当前系统时间。
            // 形态1（PC 明细页标题）：完整时间戳，如 “2026-12-22 22:42 5串1 2倍”
            //   或带秒 “2026-12-22 22:42:56”，直接作为记录标题时间。
            // 形态2（手机端未开赛票）：“预计 09-30 10:00 开奖”，只有月-日 时:分，
            //   补当前系统年份，精确到该开奖时刻（不再取前一天、不再固定中午）。
            //   对 OCR 常见误差做容错：“计”误识为“叶”、冒号误识为全角“:”/空格、数字间多余空格。
            var matchStamp = Regex.Match(text,
                @"(?<y>20\d{2})[-/](?<mo>\d{1,2})[-/](?<d>\d{1,2})[ T]?(?<h>\d{1,2})[:：.](?<mi>\d{2})(?:[:：.](?<s>\d{2}))?");
            if (matchStamp.Success)
            {
                history.SavedTime = new DateTime(
                    int.Parse(matchStamp.Groups["y"].Value),
                    int.Parse(matchStamp.Groups["mo"].Value),
                    int.Parse(matchStamp.Groups["d"].Value),
                    int.Parse(matchStamp.Groups["h"].Value),
                    int.Parse(matchStamp.Groups["mi"].Value),
                    matchStamp.Groups["s"].Success ? int.Parse(matchStamp.Groups["s"].Value) : 0);
            }
            else
            {
                // “预计 09-30 10:00 开奖”：单字符 OCR 按坐标聚行时，日期与时间之间空隙较大，
                // 常被拆成相邻多行（如 “预计 09-30” / “10:00 开奖”，甚至 “预计” / “09-30” / “10:00” / “开奖”）。
                // 因此这里以“预”字所在行为起点，取其后一小段相邻行拼成无换行的窗口再匹配，
                // 同时把窗口内的空白统一折叠，保证跨行也能取到完整的月-日 时:分。
                DateTime? expectTime = TryParseExpectedDrawTime(text);
                if (expectTime.HasValue)
                {
                    history.SavedTime = expectTime.Value;
                }
            }

            // ================= 2. 逐行解析比赛信息 =================
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            MatchModel currentMatch = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();

                // 4 位纯数字的场次 ID 直接跳过，绝不把它当成联赛名
                if (Regex.IsMatch(line, @"^\d{4}$"))
                {
                    continue;
                }

                // 球队行：一条容错正则同时识别 开赛时间 / 比分 / VS 三种中缀。
                var tm = TeamLineRx.Match(line);
                if (tm.Success)
                {
                    string home = tm.Groups["home"].Value.Trim();
                    string away = tm.Groups["away"].Value.Trim();
                    string matchNum = FindNearbyMatchNum(lines, i);

                    if (tm.Groups["mon"].Success)
                    {
                        // 形态 A：中缀是开赛时间。可能仅时间（无比分，待在线查询回填，查不到显示 VS），
                        // 也可能是注入比分后的“9/30 02:45 0:3”，此时一并取出比分，月日仍在，MatchDate 不会丢。
                        int? homeScore = tm.Groups["ths"].Success ? int.Parse(tm.Groups["ths"].Value) : (int?)null;
                        int? awayScore = tm.Groups["tas"].Success ? int.Parse(tm.Groups["tas"].Value) : (int?)null;
                        currentMatch = new MatchModel
                        {
                            MatchNum = matchNum,
                            HomeTeamAbbName = home,
                            HomeScore = homeScore,
                            AwayScore = awayScore,
                            AwayTeamAbbName = away,
                            MatchDate = BuildMatchDate(history.SavedTime,
                                                       int.Parse(tm.Groups["mon"].Value),
                                                       int.Parse(tm.Groups["day"].Value)),
                            MatchTime = $"{int.Parse(tm.Groups["hh"].Value):00}:{tm.Groups["mm"].Value}",
                            GoalLine = "0"
                        };
                    }
                    else if (tm.Groups["vs"].Success)
                    {
                        // 形态 C：中缀是 VS，无比分；MatchDate 取保存时间次日，保存时仍可二次补查。
                        currentMatch = new MatchModel
                        {
                            MatchNum = matchNum,
                            HomeTeamAbbName = home,
                            HomeScore = null,
                            AwayScore = null,
                            AwayTeamAbbName = away,
                            MatchDate = BuildMatchDate(history.SavedTime, null, null),
                            GoalLine = "0"
                        };
                    }
                    else
                    {
                        // 形态 B：中缀是比分。
                        currentMatch = new MatchModel
                        {
                            MatchNum = matchNum,
                            HomeTeamAbbName = home,
                            HomeScore = int.Parse(tm.Groups["hs"].Value),
                            AwayScore = int.Parse(tm.Groups["as"].Value),
                            AwayTeamAbbName = away,
                            MatchDate = BuildMatchDate(history.SavedTime, null, null),
                            GoalLine = "0"
                        };
                    }
                    history.matchModels.Add(currentMatch);
                    continue;
                }

                // 如果已经定位到某场比赛，解析其联赛名、让球数及赔率
                if (currentMatch != null)
                {
                    // 1a. 让球数独占一行（旧布局）：如 "+1"、"-1"、"-2"，整行只有让球数。
                    var hcap = Regex.Match(line, @"^[+-]?\d+$");
                    if (hcap.Success && !line.Contains("胜") && !line.Contains("平") && !line.Contains("负"))
                    {
                        currentMatch.GoalLine = NormalizeGoalLine(hcap.Value);
                        continue;
                    }

                    // 1b. 让球数与让球赔率同行（新布局）：圆形让球徽标下移，与“让胜/让平/让负”同一行，
                    //     OCR 聚成形如 “0 让胜 3.7 让平 3.9 让负 1.66” 或 “-1 让胜 ...”。
                    //     行首到“让胜”之间的带符号整数即让球数。
                    var hcapInline = Regex.Match(line,
                        @"^\s*(?<g>[+-]?\d{1,2})(?=\s+让胜)");
                    if (hcapInline.Success)
                    {
                        currentMatch.GoalLine = NormalizeGoalLine(hcapInline.Groups["g"].Value);
                        // 去掉行首让球数与它后面的空格，保留“让胜 ...”，供下面 HHAD 正则解析。
                        line = line.Substring(hcapInline.Length).TrimStart();
                    }

                    // 2. 解析联赛名：不含胜平负/分析/保存、非纯数字、长度较短
                    if (!line.Contains("胜") && !line.Contains("平") && !line.Contains("负") &&
                        !line.Contains("分析") && !line.Contains("保存") &&
                        !Regex.IsMatch(line, @"^\d+$") &&
                        line.Length <= 8 && string.IsNullOrEmpty(currentMatch.LeagueAbbName))
                    {
                        currentMatch.LeagueAbbName = line;
                        continue;
                    }

                    // 3. 解析 HAD 赔率 (支持星号标记选中，如：胜 1.71 平 *3.68 负 3.55)
                    var matchHad = Regex.Match(line, @"胜\s*(\*?)([\d\.]+)\s+平\s*(\*?)([\d\.]+)\s+负\s*(\*?)([\d\.]+)");
                    if (matchHad.Success)
                    {
                        currentMatch.HadWin = matchHad.Groups[2].Value;
                        currentMatch.HadDraw = matchHad.Groups[4].Value;
                        currentMatch.HadLose = matchHad.Groups[6].Value;

                        if (matchHad.Groups[1].Value == "*") currentMatch.SelectedHad.Add("h");
                        if (matchHad.Groups[3].Value == "*") currentMatch.SelectedHad.Add("d");
                        if (matchHad.Groups[5].Value == "*") currentMatch.SelectedHad.Add("a");
                        continue;
                    }

                    // 4. 解析 HHAD 赔率 (支持星号标记选中，如：让胜 1.77 让平 *3.42 让负 *3.56)
                    var matchHhad = Regex.Match(line, @"让胜\s*(\*?)([\d\.]+)\s+让平\s*(\*?)([\d\.]+)\s+让负\s*(\*?)([\d\.]+)");
                    if (matchHhad.Success)
                    {
                        currentMatch.HhadWin = matchHhad.Groups[2].Value;
                        currentMatch.HhadDraw = matchHhad.Groups[4].Value;
                        currentMatch.HhadLose = matchHhad.Groups[6].Value;

                        if (matchHhad.Groups[1].Value == "*") currentMatch.SelectedHhad.Add("h");
                        if (matchHhad.Groups[3].Value == "*") currentMatch.SelectedHhad.Add("d");
                        if (matchHhad.Groups[5].Value == "*") currentMatch.SelectedHhad.Add("a");
                        continue;
                    }
                }
            }

            // ================= 3. 自动计算理论最高奖金 =================
            if (history.matchModels.Count > 0 && !string.IsNullOrEmpty(history.CurrentPassType))
            {
                try
                {
                    var summary = BetCalculator.ComputeBetSummary(history.matchModels, history.CurrentPassType, history.CurrentMultiplier);
                    history.MaxBonus = summary.maxBonus;

                    List<MatchCardControl> cards = history.matchModels.Select(b => new MatchCardControl(b)).ToList();
                    decimal prize = BetCalculator.CalculateExactPrize(cards, history.CurrentPassType, history.CurrentMultiplier);
                    history.FinalBonus = prize;
                    history.ActualBonus = prize - history.CostMoney;
                }
                catch { /* 忽略计算异常 */ }
            }

            return history;
        }

        /// <summary>
        /// 解析手机端截图头部的“预计 MM-DD HH:mm 开奖”时间，补当前系统年份。
        /// 单字符 OCR 会把这一行按坐标拆成相邻多行，故按“预”字定位起点，
        /// 取其后若干相邻行折叠为无换行窗口再匹配；月-日必须取到，时分缺失按 00:00。
        /// 无法构成合法日期时返回 null（调用方回退系统时间）。
        /// </summary>
        private static DateTime? TryParseExpectedDrawTime(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;

            // 与“预计/开奖”等锚点字完全解耦：直接在整段文本里找横杠形式的
            // “月-日 时:分”（手机端开奖时间的独有形态）。比赛开球时间用的是斜杠
            // （9/30 02:45），PC 完整时间戳已在上一分支处理，故这里不会误抓。
            //
            // 分隔符容错：日期横杠可能被识成 - – — 一 ~ 等；冒号可能被识成 ： . ；空格；
            // 日期与时间之间允许任意空白（含被拆成多行的 \r\n），也允许完全没有空白——
            // 实测百度高精度单字符识别会把 “09-30 10:00” 粘连成 “09-3010：00”，
            // 此时日(30)与时(10)之间无任何分隔，故这里必须用 * 而不是 +。
            // 日期分隔符只认横杠系、绝不认斜杠：比赛开球时间是斜杠形态(9/30 02:45)，
            // 从而天然不会被误抓成开奖时间。
            // 月、日、时、分两侧都加边界，避免从长数字或赔率（如 3.65）里截取出伪时间。
            var rx = new Regex(
                @"(?<![0-9])(?<mo>1[0-2]|0?[1-9])\s*[-\-\u2010-\u2015\uFF0D\u4e00~～]\s*(?<d>3[01]|[12][0-9]|0?[1-9])" +
                @"\s*(?<h>[01]?[0-9]|2[0-3])\s*[:：.；;]\s*(?<mi>[0-5][0-9])(?![0-9])");

            // 折叠所有空白（含换行）为单个空格，兼容日期、时间被拆到相邻行；
            // 同时剔除识别端可能加在开奖时间数字上的 * 底色标记（如 "*09-30"），
            // 去掉后与识别端是否加标记解耦，保证时间仍能取出。
            string flat = Regex.Replace(text, @"\s+", " ").Replace("*", "");

            foreach (Match m in rx.Matches(flat))
            {
                int month = int.Parse(m.Groups["mo"].Value);
                int day = int.Parse(m.Groups["d"].Value);
                int hour = int.Parse(m.Groups["h"].Value);
                int minute = int.Parse(m.Groups["mi"].Value);
                try
                {
                    // 取第一个合法的横杠日期时间（开奖时间位于票头，出现最早）。
                    return new DateTime(DateTime.Now.Year, month, day, hour, minute, 0);
                }
                catch
                {
                    // 非法日历日期（如 2/31）：继续找下一个候选
                }
            }
            return null;
        }

        /// <summary>
        /// 归一化让球数字符串：补回正号、统一为半角，如 “1”->“+1”、“-2”->“-2”、“0”->“0”。
        /// </summary>
        private static string NormalizeGoalLine(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "0";
            string s = raw.Trim().Replace("＋", "+").Replace("－", "-");
            if (s.StartsWith("+") || s.StartsWith("-")) return s;
            if (s == "0") return "0";
            return "+" + s;
        }

        /// <summary>
        /// 向上查找最近的一行 4 位数字作为场次编号（最多回溯 3 行）。
        /// </summary>
        private static string FindNearbyMatchNum(string[] lines, int currentIndex)
        {
            for (int k = currentIndex - 1; k >= 0 && k >= currentIndex - 3; k--)
            {
                var numMatch = Regex.Match(lines[k].Trim(), @"^\d{4}$");
                if (numMatch.Success) return numMatch.Value;
            }
            return "";
        }

        /// <summary>
        /// 根据截图里的“月/日”与记录开奖时间推算完整比赛日期（yyyy-MM-dd）。
        /// month/day 为 null 时（球队行月日已被比分/VS 替换且无法恢复）以开奖时间当天兜底，
        /// 因为竞彩“预计 MM-DD HH:mm 开奖”的开奖日即票面最后一场的开赛日，绝大多数场次与开奖日同一天。
        /// 注意：savedTime 是票面开奖时间（不是导入时刻），绝不能再 +1 天，否则凌晨/当日开赛的比赛会被错算成次日。
        /// 额外处理跨年：截图月份早于开奖月份时，年份取上一年；晚于开奖月份很多时取下一年。
        /// </summary>
        private static string BuildMatchDate(DateTime savedTime, int? month, int? day)
        {
            if (!month.HasValue || !day.HasValue)
                return savedTime.ToString("yyyy-MM-dd");

            int year = savedTime.Year;
            if (savedTime.Month <= 2 && month.Value >= 11) year -= 1;
            else if (savedTime.Month >= 11 && month.Value <= 2) year += 1;

            return new DateTime(year, month.Value, day.Value).ToString("yyyy-MM-dd");
        }

        /// <summary>
        /// 把一行 OCR 球队行归一化为标准形态：
        /// “（主） 主队 中缀 客队 （客）”——括号统一为中文括号并补齐、队名与中缀之间补空格、
        /// 开赛时间粘连（9/3002:45）拆开为“9/30 02:45”。非球队行返回 null。
        /// </summary>
        private static string NormalizeTeamLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            var m = TeamLineRx.Match(line.Trim());
            if (!m.Success) return null;

            string home = m.Groups["home"].Value.Trim();
            string away = m.Groups["away"].Value.Trim();

            string middle;
            if (m.Groups["mon"].Success)
            {
                middle = $"{int.Parse(m.Groups["mon"].Value)}/{int.Parse(m.Groups["day"].Value)} "
                       + $"{int.Parse(m.Groups["hh"].Value):00}:{m.Groups["mm"].Value}";
                // 时间后若还带比分（注入比分后的形态），一并保留，避免月日在再次归一化时丢失。
                if (m.Groups["ths"].Success && m.Groups["tas"].Success)
                    middle += $" {m.Groups["ths"].Value}:{m.Groups["tas"].Value}";
            }
            else if (m.Groups["vs"].Success)
            {
                middle = "VS";
            }
            else
            {
                middle = $"{m.Groups["hs"].Value}:{m.Groups["as"].Value}";
            }

            return $"（主） {home} {middle} {away} （客）";
        }

        /// <summary>
        /// 对整段文本逐行做球队行归一化；非球队行原样保留。
        /// </summary>
        public static string NormalizeOcrText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            var outLines = new List<string>(lines.Length);
            foreach (var l in lines)
            {
                string norm = NormalizeTeamLine(l);
                outLines.Add(norm ?? l);
            }
            return string.Join(Environment.NewLine, outLines);
        }

        /// <summary>
        /// 通用 OCR 文本清洗，将杂乱无章的原始识别结果转化为标准的竞彩记录格式。
        /// 清洗末尾会对球队行做归一化，保证缺括号/时间粘连的畸形行也能被后续解析与比分替换识别。
        /// </summary>
        public static string CleanRawOcrText(string rawText)
        {
            var lines = rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            bool inMatchSection = false;
            // 头部“预计开奖”可能被单字符 OCR 拆成相邻多行（预计 / 09-30 / 10:00 / 开奖），
            // 命中“预”锚点后，用该计数把后续若干个日期/时间/开奖片段也保留下来。
            int keepHeadCount = 0;

            foreach (var l in lines)
            {
                string line = l.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                // 0. 无条件保留头部的横杠日期时间（手机端开奖时间 09-30 / 09-30 10:00）。
                //    与“预计/开奖”字样是否被识别解耦，确保时间源不会在清洗阶段被丢弃。
                //    比赛开球时间是斜杠形态（9/30），不受此规则影响。
                if (!inMatchSection && Regex.IsMatch(line, @"\d{1,2}\s*[-\u2010-\u2015\uFF0D\u4e00~～]\s*\d{1,2}"))
                {
                    sb.AppendLine(line);
                    continue;
                }

                // 1. 提取头部核心信息（预计开奖、倍数、过关方式）
                //    对 OCR 误差容错：“计”误识为“叶”、“开奖”漏识、甚至“预计”单独成行时都保留。
                bool isExpectAnchor = line.Contains("预")
                    && (line.Contains("开")
                        || Regex.IsMatch(line, @"\d{1,2}\s*[-一]\s*\d{1,2}")
                        || Regex.IsMatch(line, @"^预[计叶]?\s*$"));
                if (isExpectAnchor)
                {
                    sb.AppendLine(line);
                    // 锚点行里若日期、时间、开奖已齐全，则无需再额外保留后续行。
                    bool hasDate = Regex.IsMatch(line, @"\d{1,2}\s*[-一]\s*\d{1,2}");
                    bool hasTime = Regex.IsMatch(line, @"\d{1,2}\s*[:：.]\s*\d{2}");
                    bool hasDraw = line.Contains("开");
                    if (!(hasDate && hasTime && hasDraw)) keepHeadCount = 3;
                    continue;
                }
                // 锚点之后的拆行片段：纯日期(09-30)、纯时间(10:00)、或“开奖/开桨”，原样保留。
                if (keepHeadCount > 0 && !inMatchSection)
                {
                    bool isHeadFragment =
                        Regex.IsMatch(line, @"^\d{1,2}\s*[-一]\s*\d{1,2}\s*$") ||
                        Regex.IsMatch(line, @"^\d{1,2}\s*[:：.]\s*\d{2}\s*$") ||
                        Regex.IsMatch(line, @"^\d{1,2}\s*[-一]\s*\d{1,2}.*\d{1,2}\s*[:：.]\s*\d{2}") ||
                        Regex.IsMatch(line, @"^开[奖桨]") ||
                        line.Contains("开奖");
                    if (isHeadFragment)
                    {
                        sb.AppendLine(line);
                        keepHeadCount--;
                        continue;
                    }
                    // 遇到倍数/串关等其它有效头部信息，停止向后保留，交给下面的规则处理。
                    keepHeadCount = 0;
                }
                // 明细页标题里的完整开奖时间戳（如 “2026-12-22 22:42”）：
                // 即使与倍数/串关分行，也必须保留，作为记录标题时间来源。
                if (Regex.IsMatch(line, @"20\d{2}[-/]\d{1,2}[-/]\d{1,2}"))
                {
                    sb.AppendLine(line);
                    continue;
                }
                // “理论最高奖金”行：去掉票面上「>」右箭头（半角 > 或全角 ＞，含行尾空白），
                // 并确保该行即使没被“N倍”规则命中也能保留（可能单独成行）。
                if (line.Contains("理论") || line.Contains("最高奖"))
                {
                    string trimmed = Regex.Replace(line, @"[\s>＞]+$", "");
                    sb.AppendLine(trimmed);
                    continue;
                }
                if (Regex.IsMatch(line, @"\d+倍") || line.Contains("串1"))
                {
                    sb.AppendLine(Regex.Replace(line, @"[\s>＞]+$", ""));
                    continue;
                }

                // 2. 识别比赛块的开头：以 4 位数字开头 (如 "2008 ...")
                var matchInfo = Regex.Match(line, @"^(\d{4})\s*(.*)$");
                if (matchInfo.Success)
                {
                    inMatchSection = true;
                    sb.AppendLine(); // 场次之间加一个空行
                    sb.AppendLine(matchInfo.Groups[1].Value); // 单独打印场次编号

                    string restOfLine = matchInfo.Groups[2].Value.Trim();
                    if (!string.IsNullOrEmpty(restOfLine))
                    {
                        // 场次号与球队行可能在同一行：尝试归一化球队部分
                        string norm = NormalizeTeamLine(restOfLine);
                        sb.AppendLine(norm ?? restOfLine);
                    }
                    continue;
                }

                // 3. 如果进入了比赛区域，开始处理联赛和赔率
                if (inMatchSection)
                {
                    // 遇到结尾的无关文本，直接中断解析
                    if (line.Contains("填写方案备注") || line.Contains("足球竞猜的是") || line.Contains("名丰"))
                        break;

                    // 球队行（含 OCR 缺括号/时间粘连）：归一化后整行保留
                    string normTeam = NormalizeTeamLine(line);
                    if (normTeam != null)
                    {
                        sb.AppendLine(normTeam);
                        continue;
                    }

                    // 清理多余的“分析”二字
                    if (line.Contains("分析"))
                    {
                        line = line.Replace("分析", "").Trim();
                    }

                    // 去除半透明水印混入的“保存方案”字样（赔率/联赛行不含该词，不受影响）
                    if (line.Contains("保存方案") || line.Contains("保存方") || line == "案")
                    {
                        line = line.Replace("保存方案", "").Replace("保存方", "").Replace("方案", "").Trim();
                        if (line == "案") line = "";
                    }

                    if (!string.IsNullOrEmpty(line))
                    {
                        // 含胜平负则是赔率行
                        if (line.Contains("胜") || line.Contains("平") || line.Contains("负"))
                        {
                            sb.AppendLine(line);
                        }
                        // 否则按联赛名保留（放宽到 8 字以内）
                        else if (line.Length <= 8)
                        {
                            sb.AppendLine(line);
                        }
                    }
                }
            }

            //清洗后统一再做一遍球队行归一化，兜住各种排版
            return NormalizeOcrText(sb.ToString().Trim());
        }

        /// <summary>
        /// 把按“比赛日期 + 主客队名”在线查到的最终比分，注入到归一化后的 OCR 文本中，
        /// 使纠错窗口弹出时球队行中间就已经是比分（如：（主） 苏格兰 0:3 瑞士 （客））；
        /// 查不到比分的场次统一改写为 VS 占位。识别开赛时间行、已有比分行与 VS 行。
        /// </summary>
        public static string InjectScoresIntoOcrText(string cleanedText, IEnumerable<MatchModel> queried)
        {
            if (string.IsNullOrEmpty(cleanedText)) return cleanedText;

            var list = (queried ?? Enumerable.Empty<MatchModel>()).ToList();

            // 主队名 -> 比赛（用于按队名精确取比分）
            var scoreByName = new Dictionary<string, MatchModel>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in list)
            {
                string key = (m.HomeTeamAbbName ?? "").Trim();
                if (!string.IsNullOrEmpty(key) && !scoreByName.ContainsKey(key))
                    scoreByName[key] = m;
            }

            // 按出现顺序兜底：OCR 队名可能有出入，确保每条时间行都消费一场、被改成比分或 VS。
            var pending = new Queue<MatchModel>(list);

            var outLines = new List<string>();
            foreach (var rawLine in cleanedText.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n'))
            {
                string line = rawLine;
                var m = TeamLineRx.Match(line.Trim());
                if (m.Success)
                {
                    string home = m.Groups["home"].Value.Trim();
                    string away = m.Groups["away"].Value.Trim();

                    MatchModel hit = null;
                    if (scoreByName.TryGetValue(home, out var byName)
                        && string.Equals((byName.AwayTeamAbbName ?? "").Trim(), away, StringComparison.OrdinalIgnoreCase))
                    {
                        hit = byName;
                    }
                    else if (pending.Count > 0)
                    {
                        // 顺序兜底：优先选主队名一致的，否则直接消费队首
                        var candidate = pending.FirstOrDefault(x =>
                            string.Equals((x.HomeTeamAbbName ?? "").Trim(), home, StringComparison.OrdinalIgnoreCase));
                        if (candidate != null)
                        {
                            hit = candidate;
                            // 从队列移除该元素
                            var tmp = new Queue<MatchModel>();
                            while (pending.Count > 0)
                            {
                                var x = pending.Dequeue();
                                if (!ReferenceEquals(x, candidate)) tmp.Enqueue(x);
                            }
                            pending = tmp;
                        }
                        else
                        {
                            hit = pending.Dequeue();
                        }
                    }

                    // 保留原中缀里的开赛时间（月/日 时:分），只在其后补比分或 VS。
                    // 若直接用比分替换掉时间，再次解析时月日丢失，会把比赛日期错算成开奖日次日。
                    string keepTime = m.Groups["mon"].Success
                        ? $"{int.Parse(m.Groups["mon"].Value)}/{int.Parse(m.Groups["day"].Value)} "
                          + $"{int.Parse(m.Groups["hh"].Value):00}:{m.Groups["mm"].Value}"
                        : null;

                    string scoreOrVs = (hit != null && hit.HomeScore.HasValue && hit.AwayScore.HasValue)
                        ? $"{hit.HomeScore.Value}:{hit.AwayScore.Value}"
                        : "VS";

                    string middle = keepTime != null ? $"{keepTime} {scoreOrVs}" : scoreOrVs;

                    // 统一输出中文括号、标准空格
                    line = $"（主） {home} {middle} {away} （客）";
                }
                outLines.Add(line);
            }
            return string.Join(Environment.NewLine, outLines);
        }
    }
}