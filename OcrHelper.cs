namespace SporteryForFun;

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// 在线 OCR 辅助类：调用「百度智能云 · 通用文字识别（高精度含位置版）」识别图片文字。
// 对外接口（Initialize / RecognizeText）与本地 PaddleOCR 版保持完全一致，
// 因此主窗体的调用点 ImportHistoryFromImage 无需任何改动，仅替换本文件即可完成改造。
// 返回的文本仍按「先按 Y 坐标聚成行、行内再按 X 从左到右拼接」重建，
// 与原有 OcrRecordParser 的正则解析格式完全兼容。
//
// 背景色标记（本次新增）：
// 百度接口只返回文字与坐标、不返回颜色，因此这里拿文字块坐标回到「实际提交给接口的
// 那张图」上采样背景主色；若某块底色为红色或灰色（即竞彩里"已选中"的赔率单元格），
// 就在该数字前加一个 * 前缀，输出形如 "负 *1.72"。OcrRecordParser 的
// 「胜/平/负」与「让胜/让平/让负」两组正则均已支持该星号，会据此填充选中状态。
public class OcrHelper
{
    // ===================== 百度智能云配置 =====================
    // 在 https://console.bce.baidu.com/ 开通「文字识别」并创建应用后获得 API Key / Secret Key。
    // 出于安全考虑，优先从环境变量读取；也可直接填写下方常量，但不建议把密钥提交进代码仓库。
    private static readonly string ApiKey =
        Environment.GetEnvironmentVariable("BAIDU_OCR_AK") ?? "ByjyHpGlJuj17XrrNn1UGv5I";
    private static readonly string SecretKey =
        Environment.GetEnvironmentVariable("BAIDU_OCR_SK") ?? "QvV812ePCMcqA3DDiHTvFdPKoaUSJph5";

    // 取 token 接口与识别接口地址。
    // accurate = 通用文字识别（高精度含位置版）：返回每个字/词的位置坐标，对细小符号（如正负号）召回更好。
    private const string TokenUrl = "https://aip.baidubce.com/oauth/2.0/token";
    private const string GeneralOcrUrl = "https://aip.baidubce.com/rest/2.0/ocr/v1/accurate";

