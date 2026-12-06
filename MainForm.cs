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
    // 依赖抽离出的辅助类：BetCalculator / MatchDataService / OcrRecordParser / AiWebPlatform

    /// <summary>
    /// 主窗体：只负责整体界面布局、控件事件绑定与业务流程编排。
    /// 为便于阅读与维护，具体算法与细节处理已抽离到以下辅助类：
    ///   · BetCalculator      —— 竞彩奖金计算、投注组合生成等纯算法；
    ///   · MatchDataService   —— 赛程抓取解析、实时比分、积分榜等数据访问；
    ///   · OcrRecordParser    —— OCR 文本解析与清洗；
    ///   · AiWebPlatform      —— AI 网页脚本注入、图标与日期格式化；
    ///   · QiuXiaoCeModels    —— 球小策接口实体模型。
    /// </summary>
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
        // 【新增】左侧记录列表的“就地刷新”支撑数据：缓存最近一次显示在列表中的记录集合，
        // 使后台自动获取比分后只需替换变化的那一行并重算统计栏，而不必整表重建（避免闪烁）。
        private List<HistoryModel> _currentRecordList = new List<HistoryModel>();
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

        private AIPlatform _currentPlatform = AIPlatform.DeepSeek;
        private Dictionary<AIPlatform, string> _platformLastUrls = new Dictionary<AIPlatform, string>();

        // ------ 常量与静态资源 ------
        private const string BaseUrl = "https://webapi.sporttery.cn/gateway/uniform/football/getMatchCalculatorV1.qry";
        private const string PoolCodes = "had,hhad,crs";
        private const string DbPath = "sqliteDb.db";
        private static readonly HttpClient _httpClient = new HttpClient();

        // 【新增】复用字体对象，避免循环中 new Font 导致 GDI 句柄暴增引发卡顿
        private readonly Font _boldFont = new Font("微软雅黑", 10F, FontStyle.Bold);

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
                if (MatchDataService.StandingsCache.TryGetValue(leagueName, out var cachedData))
                {
                    standingsData = cachedData;
                }
                else
                {
                    // 缓存不存在，发起网络请求
                    standingsData = await MatchDataService.FetchStandingsDataFromApiAsync(leagueName);
                    if (standingsData == null)
                    {
                        MessageBox.Show($"未在数据源找到联赛【{leagueName}】的积分榜数据。", "提示");
                        return;
                    }
                    MatchDataService.StandingsCache[leagueName] = standingsData; // 写入缓存
                }

                // ================= 渲染 UI =================
                dgvStandings.SuspendLayout();

                bool isMatchHomeTeam(string name) => MatchDataService.IsTeamNameMatch(name, match.HomeTeamAbbName) || MatchDataService.IsTeamNameMatch(name, match.HomeTeamName);
                bool isMatchAwayTeam(string name) => MatchDataService.IsTeamNameMatch(name, match.AwayTeamAbbName) || MatchDataService.IsTeamNameMatch(name, match.AwayTeamName);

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

                var summary = BetCalculator.ComputeBetSummary(selectedMatches, _currentPassType, _currentMultiplier);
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
            if (forceResetPassType || string.IsNullOrEmpty(_currentPassType) || !BetCalculator.IsPassTypeValid(_currentPassType, matchCount, hasSingle))
            {
                if (matchCount == 1 && hasSingle) _currentPassType = "单关";
                else if (matchCount >= 2) _currentPassType = $"{matchCount}串1";
                btnPassType.Text = _currentPassType;
            }

            CalculateAmountAndBonus(selectedMatches);
            if (chkOnlySelected.Checked) ChkOnlySelected_CheckedChanged(null, null);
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


        private void CalculateAmountAndBonus(List<MatchCardControl> selectedMatches)
        {
            if (selectedMatches.Count == 0) return;
            try
            {
                var models = selectedMatches.Select(c => c.MatchData).ToList();
                var summary = BetCalculator.ComputeBetSummary(models, _currentPassType, _currentMultiplier);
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

            // 1. 状态筛选（与后台“就地刷新”共用同一套判定，避免两处规则不一致）
            records = records.Where(RecordMatchesFilter).ToList();

            // 2. 时间范围筛选
            if (dtpStartMonth != null && dtpEndMonth != null)
            {
                DateTime start = new DateTime(dtpStartMonth.Value.Year, dtpStartMonth.Value.Month, 1);
                DateTime end = new DateTime(dtpEndMonth.Value.Year, dtpEndMonth.Value.Month, 1).AddMonths(1).AddSeconds(-1);
                records = records.Where(r => r.SavedTime >= start && r.SavedTime <= end).ToList();
            }

            // 缓存本次实际显示的记录集合（与下面统计栏使用的列表保持一致），供“就地刷新”重算统计时复用
            _currentRecordList = records;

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
        /// 判断某条记录是否仍符合当前的“状态”筛选条件（规则与 ShowRecordsList 中的筛选完全一致）：
        ///   尚未录入完比分 → 属于“进行中”；
        ///   已录入完比分   → 视 FinalBonus 判定“已中奖 / 未中奖”。
        /// 抽出成独立方法，供后台“就地刷新”复用，保证列表成员判定与刷新逻辑一致。
        /// </summary>
        private bool RecordMatchesFilter(HistoryModel record)
        {
            string filter = cmbRecordFilter?.SelectedItem?.ToString() ?? "全部状态";
            if (filter == "全部状态") return true;

            bool allEntered = record.matchModels != null && record.matchModels.Count > 0
                              && record.matchModels.All(m => m.HomeScore != null && m.AwayScore != null);
            if (!allEntered) return filter == "进行中";
            return (record.FinalBonus > 0) ? (filter == "已中奖") : (filter == "未中奖");
        }

        /// <summary>
        /// 后台自动获取比分后的“就地刷新”：只替换发生变化的那个记录行，
        /// 并在需要时重算统计栏数值，不再像 ShowRecordsList 那样清空整表再逐行重建，
        /// 从而消除每分钟自动取分时左侧列表的明显闪烁（滚动位置与其它行都不受影响）。
        /// 只有当记录状态变化后脱离当前筛选条件（列表成员需要增删）时，才退回整表重建，
        /// 这种情况只在某条记录刚结算完成的瞬间发生一次。
        /// </summary>
        /// <param name="record">本次后台取分后被更新的记录。</param>
        private void UpdateRecordRowInPlace(HistoryModel record)
        {
            if (record == null) return;
            if (recordsListPanel == null || !recordsListPanel.Visible) return;

            // 1) 状态变化后若已不再符合当前筛选条件，列表成员需要调整，此时整表重建更稳妥
            if (!RecordMatchesFilter(record))
            {
                ShowRecordsList(false);
                return;
            }

            // 2) 按记录 Id（挂在行的 Tag 上）找到需要更新的那一行
            Panel oldRow = null;
            foreach (Control ctrl in recordsListFlow.Controls)
            {
                if (ctrl is Panel p && p.Tag != null && p.Tag.Equals(record.Id)) { oldRow = p; break; }
            }
            // 当前列表中找不到这条记录（例如已切到其它页面或其它筛选），无需刷新左侧
            if (oldRow == null) return;

            // 3) 只重建这一行，并放回原来的位置，保持列表顺序与滚动位置不变
            int index = recordsListFlow.Controls.GetChildIndex(oldRow);
            Panel newRow = CreateRecordRow(record);

            recordsListFlow.SuspendLayout();
            recordsListFlow.Controls.Remove(oldRow);
            recordsListFlow.Controls.Add(newRow);
            if (index >= 0) recordsListFlow.Controls.SetChildIndex(newRow, index);
            recordsListFlow.ResumeLayout();

            // 4) 若被替换的正是当前选中行，把选中高亮与引用迁移到新行（不触及右侧明细，避免右侧重建）
            if (ReferenceEquals(oldRow, _selectedRecordRow))
            {
                _selectedRecordRow = newRow;
                newRow.BackColor = Color.FromArgb(235, 245, 255);
                newRow.Invalidate();
            }

            // 5) 统计栏只统计 IsFinal == true 的记录；该记录的结算金额变化会影响统计栏，需同步重算。
            //    用缓存列表中最新对象替换同一条记录，保证统计读到的是最新结算结果。
            if (record.IsFinal == true && _currentRecordList != null)
            {
                int cachedIndex = _currentRecordList.FindIndex(r => r.Id == record.Id);
                if (cachedIndex >= 0)
                {
                    _currentRecordList[cachedIndex] = record;
                    UpdateStatistics(_currentRecordList);
                }
            }
        }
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
            // Tag 上挂记录 Id，便于后台“就地刷新”时快速定位到对应的那一行
            Panel row = new Panel { Width = 680, Height = 70, BackColor = Color.White, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 0, 6), Tag = record.Id };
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
                        Text = OcrRecordParser.CleanRawOcrText(OcrHelper.RecognizeText(ofd.FileName).Replace("\r\n", "\n").Replace("\n", Environment.NewLine)) // 模拟从图片获取的文本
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
                            var history = OcrRecordParser.ParseOcrText(txtOcr.Text);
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

                    // 【修改】仅当整条记录处于“进行中”时，才在每张卡片的主队名之后显示比赛进程（Period）；
                    // 已中奖 / 未中奖的记录一律不显示 Period。
                    ApplyPeriodBadgesForRecord(record);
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

        /// <summary>
        /// 按整条记录的状态统一刷新右侧明细卡片的比赛进程（Period）显示：
        /// 只有记录处于“进行中”（即仍有场次未录入最终比分）时，才令每张卡片在主队名之后显示比赛进程；
        /// 已中奖 / 未中奖一律传入空串，卡片据此隐藏 Period。
        /// 具体定位与排布由 MatchCardControl 内部完成，MainForm 不做坐标计算。
        /// </summary>
        private void ApplyPeriodBadgesForRecord(HistoryModel record)
        {
            if (record == null) return;

            // 记录是否“进行中”：与列表、明细状态标签使用同一判定，保证三者一致
            bool inProgress = IsRecordInProgress(record);

            foreach (Control ctrl in recordDetailCardsFlow.Controls)
            {
                if (ctrl is MatchCardControl card)
                {
                    // 进行中则显示该场比赛的进程文本，否则传空串隐藏
                    string period = inProgress ? (card.MatchData?.Period ?? string.Empty) : string.Empty;
                    card.SetPeriodText(period);
                }
            }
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

            // 编辑态仍按“是否进行中”决定是否显示 Period（进行中可继续看到比赛进程）
            ApplyPeriodBadgesForRecord(_currentDetailRecord);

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
                decimal prize = BetCalculator.CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(), _currentDetailRecord.CurrentPassType, _currentDetailRecord.CurrentMultiplier);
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
                decimal exactPrize = BetCalculator.CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(), record.CurrentPassType, record.CurrentMultiplier);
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
                await MatchDataService.FetchScoresForCurrentRecordAsync(target, useCache: false);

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
                    decimal prize = BetCalculator.CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(), target.CurrentPassType, target.CurrentMultiplier);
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

                // 左侧列表若可见，做“就地刷新”：只替换发生变化的这一行并重算统计栏，
                // 不整表重建，避免每分钟自动取分时左侧列表明显闪烁。
                UpdateRecordRowInPlace(target);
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
            // 【修改】比分/进程更新后，按记录当前状态统一刷新主队之后的 Period 显示：
            // 仅“进行中”的记录显示 Period，已中奖 / 未中奖不显示。
            ApplyPeriodBadgesForRecord(record);
            UpdateRecordDetailSummary(record);
        }

        #endregion

        #region 6. 网络请求：获取赛事数据与解析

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
                var matches = MatchDataService.ParseMatches(doc.RootElement);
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
                _ = Task.Run(() => MatchDataService.PreloadStandingsCacheAsync(_allCards.Select(c => c.MatchData.LeagueAbbName)));
            }
        }

        private void Card_OnSelectionChanged(object sender, MatchModel match) => UpdateBottomPanel();

        #endregion

        #region 7. AI 网页交互 (DeepSeek, 文心, 豆包, Kimi)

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
            string dateStr = AiWebPlatform.GetChineseDate(match.MatchDate); // 格式如：12月04日 周五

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
                AIPlatform.DeepSeek => AiWebPlatform.GetDeepSeekJs(safePrompt),
                AIPlatform.Kimi => AiWebPlatform.GetKimiJs(safePrompt),
                AIPlatform.Doubao => AiWebPlatform.GetDoubaoJs(safePrompt),
                AIPlatform.Wenxin => AiWebPlatform.GetWenxinJs(safePrompt),
                _ => ""
            };
            if (!string.IsNullOrEmpty(platformJs))
            {
                try { await webView.CoreWebView2.ExecuteScriptAsync(platformJs); } catch { /* 忽略 JS 注入失败 */ }
            }
        }

        private ToolStripButton CreateAITabButton(string text, AIPlatform platform)
        {
            var btn = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Font = new Font("微软雅黑", 10F), Padding = new Padding(8, 0, 8, 0), CheckOnClick = false, Tag = platform, TextImageRelation = TextImageRelation.ImageBeforeText, ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, Image = AiWebPlatform.GetPlatformIcon(platform) };
            btn.Click += (s, e) => SwitchAIPlatform(platform);
            return btn;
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

        #endregion
    }

}