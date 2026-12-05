using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SporteryForFun
{
    /// <summary>
    /// OCR 记录解析器：把从图片识别出的杂乱文本，解析为标准的选号记录（HistoryModel）。
    /// 从 MainForm 抽离；奖金计算委托给 BetCalculator，不依赖界面控件。
    /// </summary>
    public static class OcrRecordParser
    {
        /// <summary>
        /// 解析 OCR 文本生成 HistoryModel
        /// </summary>
        public static HistoryModel ParseOcrText(string text)
        {
            var history = new HistoryModel { SavedTime = DateTime.Now, IsFinal = false };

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

            // 预计开奖时间：如 "预计 12-04 06:00 开奖" -> 取前一天作为保存时间
            var matchDate = Regex.Match(text, @"预计\s*(\d{2})-(\d{2})");
            if (matchDate.Success)
            {
                int month = int.Parse(matchDate.Groups[1].Value);
                int day = int.Parse(matchDate.Groups[2].Value);
                // 这里假设就是当年的，如果跨年可以额外加判断
                history.SavedTime = new DateTime(DateTime.Now.Year, month, day).AddDays(-1).AddHours(12);
            }

            // ================= 2. 逐行解析比赛信息 =================
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            MatchModel currentMatch = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();

                // 【修复点 1】遇到 4 位纯数字的场次 ID 直接跳过，绝不把它当成联赛名
                if (Regex.IsMatch(line, @"^\d{4}$"))
                {
                    continue;
                }

                // 识别比赛基本信息: (主) 阿德莱德 1:2 巴吞联 (客)
                var matchTeam = Regex.Match(line, @"\(\s*主\s*\)\s*(\S+)\s*(\d+)\s*:\s*(\d+)\s*(\S+)\s*\(\s*客\s*\)");
                if (matchTeam.Success)
                {
                    // 向上找最近的一行 4 位数字作为场次编号
                    string matchNum = "";
                    for (int k = i - 1; k >= 0 && k >= i - 3; k--)
                    {
                        var numMatch = Regex.Match(lines[k].Trim(), @"^\d{4}$");
                        if (numMatch.Success) { matchNum = numMatch.Value; break; }
                    }

                    currentMatch = new MatchModel
                    {
                        MatchNum = matchNum,
                        HomeTeamAbbName = matchTeam.Groups[1].Value,
                        HomeScore = int.Parse(matchTeam.Groups[2].Value),
                        AwayScore = int.Parse(matchTeam.Groups[3].Value),
                        AwayTeamAbbName = matchTeam.Groups[4].Value,
                        MatchDate = history.SavedTime.AddDays(1).ToString("yyyy-MM-dd"),
                        GoalLine = "0" // 默认让球为0，后续如果读到让球数会覆盖
                    };
                    history.matchModels.Add(currentMatch);
                    continue;
                }

                // 如果已经定位到某场比赛，解析其联赛名、让球数及赔率
                if (currentMatch != null)
                {
                    // 1. 解析让球数 (独占一行，如 "+1", "-1", "-2")
                    if (Regex.IsMatch(line, @"^[+-]\d+$"))
                    {
                        currentMatch.GoalLine = line;
                        continue;
                    }

                    // 【修复点 2】解析联赛名：加上了 !Regex.IsMatch(line, @"^\d+$")，绝不让纯数字成为联赛名
                    if (!line.Contains("胜") && !line.Contains("平") && !line.Contains("负") &&
                        !line.Contains("分析") && !line.Contains("保存") &&
                        !Regex.IsMatch(line, @"^\d+$") && // 排除纯数字
                        line.Length <= 6 && string.IsNullOrEmpty(currentMatch.LeagueAbbName)) // 防止覆盖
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

                        // 解析是否选中 (第1、3、5个括号捕获的是星号)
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

                        // 解析是否选中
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

                    // 如果全部输入了，计算出最终结果并保存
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
        /// 通用 OCR 文本清洗，将杂乱无章的原始识别结果转化为标准的竞彩记录格式
        /// </summary>
        public static string CleanRawOcrText(string rawText)
        {
            var lines = rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            bool inMatchSection = false;

            foreach (var l in lines)
            {
                string line = l.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                // 1. 提取头部核心信息（预计开奖、倍数、过关方式）
                if (line.Contains("预计") && line.Contains("开奖"))
                {
                    sb.AppendLine(line);
                    continue;
                }
                if (Regex.IsMatch(line, @"\d+倍") || line.Contains("串1"))
                {
                    sb.AppendLine(line);
                    continue;
                }

                // 2. 识别比赛块的开头：以 4 位数字开头 (如 "4001 (主)...")
                // 正则解释：^(4001) 捕获场次号，后面跟任意字符
                var matchInfo = Regex.Match(line, @"^(\d{4})\s*(.*)$");
                if (matchInfo.Success)
                {
                    inMatchSection = true;
                    sb.AppendLine(); // 场次之间加一个空行
                    sb.AppendLine(matchInfo.Groups[1].Value); // 单独打印场次编号 (4001)

                    string restOfLine = matchInfo.Groups[2].Value.Trim();
                    if (!string.IsNullOrEmpty(restOfLine))
                    {
                        sb.AppendLine(restOfLine); // 打印球队信息
                    }
                    continue;
                }

                // 3. 如果进入了比赛区域，开始处理联赛和赔率
                if (inMatchSection)
                {
                    // 遇到结尾的无关文本，直接中断解析
                    if (line.Contains("填写方案备注") || line.Contains("足球竞猜的是") || line.Contains("名丰"))
                        break;

                    // 清理多余的“分析”二字
                    if (line.Contains("分析"))
                    {
                        line = line.Replace("分析", "").Trim();
                    }

                    // 判断是联赛名还是赔率
                    if (!string.IsNullOrEmpty(line))
                    {
                        // 如果包含胜平负，则是赔率
                        if (line.Contains("胜") || line.Contains("平") || line.Contains("负"))
                        {
                            sb.AppendLine(line);
                        }
                        // 否则就是联赛名（如：亚冠乙、英超）
                        else if (line.Length <= 8)
                        {
                            sb.AppendLine(line);
                        }
                    }
                }
            }

            return sb.ToString().Trim();
        }
    }
}