    // 复用同一个 HttpClient（开启 gzip/deflate 自动解压），避免频繁创建导致连接耗尽。
    private static readonly HttpClient _http = new HttpClient(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.GZip
                               | System.Net.DecompressionMethods.Deflate
    })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    // access_token 缓存：有效期约 30 天，到期或失效时自动重新获取。
    private static string _accessToken = "";
    private static DateTime _tokenExpireAt = DateTime.MinValue;
    private static readonly object _tokenLock = new object();

    // 接口限制：图片最长边不超过 4096px，base64 再 urlencode 后不超过 4M。
    private const int MaxImageEdge = 4000;
    // 过小的图片先放大再识别：负号、小数点等细笔画在放大后才不会被检测框吞掉。
    private const int MinImageEdge = 1600;
    // 重编码后的原始字节超过该体积时退回高质量 JPEG，避免触顶接口上限。
    private const long MaxRawBytes = 2 * 1024 * 1024;

    // 行聚类的最小像素阈值；实际阈值取「本行文字高度 × 0.5」与它的较大值，
    // 这样放大后的图片不会把同一行拆成多行，小图也不会把两行粘在一起。
    private const double MinLineThreshold = 12.0;
    // 行内相邻两块的空档超过「字高 × 该比例」时才补空格，否则紧贴，
    // 从而让 "-" 与被识别出的 "2" 粘成 "-2"，而不是 "- 2"。
    private const double SpaceGapRatio = 0.45;

    // ===================== 背景色（红/灰底）标记相关常量 =====================
    // 是否启用「红/灰底单元格上的赔率数字前加 *」这一特性；如需彻底关闭改为 false 即可。
    private const bool EnableBackgroundStarMark = true;
    // 加在赔率数字前的标记。
    private const string StarPrefix = "*";
    // 红色判定：红色分量相对绿、蓝中较大者的领先幅度（0-255）。
    // 竞彩选中格约为 (230,40,45)，领先 185，远超阈值；纯白/浅灰底差值接近 0，不会被误判。
    private const int RedDominance = 45;
    // 红色判定的最低红分量：避免深色（近黑）被当作红。
    private const int RedMinValue = 110;
    // 灰色判定：三通道极差上限（越小越"中性"，即不含明显色相）。
    private const int GrayChannelSpread = 28;
    // 灰色判定的亮度下限：低于此值视为黑/深色（文字笔画），不算灰底。
    private const int GrayMinLuminance = 105;
    // 灰色判定的亮度上限：高于此值视为白色底（普通未选中单元格），不算灰底。
    // 白底经 JPEG 压缩后通常仍在 245 以上，因此 236 这个上限不会把白底误判为灰底。
    private const int GrayMaxLuminance = 236;
    // 采样区域向外扩展的像素：按文字块高度的比例计算，并受下面两处上下限约束。
    private const double SamplePaddingRatio = 0.5;
    private const int SamplePaddingMin = 3;
    private const int SamplePaddingMax = 14;
    // 单个文字块的采样点数上限：超过则跳步采样，保证整体速度。
    private const int SamplePointBudget = 2600;

    /// <summary>
    /// 初始化（在线版无需加载本地引擎；这里只预热一次 access_token，失败静默）。
    /// </summary>
    public static void Initialize()
    {
        try { EnsureAccessToken(); } catch { /* 忽略：真正识别时会再取一次 */ }
    }

    /// <summary>
    /// 识别图片并返回按行分割的文本列表（与本地版签名一致，调用方无需改动）。
    /// 红/灰底单元格上的赔率数字会被加上 * 前缀。
    /// </summary>
    /// <param name="imagePath">图片的完整路径</param>
    /// <returns>识别出的整段文本（换行分隔）</returns>
    public static string RecognizeText(string imagePath)
    {
        Bitmap? sampleImage = null;
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return string.Empty;

            // sampleImage 就是实际提交给接口的那张位图，坐标与接口返回的 location 完全对应，
            // 必须用它（而不是原始文件）来采样颜色，否则缩小过的图会整体错位。
            string imageBase64 = BuildImageBase64(imagePath, out sampleImage);
            if (string.IsNullOrEmpty(imageBase64)) return string.Empty;

            string json = RequestOcr(imageBase64);
            return RebuildTextFromBaiduJson(json, sampleImage);
        }
        catch (Exception ex)
        {
            // 实际项目中建议记录日志
            Console.WriteLine($"OCR识别失败: {ex.Message}");
            return string.Empty;
        }
        finally
        {
            sampleImage?.Dispose();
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
                ["recognize_granularity"] = "small",   // 单字符定位，保住负数号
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
    /// 读取图片并转为 base64：过小的图片先放大、过大的先缩小，均以 PNG 无损编码，
    /// PNG 体积超限时再退回高质量 JPEG，保证正负号、小数点等细笔画不被压糊或漏检。
    /// 同时通过 out 参数交回「实际提交的那张位图」的克隆，供采样文字块背景色使用。
    /// </summary>
    private static string BuildImageBase64(string imagePath, out Bitmap? sampleImage)
    {
        sampleImage = null;
        byte[] raw = File.ReadAllBytes(imagePath);

        using var srcStream = new MemoryStream(raw);
        using var src = new Bitmap(srcStream);
        int maxEdge = Math.Max(src.Width, src.Height);

        // 目标缩放比：超大缩小守住边长上限，过小放大提升细符号召回。
        double scale = 1.0;
        if (maxEdge > MaxImageEdge) scale = (double)MaxImageEdge / maxEdge;
        else if (maxEdge < MinImageEdge) scale = (double)MinImageEdge / maxEdge;

        bool needScale = Math.Abs(scale - 1.0) > 0.001;
        bool needReencode = needScale || raw.Length > MaxRawBytes;

        // 尺寸达标且体积未超限：直接用原图字节，避免二次编码带来的损失
        if (!needReencode)
        {
            // 取色图与原图同尺寸，坐标与接口返回一致
            sampleImage = new Bitmap(src);
            return Convert.ToBase64String(raw);
        }

        Bitmap working = src;
        Bitmap? scaled = null;
        try
        {
            if (needScale)
            {
                int newW = Math.Max(1, (int)Math.Round(src.Width * scale));
                int newH = Math.Max(1, (int)Math.Round(src.Height * scale));
                scaled = new Bitmap(newW, newH);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(src, 0, 0, newW, newH);
                }
                working = scaled;
            }

            // 优先 PNG：无损，保住负号、小数点等细笔画
            using (var msPng = new MemoryStream())
            {
                working.Save(msPng, ImageFormat.Png);
                if (msPng.Length <= MaxRawBytes)
                {
                    sampleImage = new Bitmap(working);
                    return Convert.ToBase64String(msPng.ToArray());
                }
            }

            // PNG 过大时退回高质量 JPEG，兼顾体积与清晰度
            using (var msJpg = new MemoryStream())
            {
                SaveJpeg(working, msJpg, 95L);
                if (msJpg.Length <= MaxRawBytes)
                {
                    sampleImage = new Bitmap(working);
                    return Convert.ToBase64String(msJpg.ToArray());
                }
            }

            // 仍超限：再等比缩小一次重编码，确保落到接口允许的体积内
            int smallW = Math.Max(1, (int)(working.Width * 0.75));
            int smallH = Math.Max(1, (int)(working.Height * 0.75));
            using var smaller = new Bitmap(smallW, smallH);
            using (var g = Graphics.FromImage(smaller))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(working, 0, 0, smallW, smallH);
            }
            using var msJpg2 = new MemoryStream();
            SaveJpeg(smaller, msJpg2, 90L);
            // 提交的是 smaller，取色图也必须用它，保证坐标一致
            sampleImage = new Bitmap(smaller);
            return Convert.ToBase64String(msJpg2.ToArray());
        }
        finally
        {
            scaled?.Dispose();
        }
    }

    /// <summary>
    /// 以指定质量把位图编码为 JPEG（Bitmap.Save 到流无法直接指定质量，需借助编码器参数）。
    /// </summary>
    private static void SaveJpeg(Bitmap bmp, Stream target, long quality)
    {
        ImageCodecInfo? jpeg = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
        if (jpeg == null)
        {
            bmp.Save(target, ImageFormat.Jpeg);
            return;
        }

        using var parameters = new EncoderParameters(1);
        using var qualityParam = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        parameters.Param[0] = qualityParam;
        bmp.Save(target, jpeg, parameters);
    }

    /// <summary>
    /// 解析百度返回的 words_result 重建标准文本。开启 recognize_granularity=small 后，
    /// 每个文字块还会带 chars（单字符位置），优先按单字符展开，负号不会被整块合并时吞掉；
    /// 同时按每个字/词的坐标采样背景色，红底或灰底会带上待加星号的标记。
    /// </summary>
    private static string RebuildTextFromBaiduJson(string json, Bitmap? sampleImage)
    {
        if (string.IsNullOrEmpty(json)) return string.Empty;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("words_result", out var arr)
            || arr.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var blocks = new List<OcrTextBlock>();
        foreach (var item in arr.EnumerateArray())
        {
            // 单字符粒度优先：逐字定位，符号不会被合并丢弃，颜色也按每个字自己的框采样
            if (item.TryGetProperty("chars", out var chars)
                && chars.ValueKind == JsonValueKind.Array
                && chars.GetArrayLength() > 0)
            {
                bool added = false;
                foreach (var ch in chars.EnumerateArray())
                {
                    string? ct = ch.TryGetProperty("char", out var cv) && cv.ValueKind == JsonValueKind.String
                        ? cv.GetString() : null;
                    if (string.IsNullOrEmpty(ct)) continue;
                    if (!TryReadLocation(ch, out int cl, out int ctp, out int cwd, out int cht)) continue;
                    blocks.Add(MakeBlock(ct!, cl, ctp, cwd, cht,
                        IsRedOrGrayBackground(sampleImage, cl, ctp, cwd, cht)));
                    added = true;
                }
                if (added) continue;
            }

            // 无单字符数据时退回整块文字
            string? text = item.TryGetProperty("words", out var wd) ? wd.GetString() : null;
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!TryReadLocation(item, out int left, out int top, out int width, out int height)) continue;
            blocks.Add(MakeBlock(text!, left, top, width, height,
                IsRedOrGrayBackground(sampleImage, left, top, width, height)));
        }
        return RebuildTextFromBlocks(blocks);
    }

    /// <summary>
    /// 用文字块坐标在「实际提交的那张图」上采样背景主色，判断该块是否位于红底或灰底单元格上。
    /// 接口不返回颜色，这一步等价于把识别结果与本地像素做一次对齐比对。
    /// </summary>
    private static bool IsRedOrGrayBackground(Bitmap? bmp, int left, int top, int width, int height)
    {
        if (!EnableBackgroundStarMark || bmp == null) return false;

        Color bg = SampleBackgroundColor(bmp, left, top, width, height);
        return IsRedBackground(bg) || IsGrayBackground(bg);
    }

    /// <summary>
    /// 采样文字块周围区域，取出现次数最多的颜色作为「背景色」。
    /// 用众数而非平均值：文字笔画与单元格边框都只占少数像素，不会左右结果。
    /// </summary>
    private static Color SampleBackgroundColor(Bitmap bmp, int left, int top, int width, int height)
    {
        // 向外扩展一圈，让背景像素在采样区里占多数（文字本体只占中间）
        int pad = (int)Math.Round(Math.Max(1, height) * SamplePaddingRatio);
        if (pad < SamplePaddingMin) pad = SamplePaddingMin;
        if (pad > SamplePaddingMax) pad = SamplePaddingMax;

        int x0 = Math.Max(0, left - pad);
        int y0 = Math.Max(0, top - pad);
        int x1 = Math.Min(bmp.Width, left + Math.Max(1, width) + pad);
        int y1 = Math.Min(bmp.Height, top + Math.Max(1, height) + pad);
        if (x1 <= x0 || y1 <= y0) return Color.White;

        // 采样点过多时跳步，控制耗时
        int area = (x1 - x0) * (y1 - y0);
        int step = 1;
        while (area / (step * step) > SamplePointBudget) step++;

        // 每个通道压到 16 级做直方图，抵消 JPEG 压缩带来的细微抖动
        var buckets = new Dictionary<int, int>();
        int bestKey = 0, bestCount = 0;
        for (int y = y0; y < y1; y += step)
        {
            for (int x = x0; x < x1; x += step)
            {
                Color c = bmp.GetPixel(x, y);
                int key = ((c.R >> 4) << 8) | ((c.G >> 4) << 4) | (c.B >> 4);
                buckets.TryGetValue(key, out int n);
                n++;
                buckets[key] = n;
                if (n > bestCount) { bestCount = n; bestKey = key; }
            }
        }
        if (bestCount == 0) return Color.White;

        // 还原为该色阶区间的中间值
        int r = (((bestKey >> 8) & 0xF) << 4) | 0x08;
        int g = (((bestKey >> 4) & 0xF) << 4) | 0x08;
        int b = ((bestKey & 0xF) << 4) | 0x08;
        return Color.FromArgb(r, g, b);
    }

    /// <summary>
    /// 是否红色底：红色分量明显高于绿、蓝（竞彩里“已选中”的赔率单元格）。
    /// </summary>
    private static bool IsRedBackground(Color c)
    {
        int other = Math.Max(c.G, c.B);
        return c.R >= RedMinValue && (c.R - other) >= RedDominance;
    }

    /// <summary>
    /// 是否灰色底：三通道接近中性（无色相），且亮度落在“非白、非黑”的区间。
    /// 纯白底亮度高于上限、深色文字亮度低于下限，都不会被算作灰底。
    /// </summary>
    private static bool IsGrayBackground(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B));
        int min = Math.Min(c.R, Math.Min(c.G, c.B));
        if (max - min > GrayChannelSpread) return false;
        int lum = (c.R + c.G + c.B) / 3;
        return lum >= GrayMinLuminance && lum <= GrayMaxLuminance;
    }

    /// <summary>
    /// 读取节点里的 location（left/top/width/height）。
    /// </summary>
    private static bool TryReadLocation(JsonElement node, out int left, out int top, out int width, out int height)
    {
        left = top = width = height = 0;
        if (!node.TryGetProperty("location", out var loc) || loc.ValueKind != JsonValueKind.Object)
            return false;
        left = GetInt(loc, "left");
        top = GetInt(loc, "top");
        width = GetInt(loc, "width");
        height = GetInt(loc, "height");
        return true;
    }

    /// <summary>
    /// 读取节点里指定名称的整型值，缺失时返回 0。
    /// </summary>
    private static int GetInt(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32() : 0;
    }

    /// <summary>
    /// 用矩形框的四个顶点构造文字块，与原有「平均求中心点」的重建逻辑无缝衔接。
    /// starMark 标记该块底色是否为红/灰，供后续在赔率数字前补 *。
    /// </summary>
    private static OcrTextBlock MakeBlock(string text, int left, int top, int width, int height, bool starMark)
    {
        return new OcrTextBlock
        {
            Text = text,
            StarMark = starMark,
            BoxPoints = new List<OcrBoxPoint>
            {
                new OcrBoxPoint { X = left,         Y = top },
                new OcrBoxPoint { X = left + width, Y = top },
                new OcrBoxPoint { X = left + width, Y = top + height },
                new OcrBoxPoint { X = left,         Y = top + height }
            }
        };
    }

    /// <summary>
    /// 解析带坐标的文字块，重建标准文本格式（按行聚类 + 行内按 X 拼接），
    /// 并对红/灰底单元格上的赔率数字补 * 前缀。
    /// </summary>
    private static string RebuildTextFromBlocks(List<OcrTextBlock> blocks)
    {
        if (blocks == null || blocks.Count == 0) return "";

        // 1. 预处理：算出每个块的文本、中心点、左右边界与高度
        var parsedBlocks = blocks
            .Where(b => b.BoxPoints != null && b.BoxPoints.Count >= 4 && !string.IsNullOrWhiteSpace(b.Text))
            .Select(b => new ParsedBlock
            {
                Text = b.Text!.Trim(),
                Star = b.StarMark,
                CenterY = b.BoxPoints!.Average(p => p.Y),
                CenterX = b.BoxPoints!.Average(p => p.X),
                Left = b.BoxPoints!.Min(p => p.X),
                Right = b.BoxPoints!.Max(p => p.X),
                Height = b.BoxPoints!.Max(p => p.Y) - b.BoxPoints!.Min(p => p.Y)
            })
            // 过滤掉一些极短的、无意义的噪点（比如只有1个点的标点）
            .Where(b => b.Text.Length > 0)
            .OrderBy(b => b.CenterY) // 先按 Y 坐标全局排序
            .ToList();

        if (parsedBlocks.Count == 0) return "";

        // 2. 行聚类：阈值取「当前行高 × 0.5」与最小阈值的较大者，
        //    随图片分辨率自适应，放大后的同一行不会被拆开。
        var lines = new List<List<ParsedBlock>>();
        var currentLine = new List<ParsedBlock>();
        double currentY = 0;
        double currentHeight = 0;

        foreach (var block in parsedBlocks)
        {
            double threshold = Math.Max(MinLineThreshold, currentHeight * 0.5);
            if (currentLine.Count > 0 && Math.Abs(block.CenterY - currentY) <= threshold)
            {
                // 属于同一行
                currentLine.Add(block);
                if (block.Height > currentHeight) currentHeight = block.Height;
            }
            else
            {
                // 开启新的一行
                if (currentLine.Count > 0) lines.Add(currentLine);
                currentLine = new List<ParsedBlock> { block };
                currentY = block.CenterY;
                currentHeight = block.Height;
            }
        }
        if (currentLine.Count > 0) lines.Add(currentLine);

        // 全图是否存在「赔率关键词行」（含 胜/平/负，让胜/让平/让负亦包含）。
        // 正常情况下只有这类行才可能带星号；若一行都没有（极端漏识），退化为按小数点识别赔率行。
        bool anyKeywordLine = lines.Any(ln => ln.Any(b => ContainsOddsKeyword(b.Text)));

        // 3. 行内排序与拼接：按 X 从左到右，只有间距足够大才补空格
        var formattedLines = new List<string>();
        foreach (var line in lines)
        {
            // 星号只允许出现在「赔率行」上：优先按行内是否含 胜/平/负 判定；
            // 仅当全图未识别到任何赔率关键词时，才用小数点兜底（赔率必为小数）。
            // 票头「预计 09-30 10:00 开奖」这类时间是整数、比赛时间是 9/30 斜杠、
            // 状态栏数字、场次编号与比分也都是整数，都不会被判为赔率行，不会误加 *。
            bool oddsLine = anyKeywordLine
                ? line.Any(b => ContainsOddsKeyword(b.Text))
                : line.Any(b => b.Text.Contains('.'));

            var ordered = line.OrderBy(b => b.Left).ToList();
            var sb = new StringBuilder();
            ParsedBlock? prev = null;
            bool prevNumeric = false;   // 前一块是不是数字串（决定星号只加在一个数字串的开头）
            // 本行是否已经出现过 胜/平/负 赔率关键词。让球徽标（0 / +1 / -1 / -2）位于行首、
            // 在第一个关键词之前，关键词之后的才是赔率数字，据此让让球数不加 *。
            bool seenOddsKeyword = false;
            foreach (var b in ordered)
            {
                string t = NormalizeSymbols(b.Text);
                if (t.Length == 0) continue;

                if (prev != null)
                {
                    // 空档大于「字高 × 比例」才补空格，否则紧贴，保住 "-2" 这类负数
                    double refHeight = Math.Max(1.0, Math.Max(prev.Height, b.Height));
                    if (b.Left - prev.Right > refHeight * SpaceGapRatio) sb.Append(' ');
                }

                // 红/灰底单元格上的赔率数字前补 *（仅限赔率行 oddsLine），并排除行首让球数：
                //   1) 只加在一个数字串的开头（"1.72" 被拆成多个字时不会变成 "*1.*7*2"）；
                //   2) 前一个字符是正负号时跳过，避免破坏 "+1"、"-2" 这类让球数；
                //   3) 本行尚未出现 胜/平/负 关键词时，行首的独立整数（含让球 0、+1、-1、-2）
                //      一律不加 *——它只可能是让球徽标，赔率数字一定排在某个关键词之后。
                bool numeric = IsNumericText(t);
                bool goalBadgeNumber = !seenOddsKeyword && numeric && !t.Contains('.');
                if (b.Star && oddsLine && numeric && !prevNumeric && !EndsWithSign(sb) && !goalBadgeNumber)
                    sb.Append(StarPrefix);

                sb.Append(t);
                // 注意用 IsNumericLike：单字符识别时 "1.72" 会被拆成 "1" "." "7" "2"，
                // 单独的 "." 不含数字，若用它判断会让星号重复加在 "2" 前面。
                prevNumeric = IsNumericLike(t);
                if (ContainsOddsKeyword(t)) seenOddsKeyword = true;
                prev = b;
            }

            // 整行再做一次符号归一：把拼接时可能补出的 "- 2" 收敛为 "-2"，
            // 避免负号与数字被空格拆开而被下游当成正数。星号为未知字符，会原样保留。
            formattedLines.Add(NormalizeSymbols(sb.ToString()));
        }

        // 4. 返回最终拼好的纯文本
        return string.Join("\n", formattedLines);
    }

    /// <summary>
    /// 该文字块是否含赔率关键词（胜 / 平 / 负，让胜 / 让平 / 让负亦包含）。
    /// 与小数点判断一起界定“赔率行”，避免票头开奖时间等非赔率数字被误加 *。
    /// </summary>
    private static bool ContainsOddsKeyword(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (char c in text)
        {
            if (c == '胜' || c == '平' || c == '负') return true;
        }
        return false;
    }

    /// <summary>
    /// 是否为“数字串”文本（仅由数字与小数点组成，且至少含一位数字）。
    /// 用于把星号精确地加在赔率数字前，而不是加在“胜/平/负”文字或让球数上。
    /// </summary>
    private static bool IsNumericText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        bool hasDigit = false;
        foreach (char c in text)
        {
            if (char.IsDigit(c)) { hasDigit = true; continue; }
            if (c == '.') continue;
            return false;
        }
        return hasDigit;
    }

    /// <summary>
    /// 是否为“数字串的一部分”：仅由数字与小数点组成（允许只有小数点）。
    /// 单字符识别时 "1.72" 会被拆成 "1" "." "7" "2"，用本方法判断“数字串尚未结束”，
    /// 从而保证星号只补在该数字串的开头，不会出现 "*1.*7*2" 这样的结果。
    /// </summary>
    private static bool IsNumericLike(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (char c in text)
        {
            if (!char.IsDigit(c) && c != '.') return false;
        }
        return true;
    }

    /// <summary>
    /// 拼接缓冲区里最后一个非空格字符是否为正负号；
    /// 是则说明当前数字属于 "+1"/"-2" 这类让球数，不应加星号。
    /// </summary>
    private static bool EndsWithSign(StringBuilder sb)
    {
        int i = sb.Length - 1;
        while (i >= 0 && sb[i] == ' ') i--;
        return i >= 0 && (sb[i] == '+' || sb[i] == '-');
    }

    /// <summary>
    /// 归一化易混符号：把各种负号/破折号统一成半角减号，并去掉正负号、小数点两侧的多余空格，
    /// 保证 "- 2" 最终变成 "-2"，下游按数字解析时不会丢掉负号。
    /// </summary>
    private static string NormalizeSymbols(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            switch (c)
            {
                case '−':   // U+2212 数学减号
                case '–':   // U+2013 en dash
                case '—':   // U+2014 em dash
                case '－':  // U+FF0D 全角减号
                case '﹣':  // U+FE63 小减号
                    sb.Append('-');
                    break;
                case '＋':  // U+FF0B 全角加号
                    sb.Append('+');
                    break;
                case '．':  // U+FF0E 全角句点
                    sb.Append('.');
                    break;
                case '：':  // U+FF1A 全角冒号
                    sb.Append(':');
                    break;
                case '　':  // U+3000 全角空格
                    sb.Append(' ');
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        string s = sb.ToString();
        s = Regex.Replace(s, @"([+\-])\s+(?=\d)", "$1");      // "- 2"  -> "-2"
        s = Regex.Replace(s, @"(\d)\s*\.\s*(\d)", "$1.$2");   // "1 . 71" -> "1.71"
        return s.Trim();
    }

    /// <summary>
    /// 重建用的中间结构：带中心点与左右边界，便于行聚类和行内拼接。
    /// </summary>
    private sealed class ParsedBlock
    {
        public string Text { get; set; } = "";
        public bool Star { get; set; }          // 该块底色是否为红/灰
        public double CenterX { get; set; }
        public double CenterY { get; set; }
        public double Left { get; set; }
        public double Right { get; set; }
        public double Height { get; set; }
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
    /// <summary>该文字块所在单元格的背景是否为红色或灰色（供赔率数字前加 * 标记）。</summary>
    public bool StarMark { get; set; }
}
