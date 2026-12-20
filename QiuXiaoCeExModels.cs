namespace SporteryForFun
{
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    // ============ 球小策（qiuxiaoce）扩展数据模型 ============
    // 本文件分两层，避免界面层依赖服务端的原始字段命名：
    //   ① Raw 层：与官方 JSON 一一对应的反序列化实体（字段名即接口字段名）；
    //   ② View 层：界面层直接使用的视图模型（属性名沿用既有 UI 代码）。
    // 涉及接口（均需 X-API-Key）：
    //   · 近期战绩 GET /teams/{id}/form?last=10         （视角以被查询球队为主体）
    //   · 历史交锋 GET /h2h?home_id=&away_id=&limit=     （summary + matches 逐场）
    //   · 球队赛程 GET /teams/{id}/fixtures?status=finished
    //   · 单场阵容 GET /fixtures/{id}/lineups            （data[] 按队）
    // 未知字段统一用 JsonExtensionData 兜住，服务端增删字段不会导致反序列化失败。

    #region 一、Raw 层：与官方 JSON 对齐的实体

    /// <summary>球队搜索响应：GET /teams?q=（免密钥）。</summary>
    public class QiuXiaoCeTeamSearchResponse
    {
        public bool success { get; set; }
        public int count { get; set; }
        public List<QiuXiaoCeTeamBrief> data { get; set; } = new List<QiuXiaoCeTeamBrief>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>球队候选（用于把竞彩里的中文队名解析成球小策 team_id）。</summary>
    public class QiuXiaoCeTeamBrief
    {
        public int team_id { get; set; }
        public string name_en { get; set; }
        public string name_zh { get; set; }
        /// <summary>别名表首选中文名。</summary>
        public string name_zh_primary { get; set; }
        /// <summary>展示名与首选名冲突时为 true，此时应以 primary 为准。</summary>
        public bool name_zh_conflict { get; set; }
        /// <summary>全部中文别名。</summary>
        public List<string> aliases { get; set; } = new List<string>();
        /// <summary>匹配类型：exact / prefix / partial。</summary>
        public string match_type { get; set; }
        public string logo_url { get; set; }
        public string country { get; set; }
        public bool national { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>球队近期战绩响应：GET /teams/{id}/form?last=</summary>
    public class QiuXiaoCeFormResponse
    {
        public bool success { get; set; }
        public string message { get; set; }
        public QiuXiaoCeFormRaw data { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeFormRaw
    {
        /// <summary>近 N 场汇总：键名为大写 W / D / L。</summary>
        public QiuXiaoCeFormSummaryRaw summary { get; set; }
        /// <summary>逐场记录（按时间倒序）。</summary>
        public List<QiuXiaoCeFormMatchRaw> matches { get; set; } = new List<QiuXiaoCeFormMatchRaw>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeFormSummaryRaw
    {
        public int W { get; set; }
        public int D { get; set; }
        public int L { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>
    /// 近期战绩的逐场行。视角约定：本行以「被查询球队」为主体——
    /// is_home=true 表示该队本场在主场；opponent 是那场的对手；
    /// goals_for / goals_against 是该队的进 / 失球；result 是该队的胜平负。
    /// 若按「本场主队 / 客队」常规读法取数，请用同一行的 home_team / away_team。
    /// </summary>
    public class QiuXiaoCeFormMatchRaw
    {
        public long fixture_id { get; set; }
        public string date { get; set; }
        public string league_name { get; set; }
        public bool is_home { get; set; }
        /// <summary>home / away，即 is_home 的自解释写法。</summary>
        public string home_away { get; set; }
        /// <summary>本场主队（客观）。</summary>
        public string home_team { get; set; }
        /// <summary>本场客队（客观）。</summary>
        public string away_team { get; set; }
        /// <summary>被查询球队本场的对手。</summary>
        public string opponent { get; set; }
        public int goals_for { get; set; }
        public int goals_against { get; set; }
        /// <summary>该队本场结果：W / D / L。</summary>
        public string result { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>历史交锋响应：GET /h2h?home_id=&away_id=&limit=</summary>
    public class QiuXiaoCeH2HResponse
    {
        public bool success { get; set; }
        public string message { get; set; }
        /// <summary>顶层球队档案（可能为 home / away 两个块）。</summary>
        public JsonElement home { get; set; }
        public JsonElement away { get; set; }
        public QiuXiaoCeH2HRaw data { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeH2HRaw
    {
        public QiuXiaoCeH2HSummaryRaw summary { get; set; }
        /// <summary>逐场交锋记录；字段名以服务端实际返回为准，留为 JsonElement 由服务层宽松映射。</summary>
        public List<JsonElement> matches { get; set; } = new List<JsonElement>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeH2HSummaryRaw
    {
        public int games { get; set; }
        public int total { get; set; }
        public int home_wins { get; set; }
        public int draws { get; set; }
        public int away_wins { get; set; }
        public int goals_home { get; set; }
        public int goals_away { get; set; }
        public int metrics_games { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>
    /// 球队逐场赛程 / 近期战绩响应：GET /teams/{id}/fixtures?status=finished&amp;limit=
    /// 注意：逐场记录**直接位于 data 数组**（不是 data.matches），实测返回形如
    /// { success, team, status, total, count, data:[{fixture_id, date, ...}] }。
    /// </summary>
    public class QiuXiaoCeTeamFixturesResponse
    {
        public bool success { get; set; }
        /// <summary>本次使用的筛选状态（如 finished）。</summary>
        public string status { get; set; }
        /// <summary>符合筛选条件的总场数（用于分页判断）。</summary>
        public int total { get; set; }
        /// <summary>本次返回的场数。</summary>
        public int count { get; set; }
        /// <summary>逐场记录（按时间倒序），数组直接位于 data。</summary>
        public List<QiuXiaoCeTeamFixtureRaw> data { get; set; } = new List<QiuXiaoCeTeamFixtureRaw>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeTeamFixtureRaw
    {
        public long fixture_id { get; set; }
        public string date { get; set; }
        public int season { get; set; }
        public string round { get; set; }
        public int league_id { get; set; }
        public string league_name { get; set; }
        public bool is_home { get; set; }
        public string home_away { get; set; }
        /// <summary>本场主队（客观）。</summary>
        public string home_team { get; set; }
        /// <summary>本场客队（客观）。</summary>
        public string away_team { get; set; }
        public int home_goals { get; set; }
        public int away_goals { get; set; }
        public string status { get; set; }
        public string result { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    /// <summary>单场阵容响应：GET /fixtures/{id}/lineups</summary>
    public class QiuXiaoCeLineupResponse
    {
        public bool success { get; set; }
        public string message { get; set; }
        /// <summary>外层比赛基础信息块；不同子端点字段略有差异，留为 JsonElement 由服务层宽松读取。</summary>
        public JsonElement fixture { get; set; }
        /// <summary>按队分组：每项含 team_id / formation / coach_name / starters[] / bench[]。</summary>
        public List<QiuXiaoCeTeamLineupRaw> data { get; set; } = new List<QiuXiaoCeTeamLineupRaw>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeTeamLineupRaw
    {
        public int team_id { get; set; }
        public string team_name { get; set; }
        public string formation { get; set; }
        public string coach_name { get; set; }
        public List<QiuXiaoCeLineupPlayerRaw> starters { get; set; } = new List<QiuXiaoCeLineupPlayerRaw>();
        public List<QiuXiaoCeLineupPlayerRaw> bench { get; set; } = new List<QiuXiaoCeLineupPlayerRaw>();
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    public class QiuXiaoCeLineupPlayerRaw
    {
        public long player_id { get; set; }
        public string player_name { get; set; }
        /// <summary>球衣号；官方可能返回数字或字符串，用 JsonElement 接收后统一转字符串。</summary>
        public JsonElement number { get; set; }
        public string position { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement> extra { get; set; }
    }

    #endregion

    #region 二、View 层：界面层直接使用的视图模型（属性名与既有 UI 代码一致）

    /// <summary>某队「上一场首发」整块数据。</summary>
    public class QiuXiaoCeLineupData
    {
        public QiuXiaoCeLineupInfo match_info { get; set; }
        /// <summary>该场主队首发。</summary>
        public QiuXiaoCeTeamLineup home { get; set; }
        /// <summary>该场客队首发。</summary>
        public QiuXiaoCeTeamLineup away { get; set; }
    }

    /// <summary>该场对阵信息。</summary>
    public class QiuXiaoCeLineupInfo
    {
        /// <summary>形如「主队名 VS 客队名」。</summary>
        public string match_name { get; set; }
        public string home_team_name { get; set; }
        public string away_team_name { get; set; }
        public string date { get; set; }
    }

    /// <summary>单队首发（阵型 / 教练 / 首发名单）。</summary>
    public class QiuXiaoCeTeamLineup
    {
        public string team_name { get; set; }
        public string formation { get; set; }
        public string coach { get; set; }
        public List<QiuXiaoCeLineupPlayer> starters { get; set; } = new List<QiuXiaoCeLineupPlayer>();
        public List<QiuXiaoCeLineupPlayer> bench { get; set; } = new List<QiuXiaoCeLineupPlayer>();
    }

    /// <summary>首发球员。</summary>
    public class QiuXiaoCeLineupPlayer
    {
        public string name { get; set; }
        public string number { get; set; }
        /// <summary>位置：GK / DF / MF / FW。</summary>
        public string position { get; set; }
        /// <summary>兼容字段，与 number 同义。</summary>
        public string shirt_number { get; set; }
    }

    /// <summary>某队近期战绩（视图模型）：summary 为汇总，matches 为逐场（按时间倒序）。</summary>
    public class QiuXiaoCeFormData
    {
        public QiuXiaoCeFormSummary summary { get; set; }
        public List<QiuXiaoCeFormMatch> matches { get; set; } = new List<QiuXiaoCeFormMatch>();
    }

    public class QiuXiaoCeFormSummary
    {
        public int played { get; set; }
        public int wins { get; set; }
        public int draws { get; set; }
        public int losses { get; set; }
        public int goals_for { get; set; }
        public int goals_against { get; set; }
    }

    /// <summary>逐场行（战绩与交锋共用）：以「本场主队 / 客队」的客观读法呈现，界面判断色块用 home_team。</summary>
    public class QiuXiaoCeFormMatch
    {
        public string date { get; set; }
        /// <summary>赛事名称。</summary>
        public string league { get; set; }
        /// <summary>本场主队（客观）。</summary>
        public string home_team { get; set; }
        /// <summary>本场客队（客观）。</summary>
        public string away_team { get; set; }
        public string home_score { get; set; }
        public string away_score { get; set; }
        /// <summary>仅战绩行有效：被查询球队本场是否在主场。</summary>
        public bool is_home { get; set; }
        /// <summary>仅战绩行有效：被查询球队本场结果 W / D / L（用于截取场数后重算胜负平汇总）。</summary>
        public string result { get; set; }
        /// <summary>仅战绩行有效：被查询球队本场对手。</summary>
        public string opponent { get; set; }
    }

    /// <summary>两队历史交锋（视图模型）。</summary>
    public class QiuXiaoCeH2HData
    {
        public QiuXiaoCeH2HSummary summary { get; set; }
        public List<QiuXiaoCeFormMatch> matches { get; set; } = new List<QiuXiaoCeFormMatch>();
    }

    public class QiuXiaoCeH2HSummary
    {
        /// <summary>交锋场次。</summary>
        public int total { get; set; }
        public int games { get; set; }
        /// <summary>主队（home_id 对应方）取胜场次。</summary>
        public int home_wins { get; set; }
        public int draws { get; set; }
        /// <summary>客队（away_id 对应方）取胜场次。</summary>
        public int away_wins { get; set; }
    }

    #endregion
}
