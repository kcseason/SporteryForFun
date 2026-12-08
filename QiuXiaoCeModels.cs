using System.Collections.Generic;

namespace SporteryForFun
{
    // ================= 用于解析球小策（qiuxiaoce）JSON 的实体类 =================
    // 【新增】用于解析球小策 JSON 的实体类 =================
    public class QiuXiaoCeLeagueResponse
    {
        public bool success { get; set; }
        public List<QiuXiaoCeLeagueItem>? Data { get; set; }
    }
    public class QiuXiaoCeLeagueItem
    {
        public int League_id { get; set; }
        public string Name_zh { get; set; }
        public string Name_en { get; set; }
    }

    public class QiuXiaoCeStandingsResponse
    {
        public bool success { get; set; }
        public List<QiuXiaoCeTeamStanding>? data { get; set; }
    }
    public class QiuXiaoCeTeamStanding
    {
        public int rank { get; set; }
        public string team_name { get; set; }
        public int points { get; set; }
        public int matches_played { get; set; }
        public int wins { get; set; }
        public int draws { get; set; }
        public int losses { get; set; }
        public int goals_for { get; set; }
        public int goals_against { get; set; }
        public int goals_diff { get; set; }
    }
}

