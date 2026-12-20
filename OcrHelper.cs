namespace SporteryForFun;

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;

// 在线 OCR 辅助类：调用「百度智能云 · 通用文字识别（标准含位置版）」识别图片文字。
// 对外接口（Initialize / RecognizeText）与本地 PaddleOCR 版保持完全一致，
// 因此主窗体的调用点 ImportHistoryFromImage 无需任何改动，仅替换本文件即可完成改造。
// 返回的文本仍按「先按 Y 坐标聚成行、行内再按 X 从左到右拼接」重建，
// 与原有 OcrRecordParser 的正则解析格式完全兼容。
public class OcrHelper
{
    // ===================== 百度智能云配置 =====================
    // 在 https://console.bce.baidu.com/ 开通「文字识别」并创建应用后获得 API Key / Secret Key。
    // 出于安全考虑，优先从环境变量读取；也可直接填写下方常量，但不建议把密钥提交进代码仓库。
    private static readonly string ApiKey =
        Environment.GetEnvironmentVariable("BAIDU_OCR_AK") ?? "ByjyHpGlJuj17XrrNn1UGv5I";
    private static readonly string SecretKey =
        Environment.GetEnvironmentVariable("BAIDU_OCR_SK") ?? "QvV812ePCMcqA3DDiHTvFdPKoaUSJph5";

    // 取 token 接口与识别接口地址（general = 通用文字识别·标准含位置版，会返回文字坐标）。
    private const string TokenUrl = "https://aip.baidubce.com/oauth/2.0/token";
    private const string GeneralOcrUrl = "https://aip.baidubce.com/rest/2.0/ocr/v1/general";

    // 复用同一个 HttpClient，避免频繁创建导致连接耗尽。
    private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

    // access_token 缓存：有效期约 30 天，到期或失效时自动重新获取。
    private static string _accessToken = "";
    private static DateTime _tokenExpireAt = DateTime.MinValue;
    private static readonly object _tokenLock = new object();

    // 百度接口限制：图片 base64 后再 urlencode 不超过 4M，最长边不超过 4096px。
    private const int MaxImageEdge = 4000;
    // 原始文件超过该体积时先缩放重编码，避免 base64 + urlencode 后触顶接口上限。
    private const long MaxRawBytes = 2 * 1024 * 1024;

    /// <summary>
    /// 初始化（在线版无需加载本地引擎；这里只预热一次 access_token，失败静默）。
    /// </summary>
    public static void Initialize()
    {
        try { EnsureAccessToken(); } catch { /* 忽略：真正识别时会再取一次 */ }
    }

