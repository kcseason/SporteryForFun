namespace SporteryForFun
{
    /// <summary>
    /// 竞彩投注与奖金计算器：{ 从 MainForm 抽离出来的纯算法 }。
    /// 只做数据运算，不依赖任何界面控件，便于单独测试与复用。
    /// 覆盖：单关/串关的注数与花费、理论最高奖金、实际中奖奖金（含容错串关）、
    /// 竞彩官方奖金舍入规则、让球盘解析、组合生成等。
    /// </summary>
    public static class BetCalculator
    {
        /// <summary>
        /// 计算当前选号的注数、花费金额和理论最高奖金
        /// </summary>
        public static (int betCount, decimal amount, decimal maxBonus) ComputeBetSummary(List<MatchModel> selectedMatches, string passType, int multiplier)
        {
            var _passType = passType;
            var _multiplier = multiplier;

            int N = selectedMatches.Count;
            if (N == 0) return (0, 0m, 0m);

            // 收集每场比赛选择的赔率
            var oddsList = new List<List<decimal>>();
            foreach (var match in selectedMatches)
            {
                var odds = new List<decimal>();
                if (match.SelectedHad != null)
                    foreach (var h in match.SelectedHad) if (decimal.TryParse(match.GetHadOdds(h), out decimal o)) odds.Add(o);
                if (match.SelectedHhad != null)
                    foreach (var h in match.SelectedHhad) if (decimal.TryParse(match.GetHhadOdds(h), out decimal o)) odds.Add(o);
                if (odds.Count > 0) oddsList.Add(odds);
            }

            if (oddsList.Count == 0) return (0, 0m, 0m);

            int betCount = 0;
            decimal maxBonus = 0m;

            if (_passType == "单关")
            {
                // 单关：每场比赛算一注
                foreach (var odds in oddsList) { betCount += odds.Count; maxBonus += odds.Max() * 2 * _multiplier; }
            }
            else
            {
                // 串关：利用排列组合生成所有注单
                if (int.TryParse(_passType.Replace("串1", ""), out int M) && M >= 2)
                {
                    betCount = GenerateAllBets(oddsList, M).Count;
                    maxBonus = CalculateTheoreticalMaxPrize(oddsList, M, _multiplier);
                }
            }

            return (betCount, betCount * 2 * _multiplier, maxBonus);
        }

        public static bool IsPassTypeValid(string passType, int matchCount, bool hasSingle)
        {
            if (passType == "单关") return matchCount == 1 && hasSingle;
            if (passType.EndsWith("串1"))
            {
                if (int.TryParse(passType.Replace("串1", ""), out int x)) return x >= 2 && x <= matchCount;
            }
            return false;
        }

        /// <summary>
        /// 精确计算当前录入比分后的中奖金额。支持单关、容错串关（如7串1错1场也算）。
        /// </summary>
        public static decimal CalculateExactPrize(List<MatchCardControl> cards, string passType, int multiplier)
        {
            // ========== 单关算法 ==========
            if (passType == "单关")
            {
                decimal total = 0;
                foreach (var card in cards)
                {
                    var m = card.MatchData;
                    if (m.HomeScore == null || m.AwayScore == null) continue; // 单关跳过没输比分的场次

                    int home = m.HomeScore.Value;
                    int away = m.AwayScore.Value;
                    int goal = ParseGoalLine(m.GoalLine);

                    // 判定胜平负赛果
                    string hadResult = home > away ? "h" : (home == away ? "d" : "a");
                    string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

                    var hitOdds = new List<decimal>();
                    // 如果用户选了并且中了，加入赔率列表
                    if (m.SelectedHad != null && m.SelectedHad.Contains(hadResult))
                        if (decimal.TryParse(m.GetHadOdds(hadResult), out decimal o)) hitOdds.Add(o);
                    if (m.SelectedHhad != null && m.SelectedHhad.Contains(hhadResult))
                        if (decimal.TryParse(m.GetHhadOdds(hhadResult), out decimal o)) hitOdds.Add(o);

                    // 如果该场有命中的选项，计算单注奖金并累加
                    if (hitOdds.Count > 0) total += hitOdds.Max() * 2 * multiplier;
                }
                return total;
            }
            // ========== 串关算法 ==========
            else
            {
                var oddsList = new List<List<decimal>>();
                foreach (var card in cards)
                {
                    var m = card.MatchData;

                    // 核心加固：串关只要有任何一场没比分，直接返回0，不提前算奖金
                    if (m.HomeScore == null || m.AwayScore == null) return 0;

                    int home = m.HomeScore.Value;
                    int away = m.AwayScore.Value;
                    int goal = ParseGoalLine(m.GoalLine);

                    string hadResult = home > away ? "h" : (home == away ? "d" : "a");
                    string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

                    var hitOdds = new List<decimal>();
                    if (m.SelectedHad != null && m.SelectedHad.Contains(hadResult))
                        if (decimal.TryParse(m.GetHadOdds(hadResult), out decimal o)) hitOdds.Add(o);
                    if (m.SelectedHhad != null && m.SelectedHhad.Contains(hhadResult))
                        if (decimal.TryParse(m.GetHhadOdds(hhadResult), out decimal o)) hitOdds.Add(o);

                    oddsList.Add(hitOdds);
                }

                if (int.TryParse(passType.Replace("串1", "").Trim(), out int M) && M >= 2)
                {
                    // 生成 N 场比赛的索引组合 (例如 7场选6场，C(7,6)有7种组合)
                    var matchIndices = Enumerable.Range(0, cards.Count).ToList();
                    var indexCombinations = GetCombinations(matchIndices, M);
                    decimal total = 0;

                    foreach (var indices in indexCombinations)
                    {
                        bool allHit = true;
                        var currentMatchOdds = new List<List<decimal>>();

                        // 遍历该组合中的每一场比赛
                        foreach (var idx in indices)
                        {
                            if (oddsList[idx].Count == 0) // 如果该场没中（或未选、未中）
                            {
                                allHit = false;
                                break;
                            }
                            currentMatchOdds.Add(oddsList[idx]);
                        }

                        if (!allHit) continue; // 只要有一场错，该注作废

                        // 如果该组合全部命中，计算其所有复式投注（笛卡尔积）的奖金和
                        var betsForThisGroup = GetCartesianProduct(currentMatchOdds);
                        foreach (var bet in betsForThisGroup)
                        {
                            total += CalculateSingleBetPrize(bet) * multiplier;
                        }
                    }
                    return total;
                }
            }
            return 0;
        }

        /// <summary>
        /// 安全解析让球数，处理可能出现的 "+1"、"-2.0" 格式
        /// </summary>
        public static int ParseGoalLine(string goalLine)
        {
            if (string.IsNullOrWhiteSpace(goalLine) || goalLine == "-" || goalLine == "0") return 0;
            string gStr = goalLine.Replace("+", "").Trim();
            if (int.TryParse(gStr, out int g)) return g;
            if (decimal.TryParse(gStr, out decimal gd)) return (int)gd;
            return 0;
        }

        /// <summary>
        /// 生成笛卡尔积 (处理每场多选的情况)
        /// 例如: [[1.8, 3.2], [2.0]] => [[1.8, 2.0], [3.2, 2.0]]
        /// </summary>
        public static List<List<decimal>> GetCartesianProduct(List<List<decimal>> lists)
        {
            if (lists == null || lists.Count == 0) return new List<List<decimal>> { new List<decimal>() };
            var firstList = lists[0];
            var remainingLists = lists.Skip(1).ToList();
            var remainingProducts = GetCartesianProduct(remainingLists);
            var result = new List<List<decimal>>();
            foreach (var item in firstList)
            {
                foreach (var subList in remainingProducts)
                {
                    var newCombination = new List<decimal> { item };
                    newCombination.AddRange(subList);
                    result.Add(newCombination);
                }
            }
            return result;
        }

        /// <summary>
        /// 生成所有注单（供过关方式计算注数使用）
        /// </summary>
        public static List<List<decimal>> GenerateAllBets(List<List<decimal>> matches, int passType)
        {
            var allBets = new List<List<decimal>>();
            var matchIndices = Enumerable.Range(0, matches.Count).ToList();
            var indexCombinations = GetCombinations(matchIndices, passType);
            foreach (var indices in indexCombinations)
            {
                var currentMatchOdds = indices.Select(idx => matches[idx]).ToList();
                var betsForThisGroup = GetCartesianProduct(currentMatchOdds);
                allBets.AddRange(betsForThisGroup);
            }
            return allBets;
        }

        /// <summary>
        /// 计算理论最高奖金（用于左侧底部栏预览）
        /// </summary>
        public static decimal CalculateTheoreticalMaxPrize(List<List<decimal>> selectedOdds, int passTypeN, int multiplier)
        {
            int totalMatches = selectedOdds.Count;
            if (totalMatches < passTypeN) throw new ArgumentException($"选定场次({totalMatches})不能小于串关长度({passTypeN})");

            List<decimal> maxOddsPerMatch = new List<decimal>();
            foreach (var oddsList in selectedOdds)
            {
                if (oddsList == null || oddsList.Count == 0) throw new ArgumentException("每场比赛至少需要选择一个选项");
                maxOddsPerMatch.Add(oddsList.Max());
            }

            var matchIndices = Enumerable.Range(0, totalMatches).ToList();
            var matchCombinations = GetCombinations(matchIndices, passTypeN);
            decimal totalMaxPrize = 0;

            foreach (var matchIndexCombo in matchCombinations)
            {
                var currentMaxOdds = matchIndexCombo.Select(idx => maxOddsPerMatch[idx]).ToList();
                totalMaxPrize += CalculateSingleBetPrize(currentMaxOdds);
            }

            return totalMaxPrize * multiplier;
        }

        /// <summary>
        /// 计算单注奖金 (赔率乘积 * 2 * 舍入)
        /// </summary>
        public static decimal CalculateSingleBetPrize(List<decimal> oddsInBet)
        {
            if (oddsInBet == null || oddsInBet.Count == 0) return 0;
            decimal product = 1.0m;
            foreach (var odd in oddsInBet) product *= odd;
            return RoundPrize(BASE_STAKE * product);
        }

        private const decimal BASE_STAKE = 2.0m;

        /// <summary>
        /// 竞彩官方奖金舍入规则：保留两位小数，四舍六入五成双
        /// </summary>
        public static decimal RoundPrize(decimal value)
        {
            decimal shifted = value * 1000;
            long intPart = (long)Math.Floor(shifted);
            int thirdDigit = (int)(intPart % 10);
            decimal truncated = Math.Floor(value * 100) / 100;

            if (thirdDigit < 5) return truncated;
            if (thirdDigit > 5) return truncated + 0.01m;

            int secondDigit = (int)(Math.Floor(value * 100) % 10);
            return (secondDigit % 2 == 0) ? truncated : truncated + 0.01m;
        }

        /// <summary>
        /// 递归获取组合 C(n, k)
        /// </summary>
        public static List<List<T>> GetCombinations<T>(List<T> list, int length)
        {
            var result = new List<List<T>>();
            if (length == 0) { result.Add(new List<T>()); return result; }
            for (int i = 0; i < list.Count; i++)
            {
                var remaining = list.Skip(i + 1).ToList();
                var subCombinations = GetCombinations(remaining, length - 1);
                foreach (var sub in subCombinations)
                {
                    var newCombo = new List<T> { list[i] };
                    newCombo.AddRange(sub);
                    result.Add(newCombo);
                }
            }
            return result;
        }
    }
}

