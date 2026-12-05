namespace SporteryForFun
{
    using Microsoft.Web.WebView2.WinForms;
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    public class MainForm : Form
    {
        #region 1. 成员变量与常量声明

        // ------ 整体布局 ------
        private ToolStrip toolStrip;
        private SplitContainer splitContainer;
        private TableLayoutPanel _leftLayout;
        private TableLayoutPanel _rightContainer;

        // ------ 左侧：竞猜场次列表与底部面板 ------
        private FlowLayoutPanel matchListPanel;
        private Panel bottomPanel;
        private Button btnPassType;
        private Label lblBadge;
        private Button btnMultiplier;
        private Button btnSave;
        private Panel pnlMaxBonus;
        private Label lblMaxBonusTitle, lblMaxBonusValue;
        private Panel pnlAmount;
        private Label lblAmountTitle, lblAmountValue;
        private CheckBox chkOnlySelected;
        private Label lblHint;

        // ------ 左侧：选号记录列表面板 ------
        private Panel recordsListPanel;
        private FlowLayoutPanel recordsListFlow;
        private Panel _selectedRecordRow;
        private ComboBox cmbRecordFilter;
        private DateTimePicker dtpStartMonth;
        private DateTimePicker dtpEndMonth;
        private CheckBox chkShowStats;
        private Panel statsPanel;

        // 统计栏标签
        private Label lblStats1Title, lblStats1Value, lblStats1Sub;
        private Label lblStats2Title, lblStats2Value, lblStats2Sub;
        private Label lblStats3Title, lblStats3Value, lblStats3Sub;
        private Label lblStats4Title, lblStats4Value, lblStats4Sub;

        // ------ 右侧：记录明细面板 ------
        private Panel recordDetailPanel;
        private Label lblRecordDetailTitle;
        private Button btnEditRecord;
        private Button btnSaveRecord;
        private Button btnCancelRecord;
        private Button btnDeleteRecord;
        private Panel recordDetailSummaryPanel;
        private FlowLayoutPanel recordDetailCardsFlow;
        private CheckBox chkRecordIsFinal;
        private HistoryModel _currentDetailRecord;
        private bool _isEditingRecord = false;

        // ------ 右侧明细：后台自动获取比分（仅“进行中”的记录，每 1 分钟一次）------
        private System.Windows.Forms.Timer _autoScoreTimer;
        private bool _isAutoFetchingScores = false;
        private HistoryModel _pendingImmediateTarget = null; // 上一次获取未结束期间被请求补刷的记录
        private const int AutoScoreIntervalMs = 60000; // 自动获取比分的时间间隔：1 分钟

        // ------ 右侧：AI 与 资讯面板 ------
        private ToolStrip aiTabStrip;
        private Panel contentPanel;
        private WebView2 webView;
        private Panel infoPanel;
        private Label lblInfoMatchTitle;
        private TabControl infoTabControl;
        private DataGridView dgvStandings;         // 【新增】排名积分榜控件
        private MatchModel _currentInfoMatch;      // 【新增】记录当前资讯所属的比赛
        private string _pendingPrompt = null;

        // ------ 核心业务数据 ------
        private List<MatchCardControl> _allCards = new List<MatchCardControl>();
        private string _currentPassType = "";
        private int _currentMultiplier = 1;

        private enum AIPlatform { DeepSeek, Kimi, Doubao, Wenxin }
        private AIPlatform _currentPlatform = AIPlatform.DeepSeek;
        private Dictionary<AIPlatform, string> _platformLastUrls = new Dictionary<AIPlatform, string>();

        // ------ 常量与静态资源 ------
        private const string BaseUrl = "https://webapi.sporttery.cn/gateway/uniform/football/getMatchCalculatorV1.qry";
        private const string PoolCodes = "had,hhad,crs";
        private const string DbPath = "sqliteDb.db";
        private static readonly HttpClient _httpClient = new HttpClient();
        private static readonly HttpClient _scoreHttpClient = new HttpClient();
        private static readonly Dictionary<string, string> _dailyJsonCache = new Dictionary<string, string>();
        // 【新增】缓存 联赛名称 -> 联赛ID，避免重复搜索
        private static readonly Dictionary<string, int> _leagueIdCache = new Dictionary<string, int>();

        // 【新增】复用字体对象，避免循环中 new Font 导致 GDI 句柄暴增引发卡顿
        private readonly Font _boldFont = new Font("微软雅黑", 10F, FontStyle.Bold);

        // 【新增】缓存 联赛名称 -> 积分榜数据，避免同联赛不同比赛重复发起网络请求
        private static readonly Dictionary<string, List<QiuXiaoCeTeamStanding>> _standingsDataCache = new Dictionary<string, List<QiuXiaoCeTeamStanding>>();
        #endregion

        public MainForm()
        {
            InitializeUI();
            this.Load += MainForm_Load;
        }

        #region 2. UI 初始化

        private void InitializeUI()
        {
            this.Text = "竞彩数据分析系统 (AI分析版)";
            this.Size = new Size(1700, 1350);
            this.StartPosition = FormStartPosition.CenterScreen;

            // --- 顶部工具栏 ---
            toolStrip = new ToolStrip { Dock = DockStyle.Top };
            ToolStripButton btnMatches = new ToolStripButton("竞彩场次");
            ToolStripButton btnStats = new ToolStripButton("预测统计");
            ToolStripButton btnHistory = new ToolStripButton("选号记录");
            ToolStripButton btnAITemplate = new ToolStripButton("AI模板");

            btnMatches.Click += async (s, e) =>
            {
                if (recordsListPanel != null) recordsListPanel.Visible = false;
                if (_leftLayout != null) { _leftLayout.Visible = true; _leftLayout.BringToFront(); }
                SwitchRightPanel(webView);
                await FetchMatchesAsync();
            };
            btnStats.Click += (s, e) => MessageBox.Show("跳转到预测统计");
            btnHistory.Click += (s, e) => ShowRecordsList();
            btnAITemplate.Click += (s, e) => ShowAITemplateEditor();

            toolStrip.Items.Add(btnMatches);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnStats);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnHistory);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnAITemplate);
            this.Controls.Add(toolStrip);

            // --- 左右分割容器 ---
            splitContainer = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, IsSplitterFixed = true, Panel1MinSize = 680 };
            this.Controls.Add(splitContainer);
            splitContainer.BringToFront();

            // ================= 左侧布局 =================
            _leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
            _leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));

            matchListPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.FromArgb(245, 245, 245), Padding = new Padding(10) };
            _leftLayout.Controls.Add(matchListPanel, 0, 0);

            InitializeBottomPanel();
            _leftLayout.Controls.Add(bottomPanel, 0, 1);
            splitContainer.Panel1.Controls.Add(_leftLayout);

            InitializeRecordsListPanel();
            splitContainer.Panel1.Controls.Add(recordsListPanel);

            // ================= 右侧布局 =================
            _rightContainer = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
            _rightContainer.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            _rightContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            aiTabStrip = new ToolStrip { Dock = DockStyle.Fill, GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System, BackColor = Color.FromArgb(240, 240, 240), ImageScalingSize = new Size(20, 20), Padding = new Padding(5, 5, 5, 5) };

            ToolStripButton btnDeepSeek = CreateAITabButton("DeepSeek", AIPlatform.DeepSeek);
            ToolStripButton btnWenxin = CreateAITabButton("文心一言", AIPlatform.Wenxin);
            ToolStripButton btnDoubao = CreateAITabButton("豆包", AIPlatform.Doubao);
            ToolStripButton btnKimi = CreateAITabButton("Kimi", AIPlatform.Kimi);

            aiTabStrip.Items.AddRange(new ToolStripItem[] { btnDeepSeek, btnWenxin, btnDoubao, btnKimi });
            _rightContainer.Controls.Add(aiTabStrip, 0, 0);

            contentPanel = new Panel { Dock = DockStyle.Fill };
            webView = new WebView2 { Dock = DockStyle.Fill };
            webView.CoreWebView2InitializationCompleted += (s, e) =>
            {
                if (e.IsSuccess)
                {
                    webView.CoreWebView2.NavigationCompleted += CoreWebView2_NavigationCompleted;
                    webView.CoreWebView2.SourceChanged += (s2, e2) =>
                    {
                        if (webView.CoreWebView2 != null && webView.Source != null) _platformLastUrls[_currentPlatform] = webView.Source.ToString();
                    };
                    SwitchAIPlatform(AIPlatform.DeepSeek);
                }
            };
            try { webView.EnsureCoreWebView2Async(null); } catch { }
            contentPanel.Controls.Add(webView);

            InitializeInfoPanel();
            contentPanel.Controls.Add(infoPanel);

            InitializeRecordDetailPanel();
            contentPanel.Controls.Add(recordDetailPanel);

            _rightContainer.Controls.Add(contentPanel, 0, 1);
            splitContainer.Panel2.Controls.Add(_rightContainer);
        }

        private void SwitchRightPanel(Control target)
        {
            webView.Visible = (target == webView);
            infoPanel.Visible = (target == infoPanel);
            recordDetailPanel.Visible = (target == recordDetailPanel);

            if (target == webView)
            {
                aiTabStrip.Visible = true;
                if (_rightContainer != null) _rightContainer.RowStyles[0].Height = 40F;
            }
            else
            {
                aiTabStrip.Visible = false;
                if (_rightContainer != null) _rightContainer.RowStyles[0].Height = 0F;
            }

            if (target == infoPanel || target == recordDetailPanel) target.BringToFront();

            // 【修改】右侧面板切换后重新评估后台自动获取比分的运行条件：
            // 切回 AI 分析或资讯面板时明细界面隐藏，定时更新会自动停止。
            SyncAutoScoreTimer();
        }

        private void InitializeBottomPanel()
        {
            bottomPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            bottomPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.LightGray, 1), 0, 0, bottomPanel.Width, 0);

            btnPassType = new Button { Text = "单关", Location = new Point(10, 12), Size = new Size(80, 40), FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 11F, FontStyle.Bold), Cursor = Cursors.Hand };
            btnPassType.FlatAppearance.BorderColor = Color.LightGray;
            btnPassType.Click += BtnPassType_Click;

            lblBadge = new Label { Text = "0", Location = new Point(72, 3), Size = new Size(27, 27), BackColor = Color.Transparent, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 12F, FontStyle.Bold) };
            lblBadge.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush b = new SolidBrush(Color.Firebrick)) e.Graphics.FillEllipse(b, 0, 0, lblBadge.Width - 1, lblBadge.Height - 1);
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    e.Graphics.DrawString(lblBadge.Text, lblBadge.Font, textBrush, new Rectangle(0, 0, lblBadge.Width, lblBadge.Height), sf);
                }
            };

            btnMultiplier = new Button { Text = "1 倍", Location = new Point(115, 12), Size = new Size(80, 40), FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 11F, FontStyle.Bold), Cursor = Cursors.Hand };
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

            chkOnlySelected = new CheckBox { Text = "只看已选", Location = new Point(445, 22), AutoSize = true, Font = new Font("微软雅黑", 11F), Cursor = Cursors.Hand };
            chkOnlySelected.CheckedChanged += ChkOnlySelected_CheckedChanged;

            btnSave = new Button { Text = "保存", Location = new Point(610, 12), Size = new Size(100, 40), FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 12F, FontStyle.Bold), BackColor = Color.Blue, ForeColor = Color.White, Cursor = Cursors.Hand };
            btnSave.FlatAppearance.BorderColor = Color.LightGray;
            btnSave.Click += BtnSave_Click;

            lblHint = new Label { Name = "lblHint", Text = "红色框选可投单关，至少选择二场比赛", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(20, 0, 0, 0), Font = new Font("微软雅黑", 11F, FontStyle.Bold), ForeColor = Color.Firebrick, Visible = false };

            bottomPanel.Controls.AddRange(new Control[] { btnPassType, btnMultiplier, pnlMaxBonus, pnlAmount, chkOnlySelected, lblHint, lblBadge, btnSave });
            lblBadge.BringToFront();
        }

        private void InitializeInfoPanel()
        {
            infoPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Color.FromArgb(245, 245, 245) };
            Button btnBack = new Button { Text = "← 返回 AI 分析", Dock = DockStyle.Left, Width = 120, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), Cursor = Cursors.Hand };
            btnBack.FlatAppearance.BorderSize = 0;
            btnBack.Click += (s, e) => SwitchRightPanel(webView);

            lblInfoMatchTitle = new Label { Text = "比赛数据", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 12F, FontStyle.Bold) };
            topBar.Controls.Add(lblInfoMatchTitle);
            topBar.Controls.Add(btnBack);

            infoTabControl = new TabControl { Dock = DockStyle.Fill, Font = new Font("微软雅黑", 11F) };
            // 【新增】监听 Tab 切换事件
            infoTabControl.SelectedIndexChanged += async (s, e) =>
            {
                if (infoTabControl.SelectedTab.Text == "排名" && _currentInfoMatch != null)
                {
                    await LoadStandingsAsync(_currentInfoMatch);
                }
            };

            TabPage tabLineup = new TabPage("阵容") { BackColor = Color.White };
            TabPage tabStats = new TabPage("战绩") { BackColor = Color.White };
            TabPage tabRanking = new TabPage("排名") { BackColor = Color.White };

            tabLineup.Controls.Add(new Label { Text = "这里显示阵容数据...", AutoSize = true, Location = new Point(20, 20), ForeColor = Color.Gray });
            tabStats.Controls.Add(new Label { Text = "这里显示历史战绩数据...", AutoSize = true, Location = new Point(20, 20), ForeColor = Color.Gray });

            // 【新增】初始化积分榜表格
            dgvStandings = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("微软雅黑", 10F),
                MultiSelect = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 35,
                RowTemplate = { Height = 40 },
                EnableHeadersVisualStyles = false
            };

            // 【新增修复】将表头选中状态的颜色设置得和背景色一样，伪装成没有选中效果
            dgvStandings.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(245, 245, 245);
            dgvStandings.ColumnHeadersDefaultCellStyle.Font = new Font("微软雅黑", 10F, FontStyle.Bold);
            dgvStandings.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            dgvStandings.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
            dgvStandings.ColumnHeadersDefaultCellStyle.Font = new Font("微软雅黑", 10F, FontStyle.Bold);
            dgvStandings.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            dgvStandings.Columns.Add("rank", "排名");
            dgvStandings.Columns.Add("team_name", "球队");
            dgvStandings.Columns.Add("matches_played", "赛");
            dgvStandings.Columns.Add("wins", "胜");
            dgvStandings.Columns.Add("draws", "平");
            dgvStandings.Columns.Add("losses", "负");
            dgvStandings.Columns.Add("goals_for", "进球");
            dgvStandings.Columns.Add("goals_against", "失球");
            dgvStandings.Columns.Add("goals_diff", "净胜球");
            dgvStandings.Columns.Add("points", "积分");

            dgvStandings.Columns["rank"].FillWeight = 8;
            dgvStandings.Columns["team_name"].FillWeight = 30;
            dgvStandings.Columns["matches_played"].FillWeight = 8;
            dgvStandings.Columns["wins"].FillWeight = 8;
            dgvStandings.Columns["draws"].FillWeight = 8;
            dgvStandings.Columns["losses"].FillWeight = 8;
            dgvStandings.Columns["goals_for"].FillWeight = 10;
            dgvStandings.Columns["goals_against"].FillWeight = 10;
            dgvStandings.Columns["goals_diff"].FillWeight = 10;
            dgvStandings.Columns["points"].FillWeight = 10;

            foreach (DataGridViewColumn col in dgvStandings.Columns)
            {
                col.DefaultCellStyle.Alignment = (col.Name == "team_name") ? DataGridViewContentAlignment.MiddleLeft : DataGridViewContentAlignment.MiddleCenter;
                col.SortMode = DataGridViewColumnSortMode.NotSortable; // 【新增】禁用点击表头排序
            }

            tabRanking.Controls.Add(dgvStandings);

            infoTabControl.TabPages.Add(tabLineup);
            infoTabControl.TabPages.Add(tabStats);
            infoTabControl.TabPages.Add(tabRanking);

            infoPanel.Controls.Add(infoTabControl);
            infoPanel.Controls.Add(topBar);
        }

        private void InitializeRecordsListPanel()
        {
            recordsListPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(245, 245, 245), Visible = false };

            // 1. 顶部筛选工具栏
            Panel topContainer = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.FromArgb(245, 245, 245) };
            Panel recordsHeader = new Panel { Width = 680, Height = 38, BackColor = Color.White, Location = new Point(10, 2) };
            recordsHeader.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.FromArgb(220, 220, 220), 1), 0, recordsHeader.Height - 1, recordsHeader.Width, recordsHeader.Height - 1);

            cmbRecordFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("微软雅黑", 10F), Width = 90, Location = new Point(8, 5) };
            cmbRecordFilter.Items.AddRange(new string[] { "全部状态", "进行中", "已中奖", "未中奖" });

            Label lblRangeTitle = new Label { Text = "范围", AutoSize = true, Location = new Point(115, 8), Font = new Font("微软雅黑", 10F), ForeColor = Color.Black };

            dtpStartMonth = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Font = new Font("微软雅黑", 10F), Width = 110, Location = new Point(153, 5) };
            Label lblTo = new Label { Text = "到", AutoSize = true, Location = new Point(265, 8), Font = new Font("微软雅黑", 10F), ForeColor = Color.Black };
            dtpEndMonth = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Font = new Font("微软雅黑", 10F), Width = 110, Location = new Point(293, 5) };

            Button btnRefresh = new Button { Text = "刷新", FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 9F), Size = new Size(60, 26), Location = new Point(423, 6), Cursor = Cursors.Hand };
            btnRefresh.FlatAppearance.BorderColor = Color.LightGray;
            Button btnReset = new Button { Text = "重置", FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 9F), Size = new Size(60, 26), Location = new Point(493, 6), Cursor = Cursors.Hand };
            btnReset.FlatAppearance.BorderColor = Color.LightGray;

            chkShowStats = new CheckBox { Text = "统计", AutoSize = true, Location = new Point(563, 8), Font = new Font("微软雅黑", 9F), Checked = false, Cursor = Cursors.Hand };
            // 【新增】导入按钮
            Button btnImport = new Button
            {
                Text = "导入",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("微软雅黑", 9F),
                Size = new Size(50, 26),
                Location = new Point(618, 6),
                Cursor = Cursors.Hand
            };
            btnImport.FlatAppearance.BorderColor = Color.LightGray;
            btnImport.Click += (s, e) => ImportHistoryFromImage();

            // 初始化默认条件
            cmbRecordFilter.SelectedIndex = 0;
            dtpStartMonth.Value = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            dtpEndMonth.Value = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);

            // 绑定即时刷新事件
            cmbRecordFilter.SelectedIndexChanged += (s, e) => ShowRecordsList();
            dtpStartMonth.ValueChanged += (s, e) => ShowRecordsList();
            dtpEndMonth.ValueChanged += (s, e) => ShowRecordsList();
            btnRefresh.Click += (s, e) => ShowRecordsList();
            btnReset.Click += (s, e) =>
            {
                cmbRecordFilter.SelectedIndex = 0;
                dtpStartMonth.Value = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
                dtpEndMonth.Value = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
                ShowRecordsList();
            };

            recordsHeader.Controls.Add(cmbRecordFilter);
            recordsHeader.Controls.Add(lblRangeTitle);
            recordsHeader.Controls.Add(dtpStartMonth);
            recordsHeader.Controls.Add(lblTo);
            recordsHeader.Controls.Add(dtpEndMonth);
            recordsHeader.Controls.Add(btnRefresh);
            recordsHeader.Controls.Add(btnReset);
            recordsHeader.Controls.Add(chkShowStats);
            recordsHeader.Controls.Add(btnImport);
            topContainer.Controls.Add(recordsHeader);

            // 2. 统计信息看板
            // ================== 统计数据栏 ==================
            // 恢复原本的背景色
            statsPanel = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = Color.FromArgb(245, 245, 245), Visible = false };

            Panel CreateStatBlock(int x, out Label t, out Label v, out Label s)
            {
                // 【修改点】把卡片底色从纯白改为极浅的灰蓝色，与下方纯白列表区分
                Panel p = new Panel { Width = 155, Height = 56, Location = new Point(15 + x, 2), BackColor = Color.FromArgb(255, 247, 252) };

                // 边框也顺便稍微带一点冷色调
                p.Paint += (e, args) => args.Graphics.DrawRectangle(new Pen(Color.FromArgb(210, 220, 230)), 0, 0, p.Width - 1, p.Height - 1);

                t = new Label { Text = "", AutoSize = false, Width = 155, Height = 16, Location = new Point(0, 2), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 9F), ForeColor = Color.DimGray };
                v = new Label { Text = "0", AutoSize = false, Width = 155, Height = 22, Location = new Point(0, 18), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 13F, FontStyle.Bold), ForeColor = Color.Black };
                s = new Label { Text = "", AutoSize = false, Width = 155, Height = 15, Location = new Point(0, 40), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 8.5F), ForeColor = Color.DimGray };

                p.Controls.Add(t);
                p.Controls.Add(v);
                p.Controls.Add(s);
                return p;
            }

            statsPanel.Controls.Add(CreateStatBlock(0, out lblStats1Title, out lblStats1Value, out lblStats1Sub));
            statsPanel.Controls.Add(CreateStatBlock(165, out lblStats2Title, out lblStats2Value, out lblStats2Sub));
            statsPanel.Controls.Add(CreateStatBlock(330, out lblStats3Title, out lblStats3Value, out lblStats3Sub));
            statsPanel.Controls.Add(CreateStatBlock(495, out lblStats4Title, out lblStats4Value, out lblStats4Sub));

            chkShowStats.CheckedChanged += (s, e) => { statsPanel.Visible = chkShowStats.Checked; };

            // 3. 记录列表容器
            recordsListFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10, 0, 10, 10), BackColor = Color.FromArgb(245, 245, 245) };

            // 注意：Dock=Fill 最后添加，或者使用 AddRange 保证层级正确（后添加的在上面）
            recordsListPanel.Controls.Add(recordsListFlow);
            recordsListPanel.Controls.Add(statsPanel);
            recordsListPanel.Controls.Add(topContainer);
        }

        private void InitializeRecordDetailPanel()
        {
            recordDetailPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            Panel detailTopBar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Color.FromArgb(245, 245, 245) };

            Button btnDetailBack = new Button { Text = "← 返回 AI 分析", Dock = DockStyle.Left, Width = 130, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), Cursor = Cursors.Hand };
            btnDetailBack.FlatAppearance.BorderSize = 0;
            btnDetailBack.Click += (s, e) => SwitchRightPanel(webView);

            lblRecordDetailTitle = new Label { Text = "选号记录明细", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("微软雅黑", 12F, FontStyle.Bold) };

            btnEditRecord = new Button { Text = "修改", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            btnEditRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnEditRecord.Click += BtnEditRecord_Click;

            btnSaveRecord = new Button { Text = "保存", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Blue, Cursor = Cursors.Hand, Visible = false };
            btnSaveRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnSaveRecord.Click += BtnSaveRecord_Click;

            btnCancelRecord = new Button { Text = "取消", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
            btnCancelRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnCancelRecord.Click += BtnCancelRecord_Click;

            btnDeleteRecord = new Button { Text = "删除", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Firebrick, Cursor = Cursors.Hand };
            btnDeleteRecord.FlatAppearance.BorderSize = 0;
            btnDeleteRecord.Click += BtnDeleteRecord_Click;

            detailTopBar.Controls.Add(lblRecordDetailTitle);
            detailTopBar.Controls.Add(btnEditRecord);
            detailTopBar.Controls.Add(btnSaveRecord);
            detailTopBar.Controls.Add(btnCancelRecord);
            detailTopBar.Controls.Add(btnDeleteRecord);
            detailTopBar.Controls.Add(btnDetailBack);

            recordDetailSummaryPanel = new Panel { Dock = DockStyle.Top, Height = 65, BackColor = Color.FromArgb(250, 250, 250) };
            recordDetailSummaryPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.FromArgb(220, 220, 220), 1), 0, recordDetailSummaryPanel.Height - 1, recordDetailSummaryPanel.Width, recordDetailSummaryPanel.Height - 1);

            recordDetailCardsFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10), BackColor = Color.FromArgb(245, 245, 245) };

            // 利用反射开启面板的双缓冲，彻底解决动态添加控件时的闪烁
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailSummaryPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailCardsFlow, true, null);

            recordDetailPanel.Controls.Add(recordDetailCardsFlow);
            recordDetailPanel.Controls.Add(recordDetailSummaryPanel);
            recordDetailPanel.Controls.Add(detailTopBar);
        }

        /// <summary>
        /// 异步加载联赛积分榜数据（优先从缓存读取）
        /// </summary>
        private async Task LoadStandingsAsync(MatchModel match)
        {
            if (dgvStandings.Tag?.ToString() == match.MatchId) return;

            dgvStandings.Rows.Clear();
            dgvStandings.Tag = match.MatchId;
            lblInfoMatchTitle.Text = $"{match.HomeTeamName} VS {match.AwayTeamName} (正在加载积分榜...)";

            try
            {
                string leagueName = match.LeagueAbbName;
                if (string.IsNullOrEmpty(leagueName)) return;

                List<QiuXiaoCeTeamStanding> standingsData;

                // 优先从缓存中提取数据
                if (_standingsDataCache.TryGetValue(leagueName, out var cachedData))
                {
                    standingsData = cachedData;
                }
                else
                {
                    // 缓存不存在，发起网络请求
                    standingsData = await FetchStandingsDataFromApiAsync(leagueName);
                    if (standingsData == null)
                    {
                        MessageBox.Show($"未在数据源找到联赛【{leagueName}】的积分榜数据。", "提示");
                        return;
                    }
                    _standingsDataCache[leagueName] = standingsData; // 写入缓存
                }

                // ================= 渲染 UI =================
                dgvStandings.SuspendLayout();

                bool isMatchHomeTeam(string name) => IsTeamNameMatch(name, match.HomeTeamAbbName) || IsTeamNameMatch(name, match.HomeTeamName);
                bool isMatchAwayTeam(string name) => IsTeamNameMatch(name, match.AwayTeamAbbName) || IsTeamNameMatch(name, match.AwayTeamName);

                foreach (var team in standingsData)
                {
                    int rowIndex = dgvStandings.Rows.Add(
                        team.rank, team.team_name, team.matches_played, team.wins, team.draws,
                        team.losses, team.goals_for, team.goals_against, team.goals_diff, team.points
                    );

                    var rowStyle = dgvStandings.Rows[rowIndex].DefaultCellStyle;

                    if (isMatchHomeTeam(team.team_name))
                    {
                        rowStyle.BackColor = Color.FromArgb(255, 235, 235);
                        rowStyle.ForeColor = Color.Firebrick;
                        rowStyle.Font = _boldFont;
                    }
                    else if (isMatchAwayTeam(team.team_name))
                    {
                        rowStyle.BackColor = Color.FromArgb(235, 245, 255);
                        rowStyle.ForeColor = Color.RoyalBlue;
                        rowStyle.Font = _boldFont;
                    }
                }

                dgvStandings.ClearSelection();
                dgvStandings.CurrentCell = null;
                dgvStandings.ResumeLayout();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载积分榜异常: {ex.Message}", "错误");
            }
            finally
            {
                lblInfoMatchTitle.Text = $"{match.HomeTeamName} VS {match.AwayTeamName}";
            }
        }

        /// <summary>
        /// 【新增】改进的队名模糊匹配
        /// </summary>
        private bool IsTeamNameMatch(string apiTeamName, string userTeamName)
        {
            if (string.IsNullOrWhiteSpace(apiTeamName) || string.IsNullOrWhiteSpace(userTeamName)) return false;

            apiTeamName = apiTeamName.Trim().Replace(" ", "").Replace("俱乐部", "").Replace("队", "");
            userTeamName = userTeamName.Trim().Replace(" ", "");

            if (apiTeamName.Equals(userTeamName, StringComparison.OrdinalIgnoreCase)) return true;
            if (apiTeamName.Contains(userTeamName) || userTeamName.Contains(apiTeamName)) return true;

            string shorter = userTeamName.Length <= apiTeamName.Length ? userTeamName : apiTeamName;
            string longer = userTeamName.Length > apiTeamName.Length ? userTeamName : apiTeamName;

            if (shorter.Length >= 2 && shorter.Length <= 4)
            {
                bool allCharsMatch = true;
                foreach (char c in shorter)
                {
                    if (!longer.Contains(c)) { allCharsMatch = false; break; }
                }
                if (allCharsMatch) return true;
            }
            return false;
        }


        // 原有的 Card_OnInfoClicked 替换为以下代码，确保记录 _currentInfoMatch
        private void Card_OnInfoClicked(object sender, MatchModel match)
        {
            _currentInfoMatch = match;
            SwitchRightPanel(infoPanel);
            lblInfoMatchTitle.Text = $"{match.HomeTeamName} VS {match.AwayTeamName}";

            // 【修改点】默认切换到“排名”页 (索引为 2)
            if (infoTabControl.SelectedIndex == 2)
            {
                // 如果当前已经在排名页，由于点击了不同的比赛，需要强制刷新数据
                dgvStandings.Tag = null; // 清空之前的比赛标识缓存
                _ = LoadStandingsAsync(match); // 直接触发加载
            }
            else
            {
                // 如果当前在阵容或战绩页，切换到排名页（这会自动触发 SelectedIndexChanged 事件去加载数据）
                infoTabControl.SelectedIndex = 2;
            }
        }

        #endregion

        #region 3. 左侧选号面板交互与计算 (金额、过关、倍数)

        private async void MainForm_Load(object sender, EventArgs e)
        {
            splitContainer.SplitterDistance = 730;

            // 【修改】不再在窗体加载时就启动后台定时器：只有打开“选号记录”页面、选中某条“进行中”的记录
            // 并使右侧明细界面显示后，自动获取比分才有意义；启停统一交给 SyncAutoScoreTimer() 按需控制。
            // 这里只保留窗口关闭时的兜底停止。
            this.FormClosing += (s2, e2) => StopAutoScoreTimer();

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
            try
            {
                var selectedMatches = _allCards.Where(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0).Select(c => c.MatchData).ToList();
                if (selectedMatches.Count == 0) { MessageBox.Show("请先选择至少一场比赛的结果", "提示"); return; }
                if (string.IsNullOrEmpty(_currentPassType)) { MessageBox.Show("请先选择过关方式", "提示"); return; }

                var summary = ComputeBetSummary(selectedMatches);
                if (summary.betCount == 0) { MessageBox.Show("没有可用的赔率数据", "提示"); return; }

                var history = new HistoryModel
                {
                    matchModels = selectedMatches,
                    CurrentPassType = _currentPassType,
                    CurrentMultiplier = _currentMultiplier,
                    CostMoney = summary.amount,
                    MaxBonus = summary.maxBonus,
                    FinalBonus = 0m,
                    ActualBonus = 0m,
                    IsFinal = false,
                    SavedTime = DateTime.Now
                };

                long newId = ModelDbHelper<HistoryModel>.Add(history);
                history.Id = newId;

                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    var saved = db.GetById(newId);
                    if (saved != null) { _currentDetailRecord = saved; ShowRecordDetail(saved); }
                    else { _currentDetailRecord = history; ShowRecordDetail(history); }
                }
            }
            catch (Exception ex) { MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); }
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

        /// <summary>
        /// 更新底部选号统计面板的显示状态和具体金额。
        /// </summary>
        public void UpdateBottomPanel(bool forceResetPassType = false)
        {
            var selectedMatches = _allCards.Where(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0).ToList();
            int matchCount = selectedMatches.Count;

            // 如果未选择任何比赛，收缩底部面板
            if (matchCount == 0)
            {
                bottomPanel.Visible = false;
                if (_leftLayout != null) _leftLayout.RowStyles[1].Height = 0F;
                if (chkOnlySelected.Checked) ChkOnlySelected_CheckedChanged(null, null);
                return;
            }

            bottomPanel.Visible = true;
            if (_leftLayout != null) _leftLayout.RowStyles[1].Height = 65F; // 展开底部面板

            bool hasSingle = CheckHasSingle();

            // 特殊限制：只选了一场，且不支持单关，显示红色提示文本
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

            // 正常显示各控件
            lblHint.Visible = false;
            btnPassType.Visible = true;
            lblBadge.Visible = true;
            btnMultiplier.Visible = true;
            pnlMaxBonus.Visible = true;
            pnlAmount.Visible = true;
            chkOnlySelected.Visible = true;

            lblBadge.Text = matchCount.ToString();

            // 验证当前的过关方式是否合法，如果不合法，重置为默认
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
                if (int.TryParse(passType.Replace("串1", ""), out int x)) return x >= 2 && x <= matchCount;
            }
            return false;
        }

        private int GetSelectedMatchCount() => _allCards.Count(c => c.MatchData.SelectedHad.Count > 0 || c.MatchData.SelectedHhad.Count > 0);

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

        /// <summary>
        /// 计算当前选号的注数、花费金额和理论最高奖金
        /// </summary>
        private (int betCount, decimal amount, decimal maxBonus) ComputeBetSummary(List<MatchModel> selectedMatches, string passType = "", int multiplier = 0)
        {
            var _passType = string.IsNullOrEmpty(passType) ? _currentPassType : passType;
            var _multiplier = multiplier <= 0 ? _currentMultiplier : multiplier;

            int N = selectedMatches.Count;
            if (N == 0) return (0, 0m, 0m);

            // 收集每场比赛选择的赔率
            var oddsList = new List<List<decimal>>();
            foreach (var match in selectedMatches)
            {
                var odds = new List<decimal>();
                if (match.SelectedHad != null)
                    foreach (var h in match.SelectedHad) if (decimal.TryParse(match.GetHadOdds(h), out decimal o)) odds.Add(o);
                if (match.SelectedHhad != null)
                    foreach (var h in match.SelectedHhad) if (decimal.TryParse(match.GetHhadOdds(h), out decimal o)) odds.Add(o);
                if (odds.Count > 0) oddsList.Add(odds);
            }

            if (oddsList.Count == 0) return (0, 0m, 0m);

            int betCount = 0;
            decimal maxBonus = 0m;

            if (_passType == "单关")
            {
                // 单关：每场比赛算一注
                foreach (var odds in oddsList) { betCount += odds.Count; maxBonus += odds.Max() * 2 * _multiplier; }
            }
            else
            {
                // 串关：利用排列组合生成所有注单
                if (int.TryParse(_passType.Replace("串1", ""), out int M) && M >= 2)
                {
                    betCount = GenerateAllBets(oddsList, M).Count;
                    maxBonus = CalculateTheoreticalMaxPrize(oddsList, M, _multiplier);
                }
            }

            return (betCount, betCount * 2 * _multiplier, maxBonus);
        }

        private void CalculateAmountAndBonus(List<MatchCardControl> selectedMatches)
        {
            if (selectedMatches.Count == 0) return;
            try
            {
                var models = selectedMatches.Select(c => c.MatchData).ToList();
                var summary = ComputeBetSummary(models);
                lblMaxBonusValue.Text = $"{summary.maxBonus:F2} 元";
                lblAmountValue.Text = $"{summary.amount:F2} 元";
            }
            catch { lblMaxBonusValue.Text = "0.00 元"; lblAmountValue.Text = "0.00 元"; }
        }

        #endregion

        #region 4. 选号记录列表与数据统计 (包含筛选、统计看板)

        // 【修改】triggerImmediateFetch：选中记录后是否立即获取一次比分；
        // 后台自动刷新列表时传 false，避免重建时又触发一次“立即获取”造成背靠背的重复请求。
        private void ShowRecordsList(bool triggerImmediateFetch = true)
        {
            if (_leftLayout != null) _leftLayout.Visible = false;
            if (recordsListPanel == null) return;
            recordsListPanel.Visible = true;
            recordsListPanel.BringToFront();

            // 挂起布局，防止加载数据时闪烁
            recordsListFlow.SuspendLayout();
            recordsListFlow.Controls.Clear();
            _selectedRecordRow = null;

            List<HistoryModel> records;
            try
            {
                using (var db = new DatabaseHelper<HistoryModel>(DbPath)) records = db.GetAll();
            }
            catch (Exception ex)
            {
                recordsListFlow.Controls.Add(new Label { Text = "加载记录失败: " + ex.Message, AutoSize = true, ForeColor = Color.Firebrick, Padding = new Padding(15) });
                recordsListFlow.ResumeLayout();
                return;
            }

            records = records.OrderByDescending(r => r.SavedTime).ToList();

            // 1. 状态筛选
            string filter = cmbRecordFilter?.SelectedItem?.ToString() ?? "全部状态";
            if (filter != "全部状态")
            {
                records = records.Where(r =>
                {
                    bool allEntered = r.matchModels != null && r.matchModels.Count > 0 && r.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);
                    if (!allEntered) return filter == "进行中";
                    else return (r.FinalBonus > 0) ? (filter == "已中奖") : (filter == "未中奖");
                }).ToList();
            }

            // 2. 时间范围筛选
            if (dtpStartMonth != null && dtpEndMonth != null)
            {
                DateTime start = new DateTime(dtpStartMonth.Value.Year, dtpStartMonth.Value.Month, 1);
                DateTime end = new DateTime(dtpEndMonth.Value.Year, dtpEndMonth.Value.Month, 1).AddMonths(1).AddSeconds(-1);
                records = records.Where(r => r.SavedTime >= start && r.SavedTime <= end).ToList();
            }

            // 3. 更新统计数据看板：仅统计正式记录
            UpdateStatistics(records);

            if (records.Count == 0)
            {
                recordsListFlow.Controls.Add(new Label { Text = "暂无符合条件的记录", AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(15), Font = new Font("微软雅黑", 12F) });

                if (_currentDetailRecord == null || !records.Any(r => r.Id == _currentDetailRecord.Id))
                {
                    _currentDetailRecord = null;
                    SwitchRightPanel(webView);
                }
                recordsListFlow.ResumeLayout();
                return;
            }

            // 默认选中第一条（或者保留之前选中的那条）
            HistoryModel targetRecord = _currentDetailRecord != null ? records.FirstOrDefault(r => r.Id == _currentDetailRecord.Id) : null;
            if (targetRecord == null) targetRecord = records[0];

            // 【修改】若右侧明细已经在显示这条记录（处于查看态，且本次不需要立即取比分），
            // 则只更新左侧列表的选中高亮，不重建右侧明细，避免后台每分钟自动刷新时闪一次。
            bool keepDetail = !triggerImmediateFetch
                              && _currentDetailRecord != null
                              && _currentDetailRecord.Id == targetRecord.Id
                              && recordDetailPanel != null && recordDetailPanel.Visible
                              && !_isEditingRecord;

            foreach (var rec in records)
            {
                var row = CreateRecordRow(rec);
                recordsListFlow.Controls.Add(row);
                if (rec.Id == targetRecord.Id)
                {
                    if (keepDetail)
                    {
                        // 明细保持不变，只把选中高亮移到新生成的行上
                        _selectedRecordRow = row;
                        row.BackColor = Color.FromArgb(235, 245, 255);
                        row.Invalidate();
                    }
                    else
                    {
                        SelectRecordRow(row, rec, triggerImmediateFetch);
                    }
                }
            }

            recordsListFlow.ResumeLayout();
        }

        /// <summary>
        /// 根据当前筛选出的列表，重新计算统计栏的 4 个指标。
        /// </summary>
        private void UpdateStatistics(List<HistoryModel> records)
        {
            if (lblStats1Title == null) return;

            List<HistoryModel> finalRecords = records.Where(r => r.IsFinal == true).ToList();

            int totalCount = finalRecords.Count;
            decimal totalCost = finalRecords.Sum(r => r.CostMoney);

            int winCount = finalRecords.Count(r => r.FinalBonus > 0);
            decimal totalBonus = finalRecords.Sum(r => r.FinalBonus);

            decimal totalProfit = totalBonus - totalCost;
            double winRate = totalCount > 0 ? (double)winCount / totalCount * 100 : 0;
            double profitRate = totalCost > 0 ? (double)totalProfit / (double)totalCost * 100 : 0;

            lblStats1Title.Text = "正式方案数";
            lblStats1Value.Text = totalCount.ToString();
            lblStats1Sub.Text = $"金额 {totalCost:F2} 元";

            lblStats2Title.Text = "中奖方案数";
            lblStats2Value.Text = winCount.ToString();
            lblStats2Value.ForeColor = Color.Red;
            lblStats2Sub.Text = $"奖金 {totalBonus:F2} 元";

            lblStats3Title.Text = "方案中奖率";
            lblStats3Value.Text = $"{winRate:F1}%";
            lblStats3Sub.Text = $"盈利 {totalProfit:F2} 元";
            lblStats3Sub.ForeColor = totalProfit >= 0 ? Color.Green : Color.Red;

            lblStats4Title.Text = "盈利率";
            lblStats4Value.Text = $"{profitRate:F1}%";
            lblStats4Value.ForeColor = profitRate >= 0 ? Color.Green : Color.Red;
            lblStats4Sub.Text = "";
        }

        /// <summary>
        /// 生成记录列表中的单行 UI
        /// </summary>
        private Panel CreateRecordRow(HistoryModel record)
        {
            Panel row = new Panel { Width = 680, Height = 70, BackColor = Color.White, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 0, 6) };
            row.Paint += (s, e) =>
            {
                var p = (Panel)s;
                using var pen = new Pen(p.BackColor == Color.White ? Color.FromArgb(220, 220, 220) : Color.FromArgb(180, 200, 230));
                e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            };

            Label lblTime = new Label { Text = record.SavedTime.ToString("yyyy-MM-dd HH:mm:ss"), Location = new Point(15, 10), AutoSize = true, Font = new Font("微软雅黑", 11F, FontStyle.Bold), ForeColor = Color.Black };

            // 判断是否已全部录入比分
            bool allEntered = record.matchModels != null && record.matchModels.Count > 0 && record.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);

            Label lblStatus = new Label { Location = new Point(260, 10), AutoSize = true, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            if (!allEntered)
            {
                lblStatus.Text = "进行中";
                lblStatus.ForeColor = Color.DarkOrange;
            }
            else
            {
                lblStatus.Text = record.FinalBonus > 0 ? "已中奖" : "未中奖";
                lblStatus.ForeColor = record.FinalBonus > 0 ? Color.Red : Color.Gray;
            }

            Label lblCost = new Label { Text = $"花费 {record.CostMoney:F2} 元", Location = new Point(440, 10), AutoSize = true, Font = new Font("微软雅黑", 11F), ForeColor = Color.Black };

            Label lblFinalBadge = null;
            if (record.IsFinal == true)
            {
                lblFinalBadge = new Label
                {
                    Text = "正式",
                    Location = new Point(620, 25),
                    Size = new Size(32, 20),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("微软雅黑", 8.5F, FontStyle.Bold),
                    BackColor = Color.Firebrick,
                    ForeColor = Color.White,
                    Cursor = Cursors.Hand
                };
            }

            int matchCount = record.matchModels?.Count ?? 0;
            Label lblPass = new Label { Text = $"{record.CurrentPassType}  ×  {record.CurrentMultiplier}倍  ·  共{matchCount}场", Location = new Point(15, 38), AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.DimGray };

            row.Controls.Add(lblTime);
            row.Controls.Add(lblStatus);
            row.Controls.Add(lblCost);
            if (lblFinalBadge != null) row.Controls.Add(lblFinalBadge);
            row.Controls.Add(lblPass);

            // 如果已出结果，处理下方的奖金和盈利显示
            if (allEntered)
            {
                if (record.FinalBonus > 0)
                {
                    Label lblBonus = new Label
                    {
                        Text = $"奖金 {record.FinalBonus:F2} 元",
                        Location = new Point(260, 38),
                        AutoSize = true,
                        Font = new Font("微软雅黑", 11F),
                        ForeColor = Color.Red
                    };
                    row.Controls.Add(lblBonus);
                    lblBonus.Click += (s, e) => SelectRecordRow(row, record);
                }

                decimal profit = record.FinalBonus - record.CostMoney;
                Label lblProfit = new Label
                {
                    Text = $"盈利 {profit:F2} 元",
                    Location = new Point(440, 38),
                    AutoSize = true,
                    Font = new Font("微软雅黑", 11F),
                    ForeColor = profit >= 0 ? Color.Green : Color.Red
                };
                row.Controls.Add(lblProfit);
                lblProfit.Click += (s, e) => SelectRecordRow(row, record);
            }

            EventHandler onClick = (s, e) => SelectRecordRow(row, record);
            row.Click += onClick; lblTime.Click += onClick; lblStatus.Click += onClick; lblCost.Click += onClick; lblPass.Click += onClick;
            if (lblFinalBadge != null) lblFinalBadge.Click += onClick;

            return row;
        }

        private void SelectRecordRow(Panel row, HistoryModel record, bool fetchScoresImmediately = true)
        {
            // 取消之前的高亮
            if (_selectedRecordRow != null) { _selectedRecordRow.BackColor = Color.White; _selectedRecordRow.Invalidate(); }
            // 设置当前高亮
            _selectedRecordRow = row;
            row.BackColor = Color.FromArgb(235, 245, 255); // 浅蓝色背景
            row.Invalidate();

            // 【修改】选中记录并显示明细后立即获取一次最新比分（fetchScoresImmediately 控制），随后由定时器按 1 分钟周期更新
            ShowRecordDetail(record, fetchScoresImmediately);
        }

        #endregion

        #region 5. 右侧选号记录明细 (查看、修改比分、保存、删除)

        private void ShowRecordDetail(HistoryModel record, bool fetchImmediately = false)
        {
            try
            {
                _currentDetailRecord = record;
                _isEditingRecord = false;

                // 恢复查看状态下的按钮显示
                btnEditRecord.Visible = true;
                btnSaveRecord.Visible = false;
                btnCancelRecord.Visible = false;
                btnDeleteRecord.Enabled = true;
                btnDeleteRecord.BackColor = Color.Firebrick;

                lblRecordDetailTitle.Text = $"记录明细  {record.SavedTime:yyyy-MM-dd HH:mm}  {record.CurrentPassType}  {record.CurrentMultiplier}倍";

                // 利用挂起布局来防止添加卡片时的闪烁
                recordDetailCardsFlow.SuspendLayout();
                recordDetailSummaryPanel.SuspendLayout();

                recordDetailCardsFlow.Controls.Clear();
                if (record.matchModels != null)
                {
                    foreach (var m in record.matchModels)
                    {
                        var card = new MatchCardControl(m, readOnly: true);
                        card.SetScoreEditable(false); // 确保初始为只读比分
                        card.OnScoreChanged += Card_OnScoreChanged;
                        recordDetailCardsFlow.Controls.Add(card);
                    }
                }

                // 注意：必须在卡片添加完成之后再更新汇总栏，否则会读到旧卡片的比分数据
                UpdateRecordDetailSummary(record);

                recordDetailCardsFlow.ResumeLayout(false);
                recordDetailCardsFlow.PerformLayout();
                recordDetailSummaryPanel.ResumeLayout(false);
                recordDetailSummaryPanel.PerformLayout();

                SwitchRightPanel(recordDetailPanel);

                // 【修改】只有“进行中”的记录才需要自动获取比分：选中记录后立刻取一次，
                // 之后由定时器按 1 分钟周期更新；非“进行中”的记录则停止定时器。
                SyncAutoScoreTimer(fetchImmediately);
            }
            catch (Exception ex) { MessageBox.Show($"显示记录失败: {ex.Message}", "错误"); }
        }

        private void BtnEditRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            // 【修改】点击“修改”后不再自动获取比分，只做单纯的编辑操作；
            // 进入编辑模式后，后台定时器会因 _isEditingRecord = true 自动暂停获取。
            _isEditingRecord = true;

            // 【修改】进入修改模式后停止后台自动获取比分，只做单纯的编辑
            SyncAutoScoreTimer();

            btnEditRecord.Visible = false;
            btnSaveRecord.Visible = true;
            btnCancelRecord.Visible = true;
            btnDeleteRecord.Enabled = false;
            btnDeleteRecord.BackColor = Color.Gray;

            foreach (Control ctrl in recordDetailCardsFlow.Controls)
            {
                if (ctrl is MatchCardControl card)
                {
                    // 刷新卡片显示并切换为可编辑状态（比分数据以当前记录为准）
                    card.RefreshData();
                    card.SetScoreEditable(true);
                }
            }

            // 重建汇总栏，使“正式”复选框进入可编辑状态
            UpdateRecordDetailSummary(_currentDetailRecord);
        }

        private void BtnCancelRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            // 取消修改：从数据库重新读取原数据覆盖当前显示
            using (var db = new DatabaseHelper<HistoryModel>(DbPath))
            {
                var originalRecord = db.GetById(_currentDetailRecord.Id);
                if (originalRecord != null)
                {
                    ShowRecordDetail(originalRecord);
                }
                else
                {
                    ShowRecordDetail(_currentDetailRecord);
                }
            }
            if (recordsListPanel.Visible) ShowRecordsList(false);
        }

        private void BtnSaveRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            _currentDetailRecord.IsFinal = chkRecordIsFinal?.Checked ?? (_currentDetailRecord.IsFinal == true);

            // 判断是否全部输入完毕
            bool allEntered = _currentDetailRecord.matchModels != null && _currentDetailRecord.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);

            if (allEntered)
            {
                // 如果全部输入了，计算出最终结果并保存
                decimal prize = CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList());
                _currentDetailRecord.FinalBonus = prize;
                _currentDetailRecord.ActualBonus = prize - _currentDetailRecord.CostMoney;
            }
            else
            {
                // 如果没输入完，奖金归零，状态保持“进行中”
                _currentDetailRecord.FinalBonus = 0;
                _currentDetailRecord.ActualBonus = -_currentDetailRecord.CostMoney;
            }

            try
            {
                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    db.Update(_currentDetailRecord);
                }

                ShowRecordDetail(_currentDetailRecord);

                if (recordsListPanel.Visible) ShowRecordsList(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败: {ex.Message}", "错误");
            }
        }

        private void BtnDeleteRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            var result = MessageBox.Show("确定删除这条选号记录吗？", "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes) return;

            try
            {
                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    db.Delete(_currentDetailRecord.Id);
                }

                _currentDetailRecord = null;

                if (recordsListPanel.Visible) ShowRecordsList(false);
                else SwitchRightPanel(webView);
            }
            catch (Exception ex) { MessageBox.Show($"删除失败: {ex.Message}", "错误"); }
        }

        /// <summary>
        /// 当输入比分发生变化时触发，用于实时更新下方汇总栏的中奖状态
        /// </summary>
        private void Card_OnScoreChanged(MatchCardControl card)
        {
            if (_isEditingRecord)
            {
                UpdateRecordDetailSummary(_currentDetailRecord);
            }
        }

        /// <summary>
        /// 刷新右侧明细顶部的汇总栏（花费、理论最高奖、中奖情况、过关方式）
        /// </summary>
        private void UpdateRecordDetailSummary(HistoryModel record, string forceStatusText = null, Color? forceStatusColor = null)
        {
            recordDetailSummaryPanel.SuspendLayout();
            recordDetailSummaryPanel.Controls.Clear();

            Font titleFont = new Font("微软雅黑", 9F);
            Font valueFont = new Font("微软雅黑", 12F, FontStyle.Bold);

            Panel MakePanel(int x, string title, string value, Color valueColor, int width = 150)
            {
                Panel p = new Panel { Location = new Point(x, 5), Size = new Size(width, 65) };
                TableLayoutPanel tbl = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0), Padding = new Padding(0) };
                tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
                tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

                Label lblTitle = new Label { Text = title, Dock = DockStyle.Fill, Font = titleFont, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleCenter, AutoSize = false };
                Label lblValue = new Label { Text = value, Dock = DockStyle.Fill, Font = valueFont, ForeColor = valueColor, TextAlign = ContentAlignment.MiddleCenter, AutoSize = false, Padding = new Padding(0, 0, 0, 5) };

                tbl.Controls.Add(lblTitle, 0, 0);
                tbl.Controls.Add(lblValue, 0, 1);
                p.Controls.Add(tbl);
                return p;
            }

            recordDetailSummaryPanel.Controls.Add(MakePanel(15, "花费金额", $"{record.CostMoney:F2} 元", Color.Red, 150));
            recordDetailSummaryPanel.Controls.Add(MakePanel(180, "理论最高奖", $"{record.MaxBonus:F2} 元", Color.Red, 150));

            string statusText = "";
            Color statusColor = Color.Gray;

            bool allEntered = false;
            if (record.matchModels != null && record.matchModels.Count > 0)
            {
                allEntered = record.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);
            }

            if (forceStatusText != null && forceStatusColor != null)
            {
                statusText = forceStatusText;
                statusColor = forceStatusColor.Value;
            }
            else if (!allEntered)
            {
                statusText = "进行中";
                statusColor = Color.DarkOrange;
            }
            else
            {
                decimal exactPrize = CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList());
                if (exactPrize > 0)
                {
                    statusText = $"中奖 {exactPrize:F2} 元";
                    statusColor = Color.Red;
                }
                else
                {
                    statusText = "未中奖";
                }
            }

            recordDetailSummaryPanel.Controls.Add(MakePanel(345, "中奖情况", statusText, statusColor, 180));

            int matchCount = record.matchModels?.Count ?? 0;
            recordDetailSummaryPanel.Controls.Add(MakePanel(540, "过关方式", $"{record.CurrentPassType} × {record.CurrentMultiplier} (共{matchCount}场)", Color.Black, 245));

            chkRecordIsFinal = new CheckBox
            {
                Text = "正式",
                AutoSize = true,
                Location = new Point(800, 25),
                Font = titleFont,
                Checked = record.IsFinal == true,
                Enabled = _isEditingRecord,
                Cursor = _isEditingRecord ? Cursors.Hand : Cursors.Default,
                BackColor = Color.Transparent
            };
            chkRecordIsFinal.CheckedChanged += (s, e) =>
            {
                if (_isEditingRecord && _currentDetailRecord == record)
                {
                    record.IsFinal = chkRecordIsFinal.Checked;
                }
            };
            recordDetailSummaryPanel.Controls.Add(chkRecordIsFinal);
            chkRecordIsFinal.BringToFront();

            recordDetailSummaryPanel.ResumeLayout(false);
            recordDetailSummaryPanel.PerformLayout();
        }

        /// <summary>
        /// 启动后台自动获取比分定时器（每 1 分钟触发一次）。
        /// </summary>
        private void StartAutoScoreTimer()
        {
            if (_autoScoreTimer == null)
            {
                _autoScoreTimer = new System.Windows.Forms.Timer { Interval = AutoScoreIntervalMs };
                _autoScoreTimer.Tick += async (s, e) => await AutoFetchScoresIfNeededAsync();
            }
            _autoScoreTimer.Start();
        }

        /// <summary>
        /// 停止后台自动获取比分定时器。
        /// </summary>
        private void StopAutoScoreTimer()
        {
            if (_autoScoreTimer != null) _autoScoreTimer.Stop();
        }

        /// <summary>
        /// 判断当前是否具备“后台自动获取比分”的条件：
        /// 左侧停留在“选号记录”页面 + 右侧明细界面正在显示 + 当前记录处于“进行中” + 未处于修改模式。
        /// </summary>
        private bool ShouldAutoFetchScores()
        {
            if (_isEditingRecord) return false;                                          // 修改模式下不自动获取
            if (_currentDetailRecord == null) return false;                              // 当前没有选中的记录
            if (recordsListPanel == null || !recordsListPanel.Visible) return false;     // 左侧已切离“选号记录”页面
            if (recordDetailPanel == null || !recordDetailPanel.Visible) return false;   // 右侧明细界面未显示
            if (!IsRecordInProgress(_currentDetailRecord)) return false;                 // 只处理“进行中”的记录
            return true;
        }

        /// <summary>
        /// 按需同步后台自动获取比分定时器的运行状态（统一入口）：
        /// 满足条件才启动，不满足则彻底停止，避免在无关页面白白空跑。
        /// </summary>
        /// <param name="fetchImmediately">
        /// 确认需要运行时是否立刻获取一次（例如刚选中某条记录）；立即获取之后仍由定时器按 1 分钟周期继续更新。
        /// </param>
        private void SyncAutoScoreTimer(bool fetchImmediately = false)
        {
            if (ShouldAutoFetchScores())
            {
                // 条件满足才启动（Start 会重新计时，保证“立即一次 + 之后每分钟”的节奏）
                StartAutoScoreTimer();
                if (fetchImmediately) TriggerAutoFetchNow();
            }
            else
            {
                // 切走页面、明细不再显示、记录已出结果或进入修改模式时，彻底停掉后台更新
                StopAutoScoreTimer();
            }
        }

        /// <summary>
        /// 立即触发一次比分获取。若上一次获取尚未结束，则记下待补刷的记录，
        /// 等它结束后再补一次，避免连续点击不同记录时“立即获取”被丢弃。
        /// </summary>
        private async void TriggerAutoFetchNow()
        {
            if (_isAutoFetchingScores)
            {
                _pendingImmediateTarget = _currentDetailRecord;
                return;
            }
            await AutoFetchScoresIfNeededAsync();
        }

        /// <summary>
        /// 判断记录是否仍处于“进行中”：与列表/明细的显示规则保持一致，即仍有场次未录入比分。
        /// </summary>
        private static bool IsRecordInProgress(HistoryModel record)
        {
            if (record?.matchModels == null || record.matchModels.Count == 0) return false;
            return record.matchModels.Any(m => m.HomeScore == null || m.AwayScore == null);
        }

        /// <summary>
        /// 定时器回调：仅当“右侧明细界面正在显示 + 当前记录处于进行中 + 未处于修改模式”时，
        /// 自动获取最新比分、保存到数据库并刷新界面。
        /// </summary>
        private async Task AutoFetchScoresIfNeededAsync()
        {
            // 正在修改中，或上一次获取尚未结束，直接跳过
            if (_isEditingRecord || _isAutoFetchingScores) return;

            HistoryModel target = _currentDetailRecord;
            if (target == null) return;

            // 左侧必须停留在“选号记录”页面，且右侧明细界面处于显示状态（即该条选号记录正被选中查看）；
            // 一旦切离该页面或明细界面不再显示，后台自动获取比分就失去意义。
            if (recordsListPanel == null || !recordsListPanel.Visible) return;
            if (recordDetailPanel == null || !recordDetailPanel.Visible) return;

            // 只有“进行中”的记录才自动获取比分
            if (!IsRecordInProgress(target)) return;

            _isAutoFetchingScores = true;
            try
            {
                // 获取前的比分快照，用于判断本次是否取到新数据
                var before = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList(); // 【修改】把 Period 一并纳入快照，进程变化时也能刷新显示

                // 自动获取时强制拉取最新数据（不使用本地当日缓存）
                await FetchScoresForCurrentRecordAsync(target, useCache: false);

                // 获取过程中界面状态可能已变化（切换面板、进入修改模式或换了记录），需重新确认
                if (_isEditingRecord || _currentDetailRecord != target) return;
                if (recordDetailPanel == null || !recordDetailPanel.Visible) return;

                var after = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList();
                if (before.SequenceEqual(after)) return; // 比分没有变化，无需保存与刷新

                // 若比分已全部取到，按与手动“保存”相同的规则结算奖金，使状态自动由“进行中”变为“已中奖/未中奖”
                bool allEntered = target.matchModels != null && target.matchModels.Count > 0
                                  && target.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);
                if (allEntered)
                {
                    decimal prize = CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList());
                    target.FinalBonus = prize;
                    target.ActualBonus = prize - target.CostMoney;
                }

                // 保存到数据库
                try
                {
                    using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                    {
                        db.Update(target);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"自动保存比分失败: {ex.Message}");
                }

                // 刷新右侧明细界面的卡片比分与顶部汇总栏
                RefreshRecordDetailView(target);

                // 左侧列表若可见，同步刷新（状态与统计一并更新）；
                // 这里属于后台自动刷新，传 false 避免重建列表时又触发一次“立即获取”。
                if (recordsListPanel != null && recordsListPanel.Visible) ShowRecordsList(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"后台自动获取比分失败: {ex.Message}");
            }
            finally
            {
                _isAutoFetchingScores = false;

                // 【修改】本次更新后重新核对条件：若记录已出结果、明细已隐藏或已进入修改模式，则停止定时器
                // （条件仍满足时不重启，以免打乱 1 分钟的计时节奏）
                if (!ShouldAutoFetchScores()) StopAutoScoreTimer();

                // 若在本次获取期间用户又选中了另一条“进行中”的记录，则补一次立即获取，
                // 避免“点击记录立即刷新”的请求被上一次尚未完成的获取吞掉。
                var pending = _pendingImmediateTarget;
                _pendingImmediateTarget = null;
                if (pending != null && pending == _currentDetailRecord && ShouldAutoFetchScores())
                {
                    TriggerAutoFetchNow();
                }
            }
        }

        /// <summary>
        /// 仅刷新右侧明细界面的卡片比分与顶部汇总栏，不重建卡片、不改变编辑状态。
        /// </summary>
        private void RefreshRecordDetailView(HistoryModel record)
        {
            foreach (Control ctrl in recordDetailCardsFlow.Controls)
            {
                if (ctrl is MatchCardControl card)
                {
                    card.RefreshData();
                }
            }
            // 【修改】比分/进程更新后，按记录当前状态统一刷新主队之后的 Period 显示
            UpdateRecordDetailSummary(record);
        }

        #endregion

        #region 6. 核心算法：中奖金额计算与组合生成

        /// <summary>
        /// 精确计算当前录入比分后的中奖金额。支持单关、容错串关（如7串1错1场也算）。
        /// </summary>
        private decimal CalculateExactPrize(List<MatchCardControl> cards)
        {
            // ========== 单关算法 ==========
            if (_currentDetailRecord.CurrentPassType == "单关")
            {
                decimal total = 0;
                foreach (var card in cards)
                {
                    var m = card.MatchData;
                    if (m.HomeScore == null || m.AwayScore == null) continue; // 单关跳过没输比分的场次

                    int home = m.HomeScore.Value;
                    int away = m.AwayScore.Value;
                    int goal = ParseGoalLine(m.GoalLine);

                    // 判定胜平负赛果
                    string hadResult = home > away ? "h" : (home == away ? "d" : "a");
                    string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

                    var hitOdds = new List<decimal>();
                    // 如果用户选了并且中了，加入赔率列表
                    if (m.SelectedHad != null && m.SelectedHad.Contains(hadResult))
                        if (decimal.TryParse(m.GetHadOdds(hadResult), out decimal o)) hitOdds.Add(o);
                    if (m.SelectedHhad != null && m.SelectedHhad.Contains(hhadResult))
                        if (decimal.TryParse(m.GetHhadOdds(hhadResult), out decimal o)) hitOdds.Add(o);

                    // 如果该场有命中的选项，计算单注奖金并累加
                    if (hitOdds.Count > 0) total += hitOdds.Max() * 2 * _currentDetailRecord.CurrentMultiplier;
                }
                return total;
            }
            // ========== 串关算法 ==========
            else
            {
                var oddsList = new List<List<decimal>>();
                foreach (var card in cards)
                {
                    var m = card.MatchData;

                    // 核心加固：串关只要有任何一场没比分，直接返回0，不提前算奖金
                    if (m.HomeScore == null || m.AwayScore == null) return 0;

                    int home = m.HomeScore.Value;
                    int away = m.AwayScore.Value;
                    int goal = ParseGoalLine(m.GoalLine);

                    string hadResult = home > away ? "h" : (home == away ? "d" : "a");
                    string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

                    var hitOdds = new List<decimal>();
                    if (m.SelectedHad != null && m.SelectedHad.Contains(hadResult))
                        if (decimal.TryParse(m.GetHadOdds(hadResult), out decimal o)) hitOdds.Add(o);
                    if (m.SelectedHhad != null && m.SelectedHhad.Contains(hhadResult))
                        if (decimal.TryParse(m.GetHhadOdds(hhadResult), out decimal o)) hitOdds.Add(o);

                    oddsList.Add(hitOdds);
                }

                if (int.TryParse(_currentDetailRecord.CurrentPassType.Replace("串1", "").Trim(), out int M) && M >= 2)
                {
                    // 生成 N 场比赛的索引组合 (例如 7场选6场，C(7,6)有7种组合)
                    var matchIndices = Enumerable.Range(0, cards.Count).ToList();
                    var indexCombinations = GetCombinations(matchIndices, M);
                    decimal total = 0;

                    foreach (var indices in indexCombinations)
                    {
                        bool allHit = true;
                        var currentMatchOdds = new List<List<decimal>>();

                        // 遍历该组合中的每一场比赛
                        foreach (var idx in indices)
                        {
                            if (oddsList[idx].Count == 0) // 如果该场没中（或未选、未中）
                            {
                                allHit = false;
                                break;
                            }
                            currentMatchOdds.Add(oddsList[idx]);
                        }

                        if (!allHit) continue; // 只要有一场错，该注作废

                        // 如果该组合全部命中，计算其所有复式投注（笛卡尔积）的奖金和
                        var betsForThisGroup = GetCartesianProduct(currentMatchOdds);
                        foreach (var bet in betsForThisGroup)
                        {
                            total += CalculateSingleBetPrize(bet) * _currentDetailRecord.CurrentMultiplier;
                        }
                    }
                    return total;
                }
            }
            return 0;
        }

        /// <summary>
        /// 安全解析让球数，处理可能出现的 "+1"、"-2.0" 格式
        /// </summary>
        private int ParseGoalLine(string goalLine)
        {
            if (string.IsNullOrWhiteSpace(goalLine) || goalLine == "-" || goalLine == "0") return 0;
            string gStr = goalLine.Replace("+", "").Trim();
            if (int.TryParse(gStr, out int g)) return g;
            if (decimal.TryParse(gStr, out decimal gd)) return (int)gd;
            return 0;
        }

        /// <summary>
        /// 生成笛卡尔积 (处理每场多选的情况)
        /// 例如: [[1.8, 3.2], [2.0]] => [[1.8, 2.0], [3.2, 2.0]]
        /// </summary>
        private static List<List<decimal>> GetCartesianProduct(List<List<decimal>> lists)
        {
            if (lists == null || lists.Count == 0) return new List<List<decimal>> { new List<decimal>() };
            var firstList = lists[0];
            var remainingLists = lists.Skip(1).ToList();
            var remainingProducts = GetCartesianProduct(remainingLists);
            var result = new List<List<decimal>>();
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
        /// 生成所有注单（供过关方式计算注数使用）
        /// </summary>
        private static List<List<decimal>> GenerateAllBets(List<List<decimal>> matches, int passType)
        {
            var allBets = new List<List<decimal>>();
            var matchIndices = Enumerable.Range(0, matches.Count).ToList();
            var indexCombinations = GetCombinations(matchIndices, passType);
            foreach (var indices in indexCombinations)
            {
                var currentMatchOdds = indices.Select(idx => matches[idx]).ToList();
                var betsForThisGroup = GetCartesianProduct(currentMatchOdds);
                allBets.AddRange(betsForThisGroup);
            }
            return allBets;
        }

        /// <summary>
        /// 计算理论最高奖金（用于左侧底部栏预览）
        /// </summary>
        public static decimal CalculateTheoreticalMaxPrize(List<List<decimal>> selectedOdds, int passTypeN, int multiplier)
        {
            int totalMatches = selectedOdds.Count;
            if (totalMatches < passTypeN) throw new ArgumentException($"选定场次({totalMatches})不能小于串关长度({passTypeN})");

            List<decimal> maxOddsPerMatch = new List<decimal>();
            foreach (var oddsList in selectedOdds)
            {
                if (oddsList == null || oddsList.Count == 0) throw new ArgumentException("每场比赛至少需要选择一个选项");
                maxOddsPerMatch.Add(oddsList.Max());
            }

            var matchIndices = Enumerable.Range(0, totalMatches).ToList();
            var matchCombinations = GetCombinations(matchIndices, passTypeN);
            decimal totalMaxPrize = 0;

            foreach (var matchIndexCombo in matchCombinations)
            {
                var currentMaxOdds = matchIndexCombo.Select(idx => maxOddsPerMatch[idx]).ToList();
                totalMaxPrize += CalculateSingleBetPrize(currentMaxOdds);
            }

            return totalMaxPrize * multiplier;
        }

        /// <summary>
        /// 计算单注奖金 (赔率乘积 * 2 * 舍入)
        /// </summary>
        public static decimal CalculateSingleBetPrize(List<decimal> oddsInBet)
        {
            if (oddsInBet == null || oddsInBet.Count == 0) return 0;
            decimal product = 1.0m;
            foreach (var odd in oddsInBet) product *= odd;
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

            int secondDigit = (int)(Math.Floor(value * 100) % 10);
            return (secondDigit % 2 == 0) ? truncated : truncated + 0.01m;
        }

        /// <summary>
        /// 递归获取组合 C(n, k)
        /// </summary>
        private static List<List<T>> GetCombinations<T>(List<T> list, int length)
        {
            var result = new List<List<T>>();
            if (length == 0) { result.Add(new List<T>()); return result; }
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

        #endregion

        #region 7. 网络请求：获取赛事数据与解析

        private async Task FetchMatchesAsync()
        {
            matchListPanel.Controls.Clear();
            _allCards.Clear();
            bottomPanel.Visible = false;
            if (_leftLayout != null) _leftLayout.RowStyles[1].Height = 0F;

            Label lblLoading = new Label { Text = "正在请求实时数据...", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) };
            matchListPanel.Controls.Add(lblLoading);

            try
            {
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/125.0.0.0 Safari/537.36");
                var url = $"{BaseUrl}?channel=c&poolCode={PoolCodes}";
                using var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var matches = ParseMatches(doc.RootElement);
                matchListPanel.Controls.Clear();

                if (matches.Count > 0)
                {
                    // 分组方式保持不变：按场次编号前两位分组（10XX=周一、20XX=周二 …… 60XX=周六、70XX=周日）
                    // 仅调整分组之间的排列顺序：按推算出的真实比赛日期升序，日期最靠前的排在最上面
                    var groupedMatches = matches
                        .GroupBy(m => m.MatchNum.Length >= 2 ? m.MatchNum.Substring(0, 2) : "00")
                        .Select(g =>
                        {
                            DayOfWeek targetDayOfWeek = g.Key switch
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

                            // 由该组场次的比赛日期推算实际比赛日期，与标题显示的日期保持一致
                            DateTime? groupDate = null;
                            foreach (var item in g)
                            {
                                if (!DateTime.TryParse(item.MatchDate, out var dt)) continue;
                                int loopCount = 7;
                                while (dt.DayOfWeek != targetDayOfWeek && loopCount > 0) { dt = dt.AddDays(-1); loopCount--; }
                                if (!groupDate.HasValue || dt.Date < groupDate.Value) groupDate = dt.Date;
                            }

                            return new { Key = g.Key, WeekDay = targetDayOfWeek, Date = groupDate, Matches = g.ToList() };
                        })
                        .OrderBy(x => x.Date ?? DateTime.MaxValue)
                        .ThenBy(x => x.Key)
                        .ToList();

                    bool isFirstGroup = true;
                    string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };

                    foreach (var group in groupedMatches)
                    {
                        var groupMatches = group.Matches;
                        string weekDayStr = weekDays[(int)group.WeekDay];
                        string dateStr = group.Date.HasValue
                            ? $"{group.Date.Value.Month}-{group.Date.Value.Day} {weekDayStr}"
                            : $"未知日期 {weekDayStr}";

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
                        headerPanel.Controls.Add(lblHeader); headerPanel.Controls.Add(btnToggle);

                        FlowLayoutPanel cardsPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Width = 700, Padding = new Padding(0, 5, 0, 0), Margin = new Padding(0), Visible = isFirstGroup };

                        foreach (var match in groupMatches)
                        {
                            var card = new MatchCardControl(match);
                            card.OnMatchClicked += Card_OnMatchClicked;
                            card.OnSelectionChanged += Card_OnSelectionChanged;
                            card.OnInfoClicked += Card_OnInfoClicked;
                            cardsPanel.Controls.Add(card);
                            _allCards.Add(card);
                        }

                        btnToggle.Click += (s, e) => { cardsPanel.Visible = !cardsPanel.Visible; btnToggle.Text = cardsPanel.Visible ? "▲" : "▼"; };
                        dayContainer.Controls.Add(headerPanel); dayContainer.Controls.Add(cardsPanel);
                        matchListPanel.Controls.Add(dayContainer);
                        isFirstGroup = false;
                    }
                }
                else matchListPanel.Controls.Add(new Label { Text = "当前暂无竞猜场次", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) });
            }
            catch (Exception ex)
            {
                matchListPanel.Controls.Clear();
                matchListPanel.Controls.Add(new Label { Text = "获取数据失败", AutoSize = true, Font = new Font("微软雅黑", 12F), Padding = new Padding(10) });
                MessageBox.Show($"请求失败: {ex.Message}", "提示");
            }
            finally
            {
                // 【新增】触发后台空闲预加载，不阻塞前端
                _ = Task.Run(() => PreloadStandingsCacheAsync());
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
                    model.HadWin = GetStr(had, "h") ?? "-"; model.HadDraw = GetStr(had, "d") ?? "-"; model.HadLose = GetStr(had, "a") ?? "-";
                }
                if (m.TryGetProperty("hhad", out var hhad))
                {
                    model.GoalLine = GetStr(hhad, "goalLine") ?? "0"; model.HhadWin = GetStr(hhad, "h") ?? "-"; model.HhadDraw = GetStr(hhad, "d") ?? "-"; model.HhadLose = GetStr(hhad, "a") ?? "-";
                }
                if (m.TryGetProperty("poolList", out var poolList) && poolList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pool in poolList.EnumerateArray())
                    {
                        string poolCode = GetStr(pool, "poolCode");
                        bool isSingle = (pool.TryGetProperty("bettingSingle", out var bs) && ((bs.ValueKind == JsonValueKind.Number && bs.GetInt32() == 1) || (bs.ValueKind == JsonValueKind.True))) ||
                                        (pool.TryGetProperty("single", out var s) && ((s.ValueKind == JsonValueKind.Number && s.GetInt32() == 1) || (s.ValueKind == JsonValueKind.True)));
                        if (poolCode == "HAD") model.HadIsSingle = isSingle;
                        else if (poolCode == "HHAD") model.HhadIsSingle = isSingle;
                    }
                }
                if (m.TryGetProperty("crs", out var crs)) // 假设比分数据在 crs 节点下
                {
                    // 具体字段名请用抓包工具（F12）查看实际返回的 JSON 结构
                    // 这里假设字段为 homeScore / awayScore，也可能是最终的 crs 赔率键名
                    if (crs.TryGetProperty("homeScore", out var hs) && hs.ValueKind == JsonValueKind.Number)
                        model.HomeScore = hs.GetInt32();
                    if (crs.TryGetProperty("awayScore", out var aws) && aws.ValueKind == JsonValueKind.Number)
                        model.AwayScore = aws.GetInt32();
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
                if (hasMatchNum && hasTeam) { results.Add(element.Clone()); return; }
                foreach (var prop in element.EnumerateObject()) Walk(prop.Value, results);
            }
            else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) Walk(item, results);
        }

        private string GetStr(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        private string GetNumber(JsonElement element, string propName) => element.TryGetProperty(propName, out var v) && v.ValueKind == JsonValueKind.Number ? v.ToString() : null;

        private void Card_OnSelectionChanged(object sender, MatchModel match) => UpdateBottomPanel();

        #endregion

        #region 8. AI 网页交互 (DeepSeek, 文心, 豆包, Kimi)

        // 默认的 AI 提示词模板
        private const string DefaultPromptTemplate = "请根据最新的数据分析一下北京时间{dateStr}的{LeagueAllName}比赛，{HomeTeamName}对战{AwayTeamName}。请分析一下双方球队球员总价、球队战力、可能的比赛走势，以及各个平台预测的可能比分。";

        private void ShowAITemplateEditor()
        {
            using (var form = new Form())
            {
                form.Text = "编辑 AI 分析模板";
                form.Size = new Size(700, 500);
                form.StartPosition = FormStartPosition.CenterParent;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.BackColor = Color.White;

                // 顶部说明
                Label lblTip = new Label
                {
                    Text = "提示：您可以在下方自由编辑提示词。为了确保数据能正确替换，请勿删除关键变量。可以使用底部的快捷功能插入变量。",
                    Dock = DockStyle.Top,
                    Height = 35,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(10, 0, 0, 0),
                    ForeColor = Color.DimGray
                };

                // 中间多行文本框
                TextBox txtTemplate = new TextBox
                {
                    Multiline = true,
                    Dock = DockStyle.Fill,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("微软雅黑", 14F),
                    Text = string.IsNullOrEmpty(GetPromptTemplate()?.TemplateText) ? DefaultPromptTemplate : GetPromptTemplate()?.TemplateText
                };

                // ================= 底部操作区 =================
                Panel bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(245, 245, 245) };
                bottomPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.LightGray), 0, 0, bottomPanel.Width, 0); // 顶部分割线

                // 1. 左侧容器 (用于装下拉框和插入按钮)
                FlowLayoutPanel leftPanel = new FlowLayoutPanel
                {
                    Dock = DockStyle.Left,
                    Width = 320,
                    Padding = new Padding(15, 15, 0, 0),
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = false
                };

                ComboBox cmbTags = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Font = new Font("微软雅黑", 10F),
                    Width = 180,
                    Margin = new Padding(0, 0, 10, 0)
                };
                cmbTags.Items.AddRange(new object[] { "{dateStr}", "{LeagueAllName}", "{HomeTeamName}", "{AwayTeamName}" });
                cmbTags.SelectedIndex = 0;

                Button btnInsert = new Button
                {
                    Text = "插入",
                    Size = new Size(90, 30),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Font = new Font("微软雅黑", 10F),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0)
                };
                btnInsert.FlatAppearance.BorderColor = Color.LightGray;

                // 插入逻辑
                btnInsert.Click += (s, e) =>
                {
                    if (cmbTags.SelectedItem == null) return;
                    string tag = cmbTags.SelectedItem.ToString();
                    int start = txtTemplate.SelectionStart;
                    txtTemplate.Text = txtTemplate.Text.Insert(start, tag);
                    txtTemplate.SelectionStart = start + tag.Length;
                    txtTemplate.Focus();
                };

                leftPanel.Controls.Add(cmbTags);
                leftPanel.Controls.Add(btnInsert);

                // 2. 右侧容器 (用于装保存和取消按钮)
                FlowLayoutPanel rightPanel = new FlowLayoutPanel
                {
                    Dock = DockStyle.Right,
                    Width = 230,
                    Padding = new Padding(0, 15, 15, 0),
                    FlowDirection = FlowDirection.RightToLeft, // 设置为从右向左排列
                    WrapContents = false
                };

                Button btnSave = new Button
                {
                    Text = "保存",
                    Size = new Size(90, 30),
                    BackColor = Color.Blue,
                    ForeColor = Color.White,
                    Font = new Font("微软雅黑", 10F, FontStyle.Bold),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Margin = new Padding(10, 0, 0, 0)
                };
                btnSave.FlatAppearance.BorderSize = 0;

                Button btnCancel = new Button
                {
                    Text = "取消",
                    Size = new Size(90, 30),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("微软雅黑", 10F),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0)
                };
                btnCancel.FlatAppearance.BorderColor = Color.LightGray;
                btnCancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };

                // 保存校验逻辑
                btnSave.Click += (s, e) =>
                {
                    string templateText = txtTemplate.Text;

                    List<string> missingTags = new List<string>();
                    if (!templateText.Contains("{dateStr}")) missingTags.Add("{dateStr}");
                    if (!templateText.Contains("{LeagueAllName}")) missingTags.Add("{LeagueAllName}");
                    if (!templateText.Contains("{HomeTeamName}")) missingTags.Add("{HomeTeamName}");
                    if (!templateText.Contains("{AwayTeamName}")) missingTags.Add("{AwayTeamName}");

                    if (missingTags.Count > 0)
                    {
                        string missingStr = string.Join("、", missingTags);
                        MessageBox.Show($"模板中缺失了关键变量：{missingStr}\n\n请点击下方的按钮插入这些变量，否则程序将无法正确识别并替换比赛信息。",
                            "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    SavePromptTemplate(templateText);
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };

                // 注意：RightToLeft 模式下，先加入的控件会紧贴最右侧
                rightPanel.Controls.Add(btnSave);   // 最右侧
                rightPanel.Controls.Add(btnCancel); // 保存的左边

                // 组装底部面板
                bottomPanel.Controls.Add(rightPanel); // 先加 Right
                bottomPanel.Controls.Add(leftPanel);  // 再加 Left

                form.Controls.Add(txtTemplate);
                form.Controls.Add(bottomPanel);
                form.Controls.Add(lblTip);

                form.ShowDialog(this);
            }
        }

        private void SavePromptTemplate(string text)
        {
            List<PromptConfigModel> records;
            try
            {
                using var db = new DatabaseHelper<PromptConfigModel>(DbPath);
                records = db.GetAll();
                if (records.Count == 0)
                {
                    var cfg = new PromptConfigModel { TemplateText = text };
                    db.Add(cfg);
                }
                else
                {
                    var cfg = records.FirstOrDefault() ?? new PromptConfigModel();
                    cfg.TemplateText = text;
                    db.Update(cfg);
                }
            }
            catch (Exception ex)
            {
                recordsListFlow.Controls.Add(new Label { Text = "更新AI模板失败: " + ex.Message, AutoSize = true, ForeColor = Color.Firebrick, Padding = new Padding(15) });
                recordsListFlow.ResumeLayout();
            }
        }

        private PromptConfigModel GetPromptTemplate()
        {
            List<PromptConfigModel> records;
            try
            {
                using (var db = new DatabaseHelper<PromptConfigModel>(DbPath)) records = db.GetAll();
            }
            catch (Exception ex)
            {
                recordsListFlow.Controls.Add(new Label { Text = "加载AI模板失败: " + ex.Message, AutoSize = true, ForeColor = Color.Firebrick, Padding = new Padding(15) });
                recordsListFlow.ResumeLayout();
                return null;
            }

            return records.FirstOrDefault() ?? new PromptConfigModel(); ;
        }

        private async void Card_OnMatchClicked(object sender, MatchModel match)
        {
            if (webView.CoreWebView2 == null) return;
            SwitchRightPanel(webView);

            // ================= 1. 获取用户保存的模板 =================
            string template = string.IsNullOrEmpty(GetPromptTemplate().TemplateText) ? DefaultPromptTemplate : GetPromptTemplate().TemplateText;

            // ================= 2. 准备替换的参数 =================
            string dateStr = GetChineseDate(match.MatchDate); // 格式如：12月04日 周五

            // ================= 3. 执行参数替换 =================
            // 使用链式 Replace，将大括号内的占位符替换为真实数据
            string prompt = template
                .Replace("{dateStr}", dateStr)
                .Replace("{LeagueAllName}", match.LeagueAllName)
                .Replace("{HomeTeamName}", match.HomeTeamName)
                .Replace("{AwayTeamName}", match.AwayTeamName);

            // ================= 4. 发送给浏览器 =================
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
                string targetUrl = _platformLastUrls.TryGetValue(_currentPlatform, out var lastUrl) && !string.IsNullOrEmpty(lastUrl) ? lastUrl : _currentPlatform switch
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
                await Task.Delay(2000); // 给网页执行 JS 加载组件的时间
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
                try { await webView.CoreWebView2.ExecuteScriptAsync(platformJs); } catch { /* 忽略 JS 注入失败 */ }
            }
        }

        private ToolStripButton CreateAITabButton(string text, AIPlatform platform)
        {
            var btn = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Font = new Font("微软雅黑", 10F), Padding = new Padding(8, 0, 8, 0), CheckOnClick = false, Tag = platform, TextImageRelation = TextImageRelation.ImageBeforeText, ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, Image = GetPlatformIcon(platform) };
            btn.Click += (s, e) => SwitchAIPlatform(platform);
            return btn;
        }

        private Image GetPlatformIcon(AIPlatform platform)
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

        private void SwitchAIPlatform(AIPlatform platform)
        {
            _currentPlatform = platform;
            foreach (ToolStripItem item in aiTabStrip.Items) if (item is ToolStripButton btn) btn.Checked = (AIPlatform)btn.Tag == platform;

            SwitchRightPanel(webView);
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

            string targetUrl = _platformLastUrls.TryGetValue(platform, out var lastUrl) && !string.IsNullOrEmpty(lastUrl) ? lastUrl : platform switch
            {
                AIPlatform.DeepSeek => "https://chat.deepseek.com/",
                AIPlatform.Kimi => "https://kimi.moonshot.cn/",
                AIPlatform.Doubao => "https://www.doubao.com/chat/",
                AIPlatform.Wenxin => "https://wenxin.baidu.com/",
                _ => "https://chat.deepseek.com/"
            };

            webView.CoreWebView2?.Navigate(targetUrl);
        }

        private string GetChineseDate(string dateStr)
        {
            // 尝试解析官方返回的日期字符串（如 "2026-12-04"）
            if (!DateTime.TryParse(dateStr, out var date)) return dateStr;
            string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            // 【修改点】在返回的字符串前面加上年份和空格
            return $"{date.Year}年{date.Month}月{date.Day}日{weekDays[(int)date.DayOfWeek]}";
        }

        // ---------- 各大平台网页自动发消息的 JS 脚本 ----------
        private string GetDeepSeekJs(string safePrompt) => $@"(function() {{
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

        private string GetKimiJs(string safePrompt) => $@"(function() {{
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

        private string GetDoubaoJs(string safePrompt) => $@"(function() {{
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

        private string GetWenxinJs(string safePrompt) => $@"(function() {{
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

        #endregion

        /// <summary>
        /// 尝试获取比赛实时/完赛比分并填入。
        /// </summary>
        /// <param name="useCache">是否允许使用本地缓存的当日赛程数据；后台定时刷新时必须传 false 才能取到最新比分。</param>
        private async Task FetchScoresForCurrentRecordAsync(HistoryModel record, bool useCache = true)
        {
            if (record?.matchModels == null || record.matchModels.Count == 0) return;

            // 增加 User-Agent，防止被接口拦截
            if (!_scoreHttpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                _scoreHttpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            }

            try
            {
                // 提取所有需要的比赛日期 (yyyy-MM-dd)
                var dates = record.matchModels
                    .Where(m => !string.IsNullOrEmpty(m.MatchDate) && DateTime.TryParse(m.MatchDate, out _))
                    .Select(m => DateTime.Parse(m.MatchDate).ToString("yyyy-MM-dd"))
                    .Distinct()
                    .ToList();

                foreach (var date in dates)
                {
                    string json;
                    // 先查缓存
                    if (useCache && _dailyJsonCache.TryGetValue(date, out var cachedJson))
                    {
                        json = cachedJson;
                    }
                    else
                    {
                        string url = $"https://bifen4pc.qiumibao.com/json/{date}/list.htm";
                        json = await _scoreHttpClient.GetStringAsync(url);
                        _dailyJsonCache[date] = json; // 写入缓存（自动刷新时不会命中，保证每次都取最新）
                    }

                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("list", out var listElem) || listElem.ValueKind != JsonValueKind.Array)
                        continue;

                    // 遍历返回的比赛
                    foreach (var matchElem in listElem.EnumerateArray())
                    {
                        // 只处理足球
                        if (matchElem.TryGetProperty("type", out var type) && type.GetString() != "football") continue;

                        string thirdHome = matchElem.GetProperty("home_team").GetString() ?? "";
                        string thirdVisit = matchElem.GetProperty("visit_team").GetString() ?? "";

                        string homeScoreStr = matchElem.GetProperty("home_score").GetString() ?? "";
                        string visitScoreStr = matchElem.GetProperty("visit_score").GetString() ?? "";
                        string period = matchElem.GetProperty("period_cn").GetString() ?? "";

                        // 如果有比分，才进行匹配
                        if (string.IsNullOrEmpty(homeScoreStr) || string.IsNullOrEmpty(visitScoreStr)) continue;

                        // 尝试在本地记录中寻找队名匹配的项
                        var matchedModel = record.matchModels.FirstOrDefault(m =>
                        {
                            // 宽松匹配：去除空格，互相包含即视为同一支队（适应“曼城”与“曼彻斯特城”等情况）
                            string localHome = m.HomeTeamName?.Trim() ?? "";
                            string localAway = m.AwayTeamName?.Trim() ?? "";

                            return IsTeamMatch(localHome, thirdHome) && IsTeamMatch(localAway, thirdVisit);
                        });

                        if (matchedModel != null)
                        {
                            //  覆盖本地比分
                            if (int.TryParse(homeScoreStr, out int hScore) && int.TryParse(visitScoreStr, out int vScore))
                            {
                                matchedModel.HomeScore = hScore;
                                matchedModel.AwayScore = vScore;

                                var passMinutes = "";
                                // 3) 只有纯数字才接受
                                if (int.TryParse(period, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
                                    && minutes >= 0)
                                {
                                    passMinutes = minutes.ToString(CultureInfo.InvariantCulture) + "\u2032";
                                }
                                matchedModel.Period = string.IsNullOrEmpty(passMinutes) ? period : passMinutes;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"获取比分失败: {ex.Message}");
            }
        }

        // 防止重复触发后台预加载的标志位
        private bool _isPreloadingStandings = false;

        /// <summary>
        /// 【新增】后台空闲时，预加载所有涉及联赛的积分榜数据
        /// </summary>
        private async Task PreloadStandingsCacheAsync()
        {
            if (_isPreloadingStandings) return;
            _isPreloadingStandings = true;

            try
            {
                // 获取当前列表中所有不重复的联赛名称
                var leagues = _allCards
                    .Select(c => c.MatchData.LeagueAbbName)
                    .Where(l => !string.IsNullOrEmpty(l))
                    .Distinct()
                    .ToList();

                foreach (var league in leagues)
                {
                    // 如果缓存里已经有这个联赛的数据，说明已经加载过（或刚刚点过），直接跳过
                    if (_standingsDataCache.ContainsKey(league)) continue;

                    // 纯网络拉取，不碰 UI
                    var standingsData = await FetchStandingsDataFromApiAsync(league);
                    if (standingsData != null && standingsData.Count > 0)
                    {
                        _standingsDataCache[league] = standingsData;
                    }

                    // 【关键】每次请求后停顿 1.5 秒，防止频繁请求被球小策 API 限流，也避免瞬间占用大量网络带宽
                    await Task.Delay(1500);
                }
            }
            catch (Exception ex)
            {
                // 后台预加载失败静默处理，不影响用户
                System.Diagnostics.Debug.WriteLine($"后台预加载积分榜失败: {ex.Message}");
            }
            finally
            {
                _isPreloadingStandings = false;
            }
        }

        /// <summary>
        /// 【新增】纯粹从 API 拉取积分榜数据的逻辑（不包含任何 UI 操作）
        /// </summary>
        private async Task<List<QiuXiaoCeTeamStanding>> FetchStandingsDataFromApiAsync(string leagueName)
        {
            try
            {
                // 1. 查联赛ID
                int leagueId;
                if (_leagueIdCache.TryGetValue(leagueName, out int cachedId))
                {
                    leagueId = cachedId;
                }
                else
                {
                    string url1 = $"https://www.qiuxiaoce.com/wp-json/abv2-creator/v1/leagues?q={Uri.EscapeDataString(leagueName)}";
                    string json1 = await _scoreHttpClient.GetStringAsync(url1);
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var resp1 = JsonSerializer.Deserialize<QiuXiaoCeLeagueResponse>(json1, options);

                    if (resp1?.data == null || resp1.data.Count == 0) return null;

                    leagueId = resp1.data[0].league_id;
                    _leagueIdCache[leagueName] = leagueId;
                }

                // 2. 获取积分榜
                string url2 = $"https://www.qiuxiaoce.com/wp-json/abv2-creator/v1/standings?league_id={leagueId}";
                string json2 = await _scoreHttpClient.GetStringAsync(url2);
                var options2 = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var resp2 = JsonSerializer.Deserialize<QiuXiaoCeStandingsResponse>(json2, options2);

                return resp2?.data;
            }
            catch
            {
                return null; // 网络失败静默返回 null
            }
        }

        /// <summary>
        /// 队名匹配辅助方法（处理简繁体、后缀差异，如“队”、“FC”）
        /// </summary>
        private bool IsTeamMatch(string localName, string thirdName)
        {
            if (string.IsNullOrEmpty(localName) || string.IsNullOrEmpty(thirdName)) return false;
            if (localName == thirdName) return true;

            // 去除常见干扰后缀
            string cleanLocal = localName.Replace("队", "").Replace("FC", "").Replace(" ", "").Replace("日尔曼", "日耳曼");
            string cleanThird = thirdName.Replace("队", "").Replace("FC", "").Replace(" ", "").Replace("日尔曼", "日耳曼");

            if (cleanLocal.Equals("莱比锡红牛") || cleanThird.Equals("RB莱比锡") && cleanThird.Equals("莱比锡红牛") || cleanThird.Equals("RB莱比锡"))
                return true;
            if (cleanLocal.Equals("曼彻斯特联") || cleanThird.Equals("曼联") && cleanThird.Equals("曼彻斯特联") || cleanThird.Equals("曼联"))
                return true;

            return cleanLocal.Contains(cleanThird) || cleanThird.Contains(cleanLocal);
        }

        /// <summary>
        /// 导入截图并半自动解析
        /// </summary>
        private void ImportHistoryFromImage()
        {
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;

                // 这里为了演示，我们直接弹出文本框让用户粘贴/修改 OCR 结果。
                // 在实际应用中，你可以在这里调用百度 OCR SDK，把 ofd.FileName 传进去，把结果展示在弹窗里。

                using (var form = new Form())
                {
                    form.Text = "OCR 识别结果纠错与解析";
                    form.Size = new Size(750, 900);
                    form.StartPosition = FormStartPosition.CenterParent;
                    form.FormBorderStyle = FormBorderStyle.FixedDialog;
                    form.MaximizeBox = false;
                    form.MinimizeBox = false;
                    form.BackColor = Color.White;

                    Label lblTip = new Label
                    {
                        Text = "请核对并修改下方识别出的文本（保持基本格式）。\n提示：在对应的赔率前面加上星号(*)可标记为“已选中”，例如：胜 1.71 平 *3.68 负 3.55",
                        Dock = DockStyle.Top,
                        Height = 45,
                        TextAlign = ContentAlignment.MiddleLeft,
                        Padding = new Padding(10, 0, 0, 0),
                        ForeColor = Color.DimGray
                    };

                    TextBox txtOcr = new TextBox
                    {
                        Multiline = true,
                        Dock = DockStyle.Fill,
                        ScrollBars = ScrollBars.Both,
                        Font = new Font("微软雅黑", 12F),
                        WordWrap = true,
                        Text = CleanRawOcrText(OcrHelper.RecognizeText(ofd.FileName).Replace("\r\n", "\n").Replace("\n", Environment.NewLine)) // 模拟从图片获取的文本
                    };

                    Panel bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(245, 245, 245) };
                    bottomPanel.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Color.LightGray), 0, 0, bottomPanel.Width, 0);

                    Button btnParse = new Button
                    {
                        Text = "解析并保存",
                        Dock = DockStyle.Right,
                        Width = 120,
                        BackColor = Color.Blue,
                        ForeColor = Color.White,
                        Font = new Font("微软雅黑", 11F, FontStyle.Bold),
                        FlatStyle = FlatStyle.Flat,
                        Cursor = Cursors.Hand
                    };
                    btnParse.FlatAppearance.BorderSize = 0;

                    btnParse.Click += (s, e) =>
                    {
                        try
                        {
                            var history = ParseOcrText(txtOcr.Text);
                            if (history == null || history.matchModels.Count == 0)
                            {
                                MessageBox.Show("未能解析出有效比赛数据，请检查格式。", "解析失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                return;
                            }

                            // 保存到数据库
                            long newId = ModelDbHelper<HistoryModel>.Add(history);
                            history.Id = newId;
                            form.DialogResult = DialogResult.OK;
                            form.Close();

                            // 刷新列表并显示（此处不立即取比分；随后显示明细时会按“进行中”条件启动周期更新）
                            ShowRecordsList(false);
                            _currentDetailRecord = history;
                            ShowRecordDetail(history);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show($"解析异常: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    };

                    Button btnCancel = new Button
                    {
                        Text = "取消",
                        Dock = DockStyle.Right,
                        Width = 100,
                        FlatStyle = FlatStyle.Flat,
                        Font = new Font("微软雅黑", 11F),
                        Cursor = Cursors.Hand
                    };
                    btnCancel.FlatAppearance.BorderColor = Color.LightGray;
                    btnCancel.Click += (s, e) => { form.DialogResult = DialogResult.Cancel; form.Close(); };

                    bottomPanel.Controls.Add(btnParse);
                    bottomPanel.Controls.Add(btnCancel);

                    form.Controls.Add(txtOcr);
                    form.Controls.Add(bottomPanel);
                    form.Controls.Add(lblTip);

                    form.ShowDialog(this);
                }
            }
        }

        /// <summary>
        /// 解析 OCR 文本生成 HistoryModel
        /// </summary>
        private HistoryModel ParseOcrText(string text)
        {
            var history = new HistoryModel { SavedTime = DateTime.Now, IsFinal = false };

            // ================= 1. 解析全局信息 =================
            // 倍数：如 "10倍"
            var matchMult = Regex.Match(text, @"(\d+)\s*倍");
            if (matchMult.Success) history.CurrentMultiplier = int.Parse(matchMult.Groups[1].Value);

            // 金额：如 "共80元" 或 "花费80元"
            var matchCost = Regex.Match(text, @"(?:共|花费)\s*(\d+(?:\.\d+)?)\s*元");
            if (matchCost.Success) history.CostMoney = decimal.Parse(matchCost.Groups[1].Value);

            // 过关方式：如 "4串1"
            var matchPass = Regex.Match(text, @"(\d+串\d+)");
            if (matchPass.Success) history.CurrentPassType = matchPass.Groups[1].Value;

            // 预计开奖时间：如 "预计 12-04 06:00 开奖" -> 取前一天作为保存时间
            var matchDate = Regex.Match(text, @"预计\s*(\d{2})-(\d{2})");
            if (matchDate.Success)
            {
                int month = int.Parse(matchDate.Groups[1].Value);
                int day = int.Parse(matchDate.Groups[2].Value);
                // 这里假设就是当年的，如果跨年可以额外加判断
                history.SavedTime = new DateTime(DateTime.Now.Year, month, day).AddDays(-1).AddHours(12);
            }

            // ================= 2. 逐行解析比赛信息 =================
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            MatchModel currentMatch = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();

                // 【修复点 1】遇到 4 位纯数字的场次 ID 直接跳过，绝不把它当成联赛名
                if (Regex.IsMatch(line, @"^\d{4}$"))
                {
                    continue;
                }

                // 识别比赛基本信息: (主) 阿德莱德 1:2 巴吞联 (客)
                var matchTeam = Regex.Match(line, @"\(\s*主\s*\)\s*(\S+)\s*(\d+)\s*:\s*(\d+)\s*(\S+)\s*\(\s*客\s*\)");
                if (matchTeam.Success)
                {
                    // 向上找最近的一行 4 位数字作为场次编号
                    string matchNum = "";
                    for (int k = i - 1; k >= 0 && k >= i - 3; k--)
                    {
                        var numMatch = Regex.Match(lines[k].Trim(), @"^\d{4}$");
                        if (numMatch.Success) { matchNum = numMatch.Value; break; }
                    }

                    currentMatch = new MatchModel
                    {
                        MatchNum = matchNum,
                        HomeTeamAbbName = matchTeam.Groups[1].Value,
                        HomeScore = int.Parse(matchTeam.Groups[2].Value),
                        AwayScore = int.Parse(matchTeam.Groups[3].Value),
                        AwayTeamAbbName = matchTeam.Groups[4].Value,
                        MatchDate = history.SavedTime.AddDays(1).ToString("yyyy-MM-dd"),
                        GoalLine = "0" // 默认让球为0，后续如果读到让球数会覆盖
                    };
                    history.matchModels.Add(currentMatch);
                    continue;
                }

                // 如果已经定位到某场比赛，解析其联赛名、让球数及赔率
                if (currentMatch != null)
                {
                    // 1. 解析让球数 (独占一行，如 "+1", "-1", "-2")
                    if (Regex.IsMatch(line, @"^[+-]\d+$"))
                    {
                        currentMatch.GoalLine = line;
                        continue;
                    }

                    // 【修复点 2】解析联赛名：加上了 !Regex.IsMatch(line, @"^\d+$")，绝不让纯数字成为联赛名
                    if (!line.Contains("胜") && !line.Contains("平") && !line.Contains("负") &&
                        !line.Contains("分析") && !line.Contains("保存") &&
                        !Regex.IsMatch(line, @"^\d+$") && // 排除纯数字
                        line.Length <= 6 && string.IsNullOrEmpty(currentMatch.LeagueAbbName)) // 防止覆盖
                    {
                        currentMatch.LeagueAbbName = line;
                        continue;
                    }

                    // 3. 解析 HAD 赔率 (支持星号标记选中，如：胜 1.71 平 *3.68 负 3.55)
                    var matchHad = Regex.Match(line, @"胜\s*(\*?)([\d\.]+)\s+平\s*(\*?)([\d\.]+)\s+负\s*(\*?)([\d\.]+)");
                    if (matchHad.Success)
                    {
                        currentMatch.HadWin = matchHad.Groups[2].Value;
                        currentMatch.HadDraw = matchHad.Groups[4].Value;
                        currentMatch.HadLose = matchHad.Groups[6].Value;

                        // 解析是否选中 (第1、3、5个括号捕获的是星号)
                        if (matchHad.Groups[1].Value == "*") currentMatch.SelectedHad.Add("h");
                        if (matchHad.Groups[3].Value == "*") currentMatch.SelectedHad.Add("d");
                        if (matchHad.Groups[5].Value == "*") currentMatch.SelectedHad.Add("a");
                        continue;
                    }

                    // 4. 解析 HHAD 赔率 (支持星号标记选中，如：让胜 1.77 让平 *3.42 让负 *3.56)
                    var matchHhad = Regex.Match(line, @"让胜\s*(\*?)([\d\.]+)\s+让平\s*(\*?)([\d\.]+)\s+让负\s*(\*?)([\d\.]+)");
                    if (matchHhad.Success)
                    {
                        currentMatch.HhadWin = matchHhad.Groups[2].Value;
                        currentMatch.HhadDraw = matchHhad.Groups[4].Value;
                        currentMatch.HhadLose = matchHhad.Groups[6].Value;

                        // 解析是否选中
                        if (matchHhad.Groups[1].Value == "*") currentMatch.SelectedHhad.Add("h");
                        if (matchHhad.Groups[3].Value == "*") currentMatch.SelectedHhad.Add("d");
                        if (matchHhad.Groups[5].Value == "*") currentMatch.SelectedHhad.Add("a");
                        continue;
                    }
                }
            }

            // ================= 3. 自动计算理论最高奖金 =================
            if (history.matchModels.Count > 0 && !string.IsNullOrEmpty(history.CurrentPassType))
            {
                try
                {
                    var summary = ComputeBetSummary(history.matchModels, history.CurrentPassType, history.CurrentMultiplier);
                    history.MaxBonus = summary.maxBonus;

                    // 如果全部输入了，计算出最终结果并保存
                    List<MatchCardControl> cards = history.matchModels.Select(b => new MatchCardControl(b)).ToList();
                    decimal prize = CalculateExactPrize(cards);
                    history.FinalBonus = prize;
                    history.ActualBonus = prize - history.CostMoney;
                }
                catch { /* 忽略计算异常 */ }
            }

            return history;
        }

        /// <summary>
        /// 通用 OCR 文本清洗，将杂乱无章的原始识别结果转化为标准的竞彩记录格式
        /// </summary>
        private string CleanRawOcrText(string rawText)
        {
            var lines = rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            bool inMatchSection = false;

            foreach (var l in lines)
            {
                string line = l.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                // 1. 提取头部核心信息（预计开奖、倍数、过关方式）
                if (line.Contains("预计") && line.Contains("开奖"))
                {
                    sb.AppendLine(line);
                    continue;
                }
                if (Regex.IsMatch(line, @"\d+倍") || line.Contains("串1"))
                {
                    sb.AppendLine(line);
                    continue;
                }

                // 2. 识别比赛块的开头：以 4 位数字开头 (如 "4001 (主)...")
                // 正则解释：^(4001) 捕获场次号，后面跟任意字符
                var matchInfo = Regex.Match(line, @"^(\d{4})\s*(.*)$");
                if (matchInfo.Success)
                {
                    inMatchSection = true;
                    sb.AppendLine(); // 场次之间加一个空行
                    sb.AppendLine(matchInfo.Groups[1].Value); // 单独打印场次编号 (4001)

                    string restOfLine = matchInfo.Groups[2].Value.Trim();
                    if (!string.IsNullOrEmpty(restOfLine))
                    {
                        sb.AppendLine(restOfLine); // 打印球队信息
                    }
                    continue;
                }

                // 3. 如果进入了比赛区域，开始处理联赛和赔率
                if (inMatchSection)
                {
                    // 遇到结尾的无关文本，直接中断解析
                    if (line.Contains("填写方案备注") || line.Contains("足球竞猜的是") || line.Contains("名丰"))
                        break;

                    // 清理多余的“分析”二字
                    if (line.Contains("分析"))
                    {
                        line = line.Replace("分析", "").Trim();
                    }

                    // 判断是联赛名还是赔率
                    if (!string.IsNullOrEmpty(line))
                    {
                        // 如果包含胜平负，则是赔率
                        if (line.Contains("胜") || line.Contains("平") || line.Contains("负"))
                        {
                            sb.AppendLine(line);
                        }
                        // 否则就是联赛名（如：亚冠乙、英超）
                        else if (line.Length <= 8)
                        {
                            sb.AppendLine(line);
                        }
                    }
                }
            }

            return sb.ToString().Trim();
        }
    }

    // ================= 【新增】用于解析球小策 JSON 的实体类 =================
    public class QiuXiaoCeLeagueResponse
    {
        public bool success { get; set; }
        public List<QiuXiaoCeLeagueItem> data { get; set; }
    }
    public class QiuXiaoCeLeagueItem
    {
        public int league_id { get; set; }
        public string name_zh { get; set; }
        public string name_en { get; set; }
    }

    public class QiuXiaoCeStandingsResponse
    {
        public bool success { get; set; }
        public List<QiuXiaoCeTeamStanding> data { get; set; }
    }
    public class QiuXiaoCeTeamStanding
    {
        public int rank { get; set; }
        public string team_name { get; set; }
        public int points { get; set; }
        public int matches_played { get; set; }
        public int wins { get; set; }
        public int draws { get; set; }
        public int losses { get; set; }
        public int goals_for { get; set; }
        public int goals_against { get; set; }
        public int goals_diff { get; set; }
    }
}