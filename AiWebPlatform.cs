using System.Drawing.Drawing2D;

namespace SporteryForFun
{
    /// <summary>AI 平台枚举：程序内置支持的几家大模型网页。</summary>
    public enum AIPlatform { DeepSeek, Kimi, Doubao, Wenxin }

    /// <summary>
    /// AI 网页交互辅助类：从 MainForm 抽离出来的平台相关静态资源与脚本，
    /// 包括各平台“自动填入提示词并发送”的 JS 脚本、平台图标生成、日期中文化等。
    /// </summary>
    public static class AiWebPlatform
    {
        public static string GetChineseDate(string dateStr)
        {
            // 尝试解析官方返回的日期字符串（如 "2026-12-04"）
            if (!DateTime.TryParse(dateStr, out var date)) return dateStr;
            string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            // 【修改点】在返回的字符串前面加上年份和空格
            return $"{date.Year}年{date.Month}月{date.Day}日{weekDays[(int)date.DayOfWeek]}";
        }

        public static Image GetPlatformIcon(AIPlatform platform)
        {
            string fileName = platform switch { AIPlatform.DeepSeek => "deepseek.png", AIPlatform.Kimi => "kimi.png", AIPlatform.Doubao => "doubao.png", AIPlatform.Wenxin => "wenxin.png", _ => "" };
            if (File.Exists(fileName)) { try { return Image.FromFile(fileName); } catch { } }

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

