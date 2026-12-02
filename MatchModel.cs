using System.Collections.Generic;

public class MatchModel
{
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

    // 胜平负
    public string HadWin { get; set; }
    public string HadDraw { get; set; }
    public string HadLose { get; set; }

    // 让球胜平负
    public string GoalLine { get; set; }
    public string HhadWin { get; set; }
    public string HhadDraw { get; set; }
    public string HhadLose { get; set; }

    // 【修改】区分 HAD 和 HHAD 是否支持单关
    public bool HadIsSingle { get; set; }
    public bool HhadIsSingle { get; set; }

    // 存储用户在当前场次选中的项（多选）
    public List<string> SelectedHad { get; set; } = new List<string>();
    public List<string> SelectedHhad { get; set; } = new List<string>();

    // 辅助方法：根据选项编码获取具体赔率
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

    // 辅助方法：根据选项编码获取让球赔率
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
}