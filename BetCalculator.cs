namespace SporteryForFun
{
    // 纯计算工具类：输入赔率集合与过关方式，输出注数/花费/理论最高奖/实际中奖；不依赖任何 UI，便于单独测试。
    /// <summary>
    /// 竞彩投注与奖金计算器：{ 从 MainForm 抽离出来的纯算法 }。
    /// 只做数据运算，不依赖任何界面控件，便于单独测试与复用。
    /// 覆盖：单关/串关的注数与花费、理论最高奖金、实际中奖奖金（含容错串关）、
    /// 竞彩官方奖金舍入规则、让球盘解析、组合生成等。
    /// </summary>
    public static class BetCalculator
    {
        // 汇总当前选号的注数、花费金额与理论最高奖金（供“保存方案/底部面板”使用）。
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

        // 校验过关方式是否与已选场次匹配：单关须“仅 1 场且支持单关”；“N串1”须 2≤N≤场次数；其余返回 false。
        public static bool IsPassTypeValid(string passType, int matchCount, bool hasSingle)
        {
            if (passType == "单关") return matchCount == 1 && hasSingle;
            if (passType.EndsWith("串1"))
            {
                if (int.TryParse(passType.Replace("串1", ""), out int x)) return x >= 2 && x <= matchCount;
            }
            return false;
        }

        // 按已录入的真实比分精确计算中奖金额：单关逐场累加；串关枚举 C(场次, M) 组合，命中组合再取复式笛卡尔积求和。
        /// <summary>
        /// 精确计算当前录入比分后的中奖金额。支持单关、容错串关（如 7串1 错 1 场也算）。
        /// 要求每场都已录入比分：串关场景下任何一场缺失比分都会直接返回 0（不提前结算）。
        /// </summary>
        public static decimal CalculateExactPrize(List<MatchCardControl> cards, string passType, int multiplier)
        {
            if (cards == null || cards.Count == 0) return 0m;

            // ========== 单关算法 ==========
            if (passType == "单关")
            {
                return ComputeSinglePrize(cards, multiplier);
            }

            // ========== 串关算法 ==========
            // 先收集每场“命中赔率”
            var oddsList = new List<List<decimal>>();
            foreach (var card in cards)
            {
                var m = card.MatchData;

                // 核心加固：串关只要有任何一场没比分，直接返回 0，不提前算奖金
                if (m == null || m.HomeScore == null || m.AwayScore == null) return 0;

                oddsList.Add(CollectHitOdds(m));
            }

            if (int.TryParse(passType.Replace("串1", "").Trim(), out int M) && M >= 2)
            {
                return ComputeSerialPrize(oddsList, cards.Count, M, multiplier);
            }
            return 0;
        }

        // 按“当前已知比分”计算实时奖金：用于“进行中”记录的预览（例如“960.80 元/460.00 元”）。
        /// <summary>
        /// 按“当前已知比分”计算实时奖金（不要求所有场次都已完赛），供“进行中”的记录预览。
        /// 规则：
        ///   1) 已有主客比分的场次：按该比分判定胜平负 / 让球胜平负，命中已选结果即计入对应赔率；
        ///   2) 尚未开始或没有比分的场次：一律视为“竞猜失败”（该场不中，命中赔率为空）。
        /// 组合方式、复式（笛卡尔积）、倍数与舍入规则与 <see cref="CalculateExactPrize"/> 完全一致；
        /// 因此当所有场次都完赛且全部命中时，本方法的返回值与 CalculateExactPrize 相同。
        /// </summary>
        /// <param name="cards">明细界面中的比赛卡片集合（其 MatchData 即当前记录的各场比赛）。</param>
        /// <param name="passType">过关方式，如“单关”“5串1”。</param>
        /// <param name="multiplier">投注倍数。</param>
        /// <returns>按当前比分预估的可中奖金（元）；无法中奖返回 0。</returns>
        public static decimal CalculateLivePrize(List<MatchCardControl> cards, string passType, int multiplier)
        {
            if (cards == null || cards.Count == 0) return 0m;

            // 单关：逐场独立结算，没有比分的场次直接跳过（即该场不计奖金）
            if (passType == "单关")
            {
                return ComputeSinglePrize(cards, multiplier);
            }

            // 串关：先收集每场“命中赔率”；没有比分的场次保持空列表，等价于该场竞猜失败
            var oddsList = new List<List<decimal>>();
            foreach (var card in cards)
            {
                oddsList.Add(CollectHitOdds(card?.MatchData));
            }

            if (int.TryParse(passType.Replace("串1", "").Trim(), out int M) && M >= 2)
            {
                return ComputeSerialPrize(oddsList, cards.Count, M, multiplier);
            }
            return 0;
        }

        // 收集一场比赛在当前比分下“命中的赔率”：没有比分时返回空列表，等价于该场未命中。
        /// <summary>
        /// 收集单场比赛在当前已知比分下命中的赔率集合。
        /// 按比分判定胜平负（h/d/a）与让球胜平负，仅当用户已勾选且与当前赛果一致时才计入对应赔率；
        /// 比分缺失（尚未开始 / 未录入）时返回空列表，表示该场没有结果，在实时预览中按“竞猜失败”处理。
        /// </summary>
        /// <param name="m">待判定的单场比赛数据。</param>
        /// <returns>该场命中的赔率列表；未命中或无比分时为空列表。</returns>
        private static List<decimal> CollectHitOdds(MatchModel m)
        {
            var hitOdds = new List<decimal>();
            if (m == null || m.HomeScore == null || m.AwayScore == null) return hitOdds;

            int home = m.HomeScore.Value;
            int away = m.AwayScore.Value;
            int goal = ParseGoalLine(m.GoalLine);

            // 判定胜平负赛果（让球盘需在比分基础上叠加让球数）
            string hadResult = home > away ? "h" : (home == away ? "d" : "a");
            string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

            // 如果用户选了并且中了，加入赔率列表
            if (m.SelectedHad != null && m.SelectedHad.Contains(hadResult))
                if (decimal.TryParse(m.GetHadOdds(hadResult), out decimal o)) hitOdds.Add(o);
            if (m.SelectedHhad != null && m.SelectedHhad.Contains(hhadResult))
                if (decimal.TryParse(m.GetHhadOdds(hhadResult), out decimal o)) hitOdds.Add(o);

            return hitOdds;
        }

        // 单关奖金：逐场累加命中赔率最高的那一注（赔率 × 2 元 × 倍数）；没有比分的场次跳过。
        /// <summary>
        /// 单关奖金计算：每场独立成注，取该场命中赔率中的最大值 × 单注基准 2 元 × 倍数 后逐场累加。
        /// 没有比分的场次不参与计算。
        /// </summary>
        /// <param name="cards">比赛卡片集合。</param>
        /// <param name="multiplier">投注倍数。</param>
        /// <returns>单关总奖金（元）。</returns>
        private static decimal ComputeSinglePrize(List<MatchCardControl> cards, int multiplier)
        {
            decimal total = 0;
            foreach (var card in cards)
            {
                var m = card.MatchData;
                if (m == null || m.HomeScore == null || m.AwayScore == null) continue; // 单关跳过没输比分的场次

                var hitOdds = CollectHitOdds(m);
                // 如果该场有命中的选项，计算单注奖金并累加
                if (hitOdds.Count > 0) total += hitOdds.Max() * 2 * multiplier;
            }
            return total;
        }

        // 串关奖金：枚举 C(场次, 过关数) 个组合，组合内每场均须命中，再对复式（笛卡尔积）逐注求和。
        /// <summary>
        /// 串关奖金计算：枚举 C(场次, 过关数) 个场次组合，组合内每一场都必须有命中赔率；
        /// 命中组合再取复式多选的笛卡尔积（GetCartesianProduct），逐注计算单注奖金（含倍数）后累加。
        /// hitOddsList 中某场为空列表即代表该场未命中，任何包含该场的组合都会作废。
        /// </summary>
        /// <param name="hitOddsList">每场命中的赔率列表（顺序与卡片一致），空列表代表该场未中。</param>
        /// <param name="matchCount">参与串关的总场次数。</param>
        /// <param name="passN">过关数（如 5串1 的 5）。</param>
        /// <param name="multiplier">投注倍数。</param>
        /// <returns>串关总奖金（元）。</returns>
        private static decimal ComputeSerialPrize(List<List<decimal>> hitOddsList, int matchCount, int passN, int multiplier)
        {
            // 生成 matchCount 场比赛的索引组合（例如 7场选6场，C(7,6) 有 7 种组合）
            var matchIndices = Enumerable.Range(0, matchCount).ToList();
            var indexCombinations = GetCombinations(matchIndices, passN);
            decimal total = 0;

            foreach (var indices in indexCombinations)
            {
                bool allHit = true;
                var currentMatchOdds = new List<List<decimal>>();

                // 遍历该组合中的每一场比赛
                foreach (var idx in indices)
                {
                    if (hitOddsList[idx].Count == 0) // 如果该场没中（或未选、未中）
                    {
                        allHit = false;
                        break;
                    }
                    currentMatchOdds.Add(hitOddsList[idx]);
                }

                if (!allHit) continue; // 只要有一场错，该注作废

                // 如果该组合全部命中，计算其所有复式投注（笛卡尔积）的奖金和
                foreach (var bet in GetCartesianProduct(currentMatchOdds))
                {
                    total += CalculateSingleBetPrize(bet) * multiplier;
                }
            }
            return total;
        }

        // 解析让球数：兼容 "+1"、"-2.0" 等写法，返回整数；无法解析时按 0 处理。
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

        // 生成多场多选的全部投注组合（笛卡尔积），供复式注单选号与奖金计算。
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

        // 生成指定过关方式下的全部注单，用于计算注数。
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

        // 计算理论最高奖金：每场取其最高赔率，按 C(场次, 过关数) 组合求单注奖金后相加再乘以倍数。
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

        // 计算单注奖金：各场赔率连乘 × 单注基准 2 元，再按官方规则舍入。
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

        // 竞彩单注基准投注额：2 元/注。
        private const decimal BASE_STAKE = 2.0m;

        // 按竞彩官方规则舍入：保留 2 位小数，采用“四舍六入五成双”（银行家舍入）。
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

        // 递归生成从 list 中取 length 个元素的全部组合，用于枚举串关注单。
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

