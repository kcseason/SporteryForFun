namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    // ============ 球小策（qiuxiaoce）基础数据 JSON 实体模型 ============
    // 接口基址：https://www.qiuxiaoce.com/wp-json/abv2-creator/v1
    // 本文件覆盖三类「基础数据」的返回结构：
    //   · 积分榜   GET /standings?league={联赛ID}
    //   · 联赛列表 GET /leagues?q={关键词}
    //   · 球队搜索 GET /teams?q={关键词}
    // 说明：这三类接口属于免密钥接口（不配 Key 也可调用，配了 Key 同样可用）。
    //       字段名与官方返回一致；反序列化统一使用 PropertyNameCaseInsensitive，
    //       因此 "league_id" 与 "League_id"、"data" 与 "Data" 均可正常匹配，大小写差异不影响取值。
    // 字段取自官方接口的真实返回（2026-12 实测）：
    //   /standings → {success, league{...}, season, count, data[{rank,team_id,team_name,team_logo,
    //                 points,matches_played,wins,draws,losses,goals_for,goals_against,goals_diff}]}

    /// <summary>容错字符串转换器：JSON 里是字符串、数字或布尔都能读成 string。</summary>
    public class FlexibleStringConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using (var doc = JsonDocument.ParseValue(ref reader))
            {
                var e = doc.RootElement;
                switch (e.ValueKind)
                {
                    case JsonValueKind.String: return e.GetString();
                    case JsonValueKind.Null: return null;
                    default: return e.GetRawText();
                }
            }
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            if (value == null) writer.WriteNullValue();
            else writer.WriteStringValue(value);
        }
    }

    /// <summary>容错布尔转换器：true/false、字符串 "true"/"false"、数字 1/0 都能读成 bool。</summary>
    public class FlexibleBoolConverter : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.True: return true;
                case JsonTokenType.False: return false;
                case JsonTokenType.Number:
                    if (reader.TryGetInt64(out long l)) return l != 0;
                    if (reader.TryGetDouble(out double d)) return d != 0;
                    return false;
                case JsonTokenType.String:
                    string s = reader.GetString();
                    if (string.IsNullOrWhiteSpace(s)) return false;
                    s = s.Trim();
                    return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
                default:
                    return false;
            }
        }

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options)
        {
            writer.WriteBooleanValue(value);
        }
    }

    /// <summary>积分榜响应：GET /standings?league={联赛ID}</summary>
    public class QiuXiaoCeStandingsResponse
    {
        public bool success { get; set; }

        /// <summary>联赛信息块（league_id / name_zh / name_en / type / country / logo_url）。</summary>
        public QiuXiaoCeLeagueInfo league { get; set; }

        /// <summary>赛季；官方返回可能是数字（如 2026）或字符串（如 "2026"），用容错转换器统一读成字符串。</summary>
        [JsonConverter(typeof(FlexibleStringConverter))]
        public string season { get; set; }

        /// <summary>本页行数。</summary>
        public int count { get; set; }

        public List<QiuXiaoCeTeamStanding> data { get; set; } = new List<QiuXiaoCeTeamStanding>();
    }

    /// <summary>联赛信息：/standings 的 league 块与 /leagues 列表条目同结构。</summary>
    public class QiuXiaoCeLeagueInfo
    {
        public int league_id { get; set; }
        public string name_zh { get; set; }
        public string name_en { get; set; }
        /// <summary>联赛类型：League（联赛）/ Cup（杯赛）。</summary>
        public string type { get; set; }
        public string country { get; set; }
        public string logo_url { get; set; }
    }

    /// <summary>积分榜单行（排名 / 场次 / 胜平负 / 进失球 / 净胜球 / 积分）。</summary>
    public class QiuXiaoCeTeamStanding
    {
        public int rank { get; set; }
        public int team_id { get; set; }
        public string team_name { get; set; }
        public string team_logo { get; set; }
        public int points { get; set; }
        public int matches_played { get; set; }
        public int wins { get; set; }
        public int draws { get; set; }
        public int losses { get; set; }
        public int goals_for { get; set; }
        public int goals_against { get; set; }
        public int goals_diff { get; set; }
    }

    /// <summary>联赛列表 / 搜索响应：GET /leagues?q={关键词}。</summary>
    public class QiuXiaoCeLeagueResponse
    {
        public bool success { get; set; }

        /// <summary>联赛条目集合（官方 JSON 键名为 data，此处沿用既有属性名 Data）。</summary>
        public List<QiuXiaoCeLeagueItem>? Data { get; set; }
    }

    /// <summary>联赛条目。</summary>
    public class QiuXiaoCeLeagueItem
    {
        public int League_id { get; set; }
        public string Name_zh { get; set; }
        public string Name_en { get; set; }
        public string Type { get; set; }
        public string Country { get; set; }
        public string Logo_url { get; set; }
    }
}
