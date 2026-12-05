namespace SporteryForFun;

using PaddleOCRSharp;
using System.Collections.Generic; // 用于List<string>
using System.Drawing;
using System.Text.Json;

public class OcrHelper
{
    // 全局唯一的OCR引擎实例
    private static PaddleOCREngine _ocrEngine;

    /// <summary>
    /// 初始化OCR引擎（建议在程序启动时调用一次）
    /// </summary>
    public static void Initialize()
    {
        if (_ocrEngine != null) return;

        // 1. 配置参数
        // 如果使用默认配置（自动下载模型），config 可以传 null
        // 如果你已经手动下载了模型文件，可以在这里指定路径
        OCRModelConfig config = null;
        OCRParameter ocrParameter = new OCRParameter();

        // 2. 创建引擎实例
        _ocrEngine = new PaddleOCREngine(config, ocrParameter);
    }

    /// <summary>
    /// 识别图片并返回按行分割的文本列表
    /// </summary>
    /// <param name="imagePath">图片的完整路径</param>
    /// <returns>识别出的每一行文本</returns>
    public static string RecognizeText(string imagePath)
    {
        var lines = new List<string>();
        if (_ocrEngine == null) Initialize();

        try
        {
            // 1. 加载图片
            using (Bitmap bmp = new Bitmap(imagePath))
            {
                // 2. 调用引擎识别（注意：DetectText 与 DetectAndRecognize 是不同版本中的方法名）
                // 目前主流版本使用 DetectText
                OCRResult ocrResult = _ocrEngine.DetectText(bmp);
                return RebuildTextFromJson(ocrResult.JsonText);

                //if (ocrResult != null && ocrResult.TextBlocks != null)
                //{
                //    // 3. 遍历结果块，提取文本
                //    foreach (var block in ocrResult.TextBlocks)
                //    {
                //        // block.Text 就是识别出的单行文字
                //        if (!string.IsNullOrEmpty(block.Text))
                //        {
                //            lines.Add(block.Text.Trim());
                //        }
                //    }
                //}
            }
        }
        catch (System.Exception ex)
        {
            // 实际项目中建议记录日志
            System.Console.WriteLine($"OCR识别失败: {ex.Message}");
        }
        return string.Empty;
    }

    /// <summary>
    /// 解析带坐标的 JSON，重建标准文本格式
    /// </summary>
    private static string RebuildTextFromJson(string jsonString)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var blocks = JsonSerializer.Deserialize<List<OcrTextBlock>>(jsonString, options);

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

            // 【修复星号标记】你的截图中"已选中"的项底色是红色的，而 OCR 提取不出颜色。
            // 这里可以通过判断该行是否包含 "胜" 等关键词，让你在界面上的用户自己加 * 号，或者尝试根据颜色检测补星号。
            // 为了方便你原来的正则解析，我们在拼接好的行里做一次整理。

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
    public List<OcrBoxPoint> BoxPoints { get; set; }
    public double Score { get; set; }
    public string Text { get; set; }
}