using System;
using System.Collections.Generic;
using System.Linq;

namespace SporteryForFun
{
    // 任选9场纯算法：复式注数、金额、命中注数；不依赖 UI。
    /// <summary>
    /// 任选9场投注计算器。
    /// 规则：从当期 14 场中任选至少 9 场，每场可选胜/平/负中的一个或多个（复式）；每注 2 元。
    /// 注数 = 从所选场次中任取 9 场的组合数展开（恰好 9 场时即各场选法数连乘，
    /// 选 10/11/12 场单选时分别为 10/55/220 注，即官方“N转九”口径）。
    /// 命中至少 9 场即中奖，中奖注数 = C(命中场次数, 9)。奖金为浮动奖、无法赛前计算，只给出注数与金额。
    /// </summary>
    public static class Rx9Calculator
    {
        // 每注单价（元）。
        public const decimal PricePerBet = 2m;
        // 最少选择的场次数。
        public const int MinMatches = 9;

        // 汇总当前选号：已选场次数、注数、金额。
        // selectedCount：至少选了一个结果的场次数；
        // betCount：复式总注数（已选场次数不足 9 时按 0 处理，不能成注）。
        /// <summary>
        /// 计算选号汇总。
        /// </summary>
        /// <returns>(已选场次数, 注数, 金额)</returns>
        public static (int selectedCount, int betCount, decimal amount) ComputeSummary(
            IEnumerable<Rx9MatchModel> matches, int multiplier)
        {
            var picked = (matches ?? Enumerable.Empty<Rx9MatchModel>())
                .Where(m => m.SelectedHad != null && m.SelectedHad.Count > 0)
                .ToList();

            int selectedCount = picked.Count;
            if (selectedCount < MinMatches) return (selectedCount, 0, 0m);

            // 注数 = 从所选场次中任取 9 场的所有组合下、各场选法数的乘积之和，即初等对称多项式 e9。
            // 恰好选 9 场时退化为各场选法数直接连乘（与官方单式/复式口径一致）；
            // 选 10/11/12 场且每场单选时分别为 C(10,9)=10、C(11,9)=55、C(12,9)=220 注（官方“N转九”口径）。
            int betCount = ComputeBetCount(picked.Select(m => m.SelectedHad.Count));
            decimal amount = betCount * PricePerBet * Math.Max(1, multiplier);
            return (selectedCount, betCount, amount);
        }

        // 计算投注注数：e_k（k 从 1 到 9）滚动 DP，dp[k] = 任取 k 场时各场选法数乘积之和。
        // 入参 selections 为各已选场次的“选法数”（1~3）。
        private static int ComputeBetCount(IEnumerable<int> selections)
        {
            // dp[k] 表示从已处理场次中任取 k 场的选法数乘积之和；dp[0]=1 为空组合基准。
            long[] dp = new long[MinMatches + 1];
            dp[0] = 1;
            foreach (int s in selections)
            {
                if (s <= 0) continue;
                for (int k = MinMatches; k >= 1; k--)
                    dp[k] += dp[k - 1] * s;
            }
            return checked((int)dp[MinMatches]);
        }

        // 命中场次数 -> 中奖注数：命中场次中任取 9 场，每个组合为 1 注（每场只会有 1 个选法命中实际赛果）。
        // 命中不足 9 场即为 0 注（未中奖）。作用于通用赛果记录，供记录列表/明细统一判定中奖。
        /// <summary>
        /// 由“命中场次数”换算中奖注数（不足 9 场为 0）。
        /// </summary>
        public static int HitCountToWinningBets(int hitMatchCount)
        {
            if (hitMatchCount < MinMatches) return 0;
            // C(hit, 9)：命中 9 场=1 注、10 场=10 注、11 场=55 注、12 场=220 注……
            long r = 1;
            for (int i = 0; i < MinMatches; i++)
                r = r * (hitMatchCount - i) / (i + 1);
            return checked((int)r);
        }

        // 计算中奖注数：统计“猜中的场次数”（某场所选结果包含实际赛果即算该场猜中，
        // 每场至多命中 1 个选法），再由命中场次数换算中奖注数 C(命中场次, 9)。
        // 选 10 场错 1 场时命中 9 场、中 1 注；10 场全中则中 C(10,9)=10 注。
        /// <summary>
        /// 按赛果计算中奖注数。返回 0 表示未中奖。
        /// </summary>
        public static int CountWinningBets(IEnumerable<Rx9MatchModel> matches)
        {
            int hitMatches = (matches ?? Enumerable.Empty<Rx9MatchModel>())
                .Count(m => m.SelectedHad != null && m.SelectedHad.Count > 0 && m.IsHit());
            return HitCountToWinningBets(hitMatches);
        }
    }
}