    /// <summary>
    /// 识别图片并返回按行分割的文本列表（与本地版签名一致，调用方无需改动）。
    /// </summary>
    /// <param name="imagePath">图片的完整路径</param>
    /// <returns>识别出的每一行文本</returns>
    public static string RecognizeText(string imagePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return string.Empty;

            string imageBase64 = BuildImageBase64(imagePath);
            if (string.IsNullOrEmpty(imageBase64)) return string.Empty;

            string json = RequestOcr(imageBase64);
            return RebuildTextFromBaiduJson(json);
        }
        catch (Exception ex)
        {
            // 实际项目中建议记录日志
            Console.WriteLine($"OCR识别失败: {ex.Message}");
            return string.Empty;
        }
    }

    /// <summary>
    /// 调用百度 OCR 接口；遇到 token 失效（error_code 110/111）时自动重新取 token 并重试一次。
    /// </summary>
    private static string RequestOcr(string imageBase64)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            string token = EnsureAccessToken();
            if (string.IsNullOrEmpty(token)) return string.Empty;

            var fields = new Dictionary<string, string>
            {
                ["image"] = imageBase64,
                ["language_type"] = "CHN_ENG",
                ["detect_direction"] = "true",
                ["detect_language"] = "false",
                ["probability"] = "false"
            };

            using var content = new FormUrlEncodedContent(fields);
            using var resp = _http.PostAsync(GeneralOcrUrl + "?access_token=" + token, content)
                                  .GetAwaiter().GetResult();
            string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

            if (TryReadErrorCode(json, out int code))
            {
                if (code == 110 || code == 111) // access_token 失效 / 过期
                {
                    ResetAccessToken();
                    continue;
                }
                Console.WriteLine($"OCR接口返回错误: {code} {json}");
                return string.Empty;
            }
            return json;
        }
        return string.Empty;
    }

    /// <summary>
    /// 读取返回体中的 error_code；返回 true 表示这是一次错误响应（code 非 0）。
    /// </summary>
    private static bool TryReadErrorCode(string json, out int code)
    {
        code = 0;
        if (string.IsNullOrEmpty(json)) { code = -1; return true; }

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("error_code", out var e) && e.ValueKind == JsonValueKind.Number)
        {
            code = e.GetInt32();
            return code != 0;
        }
        return false;
    }

    /// <summary>
    /// 获取并缓存 access_token；过期或未获取时重新请求一次。
    /// </summary>
    private static string EnsureAccessToken()
    {
        lock (_tokenLock)
        {
            if (!string.IsNullOrEmpty(_accessToken) && DateTime.Now < _tokenExpireAt)
                return _accessToken;

            if (string.IsNullOrEmpty(ApiKey) || string.IsNullOrEmpty(SecretKey))
            {
                Console.WriteLine("未配置百度 OCR 的 API Key / Secret Key，请在环境变量 BAIDU_OCR_AK / BAIDU_OCR_SK 中设置。");
                return "";
            }

            try
            {
                string url = TokenUrl
                    + "?grant_type=client_credentials"
                    + "&client_id=" + Uri.EscapeDataString(ApiKey)
                    + "&client_secret=" + Uri.EscapeDataString(SecretKey);

                using var resp = _http.GetAsync(url).GetAwaiter().GetResult();
                string json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("access_token", out var t))
                {
                    _accessToken = t.GetString() ?? "";
                    int expiresIn = doc.RootElement.TryGetProperty("expires_in", out var ei)
                        && ei.ValueKind == JsonValueKind.Number ? ei.GetInt32() : 2592000;
                    // 提前 1 天过期，避免边界时刻失效。
                    _tokenExpireAt = DateTime.Now.AddSeconds(Math.Max(60, expiresIn - 86400));
                    return _accessToken;
                }
                Console.WriteLine($"获取 access_token 失败: {json}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取 access_token 异常: {ex.Message}");
            }
            return "";
        }
    }

    /// <summary>
    /// 清空 token 缓存，供失效后重新获取。
    /// </summary>
    private static void ResetAccessToken()
    {
        lock (_tokenLock)
        {
            _accessToken = "";
            _tokenExpireAt = DateTime.MinValue;
        }
    }

    /// <summary>
    /// 读取图片并转为 base64；体积或边长超限时先等比缩放并转 JPEG，压到接口允许范围内。
    /// </summary>
    private static string BuildImageBase64(string imagePath)
    {
        byte[] raw = File.ReadAllBytes(imagePath);
        if (raw.Length <= MaxRawBytes) return Convert.ToBase64String(raw);

        using var src = new Bitmap(imagePath);
        int maxEdge = Math.Max(src.Width, src.Height);
        double scale = maxEdge > MaxImageEdge ? (double)MaxImageEdge / maxEdge : 1.0;

        int newW = Math.Max(1, (int)(src.Width * scale));
        int newH = Math.Max(1, (int)(src.Height * scale));

        using var dst = new Bitmap(newW, newH);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, 0, 0, newW, newH);
        }

        using var ms = new MemoryStream();
        dst.Save(ms, ImageFormat.Jpeg);
        return Convert.ToBase64String(ms.ToArray());
    }

    /// <summary>
    /// 解析百度返回的 words_result（每项含 words 与 location），重建标准文本格式。
    /// </summary>
    private static string RebuildTextFromBaiduJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return string.Empty;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("words_result", out var arr)
            || arr.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var blocks = new List<OcrTextBlock>();
        foreach (var item in arr.EnumerateArray())
        {
            string text = item.TryGetProperty("words", out var w) ? w.GetString() : null;
            if (string.IsNullOrWhiteSpace(text)) continue;

            int left = 0, top = 0, width = 0, height = 0;
            if (item.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Object)
            {
                if (loc.TryGetProperty("left", out var l) && l.ValueKind == JsonValueKind.Number) left = l.GetInt32();
                if (loc.TryGetProperty("top", out var tp) && tp.ValueKind == JsonValueKind.Number) top = tp.GetInt32();
                if (loc.TryGetProperty("width", out var wd) && wd.ValueKind == JsonValueKind.Number) width = wd.GetInt32();
                if (loc.TryGetProperty("height", out var ht) && ht.ValueKind == JsonValueKind.Number) height = ht.GetInt32();
            }

            // 用矩形框的四个顶点构造 BoxPoints，与原有「平均求中心点」的重建逻辑无缝衔接。
            blocks.Add(new OcrTextBlock
            {
                Text = text,
                BoxPoints = new List<OcrBoxPoint>
                {
                    new OcrBoxPoint { X = left,         Y = top },
                    new OcrBoxPoint { X = left + width,  Y = top },
                    new OcrBoxPoint { X = left + width,  Y = top + height },
                    new OcrBoxPoint { X = left,          Y = top + height }
                }
            });
        }
        return RebuildTextFromBlocks(blocks);
    }

    /// <summary>
    /// 解析带坐标的文字块，重建标准文本格式。
    /// </summary>
    private static string RebuildTextFromBlocks(List<OcrTextBlock> blocks)
    {
        if (blocks == null || blocks.Count == 0) return "";

        // 1. 预处理：计算每个块的 Y 中心点和 X 中心点
        var parsedBlocks = blocks
            .Where(b => b.BoxPoints != null && b.BoxPoints.Count >= 4 && !string.IsNullOrWhiteSpace(b.Text))
            .Select(b => new
            {
                Text = b.Text.Trim(),
                CenterY = b.BoxPoints.Average(p => p.Y),
                CenterX = b.BoxPoints.Average(p => p.X)
            })
            // 过滤掉一些极短的、无意义的噪点（比如只有1个点的标点）
            .Where(b => b.Text.Length > 0)
            .OrderBy(b => b.CenterY) // 先按 Y 坐标全局排序
            .ToList();

        // 2. 行聚类：将 Y 坐标相近的块归为同一行（阈值设为 15 像素）
        var lines = new List<List<dynamic>>();
        List<dynamic> currentLine = new List<dynamic>();
        double currentY = -100;

        foreach (var block in parsedBlocks)
        {
            if (Math.Abs(block.CenterY - currentY) <= 15)
            {
                // 属于同一行
                currentLine.Add(block);
            }
            else
            {
                // 开启新的一行
                if (currentLine.Count > 0)
                {
                    lines.Add(currentLine);
                }
                currentLine = new List<dynamic> { block };
                currentY = block.CenterY;
            }
        }
        if (currentLine.Count > 0) lines.Add(currentLine);

        // 3. 行内排序与拼接：每一行内按 X 坐标从左到右排序
        List<string> formattedLines = new List<string>();
        foreach (var line in lines)
        {
            var sortedLine = line.OrderBy(b => b.CenterX).Select(b => (string)b.Text).ToList();

            // 将同一行的碎片文本用空格拼接起来（如 "胜" 和 "1.71" 拼成 "胜 1.71"）
            string lineText = string.Join(" ", sortedLine);

            // 说明：截图里"已选中"的项底色是红色，而 OCR 提取不出颜色，
            // 因此这里不做星号标记，由用户在纠错窗口里自行补 * 号（见 OcrRecordParser 的正则）。
            formattedLines.Add(lineText);
        }

        // 4. 返回最终拼好的纯文本
        return string.Join("\n", formattedLines);
    }
}

public class OcrBoxPoint
{
    public double X { get; set; }
    public double Y { get; set; }
}

public class OcrTextBlock
{
    public List<OcrBoxPoint>? BoxPoints { get; set; }
    public double Score { get; set; }
    public string? Text { get; set; }
}
