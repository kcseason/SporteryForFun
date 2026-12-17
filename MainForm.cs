namespace SporteryForFun
{
    using Microsoft.Web.WebView2.WinForms;
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading.Tasks;
    using System.Windows.Forms;
    // 主窗体：负责整体界面布局、控件事件绑定与业务流程编排；算法/数据访问/OCR/AI 脚本均已抽离到独立辅助类。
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
        // 顶部工具栏（承载 AI 平台切换等按钮）。
        private ToolStrip toolStrip;
        // 左右主分割容器。
        private SplitContainer splitContainer;
        // 左侧纵向布局：上为竞猜场次列表、下为选号统计面板。
        private TableLayoutPanel _leftLayout;
        // 右侧容器布局：承载 AI 页签条与内容面板。
        private TableLayoutPanel _rightContainer;

        // ------ 左侧：竞猜场次列表与底部面板 ------
        // 左侧竞猜场次卡片列表容器。
        private FlowLayoutPanel matchListPanel;
        // 左侧底部选号统计面板（过关方式、倍数、注数、金额、最高奖）。
        private Panel bottomPanel;
        // “过关方式”按钮，点击后按已选场次给出合法过关方式。
        private Button btnPassType;
        // 显示已选场次数量的角标。
        private Label lblBadge;
        // “倍数”按钮。
        private Button btnMultiplier;
        // “保存方案”按钮，把当前选号写入历史记录。
        private Button btnSave;
        // “刷新”按钮：重新拉取竞猜场次与最新赔率，同时保留当前已选赔率不变。
        private Button btnRefresh;
        // “清空”按钮：清空当前所有已选赔率（选中的过关方式/倍数一并复位）。
        private Button btnClear;
        // 底部面板中“理论最高奖”信息块。
        private Panel pnlMaxBonus;
        // 理论最高奖的标题与数值标签。
        private Label lblMaxBonusTitle, lblMaxBonusValue;
        // 底部面板中“花费金额”信息块。
        private Panel pnlAmount;
        // 花费金额的标题与数值标签。
        private Label lblAmountTitle, lblAmountValue;
        // “只看已选”复选框：勾选后场次列表只显示已选结果的场次。
        private CheckBox chkOnlySelected;
        // 仅选一场且不支持单关时显示的红色提示文本。
        private Label lblHint;

        // ------ 左侧：选号记录列表面板 ------
        // 左侧“选号记录”面板。
        private Panel recordsListPanel;
        // 选号记录行列表容器。
        private FlowLayoutPanel recordsListFlow;
        // 当前高亮选中的记录行引用。
        private Panel _selectedRecordRow;
        // 【新增】左侧记录列表的“就地刷新”支撑数据：缓存最近一次显示在列表中的记录集合，
        // 使后台自动获取比分后只需替换变化的那一行并重算统计栏，而不必整表重建（避免闪烁）。
        // 缓存最近一次实际显示在列表中的记录集合，供“就地刷新”与统计复用，避免整表重建造成闪烁。
        private List<HistoryModel> _currentRecordList = new List<HistoryModel>();
        // 记录状态筛选下拉框（全部状态/进行中/已中奖/未中奖）。
        private ComboBox cmbRecordFilter;
        // 记录筛选的时间范围（起始年月）。
        private DateTimePicker dtpStartMonth;
        // 记录筛选的时间范围（结束年月）。
        private DateTimePicker dtpEndMonth;
        // “统计”复选框：控制统计看板的显示/隐藏。
        private CheckBox chkShowStats;
        // 统计看板面板（正式方案数、中奖方案数、中奖率、盈利率）。
        private Panel statsPanel;

        // 统计栏标签
        // 统计项 1（正式方案数）的标题/数值/副标题标签。
        private Label lblStats1Title, lblStats1Value, lblStats1Sub;
        // 统计项 2（中奖方案数）标签组。
        private Label lblStats2Title, lblStats2Value, lblStats2Sub;
        // 统计项 3（中奖率）标签组。
        private Label lblStats3Title, lblStats3Value, lblStats3Sub;
        // 统计项 4（盈利率）标签组。
        private Label lblStats4Title, lblStats4Value, lblStats4Sub;

        // ------ 右侧：记录明细面板 ------
        // 右侧“记录明细”面板。
        private Panel recordDetailPanel;
        // 明细标题（记录时间、过关方式、倍数）。
        private Label lblRecordDetailTitle;
        // “修改”按钮：进入编辑态。
        private Button btnEditRecord;
        // “保存”按钮：保存编辑后的比分与“正式”标记。
        private Button btnSaveRecord;
        // “取消”按钮：放弃修改并从数据库还原。
        private Button btnCancelRecord;
        // “删除”按钮：删除当前记录。
        private Button btnDeleteRecord;
        // 明细顶部汇总栏（花费、理论最高奖、中奖情况、过关方式，以及“正式”复选框）。
        private Panel recordDetailSummaryPanel;
        // 明细中的比赛卡片容器。
        private FlowLayoutPanel recordDetailCardsFlow;
        // 明细汇总栏中的“正式”复选框（仅在编辑态可勾选）。
        private CheckBox chkRecordIsFinal;
        // 当前正在查看/编辑的记录对象。
        private HistoryModel _currentDetailRecord;
        // 是否处于“修改”编辑态（编辑态下暂停后台自动取分）。
        private bool _isEditingRecord = false;
        // 计算器窗体单例：已打开时重复点击只前置激活，避免弹出多个实例。
        private CalculatorForm _calculatorForm;
        // ------ 右侧明细：后台自动获取比分（仅“进行中”的记录，每 1 分钟一次）------
        // 后台自动获取比分的定时器（1 分钟一次）。
        private System.Windows.Forms.Timer _autoScoreTimer;
        // 是否正在执行一次自动取分，用于防重入。
        private bool _isAutoFetchingScores = false;
        // 取分进行中被请求“立即刷新”的记录，结束后补刷一次。
        private HistoryModel _pendingImmediateTarget; // 上一次获取未结束期间被请求补刷的记录
        // 自动获取比分的时间间隔（毫秒），即 1 分钟。
        private const int AutoScoreIntervalMs = 60000; // 自动获取比分的时间间隔：1 分钟

        // ------ 右侧：AI 与 资讯面板 ------
        // 右侧 AI 平台页签条（DeepSeek/Kimi/豆包/文心）。
        private ToolStrip aiTabStrip;
        // 右侧内容承载面板。
        private Panel contentPanel;
        // 内嵌浏览器控件，用于与 AI 网页交互。
        private WebView2 webView;
        // 资讯面板（阵容/战绩/排名）。
        private Panel infoPanel;
        // 资讯面板标题（当前比赛）。
        private Label lblInfoMatchTitle;
        // 资讯页签控件。
        private TabControl infoTabControl;
        // 排名页签中的积分榜表格。
        private DataGridView dgvStandings;         // 【新增】排名积分榜控件
        // 当前资讯面板对应的比赛，用于切换/刷新。
        private MatchModel _currentInfoMatch;      // 【新增】记录当前资讯所属的比赛
        // 待发送的 AI 提示词：跨页面导航时先缓存，加载完成后再注入。
        private string _pendingPrompt = string.Empty;

        // ------ 核心业务数据 ------
        // 左侧全部比赛卡片集合（选号业务的数据源）。
        private List<MatchCardControl> _allCards = new List<MatchCardControl>();
        // 【新增】球队别名缓存：键为“足彩球队名”(TeamMatchModel.ZucaiTeamName)，值为该队全部别名（第三方球队1/2）。
        // 每次点击“选号记录”都会从数据库重新装载（见 ShowRecordsList → RefreshTeamAliasCache），供队名匹配使用。
        private Dictionary<string, List<string>> _teamAliasCache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        // 【优化】界面字体统一走 UiFonts 缓存（见 UiFonts.cs），避免刷新时反复 new Font 造成 GDI 句柄与 GC 压力。
        // 当前选定的过关方式。
        private string _currentPassType = "";
        // 当前选定的倍数。
        private int _currentMultiplier = 1;

        // 当前 AI 平台。
        private AIPlatform _currentPlatform = AIPlatform.DeepSeek;
        // 各 AI 平台上次访问的 URL，切回时恢复。
        private Dictionary<AIPlatform, string> _platformLastUrls = new Dictionary<AIPlatform, string>();

        // ------ 任选9场 ------
        // 任选9场选号面板（右侧内容区，与 webView/infoPanel/recordDetailPanel 互斥显示）。
        private Rx9PickPanel _rx9PickPanel;

        // ------ 常量与静态资源 ------
        // 竞彩官方赛程接口地址。
        private const string BaseUrl = "https://webapi.sporttery.cn/gateway/uniform/football/getMatchCalculatorV1.qry";
        // 请求的玩法代码：胜平负、让球胜平负、比分。
        private const string PoolCodes = "had,hhad,crs";
        // 数据库文件路径。
        private const string DbPath = "sqliteDb.db";
        // 【新增】选号时允许同时选中的最大场次数（过关方式最多 8 串 1）。
        private const int MaxSelectableMatches = 8;
        // 复用同一个 HttpClient 请求赛程（静态，避免频繁创建导致连接/端口耗尽）。
        private static readonly HttpClient _httpClient = new HttpClient();

        // 【新增】复用字体对象，避免循环中 new Font 导致 GDI 句柄暴增引发卡顿
        // 复用加粗字体，减少循环中 new Font 造成的 GDI 句柄增长。
        private readonly Font _boldFont = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold);

        #endregion

        // 构造函数：初始化界面与底部面板，并绑定窗体加载事件。
        public MainForm()
        {
            InitializeUI();
            this.Load += MainForm_Load;
        }

        #region 2. UI 初始化

        // 构建顶部工具栏与左右分割容器等整体界面骨架。
        private void InitializeUI()
        {
            this.Text = "竞彩数据分析系统 (AI分析版)";
            this.Size = new Size(1700, 1350);
            this.StartPosition = FormStartPosition.CenterScreen;

            // --- 顶部工具栏 ---
            toolStrip = new ToolStrip { Dock = DockStyle.Top };
            ToolStripButton btnMatches = new ToolStripButton("竞彩场次");
            ToolStripButton btnRx9 = new ToolStripButton("任选9场");
            ToolStripButton btnStats = new ToolStripButton("预测统计");
            ToolStripButton btnHistory = new ToolStripButton("选号记录");
            ToolStripButton btnAITemplate = new ToolStripButton("AI模板");
            ToolStripButton btnCalculator = new ToolStripButton("计算器");
            ToolStripButton btnTeamMatch = new ToolStripButton("球队匹配");

            btnMatches.Click += async (s, e) =>
            {
                if (recordsListPanel != null) recordsListPanel.Visible = false;
                if (_rx9PickPanel != null) _rx9PickPanel.Visible = false;
                if (_leftLayout != null) { _leftLayout.Visible = true; _leftLayout.BringToFront(); }
                SwitchRightPanel(webView);
                await FetchMatchesAsync();
            };
            // 【新增】任选9场：左侧切换到任选9场选号界面，右侧保持显示选号记录明细。
            btnRx9.Click += async (s, e) =>
            {
                if (_leftLayout != null) _leftLayout.Visible = false;
                if (recordsListPanel != null) recordsListPanel.Visible = false;
                if (_rx9PickPanel != null) { _rx9PickPanel.Visible = true; _rx9PickPanel.BringToFront(); }
                SwitchRightPanel(recordDetailPanel);
                await _rx9PickPanel.EnsureLoadedAsync();
            };
            btnStats.Click += (s, e) => MessageBox.Show("跳转到预测统计");
            btnHistory.Click += (s, e) => ShowRecordsList();
            btnAITemplate.Click += (s, e) => ShowAITemplateEditor();
            btnCalculator.Click += (s, e) => OpenCalculator();
            btnTeamMatch.Click += (s, e) => OpenTeamMatch();

            toolStrip.Items.Add(btnMatches);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnRx9);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnStats);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnHistory);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnAITemplate);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnCalculator);
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(btnTeamMatch);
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

            // 【新增】任选9场选号面板：放在左侧，与“竞彩场次选号区”“选号记录列表”三者互斥，初始隐藏。
            // 右侧固定用于显示选号记录明细，与现有“选号记录”页面保持一致的左右分工。
            _rx9PickPanel = new Rx9PickPanel { Dock = DockStyle.Fill, Visible = false };
            _rx9PickPanel.OnConfirm += OnRx9Confirm;
            splitContainer.Panel1.Controls.Add(_rx9PickPanel);

            _rightContainer.Controls.Add(contentPanel, 0, 1);
            splitContainer.Panel2.Controls.Add(_rightContainer);
        }

        // 切换右侧显示的面板（浏览器/资讯/明细）；切换后重新评估后台取分是否应继续。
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

        // 初始化左侧底部选号面板（过关方式、倍数、注数、金额、最高奖、只看已选等）。
        private void InitializeBottomPanel()
        {
            bottomPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            bottomPanel.Paint += (s, e) => { using var pen = new Pen(Color.LightGray, 1); e.Graphics.DrawLine(pen, 0, 0, bottomPanel.Width, 0); };

            btnPassType = new Button { Text = "单关", Location = new Point(8, 12), Size = new Size(72, 40), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold), Cursor = Cursors.Hand };
            btnPassType.FlatAppearance.BorderColor = Color.LightGray;
            btnPassType.Click += BtnPassType_Click;

            lblBadge = new Label { Text = "0", Location = new Point(64, 3), Size = new Size(27, 27), BackColor = Color.Transparent, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold) };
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

            btnMultiplier = new Button { Text = "1 倍", Location = new Point(92, 12), Size = new Size(72, 40), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold), Cursor = Cursors.Hand };
            btnMultiplier.FlatAppearance.BorderColor = Color.LightGray;
            btnMultiplier.Click += BtnMultiplier_Click;

            pnlMaxBonus = new Panel { Location = new Point(176, 2), Size = new Size(98, 60) };
            lblMaxBonusTitle = new Label { Text = "最高奖", Dock = DockStyle.Top, Height = 22, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomCenter };
            lblMaxBonusValue = new Label { Text = "0.00 元", Dock = DockStyle.Fill, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Red, TextAlign = ContentAlignment.TopCenter };
            pnlMaxBonus.Controls.Add(lblMaxBonusValue);
            pnlMaxBonus.Controls.Add(lblMaxBonusTitle);

            pnlAmount = new Panel { Location = new Point(282, 2), Size = new Size(98, 60) };
            lblAmountTitle = new Label { Text = "金额", Dock = DockStyle.Top, Height = 22, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomCenter };
            lblAmountValue = new Label { Text = "0 元", Dock = DockStyle.Fill, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Red, TextAlign = ContentAlignment.TopCenter };
            pnlAmount.Controls.Add(lblAmountValue);
            pnlAmount.Controls.Add(lblAmountTitle);

            chkOnlySelected = new CheckBox { Text = "只看已选", Location = new Point(388, 22), AutoSize = true, Font = UiFonts.Get("微软雅黑", 11F), Cursor = Cursors.Hand };
            chkOnlySelected.CheckedChanged += ChkOnlySelected_CheckedChanged;

            // 右侧操作按钮组：刷新 / 清空 / 保存，贴面板右缘排列（保存仍为蓝色主按钮）。
            // 面板宽约 730，右缘统一收到 720（留 10px 边距）；
            // 三按钮整体右移并略缩窄（60/60/80），与左侧“只看已选”复选框（右缘约 490）拉开约 20px 间隙，避免重叠遮挡。
            btnRefresh = new Button { Text = "刷新", Location = new Point(512, 12), Size = new Size(60, 40), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 11F), BackColor = Color.White, ForeColor = Color.Black, Cursor = Cursors.Hand };
            btnRefresh.FlatAppearance.BorderColor = Color.LightGray;
            btnRefresh.Click += BtnRefresh_Click;

            btnClear = new Button { Text = "清空", Location = new Point(576, 12), Size = new Size(60, 40), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 11F), BackColor = Color.White, ForeColor = Color.Black, Cursor = Cursors.Hand };
            btnClear.FlatAppearance.BorderColor = Color.LightGray;
            btnClear.Click += BtnClear_Click;

            btnSave = new Button { Text = "保存", Location = new Point(640, 12), Size = new Size(80, 40), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), BackColor = Color.Blue, ForeColor = Color.White, Cursor = Cursors.Hand };
            btnSave.FlatAppearance.BorderColor = Color.LightGray;
            btnSave.Click += BtnSave_Click;

            lblHint = new Label { Name = "lblHint", Text = "红色框选可投单关，至少选择二场比赛", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(20, 0, 0, 0), Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold), ForeColor = Color.Firebrick, Visible = false };

            bottomPanel.Controls.AddRange(new Control[] { btnPassType, btnMultiplier, pnlMaxBonus, pnlAmount, chkOnlySelected, lblHint, lblBadge, btnRefresh, btnClear, btnSave });
            lblBadge.BringToFront();
        }

        // 初始化右侧资讯面板（阵容/战绩/排名页签及积分榜表格）。
        private void InitializeInfoPanel()
        {
            infoPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Color.FromArgb(245, 245, 245) };
            Button btnBack = new Button { Text = "← 返回 AI 分析", Dock = DockStyle.Left, Width = 120, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), Cursor = Cursors.Hand };
            btnBack.FlatAppearance.BorderSize = 0;
            btnBack.Click += (s, e) => SwitchRightPanel(webView);

            lblInfoMatchTitle = new Label { Text = "比赛数据", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold) };
            topBar.Controls.Add(lblInfoMatchTitle);
            topBar.Controls.Add(btnBack);

            infoTabControl = new TabControl { Dock = DockStyle.Fill, Font = UiFonts.Get("微软雅黑", 11F) };
            // 【新增】监听 Tab 切换事件
            infoTabControl.SelectedIndexChanged += async (s, e) =>
            {
                if (infoTabControl.SelectedTab?.Text == "排名" && _currentInfoMatch != null)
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
                Font = UiFonts.Get("微软雅黑", 10F),
                MultiSelect = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 35,
                RowTemplate = { Height = 40 },
                EnableHeadersVisualStyles = false
            };

            // 【新增修复】将表头选中状态的颜色设置得和背景色一样，伪装成没有选中效果
            dgvStandings.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(245, 245, 245);
            dgvStandings.ColumnHeadersDefaultCellStyle.Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold);
            dgvStandings.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            dgvStandings.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
            dgvStandings.ColumnHeadersDefaultCellStyle.Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold);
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

            if (dgvStandings?.Columns["rank"] is DataGridViewColumn colRank) colRank.FillWeight = 8;
            if (dgvStandings?.Columns["team_name"] is DataGridViewColumn colTeamName) colTeamName.FillWeight = 30;
            if (dgvStandings?.Columns["matches_played"] is DataGridViewColumn colPlayed) colPlayed.FillWeight = 8;
            if (dgvStandings?.Columns["wins"] is DataGridViewColumn colWins) colWins.FillWeight = 8;
            if (dgvStandings?.Columns["draws"] is DataGridViewColumn colDraws) colDraws.FillWeight = 8;
            if (dgvStandings?.Columns["losses"] is DataGridViewColumn colLosses) colLosses.FillWeight = 8;
            if (dgvStandings?.Columns["goals_for"] is DataGridViewColumn colGf) colGf.FillWeight = 10;
            if (dgvStandings?.Columns["goals_against"] is DataGridViewColumn colGa) colGa.FillWeight = 10;
            if (dgvStandings?.Columns["goals_diff"] is DataGridViewColumn colGd) colGd.FillWeight = 10;
            if (dgvStandings?.Columns["points"] is DataGridViewColumn colPts) colPts.FillWeight = 10;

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

        // 打开计算器：已存在且未关闭则前置激活，否则新建非模态窗体（独立于主窗体，可边算边操作）。
        private void OpenCalculator()
        {
            if (_calculatorForm == null || _calculatorForm.IsDisposed)
            {
                _calculatorForm = new CalculatorForm();
                // 非模态窗体关闭后释放引用，下次点击重新创建。
                _calculatorForm.FormClosed += (s, e) => _calculatorForm = null;
                _calculatorForm.Show(this);
            }
            else
            {
                // 已打开：最小化则还原，并抢到最前获取焦点。
                if (_calculatorForm.WindowState == FormWindowState.Minimized)
                    _calculatorForm.WindowState = FormWindowState.Normal;
                _calculatorForm.BringToFront();
                _calculatorForm.Activate();
            }
        }

        // 球队名称匹配工具：弹出“球队匹配”窗口，对“联赛 / 足彩球队 / 第三方球队1 / 第三方球队2”
        // 的对应关系进行增、删、改（可整批保存或取消），数据按 TeamMatchModel 结构写入数据库；
        // 窗口关闭后立即重载别名缓存，使新增/修改的匹配关系马上生效。
        private void OpenTeamMatch()
        {
            using (var form = new TeamMatchForm())
            {
                form.ShowDialog(this);
            }

            // 编辑窗口关闭后刷新缓存，保证后续“选号记录”与队名匹配使用最新数据。
            RefreshTeamAliasCache();
        }

        // 从数据库装载“足彩球队名 → 别名列表”缓存：
        //   键 = TeamMatchModel.ZucaiTeamName（足彩球队名，忽略大小写）；
        //   值 = 该行中非空的“第三方球队1 / 第三方球队2”，作为可用于匹配的别名集合。
        // 仅在点击“选号记录”时调用（见 ShowRecordsList），避免频繁查库。
        private void RefreshTeamAliasCache()
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<TeamMatchModel> rows;
                using (var db = new DatabaseHelper<TeamMatchModel>(DbPath)) rows = db.GetAll();

                foreach (var row in rows)
                {
                    string key = (row.ZucaiTeamName ?? string.Empty).Trim();
                    if (key.Length == 0) continue; // 没有足彩球队名则无法作为主键，跳过

                    if (!map.TryGetValue(key, out var aliases))
                    {
                        aliases = new List<string>();
                        map[key] = aliases;
                    }

                    // 收集两个第三方球队名中非空且不重复的项作为别名。
                    foreach (var alias in new[] { row.ThirdPartyTeamName1, row.ThirdPartyTeamName2 })
                    {
                        string a = (alias ?? string.Empty).Trim();
                        if (a.Length == 0) continue;
                        if (!aliases.Contains(a, StringComparer.OrdinalIgnoreCase)) aliases.Add(a);
                    }
                }
            }
            catch (Exception ex)
            {
                // 缓存装载失败不影响主流程（选号记录照常显示），仅输出调试信息便于排查。
                System.Diagnostics.Debug.WriteLine("加载球队别名缓存失败: " + ex.Message);
            }

            _teamAliasCache = map;
        }

        // 初始化左侧“选号记录”面板：筛选工具栏、统计看板与记录列表容器。
        private void InitializeRecordsListPanel()
        {
            recordsListPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(245, 245, 245), Visible = false };

            // 1. 顶部筛选工具栏
            Panel topContainer = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.FromArgb(245, 245, 245) };
            Panel recordsHeader = new Panel { Width = 680, Height = 38, BackColor = Color.White, Location = new Point(10, 2) };
            recordsHeader.Paint += (s, e) => { using var pen = new Pen(Color.FromArgb(220, 220, 220), 1); e.Graphics.DrawLine(pen, 0, recordsHeader.Height - 1, recordsHeader.Width, recordsHeader.Height - 1); };

            cmbRecordFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = UiFonts.Get("微软雅黑", 10F), Width = 90, Location = new Point(8, 5) };
            cmbRecordFilter.Items.AddRange(new string[] { "全部状态", "进行中", "已中奖", "未中奖" });

            Label lblRangeTitle = new Label { Text = "范围", AutoSize = true, Location = new Point(115, 8), Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black };

            dtpStartMonth = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Font = UiFonts.Get("微软雅黑", 10F), Width = 110, Location = new Point(153, 5) };
            Label lblTo = new Label { Text = "到", AutoSize = true, Location = new Point(265, 8), Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black };
            dtpEndMonth = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy年MM月", ShowUpDown = true, Font = UiFonts.Get("微软雅黑", 10F), Width = 110, Location = new Point(293, 5) };

            Button btnRefresh = new Button { Text = "刷新", FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 9F), Size = new Size(60, 26), Location = new Point(423, 6), Cursor = Cursors.Hand };
            btnRefresh.FlatAppearance.BorderColor = Color.LightGray;
            Button btnReset = new Button { Text = "重置", FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 9F), Size = new Size(60, 26), Location = new Point(493, 6), Cursor = Cursors.Hand };
            btnReset.FlatAppearance.BorderColor = Color.LightGray;

            chkShowStats = new CheckBox { Text = "统计", AutoSize = true, Location = new Point(563, 8), Font = UiFonts.Get("微软雅黑", 9F), Checked = false, Cursor = Cursors.Hand };
            // 【新增】导入按钮
            Button btnImport = new Button
            {
                Text = "导入",
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 9F),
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
                p.Paint += (e, args) => { using var pen = new Pen(Color.FromArgb(210, 220, 230)); args.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };

                t = new Label { Text = "", AutoSize = false, Width = 155, Height = 16, Location = new Point(0, 2), TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 9F), ForeColor = Color.DimGray };
                v = new Label { Text = "0", AutoSize = false, Width = 155, Height = 22, Location = new Point(0, 18), TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 13F, FontStyle.Bold), ForeColor = Color.Black };
                s = new Label { Text = "", AutoSize = false, Width = 155, Height = 15, Location = new Point(0, 40), TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 8.5F), ForeColor = Color.DimGray };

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

        // 初始化右侧“记录明细”面板：标题、修改/保存/取消/删除按钮、汇总栏与卡片容器。
        private void InitializeRecordDetailPanel()
        {
            recordDetailPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Visible = false };
            Panel detailTopBar = new Panel { Dock = DockStyle.Top, Height = 45, BackColor = Color.FromArgb(245, 245, 245) };

            Button btnDetailBack = new Button { Text = "← 返回 AI 分析", Dock = DockStyle.Left, Width = 130, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), Cursor = Cursors.Hand };
            btnDetailBack.FlatAppearance.BorderSize = 0;
            btnDetailBack.Click += (s, e) => SwitchRightPanel(webView);

            lblRecordDetailTitle = new Label { Text = "选号记录明细", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold) };

            btnEditRecord = new Button { Text = "修改", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            btnEditRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnEditRecord.Click += BtnEditRecord_Click;

            btnSaveRecord = new Button { Text = "保存", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Blue, Cursor = Cursors.Hand, Visible = false };
            btnSaveRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnSaveRecord.Click += BtnSaveRecord_Click;

            btnCancelRecord = new Button { Text = "取消", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
            btnCancelRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnCancelRecord.Click += BtnCancelRecord_Click;

            btnDeleteRecord = new Button { Text = "删除", Dock = DockStyle.Right, Width = 70, FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Firebrick, Cursor = Cursors.Hand };
            btnDeleteRecord.FlatAppearance.BorderSize = 0;
            btnDeleteRecord.Click += BtnDeleteRecord_Click;

            detailTopBar.Controls.Add(lblRecordDetailTitle);
            detailTopBar.Controls.Add(btnEditRecord);
            detailTopBar.Controls.Add(btnSaveRecord);
            detailTopBar.Controls.Add(btnCancelRecord);
            detailTopBar.Controls.Add(btnDeleteRecord);
            detailTopBar.Controls.Add(btnDetailBack);

            recordDetailSummaryPanel = new Panel { Dock = DockStyle.Top, Height = 65, BackColor = Color.FromArgb(250, 250, 250) };
            recordDetailSummaryPanel.Paint += (s, e) => { using var pen = new Pen(Color.FromArgb(220, 220, 220), 1); e.Graphics.DrawLine(pen, 0, recordDetailSummaryPanel.Height - 1, recordDetailSummaryPanel.Width, recordDetailSummaryPanel.Height - 1); };

            recordDetailCardsFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10), BackColor = Color.FromArgb(245, 245, 245) };

            // 利用反射开启面板的双缓冲，彻底解决动态添加控件时的闪烁
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailSummaryPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailCardsFlow, true, null);

            recordDetailPanel.Controls.Add(recordDetailCardsFlow);
            recordDetailPanel.Controls.Add(recordDetailSummaryPanel);
            recordDetailPanel.Controls.Add(detailTopBar);
        }

        // 异步加载指定比赛的联赛积分榜：优先读缓存，未命中再请求接口并刷新表格。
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
        // “资讯”按钮回调：记录当前比赛并切换到“排名”页签（必要时强制刷新）。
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

        // 窗体加载：仅做窗体关闭时的兜底处理；后台取分定时器交由 SyncAutoScoreTimer 按需启停。
        private async void MainForm_Load(object sender, EventArgs e)
        {
            splitContainer.SplitterDistance = 730;

            // 【修改】不再在窗体加载时就启动后台定时器：只有打开“选号记录”页面、选中某条“进行中”的记录
            // 并使右侧明细界面显示后，自动获取比分才有意义；启停统一交给 SyncAutoScoreTimer() 按需控制。
            // 这里只保留窗口关闭时的兜底停止。
            this.FormClosing += (s2, e2) => StopAutoScoreTimer();

            // 【修复】async void 事件处理器统一兜底，避免异常逃逸导致进程崩溃
            try
            {
                await FetchMatchesAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载赛程失败: {ex.Message}");
            }
        }

        // “过关方式”按钮回调：按已选场次数给出合法过关方式供选择。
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

        // “倍数”按钮回调：弹出倍数选择窗体并回填结果。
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

        // “刷新”回调：重新拉取竞猜场次与最新赔率，但保留当前已选赔率（等价于点击“竞彩场次”后维持选中状态）。
        private async void BtnRefresh_Click(object sender, EventArgs e)
        {
            // 请求期间禁用按钮，避免用户连点触发并发拉取与重复快照。
            btnRefresh.Enabled = false;
            try
            {
                // preserveSelection=true：FetchMatchesAsync 内部会先按场次号快照选择，重建卡片后写回。
                await FetchMatchesAsync(preserveSelection: true);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"刷新失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnRefresh.Enabled = true;
            }
        }

        // “清空”回调：清空当前所有已选赔率，并复位过关方式/倍数与底部面板。
        private void BtnClear_Click(object sender, EventArgs e)
        {
            // 逐张卡片清空数据层选中集合并复位界面高亮，不重建卡片，避免列表闪动。
            foreach (var card in _allCards)
            {
                var m = card.MatchData;
                if (m == null) continue;
                m.SelectedHad?.Clear();
                m.SelectedHhad?.Clear();
                card.ClearSelectionVisual();
            }

            // 复位过关方式与倍数到初始状态。
            _currentPassType = "";
            _currentMultiplier = 1;
            btnPassType.Text = "单关";
            btnMultiplier.Text = "1 倍";
            lblBadge.Text = "0";

            // 若正处于“只看已选”，先取消勾选以恢复显示全部场次，否则会停留在空列表。
            if (chkOnlySelected.Checked) chkOnlySelected.Checked = false;
            else ChkOnlySelected_CheckedChanged(null, null);

            // 无选中项，UpdateBottomPanel 会自动收起底部面板。
            UpdateBottomPanel();
        }

        // “保存方案”回调：校验选号，计算注数/花费/最高奖，写入历史记录并刷新列表。
        private void BtnSave_Click(object sender, EventArgs e)
        {
            try
            {
                var selectedMatches = _allCards.Where(c => HasAnySelection(c.MatchData)).Select(c => c.MatchData).ToList();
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

        // 【新增】任选9场“确定”回调：保存一条 GameType=rx9 的选号记录。
        // 为最大程度复用现有“选号记录/明细/开奖”链路，把 Rx9MatchModel 映射为通用 MatchModel：
        // 仅使用 HAD（胜平负）三项，让球项留空（明细里让球行显示 “-”）。
        private void OnRx9Confirm(string termNum, List<Rx9MatchModel> picked, int multiplier, int betCount, decimal amount)
        {
            try
            {
                if (picked == null || picked.Count < Rx9Calculator.MinMatches)
                {
                    MessageBox.Show($"任选9场至少选择 {Rx9Calculator.MinMatches} 场比赛。", "提示");
                    return;
                }

                // 任选9场为浮动奖（一等奖均分当期奖池），赛前无法用固定赔率推出“理论最高奖”，
                // 因此不估算、不写入虚构金额，MaxBonus 统一留 0，明细页提示以开奖公告为准。
                var matchModels = new List<MatchModel>();
                foreach (var m in picked)
                {
                    var mm = new MatchModel
                    {
                        // 任选9场没有竞彩的周编号，用 “9 + 两位序号”（如 901）便于排序且与竞彩场次区分。
                        MatchNum = (900 + m.MatchNum).ToString(),
                        MatchId = $"RX9-{termNum}-{m.MatchNum:00}",
                        LeagueAbbName = m.LeagueAbbName,
                        LeagueAllName = m.LeagueAbbName,
                        BackColor = "0E8A4D",
                        HomeTeamName = m.HomeTeamName,
                        AwayTeamName = m.AwayTeamName,
                        HomeTeamAbbName = string.IsNullOrEmpty(m.HomeTeamAbbName) ? m.HomeTeamName : m.HomeTeamAbbName,
                        AwayTeamAbbName = string.IsNullOrEmpty(m.AwayTeamAbbName) ? m.AwayTeamName : m.AwayTeamAbbName,
                        MatchDate = m.MatchDate,
                        MatchTime = "",
                        // 让球玩法不参与，固定为 “-”，HHAD 三项赔率留空。
                        GoalLine = "-",
                        HadWin = m.HadWin,
                        HadDraw = m.HadDraw,
                        HadLose = m.HadLose,
                        SelectedHad = new List<string>(m.SelectedHad ?? new List<string>()),
                        SelectedHhad = new List<string>(),
                        HadIsSingle = false,
                        HhadIsSingle = false
                    };
                    matchModels.Add(mm);

                }

                var history = new HistoryModel
                {
                    matchModels = matchModels,
                    CurrentPassType = "任选9场",
                    CurrentMultiplier = multiplier,
                    CostMoney = amount,
                    // 浮动奖，赛前无法确定单注奖金；不写入估算金额，避免误导。
                    MaxBonus = 0m,
                    FinalBonus = 0m,
                    ActualBonus = 0m,
                    IsFinal = false,
                    SavedTime = DateTime.Now,
                    GameType = "rx9",
                    TermNum = termNum
                };

                long newId = ModelDbHelper<HistoryModel>.Add(history);
                history.Id = newId;

                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    var saved = db.GetById(newId);
                    if (saved != null) { _currentDetailRecord = saved; ShowRecordDetail(saved); }
                    else { _currentDetailRecord = history; ShowRecordDetail(history); }
                }

                // 保存成功后清空当前选号，方便继续投注下一张。
                _rx9PickPanel.ResetAfterSaved();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // “只看已选”勾选变化：切换场次列表的显示范围。
        private void ChkOnlySelected_CheckedChanged(object? sender, EventArgs? e)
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
                            if (!onlySel || HasAnySelection(card.MatchData))
                                card.Visible = true;
                            else
                                card.Visible = false;
                        }
                    }
                }
            }
        }

        // 依据当前选号刷新底部面板：无选号时收起；仅 1 场且不支持单关时给红字提示；否则显示金额并校验过关方式。
        /// <summary>
        /// 更新底部选号统计面板的显示状态和具体金额。
        /// </summary>
        public void UpdateBottomPanel(bool forceResetPassType = false)
        {
            var selectedMatches = _allCards.Where(c => HasAnySelection(c.MatchData)).ToList();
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
                btnRefresh.Visible = false;
                btnClear.Visible = false;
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
            btnRefresh.Visible = true;
            btnClear.Visible = true;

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


        // 【新增】判断某场比赛是否已选中至少一个赔率结果。
        // 对 SelectedHad / SelectedHhad 为 null 的情况做防御：集合约定为非 null，
        // 但历史记录反序列化等场景下仍可能为 null，直接取 .Count 会抛 NullReferenceException。
        private static bool HasAnySelection(MatchModel m)
        {
            return m != null &&
                   ((m.SelectedHad != null && m.SelectedHad.Count > 0) ||
                    (m.SelectedHhad != null && m.SelectedHhad.Count > 0));
        }

        // 统计“至少选择了一个结果”的场次数量。
        private int GetSelectedMatchCount() => _allCards.Count(c => HasAnySelection(c.MatchData));

        // 判断“仅 1 场且该场支持单关”是否成立，用于决定是否允许“单关”。
        private bool CheckHasSingle()
        {
            var selectedMatches = _allCards.Where(c => HasAnySelection(c.MatchData)).ToList();
            if (selectedMatches.Count == 1)
            {
                var match = selectedMatches[0].MatchData;
                if (match.SelectedHad != null && match.SelectedHad.Count > 0 && match.HadIsSingle) return true;
                if (match.SelectedHhad != null && match.SelectedHhad.Count > 0 && match.HhadIsSingle) return true;
            }
            return false;
        }


        // 计算并回填注数、花费金额与理论最高奖金（调用 BetCalculator）。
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
        // 从数据库读取记录、按筛选条件过滤后重建列表与统计看板；triggerImmediateFetch 控制是否立即取一次比分。
        private void ShowRecordsList(bool triggerImmediateFetch = true)
        {
            if (_leftLayout != null) _leftLayout.Visible = false;
            if (_rx9PickPanel != null) _rx9PickPanel.Visible = false;
            if (recordsListPanel == null) return;
            recordsListPanel.Visible = true;
            recordsListPanel.BringToFront();

            // 【新增】“选号记录”每次打开都从数据库重载球队别名缓存，供队名匹配使用。
            RefreshTeamAliasCache();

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
                recordsListFlow.Controls.Add(new Label { Text = "暂无符合条件的记录", AutoSize = true, ForeColor = Color.Gray, Padding = new Padding(15), Font = UiFonts.Get("微软雅黑", 12F) });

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

        // 判断一条记录是否符合当前状态筛选（进行中/已中奖/未中奖），规则与列表筛选保持一致。
        /// <summary>
        /// 判断某条记录是否仍符合当前的“状态”筛选条件（规则与 ShowRecordsList 中的筛选完全一致）：
        ///   尚未完赛（有场次缺比分，或有比分但进程不是完场/完赛） → 属于“进行中”；
        ///   已全部完赛                                          → 视 FinalBonus 判定“已中奖 / 未中奖”。
        /// 抽出成独立方法，供后台“就地刷新”复用，保证列表成员判定与刷新逻辑一致。
        /// </summary>
        private bool RecordMatchesFilter(HistoryModel record)
        {
            string filter = cmbRecordFilter?.SelectedItem?.ToString() ?? "全部状态";
            if (filter == "全部状态") return true;

            // 【修复】进行中不再只看比分是否齐全，而以“是否所有场次都已完赛”为准，
            // 避免比赛进行中已返回实时比分时被错误归类为已中奖/未中奖。
            if (!IsRecordFinished(record)) return filter == "进行中";
            return IsRecordWon(record) ? (filter == "已中奖") : (filter == "未中奖");
        }

        // 就地刷新被更新记录的那一行并重算统计栏（不整表重建）；仅当记录状态变化脱离筛选时才退回整表重建。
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
        // 统计看板：仅统计 IsFinal==true 的记录，计算正式方案数、中奖方案数、中奖率与盈利率。
        private void UpdateStatistics(List<HistoryModel> records)
        {
            if (lblStats1Title == null) return;

            List<HistoryModel> finalRecords = records.Where(r => r.IsFinal == true).ToList();

            int totalCount = finalRecords.Count;
            decimal totalCost = finalRecords.Sum(r => r.CostMoney);

            // 中奖判定统一走 IsRecordWon：任选9场按全中判定，其浮动奖金额暂不计入奖金合计。
            int winCount = finalRecords.Count(IsRecordWon);
            decimal totalBonus = finalRecords.Where(r => !r.IsRx9).Sum(r => r.FinalBonus);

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

        // 生成记录列表的单行 UI（时间、状态、花费、盈亏，以及 IsFinal 为真时追加的“正式”徽章）。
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

            Label lblTime = new Label { Text = record.SavedTime.ToString("yyyy-MM-dd HH:mm:ss"), Location = new Point(15, 10), AutoSize = true, Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold), ForeColor = Color.Black };

            // 【修复】是否已完赛：除比分齐全外，还要求每场进程均为完场/完赛；
            // 比赛进行中接口也会返回实时比分，不能仅凭比分齐全就出结果。
            bool finished = IsRecordFinished(record);

            Label lblStatus = new Label { Location = new Point(260, 10), AutoSize = true, Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold) };
            if (!finished)
            {
                lblStatus.Text = "进行中";
                lblStatus.ForeColor = Color.DarkOrange;
            }
            else
            {
                // 【修改】中奖判定统一走 IsRecordWon：任选9场按“所选场次是否全中”判定，与浮动奖金额无关。
                bool won = IsRecordWon(record);
                lblStatus.Text = won ? "已中奖" : "未中奖";
                lblStatus.ForeColor = won ? Color.Red : Color.Gray;
            }

            Label lblCost = new Label { Text = $"花费 {record.CostMoney:F2} 元", Location = new Point(440, 10), AutoSize = true, Font = UiFonts.Get("微软雅黑", 11F), ForeColor = Color.Black };

            Label lblFinalBadge = null;
            if (record.IsFinal == true)
            {
                lblFinalBadge = new Label
                {
                    Text = "正式",
                    Location = new Point(620, 25),
                    Size = new Size(32, 20),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = UiFonts.Get("微软雅黑", 8.5F, FontStyle.Bold),
                    BackColor = Color.Firebrick,
                    ForeColor = Color.White,
                    Cursor = Cursors.Hand
                };
            }

            int matchCount = record.matchModels?.Count ?? 0;
            Label lblPass = new Label { Text = $"{record.CurrentPassType}  ×  {record.CurrentMultiplier}倍  ·  共{matchCount}场", Location = new Point(15, 38), AutoSize = true, Font = UiFonts.Get("微软雅黑", 9F), ForeColor = Color.DimGray };

            row.Controls.Add(lblTime);
            row.Controls.Add(lblStatus);
            row.Controls.Add(lblCost);
            if (lblFinalBadge != null) row.Controls.Add(lblFinalBadge);
            row.Controls.Add(lblPass);

            // 如果已完赛出结果，处理下方的奖金和盈利显示（进行中即便有实时比分也不显示）
            if (finished)
            {
                if (record.IsRx9)
                {
                    // 任选9场浮动奖金额以官方公告为准，列表不展示估算金额，只展示命中场次与中奖注数。
                    int hitCount = CountRx9HitMatches(record);
                    int rx9WinBets = Rx9Calculator.HitCountToWinningBets(hitCount);
                    int rx9SelectedCount = record.matchModels?.Count ?? 0;
                    Label lblRx9 = new Label
                    {
                        Text = rx9WinBets > 0
                            ? $"命中{hitCount}/{rx9SelectedCount}场 · 中{rx9WinBets}注(待派奖)"
                            : $"命中{hitCount}/{rx9SelectedCount}场",
                        Location = new Point(260, 38),
                        AutoSize = true,
                        Font = UiFonts.Get("微软雅黑", 11F),
                        ForeColor = rx9WinBets > 0 ? Color.Red : Color.Gray
                    };
                    row.Controls.Add(lblRx9);
                    lblRx9.Click += (s, e) => SelectRecordRow(row, record);
                }
                else if (record.FinalBonus > 0)
                {
                    Label lblBonus = new Label
                    {
                        Text = $"奖金 {record.FinalBonus:F2} 元",
                        Location = new Point(260, 38),
                        AutoSize = true,
                        Font = UiFonts.Get("微软雅黑", 11F),
                        ForeColor = Color.Red
                    };
                    row.Controls.Add(lblBonus);
                    lblBonus.Click += (s, e) => SelectRecordRow(row, record);

                    decimal profit = record.FinalBonus - record.CostMoney;
                    Label lblProfit = new Label
                    {
                        Text = $"盈利 {profit:F2} 元",
                        Location = new Point(440, 38),
                        AutoSize = true,
                        Font = UiFonts.Get("微软雅黑", 11F),
                        ForeColor = profit >= 0 ? Color.Green : Color.Red
                    };
                    row.Controls.Add(lblProfit);
                    lblProfit.Click += (s, e) => SelectRecordRow(row, record);
                }
            }

            EventHandler onClick = (s, e) => SelectRecordRow(row, record);
            row.Click += onClick; lblTime.Click += onClick; lblStatus.Click += onClick; lblCost.Click += onClick; lblPass.Click += onClick;
            if (lblFinalBadge != null) lblFinalBadge.Click += onClick;

            return row;
        }

        // 选中某条记录：更新选中高亮、显示右侧明细，并按需立即取一次比分。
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
        // 导入截图：OCR 识别文本→弹窗校对→解析为记录并保存。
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
                        Font = UiFonts.Get("微软雅黑", 12F),
                        WordWrap = true,
                        Text = OcrRecordParser.CleanRawOcrText(OcrHelper.RecognizeText(ofd.FileName).Replace("\r\n", "\n").Replace("\n", Environment.NewLine)) // 模拟从图片获取的文本
                    };

                    Panel bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(245, 245, 245) };
                    bottomPanel.Paint += (s, e) => { using var pen = new Pen(Color.LightGray); e.Graphics.DrawLine(pen, 0, 0, bottomPanel.Width, 0); };

                    Button btnParse = new Button
                    {
                        Text = "解析并保存",
                        Dock = DockStyle.Right,
                        Width = 120,
                        BackColor = Color.Blue,
                        ForeColor = Color.White,
                        Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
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
                        Font = UiFonts.Get("微软雅黑", 11F),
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

        // 在右侧展示一条记录的明细（重建卡片与汇总栏，并按需启动后台取分）。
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

        // 按记录是否“进行中”统一刷新各卡片的比赛进程（Period）：进行中显示，否则隐藏。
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

        // 进入编辑态：暂停后台取分，卡片切换为可编辑，并重建汇总栏使“正式”复选框可编辑。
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

        // 取消编辑：从数据库读回原记录覆盖当前显示。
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

        // 保存编辑：写入“正式”标记；全部录完比分时结算奖金，随后更新数据库并刷新界面。
        private void BtnSaveRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            _currentDetailRecord.IsFinal = chkRecordIsFinal?.Checked ?? (_currentDetailRecord.IsFinal == true);

            // 【修复】是否出结果统一以“所有场次均已完赛”为准：
            // 纯手动录入最终比分时 Period 为空、比分齐全即视为完赛；
            // 若比分来自自动获取且仍有场次进程未完（如 43′/中场），则不提前结算。
            bool allEntered = IsRecordFinished(_currentDetailRecord);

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

        // 删除当前记录（二次确认后执行）。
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

        // 比分变更回调：编辑态下实时重算明细汇总栏的中奖情况。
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

        // 重建明细顶部汇总栏：花费、理论最高奖、中奖情况、过关方式，以及可编辑的“正式”复选框。
        /// <summary>
        /// 刷新右侧明细顶部的汇总栏（花费、理论最高奖、中奖情况、过关方式）
        /// </summary>
        private void UpdateRecordDetailSummary(HistoryModel record, string forceStatusText = null, Color? forceStatusColor = null)
        {
            recordDetailSummaryPanel.SuspendLayout();
            recordDetailSummaryPanel.Controls.Clear();

            Font titleFont = UiFonts.Get("微软雅黑", 9F);
            Font valueFont = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold);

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

            // 【需求】记录处于“进行中”时，在“理论最高奖”右侧用“/”追加“按当前比分实时计算”的奖金；
            // 尚未开始或没有比分的场次按“竞猜失败”参与计算（见 BetCalculator.CalculateLivePrize）。
            bool canSettle = IsRecordFinished(record);

            // 【新增】任选9场分支：只设一个浮动奖级（一等奖均分当期奖池），单注奖金赛前无法确定，
            // 因此不展示任何估算金额，改为展示命中场次数与中奖注数。
            if (record.IsRx9)
            {
                int rx9Selected = record.matchModels?.Count ?? 0;
                int rx9Hit = CountRx9HitMatches(record);
                int rx9WinBets = Rx9Calculator.HitCountToWinningBets(rx9Hit);

                recordDetailSummaryPanel.Controls.Add(MakePanel(15, "花费金额", $"{record.CostMoney:F2} 元", Color.Red, 140));
                recordDetailSummaryPanel.Controls.Add(MakePanel(165, "单注奖金", "浮动奖(开奖后公布)", Color.DimGray, 215));

                string rx9Status;
                Color rx9Color;
                if (forceStatusText != null && forceStatusColor != null)
                {
                    rx9Status = forceStatusText;
                    rx9Color = forceStatusColor.Value;
                }
                else if (!canSettle)
                {
                    rx9Status = "进行中";
                    rx9Color = Color.DarkOrange;
                }
                else
                {
                    // 命中 ≥9 场即中奖，中奖注数 = C(命中场次, 9)：选 10 场错 1 场仍可中 1 注。
                    rx9Status = rx9WinBets > 0
                        ? $"中奖 {rx9WinBets} 注(以公告为准)"
                        : $"未中奖(命中{rx9Hit}/{rx9Selected}场)";
                    rx9Color = rx9WinBets > 0 ? Color.Red : Color.Gray;
                }

                recordDetailSummaryPanel.Controls.Add(MakePanel(390, "中奖情况", rx9Status, rx9Color, 180));

                int rx9Count = record.matchModels?.Count ?? 0;
                recordDetailSummaryPanel.Controls.Add(MakePanel(580, "玩法/期号", $"任选9场 第{record.TermNum}期 ×{record.CurrentMultiplier} (共{rx9Count}场)", Color.Black, 250));

                chkRecordIsFinal = CreateRecordIsFinalCheckbox(record, 845);
                recordDetailSummaryPanel.Controls.Add(chkRecordIsFinal);
                chkRecordIsFinal.BringToFront();
                recordDetailSummaryPanel.ResumeLayout(false);
                recordDetailSummaryPanel.PerformLayout();
                return;
            }

            string maxBonusText = $"{record.MaxBonus:F2} 元";
            if (!canSettle)
            {
                decimal livePrize = BetCalculator.CalculateLivePrize(
                    recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(),
                    record.CurrentPassType, record.CurrentMultiplier);
                maxBonusText = $"{record.MaxBonus:F2} 元/{livePrize:F2} 元";
            }

            // 汇总栏整体横向排布：理论最高奖需容纳“理论最高奖/实时奖金”两段文本，故加宽该面板并顺延后续面板
            recordDetailSummaryPanel.Controls.Add(MakePanel(15, "花费金额", $"{record.CostMoney:F2} 元", Color.Red, 140));
            recordDetailSummaryPanel.Controls.Add(MakePanel(165, "理论最高奖", maxBonusText, Color.Red, 215));

            string statusText = "";
            Color statusColor = Color.Gray;

            // 【修复】是否可以出结果，编辑态与查看态统一以“所有场次均已完赛”为准：
            // 纯手动录入最终比分时 Period 为空、比分齐全即视为完赛，仍可实时预览奖金；
            // 自动回填的比分若仍有场次进程未完（如 43′/中场），即便比分齐全也显示“进行中”，不提前结算。
            // 说明：canSettle（本记录是否已完赛、可以出结果）已在上方“理论最高奖”实时预览处计算，此处直接复用。

            if (forceStatusText != null && forceStatusColor != null)
            {
                statusText = forceStatusText;
                statusColor = forceStatusColor.Value;
            }
            else if (!canSettle)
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

            recordDetailSummaryPanel.Controls.Add(MakePanel(390, "中奖情况", statusText, statusColor, 160));

            int matchCount = record.matchModels?.Count ?? 0;
            recordDetailSummaryPanel.Controls.Add(MakePanel(560, "过关方式", $"{record.CurrentPassType} × {record.CurrentMultiplier} (共{matchCount}场)", Color.Black, 225));

            chkRecordIsFinal = CreateRecordIsFinalCheckbox(record, 800);
            recordDetailSummaryPanel.Controls.Add(chkRecordIsFinal);
            chkRecordIsFinal.BringToFront();

            recordDetailSummaryPanel.ResumeLayout(false);
            recordDetailSummaryPanel.PerformLayout();
        }

        // 【新增】构建“正式”复选框（任选9场与竞彩明细共用），仅编辑态可勾选。
        private CheckBox CreateRecordIsFinalCheckbox(HistoryModel record, int x)
        {
            var cb = new CheckBox
            {
                Text = "正式",
                AutoSize = true,
                Location = new Point(x, 25),
                Font = UiFonts.Get("微软雅黑", 9F),
                Checked = record.IsFinal == true,
                Enabled = _isEditingRecord,
                Cursor = _isEditingRecord ? Cursors.Hand : Cursors.Default,
                BackColor = Color.Transparent
            };
            cb.CheckedChanged += (s, e) =>
            {
                if (_isEditingRecord && _currentDetailRecord == record)
                {
                    record.IsFinal = cb.Checked;
                }
            };
            return cb;
        }

        // 启动后台自动取分定时器（按需创建，间隔 1 分钟）。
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

        // 停止后台自动取分定时器。
        /// <summary>
        /// 停止后台自动获取比分定时器。
        /// </summary>
        private void StopAutoScoreTimer()
        {
            if (_autoScoreTimer != null) _autoScoreTimer.Stop();
        }

        // 判断当前是否满足后台自动取分条件（记录页可见 + 明细显示 + 记录进行中 + 非编辑态）。
        // 左侧是否停留在“选号记录”或“任选9场”页面：这两种页面右侧都会显示选号记录明细。
        private bool IsRecordsOrRx9PageVisible()
        {
            if (recordsListPanel != null && recordsListPanel.Visible) return true;
            if (_rx9PickPanel != null && _rx9PickPanel.Visible) return true;
            return false;
        }

        /// <summary>
        /// 判断当前是否具备“后台自动获取比分”的条件：
        /// 左侧停留在“选号记录”页面 + 右侧明细界面正在显示 + 当前记录处于“进行中” + 未处于修改模式。
        /// </summary>
        private bool ShouldAutoFetchScores()
        {
            if (_isEditingRecord) return false;                                          // 修改模式下不自动获取
            if (_currentDetailRecord == null) return false;                              // 当前没有选中的记录
            if (!IsRecordsOrRx9PageVisible()) return false;                              // 左侧已切离“选号记录/任选9场”页面
            if (recordDetailPanel == null || !recordDetailPanel.Visible) return false;   // 右侧明细界面未显示
            if (!IsRecordInProgress(_currentDetailRecord)) return false;                 // 只处理“进行中”的记录
            return true;
        }

        // 统一入口：满足条件则启动（可选立即取一次），否则停止定时器。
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

        // 立即取一次比分；若上一次未结束则记下待补刷记录，待其结束后补刷一次。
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
            // 【修复】async void 方法兜底，异常不再逃逸到 UI 线程
            try
            {
                await AutoFetchScoresIfNeededAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"立即获取比分失败: {ex.Message}");
            }
        }

        // 单场比赛是否已完赛：必须“已录入比分”且“进程明确为完场/完赛”。
        /// <summary>
        /// 判断单场比赛是否已经完赛（用于结算/出结果的统一口径）。
        /// 必须同时满足：
        ///   1) 主客比分都已录入（非 null）；
        ///   2) 比赛进程为“完场/完赛”。
        /// 关键修复：第三方接口在比赛进行中（如 43′、中场、加时、点球等）同样会返回实时比分，
        /// 因此“比分齐全”不能等价于“已完赛”。只要进程不是完场/完赛，即便有比分也仍按进行中处理，
        /// 杜绝“所有场次都有比分但某场尚未踢完就被结算成已中奖”的问题。
        /// 兼容历史手动录入：手动在编辑界面录入最终比分时并不填写进程（Period 为空），
        /// 此时只要比分齐全即视为完赛，不影响旧数据与手动保存的既有行为。
        /// </summary>
        /// <param name="match">待判定的单场比赛。</param>
        /// <returns>已完赛返回 true；缺比分，或进程明确显示比赛尚未结束，返回 false。</returns>
        private static bool IsMatchFinished(MatchModel match)
        {
            if (match == null) return false;

            // 条件 1：主、客比分都必须已录入；任一缺失说明比赛结果尚未确定
            if (match.HomeScore == null || match.AwayScore == null) return false;

            // 条件 2：进程文本（去掉空白与可能附带的分钟撇号）；为空表示是手动录入的最终比分，按完赛处理
            string period = (match.Period ?? string.Empty).Trim();
            if (period.Length == 0) return true;

            // 进程明确为“完场/完赛”才认定比赛结束
            return period.Contains("完");
        }

        // 整条记录是否已完赛（所有场次都完赛）：这是“能否结算奖金/出中奖结果”的唯一口径。
        /// <summary>
        /// 判断整条选号记录是否已经完赛：记录至少包含一场比赛，且其中“每一场”都已完赛。
        /// 只有返回 true 时才允许计算 FinalBonus 并把状态显示为“已中奖/未中奖”；
        /// 只要还有任意一场未完赛（未出比分，或有比分但进程未完），整条记录都保持“进行中”。
        /// </summary>
        private static bool IsRecordFinished(HistoryModel record)
        {
            if (record?.matchModels == null || record.matchModels.Count == 0) return false;
            return record.matchModels.All(IsMatchFinished);
        }

        // 【新增】统一的“是否中奖”判定：
        // 竞彩按结算奖金 FinalBonus>0；任选9场为浮动奖、金额以官方公告为准，
        // 这里按“命中场次数 ≥ 9”判定（选超过 9 场时允许错 1 场以上仍中奖，即官方“N转九”口径），
        // 不依赖 FinalBonus 金额。
        private static bool IsRecordWon(HistoryModel record)
        {
            if (!IsRecordFinished(record)) return false;
            if (record.IsRx9)
            {
                return CountRx9HitMatches(record) >= Rx9Calculator.MinMatches;
            }
            return record.FinalBonus > 0;
        }

        // 【新增】统计任选9场记录的命中场次数：某场所选结果包含实际赛果即算该场猜中（每场至多命中 1 个选法）。
        private static int CountRx9HitMatches(HistoryModel record)
        {
            if (record?.matchModels == null) return 0;
            return record.matchModels.Count(m =>
            {
                string r = m.HomeScore == null || m.AwayScore == null
                    ? null
                    : (m.HomeScore > m.AwayScore ? "h" : (m.HomeScore == m.AwayScore ? "d" : "a"));
                return r != null && m.SelectedHad != null && m.SelectedHad.Contains(r);
            });
        }

        // 记录是否“进行中”：至少有一场比赛尚未完赛（未出比分，或有比分但进程不是完场/完赛）。
        /// <summary>
        /// 判断记录是否仍处于“进行中”：与列表/明细的显示规则保持一致。
        /// 进行中不再只看“比分是否齐全”，而是看是否还有任意一场“未完赛”，
        /// 与 <see cref="IsRecordFinished"/> 互为相反口径，保证各处判定一致。
        /// </summary>
        private static bool IsRecordInProgress(HistoryModel record)
        {
            if (record?.matchModels == null || record.matchModels.Count == 0) return false;
            return record.matchModels.Any(m => !IsMatchFinished(m));
        }

        // 定时器回调：条件满足时取最新比分、必要时结算、写库，并就地刷新右侧明细与左侧列表。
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
            if (!IsRecordsOrRx9PageVisible()) return;
            if (recordDetailPanel == null || !recordDetailPanel.Visible) return;

            // 只有“进行中”的记录才自动获取比分
            if (!IsRecordInProgress(target)) return;

            _isAutoFetchingScores = true;
            try
            {
                // 获取前的比分快照，用于判断本次是否取到新数据
                var before = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList(); // 【修改】把 Period 一并纳入快照，进程变化时也能刷新显示

                // 自动获取时强制拉取最新数据（不使用本地当日缓存）
                await MatchDataService.FetchScoresForCurrentRecordAsync(target, _teamAliasCache, useCache: false);

                // 获取过程中界面状态可能已变化（切换面板、进入修改模式或换了记录），需重新确认
                if (_isEditingRecord || _currentDetailRecord != target) return;
                if (recordDetailPanel == null || !recordDetailPanel.Visible) return;

                var after = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList();
                if (before.SequenceEqual(after)) return; // 比分没有变化，无需保存与刷新

                // 【修复】仅当所有场次都已“完赛”（有比分且进程为完场/完赛）才结算奖金；
                // 比赛进行中接口会持续回填实时比分，此时比分虽齐全但比赛尚未结束，
                // 必须保持 FinalBonus=0、状态为“进行中”，定时器也会在下一分钟继续跟进，直到真正完赛。
                if (IsRecordFinished(target))
                {
                    decimal prize;
                    if (target.IsRx9)
                    {
                        // 任选9场为浮动奖，无法用固定赔率精算金额：完赛且全中先按“已中奖”标记，
                        // 金额留 0，明细页提示“以开奖公告为准”；未中按 0 处理。
                        bool allHit = target.matchModels.All(m =>
                        {
                            string r = m.HomeScore == null || m.AwayScore == null
                                ? null
                                : (m.HomeScore > m.AwayScore ? "h" : (m.HomeScore == m.AwayScore ? "d" : "a"));
                            return r != null && m.SelectedHad != null && m.SelectedHad.Contains(r);
                        });
                        // 用 -1 作为“已中奖但金额待官方公布”的内部标记？为避免污染统计，统一仍存 0；
                        // 中奖与否在明细页按比分实时判定，这里不写虚构金额。
                        prize = 0m;
                    }
                    else
                    {
                        prize = BetCalculator.CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(), target.CurrentPassType, target.CurrentMultiplier);
                    }
                    target.FinalBonus = prize;
                    target.ActualBonus = prize - target.CostMoney;
                }
                else
                {
                    // 尚在进行中：不计提奖金，确保列表/明细状态维持“进行中”
                    target.FinalBonus = 0;
                    target.ActualBonus = -target.CostMoney;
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

        // 不重建卡片，仅刷新右侧明细的比分、进程与汇总栏。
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

        // 请求竞彩官方接口，解析赛程后按“编号前两位”分组、按推算日期升序排列，生成场次卡片。
        private async Task FetchMatchesAsync(bool preserveSelection = false)
        {
            // 【新增】刷新前快照当前已选赔率：键=场次编号 MatchNum，值=(HAD选中项, HHAD选中项)。
            // “刷新”按钮要求只更新赔率、不改变选中状态，因此先把旧卡片上的选择存下来，
            // 待新数据卡片创建后按场次号写回（新场次编号一致即可恢复，赔率取接口最新值）。
            Dictionary<string, (List<string> had, List<string> hhad)> selectionSnapshot = null;
            if (preserveSelection)
            {
                selectionSnapshot = new Dictionary<string, (List<string>, List<string>)>(StringComparer.Ordinal);
                foreach (var card in _allCards)
                {
                    var m = card.MatchData;
                    if (m == null || string.IsNullOrEmpty(m.MatchNum)) continue;
                    if (HasAnySelection(m))
                    {
                        selectionSnapshot[m.MatchNum] = (
                            new List<string>(m.SelectedHad ?? new List<string>()),
                            new List<string>(m.SelectedHhad ?? new List<string>()));
                    }
                }
            }

            // 【优化】批量增删卡片期间挂起布局，减少数百次布局计算与重绘
            matchListPanel.SuspendLayout();
            matchListPanel.Controls.Clear();
            _allCards.Clear();
            bottomPanel.Visible = false;
            if (_leftLayout != null) _leftLayout.RowStyles[1].Height = 0F;

            Label lblLoading = new Label { Text = "正在请求实时数据...", AutoSize = true, Font = UiFonts.Get("微软雅黑", 12F), Padding = new Padding(10) };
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
                        headerPanel.Paint += (s, e) => { using var pen = new Pen(Color.FromArgb(220, 220, 220), 1); e.Graphics.DrawLine(pen, 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1); };
                        Label lblHeader = new Label { Text = $"{dateStr}  共{groupMatches.Count}场", Font = UiFonts.Get("微软雅黑", 12F), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(15, 0, 0, 0) };
                        Button btnToggle = new Button { Text = isFirstGroup ? "▲" : "▼", Dock = DockStyle.Right, Width = 45, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, BackColor = Color.Transparent };
                        btnToggle.FlatAppearance.BorderSize = 0;
                        headerPanel.Controls.Add(lblHeader); headerPanel.Controls.Add(btnToggle);

                        FlowLayoutPanel cardsPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Width = 700, Padding = new Padding(0, 5, 0, 0), Margin = new Padding(0), Visible = isFirstGroup };

                        foreach (var match in groupMatches)
                        {
                            // 【新增】保留选中：刷新后按场次号把此前的选择写回到新数据上，
                            // 赔率显示取接口最新值；若某选中项在新数据里已停售（赔率为"-"），
                            // 选择仍保留（与该场赔率面板的点击保护一致），由用户自行决定是否取消。
                            if (preserveSelection && selectionSnapshot != null
                                && !string.IsNullOrEmpty(match.MatchNum)
                                && selectionSnapshot.TryGetValue(match.MatchNum, out var snap))
                            {
                                match.SelectedHad = new List<string>(snap.had);
                                match.SelectedHhad = new List<string>(snap.hhad);
                            }

                            var card = new MatchCardControl(match);
                            card.OnMatchClicked += Card_OnMatchClicked;
                            card.OnSelectionChanged += Card_OnSelectionChanged;
                            card.OnInfoClicked += Card_OnInfoClicked;
                            card.BeforeAddSelection = CanSelectCard; // 【新增】选号前限制最多可选场次
                            cardsPanel.Controls.Add(card);
                            _allCards.Add(card);
                        }

                        btnToggle.Click += (s, e) => { cardsPanel.Visible = !cardsPanel.Visible; btnToggle.Text = cardsPanel.Visible ? "▲" : "▼"; };
                        dayContainer.Controls.Add(headerPanel); dayContainer.Controls.Add(cardsPanel);
                        matchListPanel.Controls.Add(dayContainer);
                        isFirstGroup = false;
                    }
                }
                else matchListPanel.Controls.Add(new Label { Text = "当前暂无竞猜场次", AutoSize = true, Font = UiFonts.Get("微软雅黑", 12F), Padding = new Padding(10) });
            }
            catch (Exception ex)
            {
                matchListPanel.Controls.Clear();
                matchListPanel.Controls.Add(new Label { Text = "获取数据失败", AutoSize = true, Font = UiFonts.Get("微软雅黑", 12F), Padding = new Padding(10) });
                MessageBox.Show($"请求失败: {ex.Message}", "提示");
            }
            finally
            {
                matchListPanel.ResumeLayout(true); // 【修复】恢复布局并立即重排
                // 【新增】保留选中刷新后，按恢复的选择重新展开并刷新底部统计（金额/最高奖随新赔率重算）。
                // forceResetPassType 传 false：过关方式与倍数维持用户当前选择；若场次变少导致原串关非法，
                // UpdateBottomPanel 内部会自动回退到合法默认值。
                if (preserveSelection) UpdateBottomPanel(false);
                // 【修复】先在 UI 线程把联赛名定型为 List，再交给后台任务；避免后台线程枚举界面控件集合造成竞态
                var preloadLeagues = _allCards.Select(c => c.MatchData.LeagueAbbName).ToList();
                // 【新增】触发后台空闲预加载，不阻塞前端
                _ = Task.Run(() => MatchDataService.PreloadStandingsCacheAsync(preloadLeagues));
            }
        }

        // 赔率选择变化回调：刷新底部选号统计面板。
        private void Card_OnSelectionChanged(object sender, MatchModel match) => UpdateBottomPanel();

        // 【新增】选号前的场次数校验：某场比赛由“未选中”变为“选中”时回调。
        // 作用：当已选场次达到上限（MaxSelectableMatches）时，弹出提示并阻止本次选中。
        // 返回 true 允许选中；返回 false 阻止选中（由卡片自行取消本次选择）。
        private bool CanSelectCard(MatchCardControl card)
        {
            // 当前已选中的场次数（不含正在新增的这一场）
            int selectedCount = GetSelectedMatchCount();
            if (selectedCount >= MaxSelectableMatches)
            {
                MessageBox.Show($"可选场次最多为 {MaxSelectableMatches} 场，请取消其他场次重新选择。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        #endregion

        #region 7. AI 网页交互 (DeepSeek, 文心, 豆包, Kimi)

        // 默认的 AI 提示词模板
        private const string DefaultPromptTemplate = "请根据最新的数据分析一下北京时间[比赛时间]的[联赛名称]比赛，[主队]对战[客队]。请分析一下双方球队球员总价、球队战力、可能的比赛走势，以及各个平台预测的可能比分。";

        // 弹出 AI 提示词模板编辑窗体（校验关键变量、支持插入占位符）。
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
                    Font = UiFonts.Get("微软雅黑", 14F),
                    Text = string.IsNullOrEmpty(GetPromptTemplate()?.TemplateText) ? DefaultPromptTemplate : GetPromptTemplate()?.TemplateText
                };

                // ================= 底部操作区 =================
                Panel bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(245, 245, 245) };
                bottomPanel.Paint += (s, e) => { using var pen = new Pen(Color.LightGray); e.Graphics.DrawLine(pen, 0, 0, bottomPanel.Width, 0); }; // 顶部分割线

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
                    Font = UiFonts.Get("微软雅黑", 10F),
                    Width = 180,
                    Margin = new Padding(0, 0, 10, 0)
                };
                cmbTags.Items.AddRange(new object[] { "[比赛时间]", "[联赛名称]", "[主队]", "[客队]" });
                cmbTags.SelectedIndex = 0;

                Button btnInsert = new Button
                {
                    Text = "插入",
                    Size = new Size(90, 30),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Font = UiFonts.Get("微软雅黑", 10F),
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
                    txtTemplate.Text = txtTemplate?.Text?.Insert(start, tag);
                    if (txtTemplate != null) txtTemplate.SelectionStart = start + tag.Length;
                    txtTemplate?.Focus();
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
                    Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold),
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
                    Font = UiFonts.Get("微软雅黑", 10F),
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
                    if (!templateText.Contains("[比赛时间]")) missingTags.Add("[比赛时间]");
                    if (!templateText.Contains("[联赛名称]")) missingTags.Add("[联赛名称]");
                    if (!templateText.Contains("[主队]")) missingTags.Add("[主队]");
                    if (!templateText.Contains("[客队]")) missingTags.Add("[客队]");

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

        // 保存提示词模板到数据库（无则新增、有则更新）。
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

        // 读取提示词模板；读取失败时提示并返回 null。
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

        // “分析”回调：替换模板占位符生成提示词；若当前不在目标 AI 站点则先导航，加载完成后再注入发送。
        private async void Card_OnMatchClicked(object sender, MatchModel match)
        {
            // 【修复】async void 事件处理器整体兜底，避免异常逃逸导致进程崩溃
            try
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
                    .Replace("[比赛时间]", dateStr)
                    .Replace("[联赛名称]", match.LeagueAllName)
                    .Replace("[主队]", match.HomeTeamName)
                    .Replace("[客队]", match.AwayTeamName);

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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"AI 交互失败: {ex.Message}");
            }
        }

        // 浏览器导航完成回调：若有待发提示词，延迟 2 秒后注入并发送。
        private async void CoreWebView2_NavigationCompleted(object sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
        {
            // 【修复】async void 事件处理器兜底
            try
            {
                if (e.IsSuccess && !string.IsNullOrEmpty(_pendingPrompt))
                {
                    string prompt = _pendingPrompt;
                    _pendingPrompt = null;
                    await Task.Delay(2000); // 给网页执行 JS 加载组件的时间
                    await InjectPromptAndSendAsync(prompt, _currentPlatform);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"注入提示词失败: {ex.Message}");
            }
        }

        // 把提示词序列化为安全字符串，选择对应平台的 JS 脚本并注入执行。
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

        // 创建 AI 平台切换按钮（带图标与文本）。
        private ToolStripButton CreateAITabButton(string text, AIPlatform platform)
        {
            var btn = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Font = UiFonts.Get("微软雅黑", 10F), Padding = new Padding(8, 0, 8, 0), CheckOnClick = false, Tag = platform, TextImageRelation = TextImageRelation.ImageBeforeText, ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, Image = AiWebPlatform.GetPlatformIcon(platform) };
            btn.Click += (s, e) => SwitchAIPlatform(platform);
            return btn;
        }

        // 切换 AI 平台：更新页签选中态，同站点保持不变，否则导航到该平台地址。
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
