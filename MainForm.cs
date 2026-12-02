namespace SporteryForFun
{
    using Microsoft.Web.WebView2.WinForms;
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    public class MainForm : Form
    {
        private ToolStrip toolStrip;
        private SplitContainer splitContainer;

        private Label lblHeaderInfo;
        private Button btnCollapse;
        private FlowLayoutPanel matchListPanel;
        private bool isListCollapsed = false;

        private ToolStrip aiTabStrip;
        private WebView2 webView;
        private string _pendingPrompt = null;

        private enum AIPlatform { DeepSeek, Kimi, Doubao, Wenxin }
        private AIPlatform _currentPlatform = AIPlatform.DeepSeek;

        private Dictionary<AIPlatform, string> _platformLastUrls = new Dictionary<AIPlatform, string>();

        private const string BaseUrl = "https://webapi.sporttery.cn/gateway/uniform/football/getMatchCalculatorV1.qry";
        private const string PoolCodes = "had,hhad";
        private static readonly HttpClient _httpClient = new HttpClient();

        public MainForm()
        {
            InitializeUI();
            this.Load += MainForm_Load;
        }

        private void InitializeUI()
        {
            this.Text = "竞彩数据分析系统 (AI自动分析版)";
            this.Size = new Size(1700, 1400);
            this.StartPosition = FormStartPosition.CenterScreen;

            toolStrip = new ToolStrip { Dock = DockStyle.Top };
            ToolStripButton btnMatches = new ToolStripButton("竞彩场次");
            ToolStripButton btnStats = new ToolStripButton("预测统计");
            btnMatches.Click += async (s, e) => await FetchMatchesAsync();
            btnStats.Click += (s, e) => MessageBox.Show("跳转到预测统计");
            toolStrip.Items.Add(btnMatches);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnStats);
            this.Controls.Add(toolStrip);

            splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                IsSplitterFixed = true,
                Panel1MinSize = 620
            };
            this.Controls.Add(splitContainer);
            splitContainer.BringToFront();

            // ================= 左侧布局 =================
            TableLayoutPanel leftContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            leftContainer.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
            leftContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            matchListPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.FromArgb(245, 245, 245),
                Padding = new Padding(10)
            };
            leftContainer.Controls.Add(matchListPanel, 0, 1);

            Panel leftHeaderPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(235, 235, 235), Margin = new Padding(0) };
            btnCollapse = new Button { Text = "▲", Dock = DockStyle.Right, Width = 45, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnCollapse.FlatAppearance.BorderSize = 0;
            btnCollapse.Click += BtnCollapse_Click;

            lblHeaderInfo = new Label
            {
                Text = "加载中...",
                Font = new Font("微软雅黑", 12F),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(15, 0, 0, 0),
                AutoSize = false
            };

            leftHeaderPanel.Controls.Add(lblHeaderInfo);
            leftHeaderPanel.Controls.Add(btnCollapse);
            leftContainer.Controls.Add(leftHeaderPanel, 0, 0);
            splitContainer.Panel1.Controls.Add(leftContainer);

            // ================= 右侧布局 =================
            TableLayoutPanel rightContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            // 稍微增加一点高度，让带有图标的按钮显示更美观
            rightContainer.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            rightContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            aiTabStrip = new ToolStrip
            {
                Dock = DockStyle.Fill,
                GripStyle = ToolStripGripStyle.Hidden,
                RenderMode = ToolStripRenderMode.System,
                BackColor = Color.FromArgb(240, 240, 240),
                ImageScalingSize = new Size(20, 20), // 设置图标大小
                Padding = new Padding(5, 5, 5, 5)
            };

            // 【修改】按照要求调整顺序：DeepSeek -> 文心一言 -> 豆包 -> Kimi
            ToolStripButton btnDeepSeek = CreateAITabButton("DeepSeek", AIPlatform.DeepSeek);
            ToolStripButton btnWenxin = CreateAITabButton("文心一言", AIPlatform.Wenxin);
            ToolStripButton btnDoubao = CreateAITabButton("豆包", AIPlatform.Doubao);
            ToolStripButton btnKimi = CreateAITabButton("Kimi", AIPlatform.Kimi);

            aiTabStrip.Items.AddRange(new ToolStripItem[] { btnDeepSeek, btnWenxin, btnDoubao, btnKimi });
            rightContainer.Controls.Add(aiTabStrip, 0, 0);

            webView = new WebView2 { Dock = DockStyle.Fill };
            webView.CoreWebView2InitializationCompleted += (s, e) =>
            {
                if (e.IsSuccess)
                {
                    webView.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;

                    webView.CoreWebView2.SourceChanged += (s2, e2) =>
                    {
                        if (webView.CoreWebView2 != null && webView.Source != null)
                        {
                            _platformLastUrls[_currentPlatform] = webView.Source.ToString();
                        }
                    };

                    SwitchAIPlatform(AIPlatform.DeepSeek);
                }
            };
            webView.EnsureCoreWebView2Async(null);
            rightContainer.Controls.Add(webView, 0, 1);

            splitContainer.Panel2.Controls.Add(rightContainer);
        }

        // 动态创建 AI 切换按钮并加载图标
        private ToolStripButton CreateAITabButton(string text, AIPlatform platform)
        {
            var btn = new ToolStripButton(text)
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, // 同时显示图标和文字
                Font = new Font("微软雅黑", 10F),
                Padding = new Padding(8, 0, 8, 0),
                CheckOnClick = false,
                Tag = platform,
                TextImageRelation = TextImageRelation.ImageBeforeText, // 图标在文字左侧
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleRight,
                Image = GetPlatformIcon(platform) // 加载图标
            };
            btn.Click += (s, e) => SwitchAIPlatform(platform);
            return btn;
        }

        // 获取平台图标（优先读取本地 png，如果没有则动态绘制）
        private Image GetPlatformIcon(AIPlatform platform)
        {
            string fileName = platform switch
            {
                AIPlatform.DeepSeek => "deepseek.png",
                AIPlatform.Kimi => "kimi.png",
                AIPlatform.Doubao => "doubao.png",
                AIPlatform.Wenxin => "wenxin.png",
                _ => ""
            };

            // 1. 尝试从程序运行目录读取图标（如果你手头有官方图标，直接放到 bin/Debug 下即可）
            if (File.Exists(fileName))
            {
                try { return Image.FromFile(fileName); }
                catch { /* 忽略读取失败，走动态绘制 */ }
            }

            // 2. 如果本地没有，用代码动态画一个漂亮的彩色圆圈+首字母作为占位图
            Bitmap bmp = new Bitmap(20, 20);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                Color bgColor;
                string letter;

                switch (platform)
                {
                    case AIPlatform.DeepSeek: bgColor = Color.FromArgb(0, 102, 204); letter = "D"; break;
                    case AIPlatform.Kimi: bgColor = Color.FromArgb(0, 0, 0); letter = "K"; break;
                    case AIPlatform.Doubao: bgColor = Color.FromArgb(48, 119, 255); letter = "豆"; break;
                    case AIPlatform.Wenxin: bgColor = Color.FromArgb(41, 98, 255); letter = "文"; break;
                    default: bgColor = Color.Gray; letter = "?"; break;
                }

                // 画背景圆
                using (Brush b = new SolidBrush(bgColor))
                {
                    g.FillEllipse(b, 0, 0, 19, 19);
                }

                // 画文字
                using (Font f = new Font("Arial", 11F, FontStyle.Bold))
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    SizeF textSize = g.MeasureString(letter, f);
                    g.DrawString(letter, f, textBrush, (20 - textSize.Width) / 2, (20 - textSize.Height) / 2 + 1);
                }
            }
            return bmp;
        }

        private void SwitchAIPlatform(AIPlatform platform)
        {
            _currentPlatform = platform;

            foreach (ToolStripItem item in aiTabStrip.Items)
            {
                if (item is ToolStripButton btn)
                {
                    btn.Checked = (AIPlatform)btn.Tag == platform;
                }
            }

            string currentHost = webView.Source?.Host ?? "";

            bool isOnSameHost = platform switch
            {
                AIPlatform.DeepSeek => currentHost.Contains("deepseek.com"),
                AIPlatform.Kimi => currentHost.Contains("moonshot.cn"),
                AIPlatform.Doubao => currentHost.Contains("doubao.com"),
                AIPlatform.Wenxin => currentHost.Contains("baidu.com"),
                _ => false
            };

            if (isOnSameHost)
            {
                return;
            }

            string targetUrl = _platformLastUrls.TryGetValue(platform, out var lastUrl) && !string.IsNullOrEmpty(lastUrl)
                ? lastUrl
                : platform switch
                {
                    AIPlatform.DeepSeek => "https://chat.deepseek.com/",
                    AIPlatform.Kimi => "https://kimi.moonshot.cn/",
                    AIPlatform.Doubao => "https://www.doubao.com/chat/",
                    AIPlatform.Wenxin => "https://wenxin.baidu.com/",
                    _ => "https://chat.deepseek.com/"
                };

            webView.CoreWebView2.Navigate(targetUrl);
        }

        private async void MainForm_Load(object sender, EventArgs e)
        {
            splitContainer.SplitterDistance = 730;
            await FetchMatchesAsync();
        }

        private void BtnCollapse_Click(object sender, EventArgs e)
        {
            isListCollapsed = !isListCollapsed;
            matchListPanel.Visible = !isListCollapsed;
            btnCollapse.Text = isListCollapsed ? "▼" : "▲";
        }

        private async Task FetchMatchesAsync()
        {
            lblHeaderInfo.Text = "正在请求实时数据...";
            matchListPanel.Controls.Clear();

            try
            {
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");

                var url = $"{BaseUrl}?channel=c&poolCode={PoolCodes}";
                using var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);

                var matches = ParseMatches(doc.RootElement);

                if (matches.Count > 0)
                {
                    var firstDate = DateTime.Parse(matches[0].MatchDate);
                    string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                    string weekDay = weekDays[(int)firstDate.DayOfWeek];
                    lblHeaderInfo.Text = $"{firstDate.Month}-{firstDate.Day} {weekDay}  共{matches.Count}场";

                    foreach (var match in matches)
                    {
                        var card = new MatchCardControl(match);
                        card.OnMatchClicked += Card_OnMatchClicked;
                        matchListPanel.Controls.Add(card);
                    }
                }
                else
                {
                    lblHeaderInfo.Text = "当前暂无竞猜场次";
                }
            }
            catch (Exception ex)
            {
                lblHeaderInfo.Text = "获取数据失败";
                MessageBox.Show($"请求失败: {ex.Message}\n\n可能原因：\n1. 当前网络被地理封锁(403)；\n2. 接口已更改。", "提示");
            }
        }

        private List<MatchModel> ParseMatches(JsonElement element)
        {
            var results = new List<JsonElement>();
            Walk(element, results);

            var matches = new List<MatchModel>();
            foreach (var m in results)
            {
                var model = new MatchModel
                {
                    MatchId = GetStr(m, "matchNumStr") ?? "",
                    MatchNum = GetNumber(m, "matchNum") ?? "",
                    LeagueAbbName = GetStr(m, "leagueAbbName") ?? "未知联赛",
                    LeagueAllName = GetStr(m, "leagueAllName") ?? "未知联赛",
                    BackColor = GetStr(m, "backColor") ?? "FF3333",
                    HomeTeam = GetStr(m, "homeTeamAllName") ?? "主队",
                    AwayTeam = GetStr(m, "awayTeamAllName") ?? "客队",
                    HomeRank = GetStr(m, "homeRank") ?? "",
                    AwayRank = GetStr(m, "awayRank") ?? "",
                    MatchDate = GetStr(m, "matchDate") ?? "",
                    MatchTime = GetStr(m, "matchTime") ?? ""
                };

                if (m.TryGetProperty("had", out var had))
                {
                    model.HadWin = GetStr(had, "h") ?? "-";
                    model.HadDraw = GetStr(had, "d") ?? "-";
                    model.HadLose = GetStr(had, "a") ?? "-";
                }

                if (m.TryGetProperty("hhad", out var hhad))
                {
                    string goal = GetStr(hhad, "goalLine") ?? "0";
                    model.GoalLine = goal;
                    model.HhadWin = GetStr(hhad, "h") ?? "-";
                    model.HhadDraw = GetStr(hhad, "d") ?? "-";
                    model.HhadLose = GetStr(hhad, "a") ?? "-";
                }

                matches.Add(model);
            }
            return matches.OrderBy(x => x.MatchId).ToList();
        }

        private void Walk(JsonElement element, List<JsonElement> results)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var hasMatchNum = element.TryGetProperty("matchNum", out _);
                var hasTeam = element.TryGetProperty("homeTeamAllName", out _) || element.TryGetProperty("awayTeamAllName", out _);
                if (hasMatchNum && hasTeam)
                {
                    results.Add(element.Clone());
                    return;
                }
                foreach (var prop in element.EnumerateObject()) Walk(prop.Value, results);
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray()) Walk(item, results);
            }
        }

        private string GetStr(JsonElement element, string propName)
        {
            return element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        private string GetNumber(JsonElement element, string propName)
        {
            return element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.Number ? v.ToString() : null;
        }

        private async void Card_OnMatchClicked(object sender, MatchModel match)
        {
            if (webView.CoreWebView2 == null) return;

            string dateStr = GetChineseDate(match.MatchDate);
            string prompt = $"请根据最新的数据分析一下北京时间{dateStr}的{match.LeagueAllName}比赛，{match.HomeTeam}对战{match.AwayTeam}。请分析一下双方球队球员总价、球队战力、可能的比赛走势，以及各个平台预测的可能比分。";

            string currentHost = webView.Source?.Host ?? "";

            bool isOnTargetPlatform = _currentPlatform switch
            {
                AIPlatform.DeepSeek => currentHost.Contains("deepseek.com"),
                AIPlatform.Kimi => currentHost.Contains("moonshot.cn"),
                AIPlatform.Doubao => currentHost.Contains("doubao.com"),
                AIPlatform.Wenxin => currentHost.Contains("baidu.com"),
                _ => false
            };

            if (!isOnTargetPlatform)
            {
                _pendingPrompt = prompt;
                string targetUrl = _platformLastUrls.TryGetValue(_currentPlatform, out var lastUrl) && !string.IsNullOrEmpty(lastUrl)
                    ? lastUrl
                    : _currentPlatform switch
                    {
                        AIPlatform.DeepSeek => "https://chat.deepseek.com/",
                        AIPlatform.Kimi => "https://kimi.moonshot.cn/",
                        AIPlatform.Doubao => "https://www.doubao.com/chat/",
                        AIPlatform.Wenxin => "https://wenxin.baidu.com/",
                        _ => "https://chat.deepseek.com/"
                    };
                webView.CoreWebView2.Navigate(targetUrl);
            }
            else
            {
                await InjectPromptAndSendAsync(prompt, _currentPlatform);
            }
        }

        private async void CoreWebView2_NavigationCompleted(object sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess && !string.IsNullOrEmpty(_pendingPrompt))
            {
                string prompt = _pendingPrompt;
                _pendingPrompt = null;
                await Task.Delay(2000);
                await InjectPromptAndSendAsync(prompt, _currentPlatform);
            }
        }

        private async Task InjectPromptAndSendAsync(string prompt, AIPlatform platform)
        {
            string safePrompt = JsonSerializer.Serialize(prompt);

            string platformJs = platform switch
            {
                AIPlatform.DeepSeek => GetDeepSeekJs(safePrompt),
                AIPlatform.Kimi => GetKimiJs(safePrompt),
                AIPlatform.Doubao => GetDoubaoJs(safePrompt),
                AIPlatform.Wenxin => GetWenxinJs(safePrompt),
                _ => ""
            };

            if (!string.IsNullOrEmpty(platformJs))
            {
                await webView.CoreWebView2.ExecuteScriptAsync(platformJs);
            }
        }

        private string GetDeepSeekJs(string safePrompt) => $@"
        (function() {{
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
                const sendBtn = document.querySelector('div[role=""button""][aria-label*=""发送""]') 
                             || document.querySelector('div[role=""button""][aria-label*=""Send""]')
                             || document.querySelector('[data-testid=""send-button""]')
                             || document.querySelector('button[type=""submit""]');
                if (sendBtn && sendBtn.getAttribute('aria-disabled') !== 'true' && !sendBtn.disabled) {{
                    sendBtn.dispatchEvent(new MouseEvent('click', {{ bubbles: true, cancelable: true, view: window }}));
                    clearInterval(timer);
                }} else if (attempts > 10) {{
                    textarea.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }}));
                    clearInterval(timer);
                }}
            }}, 100);
        }})();";

        private string GetKimiJs(string safePrompt) => $@"
        (function() {{
            const editor = document.querySelector('.chat-input-editor')
                        || document.querySelector('[data-lexical-editor=""true""]')
                        || document.querySelector('[contenteditable=""true""][role=""textbox""]')
                        || document.querySelector('div[contenteditable=""true""]');
            if (!editor) return 'no-input';
            editor.focus();
            document.execCommand('selectAll', false, null);
            document.execCommand('insertText', false, {safePrompt});
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('.chat-editor .send-button-container')
                             || document.querySelector('button[aria-label=""发送""]')
                             || document.querySelector('button[aria-label*=""Send""]')
                             || document.querySelector('button[type=""submit""]')
                             || document.querySelector('.send-button');
                if (sendBtn && !sendBtn.disabled && sendBtn.getAttribute('aria-disabled') !== 'true') {{
                    const rect = sendBtn.getBoundingClientRect();
                    const eventOpts = {{ bubbles: true, cancelable: true, view: window, clientX: rect.left + rect.width / 2, clientY: rect.top + rect.height / 2 }};
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts));
                    sendBtn.focus();
                    sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{
                    editor.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }}));
                    clearInterval(timer);
                }}
            }}, 100);
        }})();";

        private string GetDoubaoJs(string safePrompt) => $@"
        (function() {{
            const editor = document.querySelector('.tiptap.ProseMirror') 
                        || document.querySelector('div[contenteditable=""true""]')
                        || document.querySelector('textarea[data-testid=""chat_input_input""]')
                        || document.querySelector('textarea');
            if (!editor) return 'no-input';
            editor.focus();
            if (editor.tagName === 'TEXTAREA') {{
                const nativeSetter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value').set;
                nativeSetter.call(editor, {safePrompt});
                editor.dispatchEvent(new Event('input', {{ bubbles: true }}));
                editor.dispatchEvent(new Event('change', {{ bubbles: true }}));
            }} else {{
                document.execCommand('selectAll', false, null);
                document.execCommand('insertText', false, {safePrompt});
                editor.dispatchEvent(new InputEvent('input', {{ bubbles: true, inputType: 'insertText', data: {safePrompt} }}));
            }}
            let attempts = 0;
            const timer = setInterval(() => {{
                attempts++;
                const sendBtn = document.querySelector('button[data-testid=""chat_input_send_button""]')
                             || document.querySelector('button[type=""submit""]')
                             || document.querySelector('button:has(svg)');
                if (sendBtn && !sendBtn.disabled && sendBtn.getAttribute('aria-disabled') !== 'true') {{
                    const rect = sendBtn.getBoundingClientRect();
                    const eventOpts = {{ bubbles: true, cancelable: true, view: window, clientX: rect.left + rect.width / 2, clientY: rect.top + rect.height / 2 }};
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts));
                    sendBtn.focus();
                    sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{
                    editor.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }}));
                    clearInterval(timer);
                }}
            }}, 100);
        }})();";

        private string GetWenxinJs(string safePrompt) => $@"
        (function() {{
            const input = document.querySelector('#chat-textarea') || document.querySelector('textarea') || document.querySelector('[contenteditable=""true""]');
            if (!input) return 'no-input';
            input.focus();
            if (input.tagName === 'TEXTAREA' || input.tagName === 'INPUT') {{
                const nativeSetter = Object.getOwnPropertyDescriptor(window.HTMLTextAreaElement.prototype, 'value').set;
                nativeSetter.call(input, {safePrompt});
                input.dispatchEvent(new Event('input', {{ bubbles: true }}));
                input.dispatchEvent(new Event('change', {{ bubbles: true }}));
            }} else {{
                document.execCommand('selectAll', false, null);
                document.execCommand('insertText', false, {safePrompt});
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
                    sendBtn.dispatchEvent(new PointerEvent('pointerdown', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mousedown', eventOpts));
                    sendBtn.focus();
                    sendBtn.dispatchEvent(new PointerEvent('pointerup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('mouseup', eventOpts));
                    sendBtn.dispatchEvent(new MouseEvent('click', eventOpts));
                    clearInterval(timer);
                }} else if (attempts > 15) {{
                    input.dispatchEvent(new KeyboardEvent('keydown', {{ key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }}));
                    clearInterval(timer);
                }}
            }}, 100);
        }})();";

        private string GetChineseDate(string dateStr)
        {
            if (!DateTime.TryParse(dateStr, out var date)) return dateStr;
            string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            return $"{date.Month}月{date.Day}日{weekDays[(int)date.DayOfWeek]}";
        }
    }
}