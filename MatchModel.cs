namespace SporteryForFun
{
    public class MatchModel
    {
        public string MatchId { get; set; }
        public string MatchNum { get; set; }
        public string LeagueAbbName { get; set; }
        public string LeagueAllName { get; set; }
        public string BackColor { get; set; }
        public string MatchTime { get; set; }
        public string MatchDate { get; set; }
        public string HomeTeam { get; set; }
        public string HomeRank { get; set; }
        public string AwayTeam { get; set; }
        public string AwayRank { get; set; }

        // 胜平负
        public string HadWin { get; set; }
        public string HadDraw { get; set; }
        public string HadLose { get; set; }

        // 让球胜平负
        public string GoalLine { get; set; } // 让球数，如 -1
        public string HhadWin { get; set; }
        public string HhadDraw { get; set; }
        public string HhadLose { get; set; }
    }
}