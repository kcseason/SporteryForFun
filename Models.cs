namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;

    // 所有数据库实体的基类：仅约定 long 型自增主键 Id。
    /// <summary>
    /// 所有数据库实体模型的基类，规定了必须有 Id 主键。
    /// </summary>
    public class BasicModel
    {
        // 主键：新增时无需赋值，由数据库自增分配。
        /// <summary>
        /// 主键，新增记录时无需赋值，数据库会自动分配。
        /// </summary>
        public long Id { get; set; }
    }

    // 单场比赛的数据模型：基本信息 + HAD/HHAD 赔率 + 用户选择 + 实际比分与比赛进程。
    /// <summary>
    /// 比赛数据模型，包含比赛基本信息、赔率信息、选中状态及比分。
    /// </summary>
    public class MatchModel : BasicModel
    {
        #region 基本信息
        // 官方比赛唯一 Id。
        public string MatchId { get; set; }
        // 场次编号（如 "6006"）；前两位表示星期（10=周一 … 70=周日），用于分组与排序。
        public string MatchNum { get; set; }
        // 联赛简称（如“西甲”）。
        public string LeagueAbbName { get; set; }
        // 联赛全称（如“西班牙甲级联赛”）。
        public string LeagueAllName { get; set; }
        // 联赛标签的十六进制底色（如 "FF3333"）。
        public string BackColor { get; set; }
        // 主队全称。
        public string HomeTeamName { get; set; }
        // 客队全称。
        public string AwayTeamName { get; set; }
        // 主队简称。
        public string HomeTeamAbbName { get; set; }
        // 客队简称。
        public string AwayTeamAbbName { get; set; }
        // 主队排名。
        public string HomeRank { get; set; }
        // 客队排名。
        public string AwayRank { get; set; }
        // 比赛日期（yyyy-MM-dd）。
        public string MatchDate { get; set; }
        // 开赛时间（HH:mm）。
        public string MatchTime { get; set; }
        #endregion

        #region 胜平负 (HAD) 赔率
        // 胜平负-胜 的赔率。
        public string HadWin { get; set; }
        // 胜平负-平 的赔率。
        public string HadDraw { get; set; }
        // 胜平负-负 的赔率。
        public string HadLose { get; set; }
        #endregion

        #region 让球胜平负 (HHAD) 赔率
        // 让球数（HHAD 用），如 "+1"、"-2"。
        public string GoalLine { get; set; } // 让球数，如 "+1", "-2"
        // 让球胜平负-胜 的赔率。
        public string HhadWin { get; set; }
        // 让球胜平负-平 的赔率。
        public string HhadDraw { get; set; }
        // 让球胜平负-负 的赔率。
        public string HhadLose { get; set; }
        #endregion

        #region 状态与用户选择
        // HAD（胜平负）玩法是否支持单关。
        /// <summary> HAD 玩法是否支持单关 </summary>
        public bool HadIsSingle { get; set; }
        // HHAD（让球胜平负）玩法是否支持单关。
        /// <summary> HHAD 玩法是否支持单关 </summary>
        public bool HhadIsSingle { get; set; }

        // 用户在本场选中的胜平负项集合（"h"/"d"/"a"），可多选。
        /// <summary> 用户在当前场次选中的胜平负项（如："h", "d", "a"） </summary>
        public List<string> SelectedHad { get; set; } = new List<string>();
        // 用户在本场选中的让球胜平负项集合。
        /// <summary> 用户在当前场次选中的让球胜平负项 </summary>
        public List<string> SelectedHhad { get; set; } = new List<string>();

        // 主队实际比分；null 表示尚未录入（即“进行中”）。
        /// <summary> 主队实际比分（null表示未录入） </summary>
        public int? HomeScore { get; set; }
        // 客队实际比分；null 表示尚未录入。
        /// <summary> 客队实际比分（null表示未录入） </summary>
        public int? AwayScore { get; set; }
        // 比赛进程文本（如 "43′"、"中场"、"完赛"）；仅“进行中”的记录会显示。
        public string Period { get; set; }
        #endregion

        #region 辅助方法
        // 按选项编码取 HAD 赔率：h→HadWin、d→HadDraw、a→HadLose，未知返回 "-"。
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

        // 按选项编码取 HHAD 赔率：映射规则同 GetHadOdds。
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

    // 一条历史选号记录：包含全部比赛、过关方式、倍数、花费、奖金，以及“是否正式”标记。
    /// <summary>
    /// 历史选号记录模型，用于持久化保存用户的购买记录。
    /// </summary>
    public class HistoryModel : BasicModel
    {
        // 本方案包含的所有比赛；持久化时整体序列化为 JSON 存入单列。
        /// <summary>
        /// 该方案包含的所有比赛列表。注意：存储时会被序列化为 JSON 存入单列。
        /// （【优化点】增加默认实例化，防止空引用异常）
        /// </summary>
        public List<MatchModel> matchModels { get; set; } = new List<MatchModel>();

        // 过关方式（如 "3串1"、"单关"）。
        /// <summary> 当前过关方式（如 "3串1", "单关"） </summary>
        public string CurrentPassType { get; set; }

        // 投注倍数。
        /// <summary> 投注倍数 </summary>
        public int CurrentMultiplier { get; set; }

        // 花费总金额（元）。
        /// <summary> 购买花费总金额 </summary>
        public decimal CostMoney { get; set; }

        // 理论最高奖金（元）。
        /// <summary> 预期理论最高奖金 </summary>
        public decimal MaxBonus { get; set; }

        // 结算后实际获得的奖金；0 表示进行中或未中奖。
        /// <summary> 最终实际获得的奖金（结算后更新，0表示进行中或未中奖） </summary>
        public decimal FinalBonus { get; set; }

        // 实际盈亏 = FinalBonus − CostMoney。
        /// <summary> 实际盈亏（奖金 - 花费） </summary>
        public decimal ActualBonus { get; set; }

        // 记录保存时间，默认取当前时间。
        /// <summary> 保存时间 </summary>
        public DateTime SavedTime { get; set; } = DateTime.Now;

        // 是否标记为“正式”方案；左侧统计栏与“正式”徽章只针对该值为 true 的记录。
        public bool IsFinal { get; set; } = false;

        // 玩法类型："jc"（默认，竞彩足球过关）或 "rx9"（胜负彩任选9场）。
        // 旧数据反序列化后该字段为 null，按竞彩 (jc) 处理，保证历史记录行为不变。
        /// <summary> 玩法类型：null/"jc"=竞彩足球；"rx9"=任选9场 </summary>
        public string GameType { get; set; }

        // 任选9场所属期号（如 "26181"）；竞彩记录为 null。
        /// <summary> 任选9场期号（仅 GameType=="rx9" 时有值） </summary>
        public string TermNum { get; set; }

        // 便捷判定：本条记录是否为“任选9场”方案。
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public bool IsRx9 => string.Equals(GameType, "rx9", StringComparison.OrdinalIgnoreCase);
    }

    // 任选9场（胜负彩）单场比赛模型：来源于官方 getFootBallMatchV1.qry(param=90,0) 接口。
    // 与竞彩 MatchModel 独立，避免让球、单关等竞彩专属字段污染任选9场语义。
    /// <summary>
    /// 任选9场单场比赛模型：期号、场次、联赛、主客队、参考固定奖金与赛果。
    /// </summary>
    public class Rx9MatchModel : BasicModel
    {
        // 所属期号（如 "26181"）。
        public string TermNum { get; set; }
        // 场次序号（接口 matchNum，1~14）。
        public int MatchNum { get; set; }
        // 联赛简称（接口 matchName，如“欧罗巴”）。
        public string LeagueAbbName { get; set; }
        // 主队全称（masterTeamAllName）。
        public string HomeTeamName { get; set; }
        // 客队全称（guestTeamAllName）。
        public string AwayTeamName { get; set; }
        // 主队简称（masterTeamName，界面空间受限时使用）。
        public string HomeTeamAbbName { get; set; }
        // 客队简称（guestTeamName）。
        public string AwayTeamAbbName { get; set; }
        // 比赛日期（接口 startTime，yyyy-MM-dd）。
        public string MatchDate { get; set; }
        // 开球时刻（显示用，形如 "22:00"）；由竞彩接口按下方 InfohubMatchId 补齐，接口未给时为空串。
        public string MatchTime { get; set; }
        // 官方资讯比赛 Id（胜负彩接口 infohubMatchId），用于与竞彩接口对应取开球时刻；0 表示接口未提供。
        public int InfohubMatchId { get; set; }
        // 参考固定奖金：胜 / 平 / 负（接口 h/d/a，胜负彩为浮动奖，该值仅作参考，可为空）。
        public string HadWin { get; set; }
        public string HadDraw { get; set; }
        public string HadLose { get; set; }

        // 用户在本场选中的结果集合（"h"/"d"/"a"），复式时可多选。
        public List<string> SelectedHad { get; set; } = new List<string>();

        // 主队实际比分；null 表示尚未录入。
        public int? HomeScore { get; set; }
        // 客队实际比分；null 表示尚未录入。
        public int? AwayScore { get; set; }

        // 实际赛果："h"=主胜、"d"=平、"a"=主负；未出赛果为空。
        // 优先取接口开奖 result，其次按录入比分推算。
        public string ActualResult { get; set; }

        // 按录入比分得到赛果；未录入比分返回 null。
        public string ResultFromScore()
        {
            if (HomeScore == null || AwayScore == null) return null;
            return HomeScore > AwayScore ? "h" : (HomeScore == AwayScore ? "d" : "a");
        }

        // 本场是否已猜中（用户选择包含实际赛果）。
        public bool IsHit()
        {
            string r = !string.IsNullOrEmpty(ActualResult) ? ActualResult : ResultFromScore();
            return r != null && SelectedHad != null && SelectedHad.Contains(r);
        }
    }

    // 任选9场一个期次的元数据与 14 场比赛。
    /// <summary>
    /// 任选9场期次：期号、开售/停售时间与 14 场比赛列表。
    /// </summary>
    public class Rx9Term
    {
        // 期号（如 "26181"）。
        public string TermNum { get; set; }
        // 开售时间字符串（原样保留接口格式）。
        public string SaleBeginTime { get; set; }
        // 停售（截止投注）时间字符串。
        public string SaleEndTime { get; set; }
        // 该期 14 场比赛。
        public List<Rx9MatchModel> Matches { get; set; } = new List<Rx9MatchModel>();
    }

    // AI 提示词模板配置（全局仅存一条）。
    /// <summary>
    /// AI 提示词模板配置
    /// </summary>
    public class PromptConfigModel : BasicModel
    {
        // 模板正文，含 {dateStr}、{HomeTeamName} 等占位符。
        /// <summary>
        /// 模板文本
        /// </summary>
        public string TemplateText { get; set; } = "";
    }

    public class TeamMatchModel : BasicModel
    {
        // 联赛名称（如“英超”）。
        public string LeagueName { get; set; }
        // 足彩球队名称（如“曼联”）。
        public string ZucaiTeamName { get; set; }
        // 第三方球队名称（如“曼联队”）。
        public string ThirdPartyTeamName1 { get; set; }
        // 第三方球队名称（如“曼彻斯特城联队”）。
        public string ThirdPartyTeamName2 { get; set; }
    }

    // 票据图片模型：每条数据对应一张已保存的投注票据图片，外键 HistoryId 指向一条选号记录（HistoryModel.Id）。
    // 图片本体保存在可执行程序同目录的 ticket 文件夹下，数据库只保存相对文件名，便于整目录迁移。
    /// <summary>
    /// 票据图片模型：继承 <see cref="BasicModel"/>，由通用 ORM 自动建表（表名为类名 TicketModel）。
    /// 每条记录对应一张票据图片，通过 <see cref="HistoryId"/> 关联到所属选号记录。
    /// </summary>
    public class TicketModel : BasicModel
    {
        // 外键：所属选号记录（HistoryModel）的主键 Id。
        /// <summary>外键：所属选号记录的主键 Id。</summary>
        public long HistoryId { get; set; }

        // 图片相对路径（相对可执行程序目录，如 "ticket/2026121901.png"）；数据库不存绝对路径，避免迁移后失效。
        /// <summary>图片相对路径（相对可执行程序目录，统一存放在 ticket 文件夹下）。</summary>
        public string FilePath { get; set; }

        // 票据对应的比赛日期（yyyy-MM-dd），用于按天命名（20261219、2026121901…）与展示。
        /// <summary>票据对应的比赛日期（yyyy-MM-dd），用于按天命名与排序。</summary>
        public string TicketDate { get; set; }

        // 保存时间，便于多张票据排序与排查。
        /// <summary>保存时间。</summary>
        public System.DateTime SavedTime { get; set; } = System.DateTime.Now;
    }
}