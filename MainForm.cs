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
        private FlowLayoutPanel matchListPanel;

        // 底部统计模块控件
        private Panel bottomPanel;
        private Button btnPassType;
        private Label lblBadge;
        private Button btnMultiplier;
        private Button btnSave;
        private Panel pnlMaxBonus;
        private Label lblMaxBonusTitle;
        private Label lblMaxBonusValue;
        private Panel pnlAmount;
        private Label lblAmountTitle;
        private Label lblAmountValue;
        private CheckBox chkOnlySelected;
        private Label lblHint;

        // 右侧 AI 与 资讯 界面控件
        private ToolStrip aiTabStrip;
        private Panel contentPanel; // 用于切换的容器
        private WebView2 webView;

        // 资讯 Tab 控件
        private Panel infoPanel;
        private Label lblInfoMatchTitle;
        private TabControl infoTabControl;

        private string _pendingPrompt = null;

        private enum AIPlatform { DeepSeek, Kimi, Doubao, Wenxin }
        private AIPlatform _currentPlatform = AIPlatform.DeepSeek;

        private Dictionary<AIPlatform, string> _platformLastUrls = new Dictionary<AIPlatform, string>();

        private List<MatchCardControl> _allCards = new List<MatchCardControl>();
        private string _currentPassType = "";
        private int _currentMultiplier = 1;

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
            this.Size = new Size(1700, 1350);
            this.StartPosition = FormStartPosition.CenterScreen;

            toolStrip = new ToolStrip { Dock = DockStyle.Top };
            ToolStripButton btnMatches = new ToolStripButton("竞彩场次");
            ToolStripButton btnStats = new ToolStripButton("预测统计");
            ToolStripButton btnHistory = new ToolStripButton("选号记录");
            btnMatches.Click += async (s, e) => await FetchMatchesAsync();
            btnStats.Click += (s, e) => MessageBox.Show("跳转到预测统计");
            btnHistory.Click += (s, e) => MessageBox.Show("跳转到选号记录");
            toolStrip.Items.Add(btnMatches);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnStats);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnHistory);
            this.Controls.Add(toolStrip);

            splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                IsSplitterFixed = true,
                Panel1MinSize = 680
            };
            this.Controls.Add(splitContainer);
            splitContainer.BringToFront();

            // ================= 左侧布局 =================
            TableLayoutPanel leftLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65F));

            matchListPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.FromArgb(245, 245, 245),
                Padding = new Padding(10)
            };
            leftLayout.Controls.Add(matchListPanel, 0, 0);

            // 【修复点】完整初始化底部模块
            InitializeBottomPanel();
            leftLayout.Controls.Add(bottomPanel, 0, 1);

            splitContainer.Panel1.Controls.Add(leftLayout);

            // ================= 右侧布局 =================
            TableLayoutPanel rightContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 2,
                ColumnCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            rightContainer.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            rightContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            aiTabStrip = new ToolStrip
            {
                Dock = DockStyle.Fill,
                GripStyle = ToolStripGripStyle.Hidden,
                RenderMode = ToolStripRenderMode.System,
                BackColor = Color.FromArgb(240, 240, 240),
                ImageScalingSize = new Size(20, 20),
                Padding = new Padding(5, 5, 5, 5)
            };

            ToolStripButton btnDeepSeek = CreateAITabButton("DeepSeek", AIPlatform.DeepSeek);
            ToolStripButton btnWenxin = CreateAITabButton("文心一言", AIPlatform.Wenxin);
            ToolStripButton btnDoubao = CreateAITabButton("豆包", AIPlatform.Doubao);
            ToolStripButton btnKimi = CreateAITabButton("Kimi", AIPlatform.Kimi);

            aiTabStrip.Items.AddRange(new ToolStripItem[] { btnDeepSeek, btnWenxin, btnDoubao, btnKimi });
            rightContainer.Controls.Add(aiTabStrip, 0, 0);

            // 内容容器（用来切换 WebView 和 InfoPanel）
            contentPanel = new Panel { Dock = DockStyle.Fill };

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
            contentPanel.Controls.Add(webView);

            // 资讯面板
            InitializeInfoPanel();
            contentPanel.Controls.Add(infoPanel);

            rightContainer.Controls.Add(contentPanel, 0, 1);
            splitContainer.Panel2.Controls.Add(rightContainer);
        }

        // ================= 完整初始化底部模块 =================
        private void InitializeBottomPanel()
        {
            bottomPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            bottomPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.LightGray, 1), 0, 0, bottomPanel.Width, 0);

            btnPassType = new Button
            {
                Text = "单关",
                Location = new Point(10, 12),
                Size = new Size(80, 40),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("微软雅黑", 11F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPassType.FlatAppearance.BorderColor = Color.LightGray;
            btnPassType.Click += BtnPassType_Click;

            lblBadge = new Label
            {
                Text = "0",
                Location = new Point(72, 3),
                Size = new Size(27, 27),
                BackColor = Color.Transparent,
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("微软雅黑", 12F, FontStyle.Bold)
            };
            lblBadge.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush b = new SolidBrush(Color.Firebrick))
                    e.Graphics.FillEllipse(b, 0, 0, lblBadge.Width - 1, lblBadge.Height - 1);
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    e.Graphics.DrawString(lblBadge.Text, lblBadge.Font, textBrush, new Rectangle(0, 0, lblBadge.Width, lblBadge.Height), sf);
                }
            };

            btnMultiplier = new Button
            {
                Text = "1 倍",
                Location = new Point(115, 12),
                Size = new Size(80, 40),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("微软雅黑", 11F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnMultiplier.FlatAppearance.BorderColor = Color.LightGray;
            btnMultiplier.Click += BtnMultiplier_Click;

            pnlMaxBonus = new Panel { Location = new Point(210, 2), Size = new Size(100, 60) };
            lblMaxBonusTitle = new Label { Text = "最高奖", Dock = DockStyle.Top, Height = 22, Font = new Font("微软雅黑", 10F), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomCenter };
            lblMaxBonusValue = new Label { Text = "0.00 元", Dock = DockStyle.Fill, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Red, TextAlign = ContentAlignment.TopCenter };
            pnlMaxBonus.Controls.Add(lblMaxBonusValue);
            pnlMaxBonus.Controls.Add(lblMaxBonusTitle);

            pnlAmount = new Panel { Location = new Point(325, 2), Size = new Size(100, 60) };
            lblAmountTitle = new Label { Text = "金额", Dock = DockStyle.Top, Height = 22, Font = new Font("微软雅黑", 10F), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomCenter };
            lblAmountValue = new Label { Text = "0 元", Dock = DockStyle.Fill, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Red, TextAlign = ContentAlignment.TopCenter };
            pnlAmount.Controls.Add(lblAmountValue);
            pnlAmount.Controls.Add(lblAmountTitle);

            chkOnlySelected = new CheckBox
            {
                Text = "只看已选",
                Location = new Point(445, 22),
                AutoSize = true,
                Font = new Font("微软雅黑", 11F),
                Cursor = Cursors.Hand
            };
            chkOnlySelected.CheckedChanged += ChkOnlySelected_CheckedChanged;

            btnSave = new Button
            {
                Text = "保存",
                Location = new Point(610, 12),
                Size = new Size(100, 40),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("微软雅黑", 12F, FontStyle.Bold),
                BackColor = Color.Blue,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderColor = Color.LightGray;
            btnSave.Click += BtnSave_Click;

            lblHint = new Label
            {
                Name = "lblHint",
                Text = "红色框选可投单关，至少选择二场比赛",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(20, 0, 0, 0),
                Font = new Font("微软雅黑", 11F, FontStyle.Bold),
                ForeColor = Color.Firebrick,
                Visible = false
            };

            bottomPanel.Controls.AddRange(new Control[] { btnPassType, btnMultiplier, pnlMaxBonus, pnlAmount, chkOnlySelected, lblHint, lblBadge, btnSave });
            lblBadge.BringToFront();
        }

        // ================= 初始化资讯面板 =================
        private void InitializeInfoPanel()
        {
            infoPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };

            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Color.FromArgb(245, 245, 245) };
            Button btnBack = new Button { Text = "← 返回 AI 分析", Dock = DockStyle.Left, Width = 120, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), Cursor = Cursors.Hand };
            btnBack.FlatAppearance.BorderSize = 0;
            btnBack.Click += (s, e) =>
            {
                infoPanel.Visible = false;
                webView.Visible = true;
                aiTabStrip.Visible = true;
            };

            lblInfoMatchTitle = new Label { Text = "比赛数据", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 12F, FontStyle.Bold) };

            topBar.Controls.Add(lblInfoMatchTitle);
            topBar.Controls.Add(btnBack);

            infoTabControl = new TabControl { Dock = DockStyle.Fill, Font = new Font("微软雅黑", 11F) };

            TabPage tabLineup = new TabPage("阵容") { BackColor = Color.White };
            TabPage tabStats = new TabPage("战绩") { BackColor = Color.White };
            TabPage tabRanking = new TabPage("排名") { BackColor = Color.White };

            tabLineup.Controls.Add(new Label { Text = "这里显示阵容数据...", AutoSize = true, Location = new Point(20, 20), ForeColor = Color.Gray });
            tabStats.Controls.Add(new Label { Text = "这里显示历史战绩数据...", AutoSize = true, Location = new Point(20, 20), ForeColor = Color.Gray });
            tabRanking.Controls.Add(new Label { Text = "这里显示联赛排名数据...", AutoSize = true, Location = new Point(20, 20), ForeColor = Color.Gray });

            infoTabControl.TabPages.Add(tabLineup);
            infoTabControl.TabPages.Add(tabStats);
            infoTabControl.TabPages.Add(tabRanking);

            infoPanel.Controls.Add(infoTabControl);
            infoPanel.Controls.Add(topBar);
        }

        // 接收资讯点击事件
        private void Card_OnInfoClicked(object sender, MatchModel match)
        {
            webView.Visible = false;
            aiTabStrip.Visible = false;
            infoPanel.Visible = true;
            infoPanel.BringToFront();

            lblInfoMatchTitle.Text = $"{match.HomeTeamName} VS {match.AwayTeamName}";
            infoTabControl.SelectedIndex = 0;
        }

        private async void MainForm_Load(object sender, EventArgs e)
        {
            splitContainer.SplitterDistance = 730;
            await FetchMatchesAsync();
        }

        private void BtnPassType_Click(object sender, EventArgs e)
        {
            int matchCount = GetSelectedMatchCount();
            bool hasSingle = CheckHasSingle();
            if (matchCount == 0) return;

            using (var form = new PassTypeForm(matchCount, hasSingle, _currentPassType))
            {
                if (form.ShowDialog() == DialogResult.OK)
                {
                    _currentPassType = form.SelectedPassType;
                    btnPassType.Text = _currentPassType;
                    UpdateBottomPanel();
                }
            }
        }

        private void BtnMultiplier_Click(object sender, EventArgs e)
        {
            using (var form = new MultiplierForm(_currentMultiplier))
            {
                if (form.ShowDialog() == DialogResult.OK)
                {
                    _currentMultiplier = form.SelectedMultiplier;
                    btnMultiplier.Text = $"{_currentMultiplier} 倍";
                    UpdateBottomPanel();
                }
            }
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {

        }

        private void ChkOnlySelected_CheckedChanged(object sender, EventArgs e)
        {
            bool onlySel = chkOnlySelected.Checked;
            foreach (Control ctrl in matchListPanel.Controls)
            {
                if (ctrl is FlowLayoutPanel dayContainer)
                {
                    var cardsPanel = dayContainer.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
                    if (cardsPanel != null)
                    {
                        foreach (MatchCardControl card in cardsPanel.Controls.OfType<MatchCardControl>())
                        {
                            if (!onlySel || (card.MatchData.SelectedHad.Count > 0 || card.MatchData.SelectedHhad.Count > 0))
                                card.Visible = true;
                            else
                                card.Visible = false;
                        }
                    }
                }
            }
        }

        public void UpdateBottomPanel(bool forceResetPassType = false)
        {
            var selectedMatches = _allCards.Where(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0).ToList();
            int matchCount = selectedMatches.Count;

            if (matchCount == 0)
            {
                bottomPanel.Visible = false;
                if (chkOnlySelected.Checked) ChkOnlySelected_CheckedChanged(null, null);
                return;
            }

            bottomPanel.Visible = true;
            bool hasSingle = CheckHasSingle();

            if (matchCount == 1 && !hasSingle)
            {
                lblHint.Visible = true;
                lblHint.BringToFront();

                btnPassType.Visible = false;
                lblBadge.Visible = false;
                btnMultiplier.Visible = false;
                pnlMaxBonus.Visible = false;
                pnlAmount.Visible = false;
                chkOnlySelected.Visible = false;

                if (chkOnlySelected.Checked) ChkOnlySelected_CheckedChanged(null, null);
                return;
            }

            lblHint.Visible = false;
            btnPassType.Visible = true;
            lblBadge.Visible = true;
            btnMultiplier.Visible = true;
            pnlMaxBonus.Visible = true;
            pnlAmount.Visible = true;
            chkOnlySelected.Visible = true;

            lblBadge.Text = matchCount.ToString();

            if (forceResetPassType || string.IsNullOrEmpty(_currentPassType) || !IsPassTypeValid(_currentPassType, matchCount, hasSingle))
            {
                if (matchCount == 1 && hasSingle) _currentPassType = "单关";
                else if (matchCount >= 2) _currentPassType = $"{matchCount}串1";
                btnPassType.Text = _currentPassType;
            }

            CalculateAmountAndBonus(selectedMatches);

            if (chkOnlySelected.Checked) ChkOnlySelected_CheckedChanged(null, null);
        }

        private bool IsPassTypeValid(string passType, int matchCount, bool hasSingle)
        {
            if (passType == "单关") return matchCount == 1 && hasSingle;
            if (passType.EndsWith("串1"))
            {
                if (int.TryParse(passType.Replace("串1", ""), out int x))
                    return x >= 2 && x <= matchCount;
            }
            return false;
        }

        private int GetSelectedMatchCount()
        {
            return _allCards.Count(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0);
        }

        private bool CheckHasSingle()
        {
            var selectedMatches = _allCards.Where(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0).ToList();
            if (selectedMatches.Count == 1)
            {
                var match = selectedMatches[0].MatchData;
                if (match.SelectedHad.Count > 0 && match.HadIsSingle) return true;
                if (match.SelectedHhad.Count > 0 && match.HhadIsSingle) return true;
            }
            return false;
        }

        private void CalculateAmountAndBonus(List<MatchCardControl> selectedMatches)
        {
            int N = selectedMatches.Count;
            if (N == 0) return;

            var oddsList = new List<List<decimal>>();
            foreach (var match in selectedMatches)
            {
                var odds = new List<decimal>();
                foreach (var h in match.MatchData.SelectedHad)
                {
                    if (decimal.TryParse(match.MatchData.GetHadOdds(h), out decimal o)) odds.Add(o);
                }
                foreach (var h in match.MatchData.SelectedHhad)
                {
                    if (decimal.TryParse(match.MatchData.GetHhadOdds(h), out decimal o)) odds.Add(o);
                }
                if (odds.Count > 0) oddsList.Add(odds);
            }

            if (oddsList.Count == 0) return;

            int betCount = 0;
            decimal maxBonus = 0m;

            if (_currentPassType == "单关")
            {
                foreach (var odds in oddsList)
                {
                    betCount += odds.Count;
                    maxBonus += odds.Max() * 2 * _currentMultiplier;
                }
            }
            else
            {
                int M = int.Parse(_currentPassType.Replace("串1", ""));
                betCount = GenerateAllBets(oddsList, M).Count;
                maxBonus = CalculateTheoreticalMaxPrize(oddsList, M, _currentMultiplier);
            }

            decimal finalAmount = betCount * 2 * _currentMultiplier;

            lblMaxBonusValue.Text = $"{maxBonus:F2} 元";
            lblAmountValue.Text = $"{finalAmount:F2} 元";
        }

        private ToolStripButton CreateAITabButton(string text, AIPlatform platform)
        {
            var btn = new ToolStripButton(text)
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                Font = new Font("微软雅黑", 10F),
                Padding = new Padding(8, 0, 8, 0),
                CheckOnClick = false,
                Tag = platform,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleRight,
                Image = GetPlatformIcon(platform)
            };
            btn.Click += (s, e) => SwitchAIPlatform(platform);
            return btn;
        }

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

            if (File.Exists(fileName))
            {
                try { return Image.FromFile(fileName); }
                catch { }
            }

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

            // 切回网页时，确保浏览器显示
            webView.Visible = true;
            infoPanel.Visible = false;

            string currentHost = webView.Source?.Host ?? "";

            bool isOnSameHost = platform switch
            {
                AIPlatform.DeepSeek => currentHost.Contains("deepseek.com"),
                AIPlatform.Kimi => currentHost.Contains("moonshot.cn"),
                AIPlatform.Doubao => currentHost.Contains("doubao.com"),
                AIPlatform.Wenxin => currentHost.Contains("baidu.com"),
                _ => false
            };

            if (isOnSameHost) return;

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

        private async Task FetchMatchesAsync()
        {
            matchListPanel.Controls.Clear();
            _allCards.Clear();
            bottomPanel.Visible = false;
            Label lblLoading = new Label { Text = "正在请求实时数据...", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) };
            matchListPanel.Controls.Add(lblLoading);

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

                matchListPanel.Controls.Clear();

                if (matches.Count > 0)
                {
                    var groupedMatches = matches
                        .GroupBy(m => m.MatchNum.Length >= 2 ? m.MatchNum.Substring(0, 2) : "00")
                        .OrderBy(g => g.Key);

                    bool isFirstGroup = true;

                    foreach (var group in groupedMatches)
                    {
                        var groupMatches = group.ToList();
                        var firstMatch = groupMatches[0];

                        DayOfWeek targetDayOfWeek = group.Key switch
                        {
                            "10" => DayOfWeek.Monday,
                            "20" => DayOfWeek.Tuesday,
                            "30" => DayOfWeek.Wednesday,
                            "40" => DayOfWeek.Thursday,
                            "50" => DayOfWeek.Friday,
                            "60" => DayOfWeek.Saturday,
                            "70" => DayOfWeek.Sunday,
                            _ => DayOfWeek.Monday
                        };

                        string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
                        string weekDayStr = weekDays[(int)targetDayOfWeek];
                        string dateStr = "";

                        if (DateTime.TryParse(firstMatch.MatchDate, out var dt))
                        {
                            int loopCount = 7;
                            while (dt.DayOfWeek != targetDayOfWeek && loopCount > 0)
                            {
                                dt = dt.AddDays(-1);
                                loopCount--;
                            }
                            dateStr = $"{dt.Month}-{dt.Day} {weekDayStr}";
                        }
                        else
                        {
                            dateStr = $"未知日期 {weekDayStr}";
                        }

                        if (!isFirstGroup)
                        {
                            Panel divider = new Panel { Width = 680, Height = 1, BackColor = Color.FromArgb(200, 200, 200), Margin = new Padding(0) };
                            matchListPanel.Controls.Add(divider);
                        }

                        FlowLayoutPanel dayContainer = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Width = 700, Margin = new Padding(0), BackColor = Color.Transparent };

                        Panel headerPanel = new Panel { Width = 680, Height = 40, BackColor = Color.White, Margin = new Padding(0) };
                        headerPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.FromArgb(220, 220, 220), 1), 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1);

                        Label lblHeader = new Label { Text = $"{dateStr}  共{groupMatches.Count}场", Font = new Font("微软雅黑", 12F), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(15, 0, 0, 0) };

                        Button btnToggle = new Button { Text = isFirstGroup ? "▲" : "▼", Dock = DockStyle.Right, Width = 45, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, BackColor = Color.Transparent };
                        btnToggle.FlatAppearance.BorderSize = 0;

                        headerPanel.Controls.Add(lblHeader);
                        headerPanel.Controls.Add(btnToggle);

                        FlowLayoutPanel cardsPanel = new FlowLayoutPanel
                        {
                            FlowDirection = FlowDirection.TopDown,
                            WrapContents = false,
                            AutoSize = true,
                            AutoSizeMode = AutoSizeMode.GrowAndShrink,
                            Width = 700,
                            Padding = new Padding(0, 5, 0, 0),
                            Margin = new Padding(0),
                            Visible = isFirstGroup
                        };

                        foreach (var match in groupMatches)
                        {
                            var card = new MatchCardControl(match);
                            card.OnMatchClicked += Card_OnMatchClicked;
                            card.OnSelectionChanged += Card_OnSelectionChanged;
                            card.OnInfoClicked += Card_OnInfoClicked; // 绑定资讯事件
                            cardsPanel.Controls.Add(card);
                            _allCards.Add(card);
                        }

                        btnToggle.Click += (s, e) =>
                        {
                            cardsPanel.Visible = !cardsPanel.Visible;
                            btnToggle.Text = cardsPanel.Visible ? "▲" : "▼";
                        };

                        dayContainer.Controls.Add(headerPanel);
                        dayContainer.Controls.Add(cardsPanel);
                        matchListPanel.Controls.Add(dayContainer);

                        isFirstGroup = false;
                    }
                }
                else
                {
                    Label lblEmpty = new Label { Text = "当前暂无竞猜场次", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) };
                    matchListPanel.Controls.Add(lblEmpty);
                }
            }
            catch (Exception ex)
            {
                matchListPanel.Controls.Clear();
                Label lblError = new Label { Text = "获取数据失败", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) };
                matchListPanel.Controls.Add(lblError);
                MessageBox.Show($"请求失败: {ex.Message}", "提示");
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
                    HomeTeamName = GetStr(m, "homeTeamAllName") ?? "主队",
                    AwayTeamName = GetStr(m, "awayTeamAllName") ?? "客队",
                    HomeTeamAbbName = GetStr(m, "homeTeamAbbName") ?? "主队",
                    AwayTeamAbbName = GetStr(m, "awayTeamAbbName") ?? "客队",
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

                if (m.TryGetProperty("poolList", out var poolList) && poolList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pool in poolList.EnumerateArray())
                    {
                        string poolCode = GetStr(pool, "poolCode");
                        bool isSingle = (pool.TryGetProperty("bettingSingle", out var bs) &&
                                        ((bs.ValueKind == JsonValueKind.Number && bs.GetInt32() == 1) ||
                                         (bs.ValueKind == JsonValueKind.True))) ||
                                        (pool.TryGetProperty("single", out var s) &&
                                        ((s.ValueKind == JsonValueKind.Number && s.GetInt32() == 1) ||
                                         (s.ValueKind == JsonValueKind.True)));

                        if (poolCode == "HAD")
                        {
                            model.HadIsSingle = isSingle;
                        }
                        else if (poolCode == "HHAD")
                        {
                            model.HhadIsSingle = isSingle;
                        }
                    }
                }

                matches.Add(model);
            }
            return matches.OrderBy(x => x.MatchNum).ToList();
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

        private string GetStr(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        private string GetNumber(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.Number ? v.ToString() : null;

        private void Card_OnSelectionChanged(object sender, MatchModel match)
        {
            UpdateBottomPanel();
        }

        private async void Card_OnMatchClicked(object sender, MatchModel match)
        {
            if (webView.CoreWebView2 == null) return;

            infoPanel.Visible = false;
            webView.Visible = true;
            aiTabStrip.Visible = true;

            string dateStr = GetChineseDate(match.MatchDate);
            string prompt = $"请根据最新的数据分析一下北京时间{dateStr}的{match.LeagueAllName}比赛，{match.HomeTeamName}对战{match.AwayTeamName}。请分析一下双方球队球员总价、球队战力、可能的比赛走势，以及各个平台预测的可能比分。";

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
            else await InjectPromptAndSendAsync(prompt, _currentPlatform);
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
            if (!string.IsNullOrEmpty(platformJs)) await webView.CoreWebView2.ExecuteScriptAsync(platformJs);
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

        /// <summary>
        /// 计算理论最高奖金（修正版）
        /// 逻辑：同一场比赛只能出一个结果，因此每场只取用户选择的最高赔率进行计算。
        /// </summary>
        /// <param name="selectedOdds">每场比赛用户选择的赔率列表。
        /// 例如: [[8.0, 12.0], [3.5]] 表示第一场选了两个比分，第二场选了一个</param>
        /// <param name="passTypeN">串关长度 N。例如 4串1 传 4, 5串3 传 3</param>
        /// <param name="multiplier">投注倍数</param>
        /// <returns>理论最高总奖金</returns>
        public static decimal CalculateTheoreticalMaxPrize(List<List<decimal>> selectedOdds, int passTypeN, int multiplier)
        {
            int totalMatches = selectedOdds.Count;
            if (totalMatches < passTypeN)
            {
                throw new ArgumentException($"选定场次({totalMatches})不能小于串关长度({passTypeN})");
            }

            // 【关键修正步骤】
            // 因为同一场比赛不可能同时中两个选项，所以在计算“最高可能奖金”时，
            // 每场比赛我们只关心那个能带来最高收益的选项。
            // 我们将每场的赔率列表简化为单个最大值。
            List<decimal> maxOddsPerMatch = new List<decimal>();
            foreach (var oddsList in selectedOdds)
            {
                if (oddsList == null || oddsList.Count == 0)
                {
                    throw new ArgumentException("每场比赛至少需要选择一个选项");
                }
                // 取出该场比赛所选选项中的最大赔率
                decimal maxOdd = oddsList.Max();
                maxOddsPerMatch.Add(maxOdd);
            }

            // 现在问题简化为：从 M 个最大赔率中，任选 N 个进行串联
            // 注意：如果是 M串1 (N=M)，则只有一种组合，即所有最大赔率相乘。
            // 如果是 M串N (N<M)，则需要计算 C(M, N) 种组合的奖金总和。

            var matchIndices = Enumerable.Range(0, totalMatches).ToList();
            var matchCombinations = GetCombinations(matchIndices, passTypeN);

            decimal totalMaxPrize = 0;

            foreach (var matchIndexCombo in matchCombinations)
            {
                // 获取这 N 场比赛对应的【最大赔率】
                var currentMaxOdds = matchIndexCombo.Select(idx => maxOddsPerMatch[idx]).ToList();

                // 计算这一注（由N个最高赔率组成）的奖金
                // 注意：这里不需要笛卡尔积了，因为每场已经只取了一个最大值
                totalMaxPrize += CalculateSingleBetPrize(currentMaxOdds);
            }

            return totalMaxPrize * multiplier;
        }

        /// <summary>
        /// 计算单注奖金
        /// </summary>
        public static decimal CalculateSingleBetPrize(List<decimal> oddsInBet)
        {
            if (oddsInBet == null || oddsInBet.Count == 0) return 0;

            decimal product = 1.0m;
            foreach (var odd in oddsInBet)
            {
                product *= odd;
            }

            return RoundPrize(BASE_STAKE * product);
        }

        private const decimal BASE_STAKE = 2.0m;

        /// <summary>
        /// 竞彩官方奖金舍入规则：保留两位小数，四舍六入五成双
        /// </summary>
        public static decimal RoundPrize(decimal value)
        {
            decimal shifted = value * 1000;
            long intPart = (long)Math.Floor(shifted);
            int thirdDigit = (int)(intPart % 10);
            decimal truncated = Math.Floor(value * 100) / 100;

            if (thirdDigit < 5) return truncated;
            if (thirdDigit > 5) return truncated + 0.01m;

            // 第三位是5，看第二位奇偶
            int secondDigit = (int)(Math.Floor(value * 100) % 10);
            return (secondDigit % 2 == 0) ? truncated : truncated + 0.01m;
        }

        /// <summary>
        /// 递归获取组合 C(n, k)
        /// </summary>
        private static List<List<T>> GetCombinations<T>(List<T> list, int length)
        {
            var result = new List<List<T>>();
            if (length == 0)
            {
                result.Add(new List<T>());
                return result;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var remaining = list.Skip(i + 1).ToList();
                var subCombinations = GetCombinations(remaining, length - 1);

                foreach (var sub in subCombinations)
                {
                    var newCombo = new List<T> { list[i] };
                    newCombo.AddRange(sub);
                    result.Add(newCombo);
                }
            }
            return result;
        }

        /// <summary>
        /// 2. 获取赔率的笛卡尔积 (处理每场多选的情况)
        /// 输入: [[1.8, 3.2], [2.0], [1.95]]
        /// 输出: [[1.8, 2.0, 1.95], [3.2, 2.0, 1.95]]
        /// </summary>
        private static List<List<decimal>> GetCartesianProduct(List<List<decimal>> lists)
        {
            if (lists == null || lists.Count == 0)
                return new List<List<decimal>> { new List<decimal>() };

            // 取第一个列表
            var firstList = lists[0];
            // 递归处理剩余列表
            var remainingLists = lists.Skip(1).ToList();
            var remainingProducts = GetCartesianProduct(remainingLists);

            var result = new List<List<decimal>>();

            // 将第一个列表的每个元素与剩余列表的组合进行拼接
            foreach (var item in firstList)
            {
                foreach (var subList in remainingProducts)
                {
                    var newCombination = new List<decimal> { item };
                    newCombination.AddRange(subList);
                    result.Add(newCombination);
                }
            }
            return result;
        }

        /// <summary>
        /// 主方法：生成所有最终注单
        /// </summary>
        /// <param name="matches">每场比赛的赔率列表</param>
        /// <param name="passType">串关类型，如4串1传4，4串2传2</param>
        private static List<List<decimal>> GenerateAllBets(List<List<decimal>> matches, int passType)
        {
            var allBets = new List<List<decimal>>();

            // 第一步：获取场次的索引组合 (例如 4串1 -> 选4个索引)
            var matchIndices = Enumerable.Range(0, matches.Count).ToList();
            var indexCombinations = GetCombinations(matchIndices, passType);

            // 第二步：对每一组场次组合，计算其赔率的笛卡尔积
            foreach (var indices in indexCombinations)
            {
                // 提取该组场次对应的赔率列表
                var currentMatchOdds = indices.Select(idx => matches[idx]).ToList();

                // 计算笛卡尔积，得到具体的注单
                var betsForThisGroup = GetCartesianProduct(currentMatchOdds);

                allBets.AddRange(betsForThisGroup);
            }

            return allBets;
        }
    }
}