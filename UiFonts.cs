using System.Collections.Generic;
using System.Drawing;

namespace SporteryForFun
{
    /// <summary>
    /// 【新增】界面字体缓存：把高频、重复创建的 Font 复用起来。
    /// 背景：大量控件在刷新时会反复 new Font，持续产生 GDI 句柄与 GC 压力；
    /// 这里按 “字体名 + 字号 + 字形” 缓存 Font 实例，之后所有控件共用同一份（Font 不可变，可安全共享）。
    /// </summary>
    public static class UiFonts
    {
        // 字体缓存：key = "字体名|字号|字形"，value = 复用的 Font 实例。
        private static readonly Dictionary<string, Font> _cache = new Dictionary<string, Font>();

        // 取（并缓存）指定字体名、字号、字形的 Font 实例；同一组合始终返回同一个对象，避免重复创建。
        /// <summary>
        /// 取得（并缓存）指定字体名、字号、字形的 Font 实例；同一组合始终返回同一个对象。
        /// </summary>
        /// <param name="family">字体名，例如 "微软雅黑"。</param>
        /// <param name="size">字号（磅）。</param>
        /// <param name="style">字形，默认常规体。</param>
        public static Font Get(string family, float size, FontStyle style = FontStyle.Regular)
        {
            string key = $"{family}|{size}|{style}";
            if (_cache.TryGetValue(key, out var font)) return font;

            font = new Font(family, size, style);
            _cache[key] = font;
            return font;
        }
    }
}
