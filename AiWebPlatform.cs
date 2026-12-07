using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace SporteryForFun
{
    // 枚举含义：DeepSeek=深度求索、Kimi=月之暗面、Doubao=字节豆包、Wenxin=百度文心；顺序即顶部标签顺序。
    /// <summary>AI 平台枚举：程序内置支持的几家大模型网页。</summary>
    public enum AIPlatform { DeepSeek, Kimi, Doubao, Wenxin }

    // 无实例状态，全部方法为静态，可在任意线程直接调用。
    /// <summary>
    /// AI 网页交互辅助类：从 MainForm 抽离出来的平台相关静态资源与脚本，
    /// 包括各平台“自动填入提示词并发送”的 JS 脚本、平台图标生成、日期中文化等。
    /// </summary>
    public static class AiWebPlatform
    {
        // 把接口的“2026-12-04”转成“2026年12月04日 周五”这类中文短日期；解析失败时返回原始字符串。
        public static string GetChineseDate(string dateStr)
        {
            // 尝试解析官方返回的日期字符串（如 "2026-12-04"）
            if (!DateTime.TryParse(dateStr, out var date)) return dateStr;
            string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            // 【修改点】在返回的字符串前面加上年份和空格
            return $"{date.Year}年{date.Month}月{date.Day}日{weekDays[(int)date.DayOfWeek]}";
        }

        // 用 GDI+ 即时绘制 20×20 的平台圆形图标（区分各平台配色与首字/字母），返回 Image 供工具栏按钮使用。
        public static Image GetPlatformIcon(AIPlatform platform)
        {
            string fileName = platform switch { AIPlatform.DeepSeek => "deepseek.png", AIPlatform.Kimi => "kimi.png", AIPlatform.Doubao => "doubao.png", AIPlatform.Wenxin => "wenxin.png", _ => "" };
            // 【修复】改用程序目录的绝对路径（不再依赖当前工作目录）；并复制成独立 Bitmap，避免 Image.FromFile 长期锁定图标文件
            if (!string.IsNullOrEmpty(fileName))
            {
                string iconPath = Path.Combine(AppContext.BaseDirectory, fileName);
                if (File.Exists(iconPath))
                {
                    try
                    {
                        using var fs = new FileStream(iconPath, FileMode.Open, FileAccess.Read);
                        using var original = Image.FromStream(fs);
                        return new Bitmap(original); // 复制一份，脱离对文件流的依赖
                    }
                    catch { }
                }
            }

            Bitmap bmp = new Bitmap(20, 20);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Color bgColor; string letter;
                switch (platform)
                {
                    case AIPlatform.DeepSeek: bgColor = Color.FromArgb(0, 102, 204); letter = "D"; break;
                    case AIPlatform.Kimi: bgColor = Color.FromArgb(0, 0, 0); letter = "K"; break;
                    case AIPlatform.Doubao: bgColor = Color.FromArgb(48, 119, 255); letter = "豆"; break;
                    case AIPlatform.Wenxin: bgColor = Color.FromArgb(41, 98, 255); letter = "文"; break;
                    default: bgColor = Color.Gray; letter = "?"; break;
                }
                using (Brush b = new SolidBrush(bgColor)) g.FillEllipse(b, 0, 0, 19, 19);
                using (Font f = new Font("Arial", 11F, FontStyle.Bold))
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    SizeF textSize = g.MeasureString(letter, f);
                    g.DrawString(letter, f, textBrush, (20 - textSize.Width) / 2, (20 - textSize.Height) / 2 + 1);
                }
            }
            return bmp;
        }

        // 注入 DeepSeek 页面的脚本：定位输入框→以原生 setter 赋值→派发 input 事件→轮询后点击发送，多次重试兜底。
        public static string GetDeepSeekJs(string safePrompt) => $@"(function() {{
            const textarea = document.querySelector('#chat-input') || document.querySelector('textarea');
            if (!textarea) return 'no-input';
            textarea.focus();
            const nativeSetter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value').set;
            nativeSetter.call(textarea, {safePrompt});
            textarea.dispatchEvent(new Event('input', {{ bubbles: true }}));
            textarea.dispatchEvent(new Event('change', {{ bubbles: true }}));
            textarea.dispatchEvent(new KeyboardEvent('keyup', {{ key: 'a', bubbles: true }}));
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('div[role=""button""][aria-label*=""发送""]') || document.querySelector('div[role=""button""][aria-label*=""Send""]') || document.querySelector('[data-testid=""send-button""]') || document.querySelector('button[type=""submit""]');
                if (sendBtn && sendBtn.getAttribute('aria-disabled') !== 'true' && !sendBtn.disabled) {{ sendBtn.dispatchEvent(new MouseEvent('click', {{ bubbles: true, cancelable: true, view: window }})); clearInterval(timer); }}
                else if (attempts > 10) {{ textarea.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }})); clearInterval(timer); }}
            }}, 100);
        }})();";

        // 注入 Kimi 页面的脚本：同样走“赋值→派发事件→点击发送”流程，输入框/按钮选择器按 Kimi 页面结构适配。
        public static string GetKimiJs(string safePrompt) => $@"(function() {{
            const editor = document.querySelector('.chat-input-editor') || document.querySelector('[data-lexical-editor=""true""]') || document.querySelector('[contenteditable=""true""][role=""textbox""]') || document.querySelector('div[contenteditable=""true""]');
            if (!editor) return 'no-input';
            editor.focus();
            document.execCommand('selectAll', false, null);
            document.execCommand('insertText', false, {safePrompt});
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('.chat-editor .send-button-container') || document.querySelector('button[aria-label=""发送""]') || document.querySelector('button[aria-label*=""Send""]') || document.querySelector('button[type=""submit""]') || document.querySelector('.send-button');
                if (sendBtn && !sendBtn.disabled && sendBtn.getAttribute('aria-disabled') !== 'true') {{
                    const rect = sendBtn.getBoundingClientRect();
                    const eventOpts = {{ bubbles: true, cancelable: true, view: window, clientX: rect.left + rect.width / 2, clientY: rect.top + rect.height / 2 }};
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts)); sendBtn.focus(); sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{ editor.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }})); clearInterval(timer); }}
            }}, 100);
        }})();";

        // 注入豆包页面的脚本：适配豆包富文本编辑区，必要时以回车键兜底触发发送。
        public static string GetDoubaoJs(string safePrompt) => $@"(function() {{
            const editor = document.querySelector('.tiptap.ProseMirror') || document.querySelector('div[contenteditable=""true""]') || document.querySelector('textarea[data-testid=""chat_input_input""]') || document.querySelector('textarea');
            if (!editor) return 'no-input';
            editor.focus();
            if (editor.tagName === 'TEXTAREA') {{
                const nativeSetter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value').set;
                nativeSetter.call(editor, {safePrompt});
                editor.dispatchEvent(new Event('input', {{ bubbles: true }})); editor.dispatchEvent(new Event('change', {{ bubbles: true }}));
            }} else {{
                document.execCommand('selectAll', false, null); document.execCommand('insertText', false, {safePrompt});
                editor.dispatchEvent(new InputEvent('input', {{ bubbles: true, inputType: 'insertText', data: {safePrompt} }}));
            }}
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('button[data-testid=""chat_input_send_button""]') || document.querySelector('button[type=""submit""]') || document.querySelector('button:has(svg)');
                if (sendBtn && !sendBtn.disabled && sendBtn.getAttribute('aria-disabled') !== 'true') {{
                    const rect = sendBtn.getBoundingClientRect();
                    const eventOpts = {{ bubbles: true, cancelable: true, view: window, clientX: rect.left + rect.width / 2, clientY: rect.top + rect.height / 2 }};
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts)); sendBtn.focus(); sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{ editor.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }})); clearInterval(timer); }}
            }}, 100);
        }})();";

        // 注入文心页面的脚本：兼容 textarea 与 contenteditable 两类输入控件。
        public static string GetWenxinJs(string safePrompt) => $@"(function() {{
            const input = document.querySelector('#chat-textarea') || document.querySelector('textarea') || document.querySelector('[contenteditable=""true""]');
            if (!input) return 'no-input';
            input.focus();
            if (input.tagName === 'TEXTAREA' || input.tagName === 'INPUT') {{
                const nativeSetter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value').set;
                nativeSetter.call(input, {safePrompt});
                input.dispatchEvent(new Event('input', {{ bubbles: true }})); input.dispatchEvent(new Event('change', {{ bubbles: true }}));
            }} else {{
                document.execCommand('selectAll', false, null); document.execCommand('insertText', false, {safePrompt});
                input.dispatchEvent(new InputEvent('input', {{ bubbles: true, inputType: 'insertText', data: {safePrompt} }}));
                input.dispatchEvent(new Event('blur', {{ bubbles: true }}));
            }}
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('#chat-submit-button') || document.querySelector('button[class*=""send""]') || document.querySelector('button.absolute.p-1') || document.querySelector('div[class*=""send-btn""]');
                if (sendBtn && !sendBtn.disabled && sendBtn.getAttribute('aria-disabled') !== 'true') {{
                    const rect = sendBtn.getBoundingClientRect();
                    const eventOpts = {{ bubbles: true, cancelable: true, view: window, clientX: rect.left + rect.width / 2, clientY: rect.top + rect.height / 2 }};
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts)); sendBtn.focus(); sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts)); sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{ input.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }})); clearInterval(timer); }}
            }}, 100);
        }})();";
    }
}

