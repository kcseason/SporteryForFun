namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// 所有数据库实体模型的基类，规定了必须有 Id 主键。
    /// </summary>
    public class BasicModel
    {
        /// <summary>
        /// 主键，新增记录时无需赋值，数据库会自动分配。
        /// </summary>
        public long Id { get; set; }
    }

    /// <summary>
    /// 比赛数据模型，包含比赛基本信息、赔率信息、选中状态及比分。
    /// </summary>
    public class MatchModel : BasicModel
    {
        #region 基本信息
        public string MatchId { get; set; }
        public string MatchNum { get; set; }
        public string LeagueAbbName { get; set; }
        public string LeagueAllName { get; set; }
        public string BackColor { get; set; }
        public string HomeTeamName { get; set; }
        public string AwayTeamName { get; set; }
        public string HomeTeamAbbName { get; set; }
        public string AwayTeamAbbName { get; set; }
        public string HomeRank { get; set; }
        public string AwayRank { get; set; }
        public string MatchDate { get; set; }
        public string MatchTime { get; set; }
        #endregion

        #region 胜平负 (HAD) 赔率
        public string HadWin { get; set; }
        public string HadDraw { get; set; }
        public string HadLose { get; set; }
        #endregion

        #region 让球胜平负 (HHAD) 赔率
        public string GoalLine { get; set; } // 让球数，如 "+1", "-2"
        public string HhadWin { get; set; }
        public string HhadDraw { get; set; }
        public string HhadLose { get; set; }
        #endregion

        #region 状态与用户选择
        /// <summary> HAD 玩法是否支持单关 </summary>
        public bool HadIsSingle { get; set; }
        /// <summary> HHAD 玩法是否支持单关 </summary>
        public bool HhadIsSingle { get; set; }

        /// <summary> 用户在当前场次选中的胜平负项（如："h", "d", "a"） </summary>
        public List<string> SelectedHad { get; set; } = new List<string>();
        /// <summary> 用户在当前场次选中的让球胜平负项 </summary>
        public List<string> SelectedHhad { get; set; } = new List<string>();

        /// <summary> 主队实际比分（null表示未录入） </summary>
        public int? HomeScore { get; set; }
        /// <summary> 客队实际比分（null表示未录入） </summary>
        public int? AwayScore { get; set; }
        public string Period { get; set; } 
        #endregion

        #region 辅助方法
        /// <summary>
        /// 根据选项编码获取 HAD 对应赔率（h=胜，d=平，a=负）
        /// </summary>
        public string GetHadOdds(string option)
        {
            return option switch
            {
                "h" => HadWin,
                "d" => HadDraw,
                "a" => HadLose,
                _ => "-"
            };
        }

        /// <summary>
        /// 根据选项编码获取 HHAD 对应赔率
        /// </summary>
        public string GetHhadOdds(string option)
        {
            return option switch
            {
                "h" => HhadWin,
                "d" => HhadDraw,
                "a" => HhadLose,
                _ => "-"
            };
        }
        #endregion
    }

    /// <summary>
    /// 历史选号记录模型，用于持久化保存用户的购买记录。
    /// </summary>
    public class HistoryModel : BasicModel
    {
        /// <summary>
        /// 该方案包含的所有比赛列表。注意：存储时会被序列化为 JSON 存入单列。
        /// （【优化点】增加默认实例化，防止空引用异常）
        /// </summary>
        public List<MatchModel> matchModels { get; set; } = new List<MatchModel>();

        /// <summary> 当前过关方式（如 "3串1", "单关"） </summary>
        public string CurrentPassType { get; set; }

        /// <summary> 投注倍数 </summary>
        public int CurrentMultiplier { get; set; }

        /// <summary> 购买花费总金额 </summary>
        public decimal CostMoney { get; set; }

        /// <summary> 预期理论最高奖金 </summary>
        public decimal MaxBonus { get; set; }

        /// <summary> 最终实际获得的奖金（结算后更新，0表示进行中或未中奖） </summary>
        public decimal FinalBonus { get; set; }

        /// <summary> 实际盈亏（奖金 - 花费） </summary>
        public decimal ActualBonus { get; set; }

        /// <summary> 保存时间 </summary>
        public DateTime SavedTime { get; set; } = DateTime.Now;

        public bool IsFinal { get; set; } = false;
    }

    /// <summary>
    /// AI 提示词模板配置
    /// </summary>
    public class PromptConfigModel : BasicModel
    {
        /// <summary>
        /// 模板文本
        /// </summary>
        public string TemplateText { get; set; } = "";
    }
}