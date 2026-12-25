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
    using System.IO;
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
        // 【新增】已保存过票据的选号记录 Id 集合（打开“选号记录”时与列表同步刷新），
        // 供列表行快速判断是否要显示“票据”徽章，避免逐行查询数据库；为 null 时按需懒加载一次。
        private HashSet<long> _historyIdsWithTickets;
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
        // 【新增】明细顶部的“上一条 / 下一条”导航按钮：按列表顺序切换选号记录（其明细数据或票据）。
        private Button _btnPrevRecord;
        private Button _btnNextRecord;
        // 【新增】明细顶部右侧按钮条容器：内部按钮用绝对坐标定位（见 LayoutDetailButtons），
        // 位置不再依赖控件的添加顺序与 z-order，稳定保证“◀ 上一条 / ▶ 下一条”紧贴“修改”按钮左侧且左右不颠倒。
        private Panel _pnlDetailButtons;
        // 【新增】卡片流当前绑定的记录 Id（-1 表示内容已过期）：
        // “票据”视图下切换记录时不重建明细卡片，待用户取消勾选“票据”回到明细视图时再按需补建。
        private long _cardsBoundRecordId = -1;
        // 【新增】明细顶部按钮的鼠标悬浮提示组件：
        // 必须由字段长期持有引用，若只在方法内 new 而被回收，ToolTip 会直接失效（提示不再弹出）。
        private ToolTip _detailButtonToolTip;
        // 明细顶部汇总栏（花费、理论最高奖、中奖情况、过关方式，以及“正式”复选框）。
        private Panel recordDetailSummaryPanel;
        // 明细中的比赛卡片容器。
        private FlowLayoutPanel recordDetailCardsFlow;
        // 明细汇总栏中的“正式”复选框（仅在编辑态可勾选）。
        private CheckBox chkRecordIsFinal;
        // 【新增】明细汇总栏各“值”Label 的引用：用于编辑赔率 / 删除场次后【就地】刷新对应文本，
        // 避免每次改动都重建整个汇总栏（重建会连带“正式”复选框一起重建，造成闪烁与失焦）。
        // 花费金额值。
        private Label _sumCostValue;
        // 理论最高奖（进行中时为“理论最高奖/实时奖金”）值。
        private Label _sumMaxBonusValue;
        // 中奖情况值。
        private Label _sumStatusValue;
        // 过关方式（任选9为“玩法/期号”）值。
        private Label _sumPassTypeValue;
        // 当前正在查看/编辑的记录对象。
        private HistoryModel _currentDetailRecord;
        // 是否处于“修改”编辑态（编辑态下暂停后台自动取分）。
        private bool _isEditingRecord = false;

        // ------ 右侧明细：票据图片（编辑票据 / 票据查看）------
        // “编辑票据”按钮：查看态下进入票据编辑态，明细区切换为可粘贴图片的面板。
        private Button _btnEditTicket;
        // 票据编辑态顶部的“保存 / 取消 / 删除”按钮。
        private Button _btnSaveTicket, _btnCancelTicket, _btnDeleteTicket;
        // 票据查看 / 编辑面板（与明细卡片流互斥显示，二者都填在明细汇总栏下方）。
        private Panel _ticketViewPanel;
        // 票据编辑态的工具条（保存/取消/删除、粘贴图片、提示）；查看态隐藏。
        private Panel _ticketEditBar;
        // 票据图片展示区。
        private PictureBox _ticketPictureBox;
        // 上一张 / 下一张导航按钮。
        private Button _btnPrevTicket, _btnNextTicket;
        // 【新增】票据编辑工具条提示行里的 “ticket” 链接（点击打开 ticket 目录并定位当前图片）。
        private LinkLabel _lnkTicketFolder;
        // 票据翻页指示（如 1/3）。
        private Label _lblTicketIndex;
        // “暂无票据”占位提示。
        private Label _lblTicketEmpty;
        // 汇总栏上的“票据”复选框：勾选查看票据图片，取消回到明细数据；票据编辑态下禁用。
        private CheckBox _chkRecordTicket;
        // 当前记录已保存的票据列表（按 Id 升序）。
        private List<TicketModel> _tickets = new List<TicketModel>();
        // 当前正在查看的票据下标（-1 表示无）。
        private int _ticketIndex = -1;
        // 是否处于“编辑票据”态。
        private bool _isEditingTicket = false;
        // 票据编辑态暂存的图片：已保存票据的图片（原样保留）+ 新粘贴未保存的图片。
        private readonly List<Image> _ticketEditImages = new List<Image>();
        // 与 _ticketEditImages 一一对应：true=本次新粘贴、尚未入库的图片；false=已保存票据的图片。
        private readonly List<bool> _ticketEditIsNew = new List<bool>();
        // 【新增】与 _ticketEditImages 一一对应：已保存票据的文件相对路径（ticket/xxx.jpg）；
        // 本次新粘贴、尚未落盘的图片为 null —— 供提示行上的 ticket 链接定位当前图片使用。
        private readonly List<string> _ticketEditPaths = new List<string>();
        // 票据编辑态当前查看的图片下标。
        private int _ticketEditIndex = -1;
        // 是否正在用代码切换“票据”复选框，用于抑制其 CheckedChanged 事件。
        private bool _suppressTicketCheckChanged = false;
        // 票据图片保存的子目录名（位于可执行程序同目录下）。
        private const string TicketFolderName = "ticket";
        // 票据图片 JPEG 编码质量（0-100）：85 兼顾体积与文字清晰度，想更小可下调到 75。
        private const long TicketJpegQuality = 85;
        // 票据图片最长边像素上限：超过则等比缩小，用于压制手机整屏截图/拍照的超大尺寸。
        private const int TicketMaxEdge = 2400;
        // 计算器窗体单例：已打开时重复点击只前置激活，避免弹出多个实例。
        private CalculatorForm _calculatorForm;
        // ------ 右侧明细：比分订阅（仅“进行中”的记录，按比赛时段自适应取数）------
        // 比分订阅中心：订阅注册 + 自适应调度 + 按场取数 + 变化才通知，
        // 取代原先“每 1 分钟拉取整日列表”的盲轮询定时器。
        private readonly ScoreSubscriptionHub _scoreHub = new ScoreSubscriptionHub();
        // 订阅时段提前量：开球前 5 分钟开始取数。
        private const int ScoreWindowLeadMinutes = 5;
        // 订阅时段后延量：开球后 135 分钟（覆盖下半场与补时）停止取数。
        private const int ScoreWindowTailMinutes = 135;
        // 无法解析开球时刻时的兜底时段起始时刻（当日 12:00 起）。
        private const int ScoreWindowFallbackStartHour = 12;
        // 无法解析开球时刻时的兜底时段长度（当日 12:00 至次日 06:00，共 18 小时）。
        private static readonly TimeSpan ScoreWindowFallbackSpan = TimeSpan.FromHours(18);

        // ------ 全局等待层（“数据载入中……”缓冲界面）------
        // 覆盖整个窗体客户区（含顶部工具栏）：点击“竞猜场次 / 任选9场 / 选号记录”或底部“刷新”时显示，
        // 待数据全部取回、界面渲染完成后再隐藏，避免用户在加载过程中看到半成品界面或反复点击。
        private LoadingOverlay _loadingOverlay;
        // 等待层嵌套计数：同一时刻可能有多层加载（如“选号记录”内部还会触发一次首轮比分获取），
        // 每次 BeginLoading +1、EndLoading -1，只有计数归零才真正隐藏，防止内层提前撤下外层。
        private int _loadingDepth = 0;
        // 等待层最短显示时长（毫秒）：数据命中本地缓存时几乎瞬间完成，
        // 若无最短显示时间，等待层会一闪而过，观感上反而像界面闪屏。
        private const int LoadingMinVisibleMs = 250;
        // 等待层统一提示文案。
        private const string LoadingText = "数据载入中......";
        // 【修复】右侧“应当显示”的面板（webView / infoPanel / recordDetailPanel）。
        // 等待层显示期间 WebView2 一律不真正显示：它是基于子窗口的控件，可见时会阻塞等待层的整窗重绘，
        // 因此这里只记录目标面板，待等待层撤下后再由 ApplyDesiredRightPanel 统一恢复显示。
        private Control _desiredRightPanel;
        // 【新增】右侧面板“异步呈现”延时定时器：等待层撤下后先把左侧界面完整呈现，
        // 再通过它延后一拍显示 WebView2。WebView2 属于子窗口控件，显示/合成会同步占用 UI 线程
        // （实测可达数百毫秒到数秒）；若与“撤下等待层”同一帧执行，用户会看到界面整体顿住。
        // 延后执行后，用户先看到完整数据，右侧浏览器随后补齐。
        private System.Windows.Forms.Timer _rightPanelRevealTimer;
        // 【新增】WebView2 尚未显示期间盖在右侧内容区上的占位提示，避免右侧出现一片空白；
        // WebView2 真正显示后立即隐藏。注意：WebView2 是子窗口控件，普通标签无法遮住已经显示的它，
        // 因此占位只在它处于隐藏状态时才有实际效果。
        private Label _rightPanelPlaceholder;
        // 【新增】WebView2 延后显示的时间（毫秒）。需大于一帧的绘制耗时，
        // 以保证“撤下等待层 → 左侧界面重绘”这条更紧急的消息先被处理完毕。
        private const int RightPanelRevealDelayMs = 60;
        // 【新增】左侧场次列表“分批让出消息循环”的建卡粒度：每创建这么多张卡片就 await 一次，
        // 让等待层的滚动动画在数百张卡片创建期间仍能连续刷新。
        private const int CardsPerYield = 12;

        // ------ 右侧：AI 与 资讯面板 ------
        // 右侧 AI 平台页签条（DeepSeek/Kimi/豆包/文心）。
        private ToolStrip aiTabStrip;
        // 右侧内容承载面板。
        private Panel contentPanel;
        // 内嵌浏览器控件，用于与 AI 网页交互。
        private WebView2 webView;
        // 【新增】WebView2 运行环境（用户数据目录已重定向到 %LocalAppData%），供异步初始化复用。
        private Microsoft.Web.WebView2.Core.CoreWebView2Environment _coreWebView2Environment;
        // 资讯面板（阵容/战绩/排名）。
        private Panel infoPanel;
        // 资讯面板标题（当前比赛）。
        private Label lblInfoMatchTitle;
        // 资讯页签控件。
        private TabControl infoTabControl;
        // 排名页签中的积分榜表格。
        private DataGridView dgvStandings;         // 【新增】排名积分榜控件

        // —— 资讯面板：阵容页（两队各自“上一场首发”列表）——
        private Label _lblLineupHomeTitle;          // 主队“上一场首发”区块标题
        private Label _lblLineupHomeSub;            // 主队区块说明行（对阵 / 日期 / 阵型 / 教练）
        private Label _lblLineupAwayTitle;          // 客队“上一场首发”区块标题
        private Label _lblLineupAwaySub;            // 客队区块说明行
        private DataGridView dgvLineupHomeLeft;     // 主队上一场：该场主队首发
        private DataGridView dgvLineupHomeRight;    // 主队上一场：该场客队首发
        private DataGridView dgvLineupAwayLeft;     // 客队上一场：该场主队首发
        private DataGridView dgvLineupAwayRight;    // 客队上一场：该场客队首发
        private string _lineupLoadedKey;            // 阵容页已加载的比赛标识，避免重复请求

        // —— 资讯面板：战绩页（近期战绩 + 历史交锋列表）——
        private Button _btnStatsLast5;              // “近5场”切换按钮
        private Button _btnStatsLast10;             // “近10场”切换按钮
        private Label _lblFormHomeTitle;            // 主队近期战绩标题
        private Label _lblFormHomeSub;              // 主队近期战绩汇总
        private Label _lblFormAwayTitle;            // 客队近期战绩标题
        private Label _lblFormAwaySub;              // 客队近期战绩汇总
        private Label _lblH2HTitle;                 // 双方交锋标题
        private Label _lblH2HSub;                   // 双方交锋汇总
        private DataGridView dgvFormHome;           // 主队近期战绩列表
        private DataGridView dgvFormAway;           // 客队近期战绩列表
        private DataGridView dgvH2H;                // 双方历史交锋列表
        private int _statsLimit = 10;               // 战绩筛选场数：5 或 10，默认 10
        private string _statsLoadedKey;             // 战绩页已加载标识（比赛 + 场数）
        // 战绩配色：胜方红色、负方绿色、平局双方浅蓝（“结果”列与两队队名统一使用）。
        private static readonly Color ResultWinColor = Color.FromArgb(200, 40, 40);    // 胜：红
        private static readonly Color ResultLoseColor = Color.FromArgb(30, 150, 80);   // 负：绿
        private static readonly Color ResultDrawColor = Color.FromArgb(90, 150, 215);  // 平：浅蓝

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

            // 【新增】订阅中心：比分发生变化时回到 UI 线程刷新界面（取代原先的 1 分钟轮询定时器）。
            _scoreHub.ScoreChanged += OnScoreBatch;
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
                // 【新增】整个“竞猜场次”加载过程显示等待层：数据取回、卡片全部生成并完成一次绘制后才撤下。
                await RunWithLoadingAsync(() => FetchMatchesAsync());
                // 【修复】右侧面板改为“数据加载完成、等待层撤下之后”再切换：
                // WebView2 一旦可见，等待层的整窗重绘就要与浏览器进程同步合成，会把 UI 线程挂住数秒，
                // 表现为“等待层刚出现就停止滚动、界面卡住一会儿”。先加载、后显示即可彻底避免。
                SwitchRightPanel(webView);
            };
            // 【新增】任选9场：左侧切换到任选9场选号界面，右侧保持显示选号记录明细。
            btnRx9.Click += async (s, e) =>
            {
                if (_leftLayout != null) _leftLayout.Visible = false;
                if (recordsListPanel != null) recordsListPanel.Visible = false;
                if (_rx9PickPanel != null) { _rx9PickPanel.Visible = true; _rx9PickPanel.BringToFront(); }
                SwitchRightPanel(recordDetailPanel);
                // 【新增】任选9场加载同样显示等待层（首次进入会请求期次列表与全部 14 场对阵数据）。
                if (_rx9PickPanel != null) await RunWithLoadingAsync(() => _rx9PickPanel.EnsureLoadedAsync());
            };
            btnStats.Click += (s, e) => MessageBox.Show("跳转到预测统计");
            // 【新增】“选号记录”：先在等待层下同步生成列表与右侧明细界面，
            // 再等待首轮比分取回完成，最后才撤下等待层，保证界面完整呈现后才解除遮挡。
            btnHistory.Click += async (s, e) => await RunWithLoadingAsync(async () =>
            {
                // triggerImmediateFetch 传 false：首轮比分改由下方 await 统一等待，
                // 避免 ShowRecordsList 内部再各自触发一次“发射即忘”的取分，造成重复请求。
                ShowRecordsList(false);
                await FetchScoresOnceForRecordsAsync();
            });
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
            // 【修改】改由 InitializeWebView2Async 异步创建环境并初始化：用户数据目录重定向到 LocalAppData，
            // 不再在 exe 同目录生成“SporteryForFun.exe.WebView2”缓存文件夹（实测已达 500MB 以上）。
            _ = InitializeWebView2Async();
            contentPanel.Controls.Add(webView);

            // 【新增】WebView2 异步呈现期间的占位提示：与 webView 同区域、同样 Fill 停靠，
            // 仅在 webView 尚未显示时可见（见 ShowRightPanelPlaceholder）。
            _rightPanelPlaceholder = new Label
            {
                Text = "AI 分析页面载入中......",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.Gray,
                BackColor = Color.FromArgb(250, 250, 250),
                Visible = false,
                Font = UiFonts.Get("微软雅黑", 12F)
            };
            contentPanel.Controls.Add(_rightPanelPlaceholder);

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

            // 【新增】全局等待层：最后加入并置顶，铺满整个客户区（含顶部工具栏）。
            // 它不参与 Dock 布局（Dock=None），Bounds 手动与客户区同步，因此不会改变既有控件的停靠排版；
            // 置顶后绘制在所有兄弟控件之上，加载期间可挡住工具栏与左右分栏的全部操作。
            _loadingOverlay = new LoadingOverlay { Visible = false };
            SyncLoadingOverlayBounds();
            this.Controls.Add(_loadingOverlay);
            _loadingOverlay.BringToFront();
            this.Resize += (s, e) => SyncLoadingOverlayBounds();

            // 【新增】右侧面板“异步呈现”定时器：单次触发，Tick 中才真正显示 WebView2。
            // 它是“左侧界面先呈现、右侧浏览器后补齐”的关键：定时器消息的优先级低于重绘消息，
            // 因此必然在等待层撤下、左侧列表重绘完成之后才会执行。
            _rightPanelRevealTimer = new System.Windows.Forms.Timer { Interval = RightPanelRevealDelayMs };
            _rightPanelRevealTimer.Tick += (s, e) =>
            {
                _rightPanelRevealTimer.Stop();
                ApplyDesiredRightPanel();
            };
        }

        // ==================== 全局等待层（“数据载入中……”） ====================

        // 让等待层始终铺满窗体客户区（含顶部工具栏区域）。
        /// <summary>
        /// 把等待层的边界同步为窗体客户区大小。
        /// 采用手动设置 Bounds 而不是 Dock，是为了让它能覆盖停靠的工具栏，
        /// 同时不影响工具栏、分割容器等既有控件的停靠排版顺序。
        /// </summary>
        private void SyncLoadingOverlayBounds()
        {
            if (_loadingOverlay == null) return;
            _loadingOverlay.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        }

        // 显示等待层（支持嵌套：内层数据取完不会把外层的等待层提前撤掉）。
        /// <summary>
        /// 显示“数据载入中……”等待层。支持嵌套调用：每次调用计数 +1，只有计数归零才真正隐藏。
        /// 显示后立即强制绘制一次，确保耗时操作开始之前等待层已经出现在屏幕上（否则同步执行的耗时段内界面无变化）。
        /// </summary>
        private void BeginLoading()
        {
            if (_loadingOverlay == null) return;

            _loadingDepth++;

            // 【新增】先取消已排定的延后揭示：加载期间不应显示 WebView2，等本次加载结束再重新排定。
            StopRightPanelRevealTimer();

            // 【修复】顺序调整：必须在“等待层出现之前”先隐藏 WebView2。
            // 它基于子窗口，显示/隐藏都要与浏览器进程同步合成，会同步阻塞 UI 线程数百毫秒到数秒；
            // 若把隐藏动作放在等待层显示之后，等待层的滚动动画就会出现“刚出现就停住”的现象（用户可直接看到）。
            // 提前到等待层显示之前执行，这段停顿只表现为“点击后极短暂的一顿”，随后等待层全程流畅滚动。
            if (webView != null && webView.Visible)
            {
                webView.Visible = false;
                // 若右侧原本就该显示浏览器页，则先摆好占位提示，撤层后的空档不至于是一片空白
                if (_desiredRightPanel == webView) ShowRightPanelPlaceholder();
            }

            if (!_loadingOverlay.Visible)
            {
                SyncLoadingOverlayBounds();
                _loadingOverlay.Visible = true;
            }
            // 确保等待层位于最顶层（例如主界面尺寸变化后依然覆盖工具栏）
            _loadingOverlay.BringToFront();
            // 强制同步绘制，避免“点了按钮却看不出正在加载”的卡死观感
            _loadingOverlay.Update();
        }

        // 关闭等待层（仅当嵌套计数归零时真正隐藏）。
        /// <summary>
        /// 撤下等待层。只在嵌套计数归零时真正隐藏；隐藏动作本身会让下层界面重绘，
        /// 因此用户看到的是“等待层消失的同时，完整界面已经呈现”。
        /// </summary>
        private void EndLoading()
        {
            if (_loadingOverlay == null) return;
            if (_loadingDepth > 0) _loadingDepth--;
            if (_loadingDepth == 0)
            {
                // 【修复】先把等待层撤下：这一帧只负责把左侧界面（比赛列表/记录列表）呈现出来。
                _loadingOverlay.Visible = false;
                // 【修复】右侧面板不再同步恢复，改为“异步揭示”：
                // WebView2 的显示交给延后定时器（见 ScheduleRevealRightPanel），
                // 于是用户先看到完整数据，右侧浏览器随后补齐，不会出现界面整体顿住。
                ScheduleRevealRightPanel();
            }
        }

        // 【新增】创建 WebView2 运行环境并把用户数据目录重定向到 %LocalAppData%。
        // 这样做是为了不在 exe 同目录生成“SporteryForFun.exe.WebView2”：它是浏览器缓存与会话数据，
        // 不是程序本体，实测可涨到 500MB 以上，拷贝部署时既笨重、带走与否又两难。
        // CreateAsync 首个参数传 null 表示继续使用系统安装的 Evergreen 内核；
        // 若改为随程序分发的固定版本内核，把其目录传入即可。
        private async Task InitializeWebView2Async()
        {
            try
            {
                string userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SporteryForFun", "WebView2");
                Directory.CreateDirectory(userDataFolder);
                _coreWebView2Environment =
                    await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, userDataFolder);
                var environment = _coreWebView2Environment;
                if (InvokeRequired)
                {
                    // 续体若落在非 UI 线程，则切回 UI 线程再初始化控件
                    // （EnsureCoreWebView2Async 必须在 UI 线程调用）。
                    BeginInvoke(new Action(() => { try { webView.EnsureCoreWebView2Async(environment); } catch { } }));
                }
                else
                {
                    await webView.EnsureCoreWebView2Async(environment);
                }
            }
            catch
            {
                // 环境创建失败（如系统未安装 WebView2 Runtime）时静默降级：仅“分析”页不可用，
                // 其余功能不受影响，也不抛出异常打断窗体初始化。
            }
        }

        // 统一的“显示等待层 → 执行加载 → 撤下等待层”包装。
        /// <summary>
        /// 在等待层下执行一段加载逻辑：先显示等待层并立即绘制，再执行体内（同步或异步）的数据加载，
        /// 待其完成并让界面完成一次真实绘制之后，才撤下等待层。
        /// 同时保证等待层的最短显示时长，避免命中本地缓存时一闪而过造成的闪屏观感。
        /// </summary>
        /// <param name="work">需要执行的加载逻辑（内部可包含 HTTP 请求等异步操作）。</param>
        private async Task RunWithLoadingAsync(Func<Task> work)
        {
            // 计时用于保证最短显示时长
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // 统一提示文案（LoadingOverlay 已内置同样的默认文案，这里显式设置便于日后按场景区分）
            if (_loadingOverlay != null) _loadingOverlay.SetText(LoadingText);

            BeginLoading();
            try
            {
                if (work != null) await work();
                // 让出一次消息循环：使本次新增的比赛卡片、记录行等控件完成一次真实绘制
                await Task.Yield();
            }
            catch (Exception ex)
            {
                // 兜底：本方法由 async void 事件处理器调用，异常一旦逃逸会直接崩溃进程；
                // 各加载逻辑内部已有自己的失败提示，这里只记录日志。
                System.Diagnostics.Debug.WriteLine($"加载过程失败: {ex.Message}");
            }
            finally
            {
                int remain = LoadingMinVisibleMs - (int)sw.ElapsedMilliseconds;
                if (remain > 0) await Task.Delay(remain);

                EndLoading();
            }
        }

        // 切换右侧显示的面板（浏览器/资讯/明细）；切换后重新评估后台取分是否应继续。
        private void SwitchRightPanel(Control target)
        {
            // 【修复】记住右侧“应当显示”的面板：等待层显示期间 WebView2 只记录、不真正显示，
            // 等等待层撤下后由 ApplyDesiredRightPanel 统一恢复，避免阻塞等待层动画。
            _desiredRightPanel = target;

            if (target == webView)
            {
                // 【修复】WebView2 一律走“异步揭示”：先摆上占位提示，再由延后定时器真正显示控件本体。
                // 若此刻正处于加载中（等待层仍在显示），占位在等待层之下、用户看不到，
                // 撤层后会由 EndLoading 重新排定揭示，因此不会漏显示。
                infoPanel.Visible = false;
                recordDetailPanel.Visible = false;
                ShowRightPanelPlaceholder();
                ScheduleRevealRightPanel();

                aiTabStrip.Visible = true;
                if (_rightContainer != null) _rightContainer.RowStyles[0].Height = 40F;
            }
            else
            {
                // 普通面板（资讯/明细）显示开销很小，保持同步切换，无需延迟
                webView.Visible = false;
                HideRightPanelPlaceholder();
                infoPanel.Visible = (target == infoPanel);
                recordDetailPanel.Visible = (target == recordDetailPanel);
                target.BringToFront();

                aiTabStrip.Visible = false;
                if (_rightContainer != null) _rightContainer.RowStyles[0].Height = 0F;
            }

            // 【修改】右侧面板切换后重新评估后台自动获取比分的运行条件：
            // 切回 AI 分析或资讯面板时明细界面隐藏，定时更新会自动停止。
            SyncScoreSubscription();
        }

        // 等待层撤下后，按“期望显示的右侧面板”真正恢复显示（核心是 WebView2）。
        /// <summary>
        /// 等待层撤下之后，按 <see cref="_desiredRightPanel"/> 真正恢复右侧面板的显示状态。
        /// 之所以不直接在 SwitchRightPanel 里显示 WebView2：它属于子窗口控件，显示/合成会同步占用 UI 线程，
        /// 若与“撤下等待层”同时进行，用户会看到界面停顿；延后到等待层撤下、界面重绘完成之后再执行，
        /// 既保证面板显示正确，又保持界面流畅。嵌套加载时（计数未归零）不执行，等真正结束再恢复。
        /// </summary>
        private void ApplyDesiredRightPanel()
        {
            if (_loadingDepth > 0) return;   // 仍处于（嵌套）加载中，等 EndLoading 再重新排定揭示

            Control target = _desiredRightPanel ?? webView;
            if (target == webView)
            {
                // 真正显示 WebView2：这一步的同步合成耗时此时已落在“左侧界面呈现之后”，
                // 用户感知为“右侧浏览器稍后补齐”，而不是整个界面卡住不动。
                webView.Visible = true;
                HideRightPanelPlaceholder();
            }
            else
            {
                webView.Visible = false;
                HideRightPanelPlaceholder();
                infoPanel.Visible = (target == infoPanel);
                recordDetailPanel.Visible = (target == recordDetailPanel);
                target.BringToFront();
            }
        }

        // 【新增】显示 WebView2 的占位提示（仅当 webView 处于隐藏状态时才有实际效果：
        // WebView2 是子窗口控件，会浮在同级普通控件之上，普通标签无法遮住已经显示的它）。
        /// <summary>
        /// 在右侧内容区显示“AI 分析页面载入中……”占位提示，用于 WebView2 异步揭示的空档期。
        /// </summary>
        private void ShowRightPanelPlaceholder()
        {
            if (_rightPanelPlaceholder == null) return;
            if (webView != null && webView.Visible) return;   // 浏览器已可见时无需占位（它盖不住子窗口）
            _rightPanelPlaceholder.Visible = true;
            _rightPanelPlaceholder.BringToFront();
        }

        /// <summary>
        /// 隐藏右侧内容区的占位提示（WebView2 已显示或右侧改为其他面板时调用）。
        /// </summary>
        private void HideRightPanelPlaceholder()
        {
            if (_rightPanelPlaceholder == null) return;
            _rightPanelPlaceholder.Visible = false;
        }

        // 【新增】把“恢复右侧面板（核心是显示 WebView2）”排入延后执行队列。
        /// <summary>
        /// 延后一拍再恢复右侧面板的显示，避免 WebView2 的同步合成阻塞当前帧的界面重绘。
        /// 采用 WinForms 定时器而不是 BeginInvoke：定时器消息（WM_TIMER）优先级低于重绘消息（WM_PAINT），
        /// 能保证“撤下等待层 → 左侧列表完整呈现”这条更紧急的消息先被执行完毕。
        /// 重复调用会自动重置计时（以最后一次请求为准），因此嵌套加载、连续点击都不会重复揭示。
        /// </summary>
        private void ScheduleRevealRightPanel()
        {
            if (_rightPanelRevealTimer == null || !IsHandleCreated)
            {
                // 定时器尚未就绪或窗体句柄尚未创建时退化为同步执行，保证面板显示功能不缺失
                ApplyDesiredRightPanel();
                return;
            }

            _rightPanelRevealTimer.Stop();
            _rightPanelRevealTimer.Start();   // 重新计时：总是以最后一次请求为准
        }

        /// <summary>
        /// 停止“右侧面板延后揭示”定时器（加载开始时取消待办、窗体关闭时终止）。
        /// </summary>
        private void StopRightPanelRevealTimer()
        {
            if (_rightPanelRevealTimer != null) _rightPanelRevealTimer.Stop();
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
                if (_currentInfoMatch == null) return;
                string tab = infoTabControl.SelectedTab?.Text;
                if (tab == "阵容")
                {
                    await LoadLineupAsync(_currentInfoMatch);
                }
                else if (tab == "战绩")
                {
                    await LoadStatsAsync(_currentInfoMatch);
                }
                else if (tab == "排名")
                {
                    await LoadStandingsAsync(_currentInfoMatch);
                }
            };

            TabPage tabLineup = new TabPage("阵容") { BackColor = Color.White };
            TabPage tabStats = new TabPage("战绩") { BackColor = Color.White };
            TabPage tabRanking = new TabPage("排名") { BackColor = Color.White };

            // 阵容页：上下两块列表，分别展示主队与客队“上一场首发”（控件一次建好，加载时只刷新行）。
            BuildLineupTab(tabLineup);

            // 战绩页：顶部“近5场 / 近10场”切换，主体为主队近况 / 客队近况 / 双方交锋三块列表。
            BuildStatsTab(tabStats);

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
            btnImport.Click += async (s, e) => await ImportHistoryFromImage();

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

            lblRecordDetailTitle = new Label { Text = "选号记录", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold) };

            btnEditRecord = new Button { Text = "修改", Size = new Size(70, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            btnEditRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnEditRecord.Click += BtnEditRecord_Click;
            btnEditRecord.VisibleChanged += (s, e) => LayoutDetailButtons();

            // 【新增】“编辑票据”按钮：查看态可见，进入票据粘贴/保存/删除编辑态。
            _btnEditTicket = new Button { Text = "编辑票据", Size = new Size(80, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand };
            _btnEditTicket.FlatAppearance.BorderColor = Color.LightGray;
            _btnEditTicket.Click += BtnEditTicket_Click;
            _btnEditTicket.VisibleChanged += (s, e) => LayoutDetailButtons();

            btnSaveRecord = new Button { Text = "保存", Size = new Size(70, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Blue, Cursor = Cursors.Hand, Visible = false };
            btnSaveRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnSaveRecord.Click += BtnSaveRecord_Click;
            btnSaveRecord.VisibleChanged += (s, e) => LayoutDetailButtons();

            btnCancelRecord = new Button { Text = "取消", Size = new Size(70, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.Black, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
            btnCancelRecord.FlatAppearance.BorderColor = Color.LightGray;
            btnCancelRecord.Click += BtnCancelRecord_Click;
            btnCancelRecord.VisibleChanged += (s, e) => LayoutDetailButtons();

            btnDeleteRecord = new Button { Text = "删除", Size = new Size(70, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F), ForeColor = Color.White, BackColor = Color.Firebrick, Cursor = Cursors.Hand };
            btnDeleteRecord.FlatAppearance.BorderSize = 0;
            btnDeleteRecord.Click += BtnDeleteRecord_Click;
            btnDeleteRecord.VisibleChanged += (s, e) => LayoutDetailButtons();

            // 【修改】“上一条 / 下一条”导航按钮：浏览上一条 / 下一条选号记录（其明细数据或票据图片）。
            // 只放方向图标、宽度略窄；相对位置由 LayoutDetailButtons 统一排定，
            // 固定排在“修改”按钮之前（左侧），且始终是“◀ 在左、▶ 在右”。
            _btnPrevRecord = new Button { Text = "◀", Size = new Size(38, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.White, Cursor = Cursors.Hand, Enabled = false };
            _btnPrevRecord.FlatAppearance.BorderColor = Color.LightGray;
            _btnPrevRecord.Click += (s, e) => NavigateRecord(-1);

            _btnNextRecord = new Button { Text = "▶", Size = new Size(38, DetailButtonHeight), FlatStyle = FlatStyle.Flat, Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.White, Cursor = Cursors.Hand, Enabled = false };
            _btnNextRecord.FlatAppearance.BorderColor = Color.LightGray;
            _btnNextRecord.Click += (s, e) => NavigateRecord(1);

            // 【修改】右侧按钮放入一个固定宽度的按钮条容器，容器内部由 LayoutDetailButtons 用绝对坐标排布：
            // 从左到右固定为“◀ → ▶ → 修改 → 保存 / 取消 → 编辑票据 → 删除”，且按钮之间紧贴、不留空隙。
            // 位置与 Controls.Add 的先后无关，因此不会再出现两个箭头左右颠倒、或跑到“修改”按钮右侧的问题。
            _pnlDetailButtons = new Panel { Dock = DockStyle.Right, Width = 0, BackColor = Color.Transparent };
            _pnlDetailButtons.Controls.Add(btnDeleteRecord);
            _pnlDetailButtons.Controls.Add(btnCancelRecord);
            _pnlDetailButtons.Controls.Add(btnSaveRecord);
            _pnlDetailButtons.Controls.Add(_btnEditTicket);
            _pnlDetailButtons.Controls.Add(_btnPrevRecord);
            _pnlDetailButtons.Controls.Add(_btnNextRecord);
            _pnlDetailButtons.Controls.Add(btnEditRecord);
            _pnlDetailButtons.Resize += (s, e) => LayoutDetailButtons();

            detailTopBar.Controls.Add(lblRecordDetailTitle);
            detailTopBar.Controls.Add(_pnlDetailButtons);
            detailTopBar.Controls.Add(btnDetailBack);
            LayoutDetailButtons();   // 初始排布一次（此时“保存 / 取消”默认隐藏，不占位置）

            // 【新增】为明细顶部各按钮设置鼠标悬浮提示：
            // “◀ / ▶”分别提示“上一个 / 下一个”，“修改”提示“修改记录”，“编辑票据”提示“编辑票据”，“删除”提示“删除记录”。
            _detailButtonToolTip = new ToolTip
            {
                AutoPopDelay = 5000,     // 悬浮后提示停留 5 秒
                InitialDelay = 400,      // 移入按钮后 0.4 秒弹出
                ReshowDelay = 100,       // 在按钮间移动时快速切换提示
                ShowAlways = true        // 窗体非激活时也能显示，避免偶发不弹出
            };
            _detailButtonToolTip.SetToolTip(_btnPrevRecord, "上一个");
            _detailButtonToolTip.SetToolTip(_btnNextRecord, "下一个");
            _detailButtonToolTip.SetToolTip(btnEditRecord, "修改记录");
            _detailButtonToolTip.SetToolTip(_btnEditTicket, "编辑票据");
            _detailButtonToolTip.SetToolTip(btnDeleteRecord, "删除记录");
            // ToolTip 是组件而非普通控件，不会随窗体自动释放，这里在窗体关闭时显式释放。
            this.FormClosed += (s, e) => _detailButtonToolTip?.Dispose();

            recordDetailSummaryPanel = new Panel { Dock = DockStyle.Top, Height = 65, BackColor = Color.FromArgb(250, 250, 250) };
            recordDetailSummaryPanel.Paint += (s, e) => { using var pen = new Pen(Color.FromArgb(220, 220, 220), 1); e.Graphics.DrawLine(pen, 0, recordDetailSummaryPanel.Height - 1, recordDetailSummaryPanel.Width, recordDetailSummaryPanel.Height - 1); };

            recordDetailCardsFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10), BackColor = Color.FromArgb(245, 245, 245) };

            // 【新增】票据面板：与卡片流互斥显示。编辑态顶部是工具条，下方是图片展示区。
            InitializeTicketPanel();

            // 利用反射开启面板的双缓冲，彻底解决动态添加控件时的闪烁
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailSummaryPanel, true, null);
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(recordDetailCardsFlow, true, null);

            recordDetailPanel.Controls.Add(recordDetailCardsFlow);
            recordDetailPanel.Controls.Add(_ticketViewPanel);
            recordDetailPanel.Controls.Add(recordDetailSummaryPanel);
            recordDetailPanel.Controls.Add(detailTopBar);
        }

        // 【新增】明细顶部右侧按钮的统一高度与按钮间距（若要调整按钮高度，只改 DetailButtonHeight）。
        // 【修改】按钮间距按需求设为 0：相邻按钮之间不留空隙、直接紧贴；若要恢复原来的疏排，把 DetailButtonGap 调回 6 即可。
        private const int DetailButtonHeight = 31;
        private const int DetailButtonGap = 0;

        // 【修改】按固定次序重排明细顶部右侧按钮条：◀ 上一条 → ▶ 下一条 → 修改 → 保存 / 取消 → 编辑票据 → 删除。
        // 全部用绝对坐标定位，与 Controls.Add 的顺序无关：
        //   · “◀ 在左、▶ 在右”永远成立，两个箭头排在“修改”按钮之前（左侧）；
        //   · “保存 / 取消”只在编辑态出现，恰好占住同时隐藏的“修改 / 编辑票据”的位置，查看态与编辑态按钮不会整体位移；
        //   · 按钮间距取 DetailButtonGap（当前为 0），相邻按钮紧贴、不留空隙；
        //   · 容器宽度随可见按钮的实际占宽变化，不会在标题一侧留下空白。
        private void LayoutDetailButtons()
        {
            if (_pnlDetailButtons == null || _pnlDetailButtons.IsDisposed) return;

            Control[] order = { _btnPrevRecord, _btnNextRecord, btnEditRecord, btnSaveRecord, btnCancelRecord, _btnEditTicket, btnDeleteRecord };

            int y = Math.Max(0, (_pnlDetailButtons.Height - DetailButtonHeight) / 2);
            int x = 0;

            foreach (var btn in order)
            {
                if (btn == null || btn.IsDisposed || !btn.Visible) continue;
                btn.Location = new Point(x, y);
                if (btn.Height != DetailButtonHeight) btn.Size = new Size(btn.Width, DetailButtonHeight);
                x += btn.Width + DetailButtonGap;
            }

            if (x > 0) x -= DetailButtonGap;                 // 末位按钮后不留多余间距
            if (_pnlDetailButtons.Width != x) _pnlDetailButtons.Width = x;
        }

        // 【新增】初始化票据面板：编辑工具条（粘贴图片/保存/取消/删除）+ 图片区 + 上一张/下一张导航。
        private void InitializeTicketPanel()
        {
            _ticketViewPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(245, 245, 245), Visible = false };

            // 编辑态工具条（查看态隐藏）
            _ticketEditBar = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Color.FromArgb(250, 250, 250), Visible = false };

            Button btnPasteTicket = new Button
            {
                Text = "粘贴图片 (Ctrl+V)",
                Location = new Point(12, 8),
                Size = new Size(150, 30),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 9.5F),
                Cursor = Cursors.Hand
            };
            btnPasteTicket.FlatAppearance.BorderColor = Color.LightGray;
            btnPasteTicket.Click += (s, e) => PasteTicketImageFromClipboard();

            _btnDeleteTicket = new Button
            {
                Text = "删除",
                Size = new Size(70, 30),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 10F),
                ForeColor = Color.White,
                BackColor = Color.Firebrick,
                Cursor = Cursors.Hand
            };
            _btnDeleteTicket.FlatAppearance.BorderSize = 0;
            _btnDeleteTicket.Click += BtnDeleteTicket_Click;

            _btnCancelTicket = new Button
            {
                Text = "取消",
                Size = new Size(70, 30),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 10F),
                ForeColor = Color.Black,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            _btnCancelTicket.FlatAppearance.BorderColor = Color.LightGray;
            _btnCancelTicket.Click += BtnCancelTicket_Click;

            _btnSaveTicket = new Button
            {
                Text = "保存",
                Size = new Size(70, 30),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 10F),
                ForeColor = Color.White,
                BackColor = Color.Blue,
                Cursor = Cursors.Hand
            };
            _btnSaveTicket.FlatAppearance.BorderColor = Color.LightGray;
            _btnSaveTicket.Click += BtnSaveTicket_Click;

            // 右对齐：保存 → 取消 → 删除
            _btnDeleteTicket.Location = new Point(_ticketEditBar.Width - 82, 8);
            _btnCancelTicket.Location = new Point(_ticketEditBar.Width - 156, 8);
            _btnSaveTicket.Location = new Point(_ticketEditBar.Width - 230, 8);
            _btnDeleteTicket.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnCancelTicket.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnSaveTicket.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // 【新增】提示行改用 LinkLabel：把其中的 “ticket” 做成带下划线链接，
            // 点击后打开程序目录下的 ticket 文件夹，并尽量定位到当前正在查看的这张票据图片。
            _lnkTicketFolder = new LinkLabel
            {
                Text = "可直接 Ctrl+V 粘贴截图；保存后图片存入程序目录 ticket 文件夹",
                AutoSize = true,
                Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold),
                ForeColor = Color.DimGray,                       // 普通文字沿用原来的深灰
                LinkColor = Color.FromArgb(0, 102, 204),         // 链接文字：蓝色，便于识别可点击
                ActiveLinkColor = Color.FromArgb(0, 70, 150),    // 按下时的深蓝
                VisitedLinkColor = Color.FromArgb(0, 102, 204),  // 点过之后仍保持蓝色，不会变紫
                LinkBehavior = LinkBehavior.AlwaysUnderline,   // 下划线常显（LinkBehavior 只有 SystemDefault/AlwaysUnderline/HoverUnderline/NeverUnderline 四个成员，没有 Underline）
                Location = new Point(172, 15),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            // LinkArea 只把 “ticket” 这 6 个字符圈为链接区域；起点用 IndexOf 算，日后微调文案也不会错位。
            int ticketLinkStart = _lnkTicketFolder.Text.IndexOf("ticket", StringComparison.Ordinal);
            if (ticketLinkStart >= 0) _lnkTicketFolder.LinkArea = new LinkArea(ticketLinkStart, "ticket".Length);
            _lnkTicketFolder.LinkClicked += (s, e) => OpenTicketFolderAndLocate();

            _ticketEditBar.Controls.Add(btnPasteTicket);
            _ticketEditBar.Controls.Add(_lnkTicketFolder);
            _ticketEditBar.Controls.Add(_btnSaveTicket);
            _ticketEditBar.Controls.Add(_btnCancelTicket);
            _ticketEditBar.Controls.Add(_btnDeleteTicket);

            // 图片展示区（填满剩余空间）
            _ticketPictureBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                SizeMode = PictureBoxSizeMode.Zoom,
                Visible = false
            };

            _btnPrevTicket = new Button
            {
                Text = "‹",
                Size = new Size(46, 60),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 16F, FontStyle.Bold),
                ForeColor = Color.Black,
                BackColor = Color.FromArgb(230, 230, 230),
                Cursor = Cursors.Hand,
                Visible = false
            };
            _btnPrevTicket.FlatAppearance.BorderColor = Color.LightGray;
            _btnPrevTicket.Click += (s, e) => TicketNavigate(-1);

            _btnNextTicket = new Button
            {
                Text = "›",
                Size = new Size(46, 60),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 16F, FontStyle.Bold),
                ForeColor = Color.Black,
                BackColor = Color.FromArgb(230, 230, 230),
                Cursor = Cursors.Hand,
                Visible = false
            };
            _btnNextTicket.FlatAppearance.BorderColor = Color.LightGray;
            _btnNextTicket.Click += (s, e) => TicketNavigate(1);

            _lblTicketIndex = new Label
            {
                Text = "",
                AutoSize = false,
                Size = new Size(80, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiFonts.Get("微软雅黑", 10F),
                ForeColor = Color.Black,
                BackColor = Color.FromArgb(235, 235, 235),
                Visible = false
            };

            _lblTicketEmpty = new Label
            {
                Text = "暂无票据图片，可点击“编辑票据”后粘贴",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiFonts.Get("微软雅黑", 11F),
                ForeColor = Color.DimGray,
                BackColor = Color.White
            };

            _ticketViewPanel.Controls.Add(_ticketPictureBox);
            _ticketViewPanel.Controls.Add(_lblTicketEmpty);
            // 导航按钮与页码用绝对定位，在尺寸变化时重新摆放
            _ticketViewPanel.Controls.Add(_btnPrevTicket);
            _ticketViewPanel.Controls.Add(_btnNextTicket);
            _ticketViewPanel.Controls.Add(_lblTicketIndex);
            _ticketViewPanel.Controls.Add(_ticketEditBar);
            _ticketViewPanel.Resize += (s, e) => PositionTicketNavButtons();
            PositionTicketNavButtons();
        }

        // 【新增】把上一张/下一张按钮与页码摆到图片区左/右垂直居中、页码底部居中。
        private void PositionTicketNavButtons()
        {
            if (_ticketViewPanel == null) return;
            int top = (_ticketViewPanel.ClientSize.Height - (_ticketEditBar.Visible ? _ticketEditBar.Height : 0)) / 2 - 30;
            _btnPrevTicket.Location = new Point(10, top);
            _btnNextTicket.Location = new Point(_ticketViewPanel.ClientSize.Width - 56, top);
            _lblTicketIndex.Location = new Point((_ticketViewPanel.ClientSize.Width - 80) / 2, _ticketViewPanel.ClientSize.Height - 40);
        }

        // 【新增】提示行上 “ticket” 链接的点击处理：打开 ticket 文件夹，
        // 并在能取到当前票据文件时用资源管理器的 /select 参数定位选中该图片；
        // 当前页是本次新粘贴、尚未落盘的图片（或文件已丢失）时，只打开文件夹本身。
        private void OpenTicketFolderAndLocate()
        {
            try
            {
                string folder = TicketFolderFullPath;
                if (!System.IO.Directory.Exists(folder)) System.IO.Directory.CreateDirectory(folder);

                string current = GetCurrentTicketFileName();   // 相对路径（ticket/xxx.jpg），取不到时为 null
                string full = null;
                if (!string.IsNullOrWhiteSpace(current))
                {
                    string fileName = System.IO.Path.GetFileName(current.Replace('/', System.IO.Path.DirectorySeparatorChar));
                    string candidate = System.IO.Path.Combine(folder, fileName);
                    if (System.IO.File.Exists(candidate)) full = candidate;
                }

                var psi = full != null
                    ? new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + full + "\"")
                    : new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + folder + "\"");
                psi.UseShellExecute = true;   // 交给 Shell 打开，explorer.exe 才会生效 /select 参数
                using var opened = System.Diagnostics.Process.Start(psi);   // 及时释放进程句柄，不影响已打开的窗口
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"打开票据目录失败: {ex.Message}", "提示");
            }
        }

        // 【新增】取当前正在编辑（编辑态）或正在查看（查看态）的票据图片相对路径；
        // 编辑态与暂存列表一一对应，新粘贴未落盘时返回 null；没有当前图片时同样返回 null。
        private string GetCurrentTicketFileName()
        {
            if (_isEditingTicket)
            {
                if (_ticketEditIndex < 0 || _ticketEditIndex >= _ticketEditPaths.Count) return null;
                return _ticketEditPaths[_ticketEditIndex];
            }
            if (_ticketIndex < 0 || _ticketIndex >= _tickets.Count) return null;
            return _tickets[_ticketIndex].FilePath;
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

            // 切换比赛时清空三个页签的“已加载”标识，保证停留在任一页签也会强制换成新比赛的数据。
            dgvStandings.Tag = null;   // 清空之前的比赛标识缓存
            _lineupLoadedKey = null;
            _statsLoadedKey = null;

            // 【修改点】默认切换到“排名”页 (索引为 2)
            if (infoTabControl.SelectedIndex == 2)
            {
                // 如果当前已经在排名页，由于点击了不同的比赛，需要强制刷新数据
                _ = LoadStandingsAsync(match); // 直接触发加载
            }
            else
            {
                // 如果当前在阵容或战绩页，切换到排名页（这会自动触发 SelectedIndexChanged 事件去加载数据）
                infoTabControl.SelectedIndex = 2;
            }
        }

        // ==================== 资讯面板：阵容 / 战绩 页签 ====================
        // 说明：两个页签的列表都在初始化时一次性建好，加载数据时只刷新行（Rows.Clear + Add），
        //       不增删控件，因此反复点击“阵容 / 战绩”或切换比赛都不会闪烁。

        // ---------- 阵容页 ----------

        /// <summary>构建“阵容”页：上下两块，分别对应主队与客队的“上一场比赛首发”。</summary>
        private void BuildLineupTab(TabPage page)
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Color.White
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            layout.Controls.Add(BuildLineupBlock("主队", Color.Firebrick, out _lblLineupHomeTitle, out _lblLineupHomeSub, out dgvLineupHomeLeft, out dgvLineupHomeRight), 0, 0);
            layout.Controls.Add(BuildLineupBlock("客队", Color.RoyalBlue, out _lblLineupAwayTitle, out _lblLineupAwaySub, out dgvLineupAwayLeft, out dgvLineupAwayRight), 0, 1);

            page.Controls.Add(layout);
        }

        /// <summary>创建阵容页的一块：标题 + 说明行 + 左右两栏首发列表（左为该场主队，右为该场客队）。</summary>
        private Panel BuildLineupBlock(string role, Color accent, out Label title, out Label sub, out DataGridView leftGrid, out DataGridView rightGrid)
        {
            var box = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            title = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Text = "  " + role + "上一场首发",
                Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
                ForeColor = accent,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                BackColor = Color.FromArgb(248, 248, 248),
                BorderStyle = BorderStyle.FixedSingle
            };
            sub = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Font = UiFonts.Get("微软雅黑", 9.5F),
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0)
            };

            leftGrid = CreateLineupGrid();
            rightGrid = CreateLineupGrid();

            var cols = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.White };
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            var leftPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(10, 2, 6, 10) };
            leftPanel.Controls.Add(leftGrid);
            var rightPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(6, 2, 10, 10) };
            rightPanel.Controls.Add(rightGrid);
            cols.Controls.Add(leftPanel, 0, 0);
            cols.Controls.Add(rightPanel, 1, 0);

            box.Controls.Add(cols);
            box.Controls.Add(sub);
            box.Controls.Add(title);
            return box;
        }

        /// <summary>阵容列表：号码 / 位置 / 球员 三列。</summary>
        private static DataGridView CreateLineupGrid()
        {
            var grid = CreateInfoGrid();
            AddInfoColumn(grid, "number", "号码", 14, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "position", "位置", 22, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "player", "球员", 64, DataGridViewContentAlignment.MiddleLeft);
            return grid;
        }

        /// <summary>
        /// 加载“阵容”页：分别取主 / 客队“最近一场已完赛比赛”的首发阵容并填入两块列表。
        /// 同一场比赛只请求一次；请求失败时清除标识，允许再次点击重试。
        /// </summary>
        private async Task LoadLineupAsync(MatchModel match)
        {
            if (match == null || dgvLineupHomeLeft == null) return;
            if (string.Equals(_lineupLoadedKey, match.MatchId, StringComparison.Ordinal)) return;
            _lineupLoadedKey = match.MatchId;

            if (!QiuXiaoCeExService.HasApiKey)
            {
                HighlightLineupBlocks("未配置球小策密钥，无法获取首发阵容");
                return;
            }

            HighlightLineupBlocks("正在加载双方上一场首发阵容…");
            try
            {
                int? homeId = await QiuXiaoCeExService.ResolveTeamIdAsync(GetTeamNameCandidates(match.HomeTeamAbbName, match.HomeTeamName));
                int? awayId = await QiuXiaoCeExService.ResolveTeamIdAsync(GetTeamNameCandidates(match.AwayTeamAbbName, match.AwayTeamName));

                var homeTask = homeId.HasValue
                    ? QiuXiaoCeExService.GetLastLineupAsync(homeId.Value)
                    : Task.FromResult<QiuXiaoCeLineupData>(null);
                var awayTask = awayId.HasValue
                    ? QiuXiaoCeExService.GetLastLineupAsync(awayId.Value)
                    : Task.FromResult<QiuXiaoCeLineupData>(null);
                await Task.WhenAll(homeTask, awayTask);

                FillLineupBlock(_lblLineupHomeTitle, _lblLineupHomeSub, dgvLineupHomeLeft, dgvLineupHomeRight, "主队", match.HomeTeamName, homeTask.Result);
                FillLineupBlock(_lblLineupAwayTitle, _lblLineupAwaySub, dgvLineupAwayLeft, dgvLineupAwayRight, "客队", match.AwayTeamName, awayTask.Result);
            }
            catch (Exception ex)
            {
                _lineupLoadedKey = null;   // 允许再次点击重试
                HighlightLineupBlocks("加载阵容失败：" + ex.Message);
            }
        }

        /// <summary>把阵容页两块列表统一置为提示状态（清空数据行，提示写在说明行）。</summary>
        private void HighlightLineupBlocks(string hint)
        {
            ClearInfoGrid(dgvLineupHomeLeft); ClearInfoGrid(dgvLineupHomeRight);
            ClearInfoGrid(dgvLineupAwayLeft); ClearInfoGrid(dgvLineupAwayRight);
            SetSubText(_lblLineupHomeSub, hint);
            SetSubText(_lblLineupAwaySub, hint);
            _lblLineupHomeTitle.Text = "  主队上一场首发";
            _lblLineupAwayTitle.Text = "  客队上一场首发";
        }

        /// <summary>把一场比赛的双发首发填入一块阵容列表（左 = 该场主队，右 = 该场客队）。</summary>
        private void FillLineupBlock(Label title, Label sub, DataGridView leftGrid, DataGridView rightGrid, string role, string focusTeam, QiuXiaoCeLineupData data)
        {
            ClearInfoGrid(leftGrid);
            ClearInfoGrid(rightGrid);

            string info = data?.match_info?.match_name;
            if (string.IsNullOrEmpty(info) && data != null)
            {
                string h0 = data.match_info?.home_team_name ?? data.home?.team_name ?? "";
                string a0 = data.match_info?.away_team_name ?? data.away?.team_name ?? "";
                if (!string.IsNullOrEmpty(h0) || !string.IsNullOrEmpty(a0)) info = h0 + " VS " + a0;
            }
            string date = string.IsNullOrEmpty(data?.match_info?.date) ? "" : "　（" + FormatFullDate(data.match_info.date) + "）";
            title.Text = "  " + role + " · " + focusTeam + " 上一场首发：" + (string.IsNullOrEmpty(info) ? "（暂无对阵信息）" : info) + date;

            bool hasHome = data?.home?.starters != null && data.home.starters.Count > 0;
            bool hasAway = data?.away?.starters != null && data.away.starters.Count > 0;
            if (!hasHome && !hasAway)
            {
                SetSubText(sub, "暂无上一场首发数据（该场比赛未公布阵容，或球队名未匹配成功）");
                return;
            }

            string hn = data.match_info?.home_team_name;
            if (string.IsNullOrEmpty(hn)) hn = data.home?.team_name;
            if (string.IsNullOrEmpty(hn)) hn = "主队";
            string an = data.match_info?.away_team_name;
            if (string.IsNullOrEmpty(an)) an = data.away?.team_name;
            if (string.IsNullOrEmpty(an)) an = "客队";

            SetSubText(sub, "左：" + hn + "（阵型 " + ShowDash(data?.home?.formation) + " · 教练 " + ShowDash(data?.home?.coach) + "）　|　右：" + an + "（阵型 " + ShowDash(data?.away?.formation) + " · 教练 " + ShowDash(data?.away?.coach) + "）");

            FillLineupSide(leftGrid, data.home, Color.FromArgb(255, 245, 245));
            FillLineupSide(rightGrid, data.away, Color.FromArgb(242, 248, 255));
        }

        /// <summary>把单队首发逐行填入列表：号码 / 位置 / 球员。</summary>
        private void FillLineupSide(DataGridView grid, QiuXiaoCeTeamLineup lineup, Color rowBack)
        {
            if (grid == null || lineup?.starters == null || lineup.starters.Count == 0) return;
            grid.SuspendLayout();
            foreach (var p in lineup.starters)
            {
                if (p == null) continue;
                string num = string.IsNullOrEmpty(p.number) ? (p.shirt_number ?? "") : p.number;
                int r = grid.Rows.Add(num, FormatPositionCn(p.position), p.name);
                if (!rowBack.IsEmpty) grid.Rows[r].DefaultCellStyle.BackColor = rowBack;
            }
            grid.ClearSelection();
            grid.ResumeLayout();
        }

        // ---------- 战绩页 ----------

        /// <summary>构建“战绩”页：顶部“近5场 / 近10场”切换条，主体为上排两队近期战绩、下排双方历史交锋。</summary>
        private void BuildStatsTab(TabPage page)
        {
            // 改用横向流式面板自动排布：标签按字号真实宽度占位，右侧按钮顺次排列，
            // 避免“近期战绩场数：”在部分字体/DPI 下变宽后压住“近5场 / 近10场”。
            var tool = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = Color.FromArgb(248, 248, 248),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoScroll = false,
                Padding = new Padding(12, 7, 0, 0)
            };
            var lbl = new Label
            {
                Text = "近期战绩场数：",
                AutoSize = true,
                Font = UiFonts.Get("微软雅黑", 10F),
                ForeColor = Color.DimGray,
                Margin = new Padding(0, 5, 16, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            _btnStatsLast5 = CreateStatsLimitButton("近5场", Point.Empty);
            _btnStatsLast5.Margin = new Padding(0, 0, 8, 0);
            _btnStatsLast10 = CreateStatsLimitButton("近10场", Point.Empty);
            _btnStatsLast10.Margin = new Padding(0, 0, 0, 0);
            _btnStatsLast5.Click += (s, e) => ApplyStatsLimit(5);
            _btnStatsLast10.Click += (s, e) => ApplyStatsLimit(10);
            tool.Controls.Add(lbl);
            tool.Controls.Add(_btnStatsLast5);
            tool.Controls.Add(_btnStatsLast10);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.White };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 32F));

            layout.Controls.Add(BuildStatsBlock("主队近期战绩", Color.Firebrick, true, out _lblFormHomeTitle, out _lblFormHomeSub, out dgvFormHome), 0, 0);
            layout.Controls.Add(BuildStatsBlock("客队近期战绩", Color.RoyalBlue, true, out _lblFormAwayTitle, out _lblFormAwaySub, out dgvFormAway), 0, 1);
            layout.Controls.Add(BuildStatsBlock("双方历史交锋（最近 5 次）", Color.FromArgb(60, 60, 60), false, out _lblH2HTitle, out _lblH2HSub, out dgvH2H), 0, 2);

            page.Controls.Add(layout);
            page.Controls.Add(tool);

            SetStatsLimitButtons();
        }

        /// <summary>创建战绩页的一块：标题 + 汇总行 + 逐场战绩列表。</summary>
        private Panel BuildStatsBlock(string caption, Color accent, bool withResult, out Label title, out Label sub, out DataGridView grid)
        {
            var box = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            title = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Text = "  " + caption,
                Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
                ForeColor = accent,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0),
                BackColor = Color.FromArgb(248, 248, 248),
                BorderStyle = BorderStyle.FixedSingle
            };
            sub = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Font = UiFonts.Get("微软雅黑", 9.5F),
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(8, 0, 0, 0)
            };

            grid = withResult ? CreateFormGrid() : CreateH2HGrid();

            box.Controls.Add(grid);
            box.Controls.Add(sub);
            box.Controls.Add(title);
            return box;
        }

        /// <summary>近期战绩列表：结果 / 日期 / 赛事 / 主队 / 比分 / 客队。</summary>
        private static DataGridView CreateFormGrid()
        {
            var grid = CreateInfoGrid();
            AddInfoColumn(grid, "result", "结果", 9, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "date", "日期", 19, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "league", "赛事", 16, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "home", "主队", 24, DataGridViewContentAlignment.MiddleRight);
            AddInfoColumn(grid, "score", "比分", 12, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "away", "客队", 24, DataGridViewContentAlignment.MiddleLeft);
            return grid;
        }

        /// <summary>历史交锋列表：日期 / 赛事 / 主队 / 比分 / 客队。</summary>
        private static DataGridView CreateH2HGrid()
        {
            var grid = CreateInfoGrid();
            AddInfoColumn(grid, "date", "日期", 20, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "league", "赛事", 16, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "home", "主队", 26, DataGridViewContentAlignment.MiddleRight);
            AddInfoColumn(grid, "score", "比分", 14, DataGridViewContentAlignment.MiddleCenter);
            AddInfoColumn(grid, "away", "客队", 26, DataGridViewContentAlignment.MiddleLeft);
            return grid;
        }

        /// <summary>创建“近N场”切换按钮。</summary>
        private static Button CreateStatsLimitButton(string text, Point location)
        {
            var btn = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(72, 28),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 9.5F),
                Cursor = Cursors.Hand,
                BackColor = Color.White
            };
            btn.FlatAppearance.BorderColor = Color.LightGray;
            return btn;
        }

        /// <summary>切换战绩场数（5 / 10），并按新档重新拉取。</summary>
        private void ApplyStatsLimit(int limit)
        {
            if (_statsLimit == limit) return;
            _statsLimit = limit;
            SetStatsLimitButtons();
            _statsLoadedKey = null;
            if (_currentInfoMatch != null) _ = LoadStatsAsync(_currentInfoMatch);
        }

        /// <summary>刷新“近5场 / 近10场”按钮的选中外观。</summary>
        private void SetStatsLimitButtons()
        {
            if (_btnStatsLast5 == null || _btnStatsLast10 == null) return;
            bool is5 = _statsLimit == 5;
            Color onBack = Color.FromArgb(0, 102, 204);
            _btnStatsLast5.BackColor = is5 ? onBack : Color.White;
            _btnStatsLast5.ForeColor = is5 ? Color.White : Color.Black;
            _btnStatsLast10.BackColor = is5 ? Color.White : onBack;
            _btnStatsLast10.ForeColor = is5 ? Color.Black : Color.White;
        }

        /// <summary>
        /// 加载“战绩”页：两支球队近期战绩（场数由顶部按钮决定，5 或 10）+ 两队最近 5 次交锋。
        /// 同一场比赛 + 同一场数只请求一次；请求失败清除标识，允许再次点击重试。
        /// </summary>
        private async Task LoadStatsAsync(MatchModel match)
        {
            if (match == null || dgvFormHome == null) return;
            string key = match.MatchId + "_" + _statsLimit;
            if (string.Equals(_statsLoadedKey, key, StringComparison.Ordinal)) return;
            _statsLoadedKey = key;

            _lblFormHomeTitle.Text = "  " + match.HomeTeamName + " · 近" + _statsLimit + "场";
            _lblFormAwayTitle.Text = "  " + match.AwayTeamName + " · 近" + _statsLimit + "场";
            _lblH2HTitle.Text = "  双方历史交锋（最近 5 次）";

            if (!QiuXiaoCeExService.HasApiKey)
            {
                HighlightStatsBlocks("未配置球小策密钥，无法获取战绩数据");
                return;
            }

            HighlightStatsBlocks("正在加载战绩…");
            try
            {
                int? homeId = await QiuXiaoCeExService.ResolveTeamIdAsync(GetTeamNameCandidates(match.HomeTeamAbbName, match.HomeTeamName));
                int? awayId = await QiuXiaoCeExService.ResolveTeamIdAsync(GetTeamNameCandidates(match.AwayTeamAbbName, match.AwayTeamName));

                var homeTask = homeId.HasValue
                    ? QiuXiaoCeExService.GetTeamFormAsync(homeId.Value, _statsLimit)
                    : Task.FromResult<QiuXiaoCeFormData>(null);
                var awayTask = awayId.HasValue
                    ? QiuXiaoCeExService.GetTeamFormAsync(awayId.Value, _statsLimit)
                    : Task.FromResult<QiuXiaoCeFormData>(null);
                var h2hTask = (homeId.HasValue && awayId.HasValue)
                    ? QiuXiaoCeExService.GetH2HAsync(homeId.Value, awayId.Value)
                    : Task.FromResult<QiuXiaoCeH2HData>(null);
                await Task.WhenAll(homeTask, awayTask, h2hTask);

                FillFormBlock(_lblFormHomeSub, dgvFormHome, homeTask.Result, _statsLimit, match.HomeTeamAbbName, match.HomeTeamName);
                FillFormBlock(_lblFormAwaySub, dgvFormAway, awayTask.Result, _statsLimit, match.AwayTeamAbbName, match.AwayTeamName);
                await FillH2HBlockAsync(_lblH2HSub, dgvH2H, h2hTask.Result, match.HomeTeamName, match.AwayTeamName, homeId, awayId);
            }
            catch (Exception ex)
            {
                _statsLoadedKey = null;   // 允许再次点击重试
                HighlightStatsBlocks("加载战绩失败：" + ex.Message);
            }
        }

        /// <summary>把战绩页三块列表统一置为提示状态。</summary>
        private void HighlightStatsBlocks(string hint)
        {
            ClearInfoGrid(dgvFormHome); ClearInfoGrid(dgvFormAway); ClearInfoGrid(dgvH2H);
            SetSubText(_lblFormHomeSub, hint);
            SetSubText(_lblFormAwaySub, hint);
            SetSubText(_lblH2HSub, hint);
        }

        /// <summary>把某队近期战绩逐场填入列表，并按“本队视角”标注胜平负。</summary>
        private void FillFormBlock(Label sub, DataGridView grid, QiuXiaoCeFormData form, int limit, string abb, string full)
        {
            ClearInfoGrid(grid);

            if (form == null || form.matches == null || form.matches.Count == 0)
            {
                SetSubText(sub, "暂无数据：接口未返回该队近期战绩（可能球队名未匹配成功）");
                return;
            }

            int shown = Math.Min(limit, form.matches.Count);
            string summary = "";
            if (form.summary != null)
                summary = "近 " + shown + " 场：" + form.summary.wins + " 胜 " + form.summary.draws + " 平 " + form.summary.losses + " 负";
            SetSubText(sub, summary);

            grid.SuspendLayout();
            int n = 0;
            foreach (var m in form.matches)
            {
                if (n >= limit) break;
                n++;
                AddFormRow(grid, m, abb, full);
            }
            grid.ClearSelection();
            grid.ResumeLayout();
        }

        /// <summary>写入一行近期战绩；结果列按本队视角标注，两队队名按本场比分着色（胜红 / 负绿 / 平浅蓝），并加粗本队所在一侧。</summary>
        private void AddFormRow(DataGridView grid, QiuXiaoCeFormMatch m, string abb, string full)
        {
            bool isHome = MatchDataService.IsTeamNameMatch(m.home_team, abb) || MatchDataService.IsTeamNameMatch(m.home_team, full);
            bool isAway = MatchDataService.IsTeamNameMatch(m.away_team, abb) || MatchDataService.IsTeamNameMatch(m.away_team, full);

            int hs, aw;
            // 两次 TryParse 必须都执行，不能写成 A && B：&& 短路会让 aw 在 hs 解析失败时未被赋值（CS0165）。
            bool hasHomeScore = int.TryParse(m.home_score, out hs);
            bool hasAwayScore = int.TryParse(m.away_score, out aw);
            bool hasScore = hasHomeScore && hasAwayScore;

            // 结果列：本队视角的胜平负，配色与队名保持一致。
            string result = "";
            Color resultColor = Color.DimGray;
            if (hasScore && (isHome || isAway))
            {
                int mine = isHome ? hs : aw;
                int other = isHome ? aw : hs;
                if (mine > other) { result = "胜"; resultColor = ResultWinColor; }
                else if (mine == other) { result = "平"; resultColor = ResultDrawColor; }
                else { result = "负"; resultColor = ResultLoseColor; }
            }

            // 近期战绩只给当前查询的本队队名按结果着色（胜红/负绿/平浅蓝），
            // 对手队名保持默认深灰，不再随胜负变色。
            Color homeNameColor = Color.FromArgb(60, 60, 60);
            Color awayNameColor = Color.FromArgb(60, 60, 60);
            if (hasScore && (isHome || isAway))
            {
                if (isHome) homeNameColor = resultColor;
                if (isAway) awayNameColor = resultColor;
            }

            int r = grid.Rows.Add(result, FormatFullDate(m.date), m.league ?? "", m.home_team ?? "", FormatScore(m), m.away_team ?? "");
            var row = grid.Rows[r];
            row.Cells[0].Style.ForeColor = resultColor;
            row.Cells[0].Style.Font = _boldFont;
            row.Cells[3].Style.ForeColor = homeNameColor;
            row.Cells[5].Style.ForeColor = awayNameColor;
            row.Cells[4].Style.ForeColor = Color.FromArgb(50, 50, 50);
            row.Cells[4].Style.Font = _boldFont;
            if (isHome) row.Cells[3].Style.Font = _boldFont;
            if (isAway) row.Cells[5].Style.Font = _boldFont;
        }

        /// <summary>把两队历史交锋（固定最近 5 次）逐场填入列表，并给出胜平负汇总。</summary>
        private async Task FillH2HBlockAsync(Label sub, DataGridView grid, QiuXiaoCeH2HData h2h,
            string homeName, string awayName, int? homeId, int? awayId)
        {
            ClearInfoGrid(grid);

            // 先让 UI 把“正在加载…”画出来，再开始填充列表。
            await Task.Yield();

            if (h2h == null || h2h.matches == null || h2h.matches.Count == 0)
            {
                SetSubText(sub, "暂无数据：接口未返回两队历史交锋记录（可能球队名未匹配成功）");
                return;
            }

            // 阵营识别名集合：竞彩名（简称/全称） + 本地“球队匹配”里配置的别名。
            // 关键修复：竞彩名“曼彻斯特联”与接口逐场名“曼联”既不相等也不互相包含，仅靠包含匹配会全部漏识别。
            // 这里不依赖任何外部反查接口（服务层无需额外方法）：先由 LearnH2HTeamNames 扫一遍逐场记录，
            // 把“只认出一侧”的行里另一侧的名字学到对应阵营（交锋必然只在这两队之间进行），再正式统计。
            var homeCandList = new List<string>(GetTeamNameCandidates(homeName, homeName));
            var awayCandList = new List<string>(GetTeamNameCandidates(awayName, awayName));
            LearnH2HTeamNames(h2h, homeCandList, awayCandList);
            string[] homeCands = homeCandList.ToArray();
            string[] awayCands = awayCandList.ToArray();

            int homeWins = 0, draws = 0, awayWins = 0;

            grid.SuspendLayout();
            int shownCount = 0;
            foreach (var m in h2h.matches)
            {
                if (shownCount >= 5) break;
                shownCount++;

                // 交锋逐场同样按该场比分给两队队名着色：胜红 / 负绿 / 平浅蓝。
                int hs, aw;
                // 同上：拆成两次独立解析，确保 aw 一定被赋值。
                bool hasHomeScore = int.TryParse(m.home_score, out hs);
                bool hasAwayScore = int.TryParse(m.away_score, out aw);
                bool hasScore = hasHomeScore && hasAwayScore;
                Color homeNameColor = Color.FromArgb(60, 60, 60);
                Color awayNameColor = Color.FromArgb(60, 60, 60);
                if (hasScore)
                {
                    if (hs > aw) { homeNameColor = ResultWinColor; awayNameColor = ResultLoseColor; }
                    else if (hs < aw) { homeNameColor = ResultLoseColor; awayNameColor = ResultWinColor; }
                    else { homeNameColor = ResultDrawColor; awayNameColor = ResultDrawColor; }
                }

                // 按本场主/客队名归属到“主队方 / 客队方”，再据比分累计胜平负。
                if (hasScore)
                {
                    int sideOfRowHome = SideOfTeam(m.home_team, homeCands, awayCands); // 1=主队方 2=客队方 0=未识别
                    int sideOfRowAway = SideOfTeam(m.away_team, homeCands, awayCands);

                    // 互补推断：交锋只可能在这两队之间进行，只认出一方时，另一方必然属于对面阵营。
                    if (sideOfRowHome == 0 && sideOfRowAway == 1) sideOfRowHome = 2;
                    else if (sideOfRowHome == 0 && sideOfRowAway == 2) sideOfRowHome = 1;
                    if (sideOfRowAway == 0 && sideOfRowHome == 1) sideOfRowAway = 2;
                    else if (sideOfRowAway == 0 && sideOfRowHome == 2) sideOfRowAway = 1;

                    if (sideOfRowHome != 0 && sideOfRowAway != 0 && sideOfRowHome != sideOfRowAway)
                    {
                        if (hs == aw)
                        {
                            draws++;
                        }
                        else
                        {
                            // 取胜的那一方所在的阵营。
                            int winnerSide = hs > aw ? sideOfRowHome : sideOfRowAway;
                            if (winnerSide == 1) homeWins++;
                            else awayWins++;
                        }
                    }
                }

                int r = grid.Rows.Add(FormatFullDate(m.date), m.league ?? "", m.home_team ?? "", FormatScore(m), m.away_team ?? "");
                grid.Rows[r].Cells[2].Style.ForeColor = homeNameColor;
                grid.Rows[r].Cells[4].Style.ForeColor = awayNameColor;
                grid.Rows[r].Cells[3].Style.ForeColor = Color.FromArgb(50, 50, 50);
                grid.Rows[r].Cells[3].Style.Font = _boldFont;
            }
            grid.ClearSelection();
            grid.ResumeLayout();

            // 汇总口径与列表实际展示的场次数一致（最近 5 场，不足 5 场则按实际）。
            SetSubText(sub, homeName + " " + homeWins + " 胜 · 平 " + draws + " · " + awayName + " " + awayWins
                + " 胜（共 " + shownCount + " 场）");
        }

        /// <summary>
        /// 从交锋逐场记录里“学习”两队名并补进候选集合：交锋必然发生在这两队之间，
        /// 某一行只要有一侧能被现有候选名认出，另一侧的名字就属于对面阵营（如“曼联”归到“曼彻斯特联”）。
        /// 纯本地推断，不依赖任何外部接口，因此服务层无需额外方法即可完成阵营归属。
        /// </summary>
        private static void LearnH2HTeamNames(QiuXiaoCeH2HData h2h, List<string> homeCands, List<string> awayCands)
        {
            if (h2h == null || h2h.matches == null || homeCands == null || awayCands == null) return;

            int scanned = 0;
            foreach (var m in h2h.matches)
            {
                if (scanned >= 5) break;
                scanned++;

                string[] hsArr = homeCands.ToArray();
                string[] asArr = awayCands.ToArray();
                int sideHome = SideOfTeam(m.home_team, hsArr, asArr);   // 1=主队方 2=客队方 0=未识别
                int sideAway = SideOfTeam(m.away_team, hsArr, asArr);

                // 互补推断：只认出一方时，另一方必然属于对面阵营。
                if (sideHome == 0 && sideAway == 1) sideHome = 2;
                else if (sideHome == 0 && sideAway == 2) sideHome = 1;
                if (sideAway == 0 && sideHome == 1) sideAway = 2;
                else if (sideAway == 0 && sideHome == 2) sideAway = 1;

                if (sideHome == 0 || sideAway == 0 || sideHome == sideAway) continue;

                // 把该行里“原先认不出、但阵营已确定”的队名学到对应阵营，供后续行使用。
                if (!string.IsNullOrWhiteSpace(m.home_team) && !TeamNameMatches(m.home_team, sideHome == 1 ? hsArr : asArr))
                    AddUnique(sideHome == 1 ? homeCands : awayCands, m.home_team);
                if (!string.IsNullOrWhiteSpace(m.away_team) && !TeamNameMatches(m.away_team, sideAway == 1 ? hsArr : asArr))
                    AddUnique(sideAway == 1 ? homeCands : awayCands, m.away_team);
            }
        }

        /// <summary>
        /// 判断交锋逐场里的某个队名属于主队方(1)还是客队方(2)，都不匹配返回 0。
        /// 先做候选名精确匹配，再做归一化后的包含匹配，兼容“马竞/马德里竞技”这类简称。
        /// </summary>
        private static int SideOfTeam(string team, string[] homeCands, string[] awayCands)
        {
            if (string.IsNullOrWhiteSpace(team)) return 0;
            if (TeamNameMatches(team, homeCands)) return 1;
            if (TeamNameMatches(team, awayCands)) return 2;
            return 0;
        }

        /// <summary>队名与候选集合是否为同一队：去空白/标点后相等，或短名（≥2字）被另一方包含。</summary>
        private static bool TeamNameMatches(string team, string[] candidates)
        {
            if (string.IsNullOrWhiteSpace(team) || candidates == null) return false;
            string t = NormalizeTeamName(team);
            if (t.Length < 2) return false;
            foreach (var c in candidates)
            {
                if (string.IsNullOrWhiteSpace(c)) continue;
                string cc = NormalizeTeamName(c);
                if (cc.Length < 2) continue;
                if (t == cc) return true;
                if (t.Contains(cc) || cc.Contains(t)) return true;
            }
            return false;
        }

        /// <summary>队名归一化：去除空白与常见标点、统一小写，便于“维戈塞尔塔/塞尔塔”等包含匹配。</summary>
        private static string NormalizeTeamName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsWhiteSpace(ch)) continue;
                // 去掉空格及常见队名连接标点，保留中英文与数字。
                if (ch == '-' || ch == '·' || ch == '.' || ch == '(' || ch == ')' || ch == '（' || ch == '）') continue;
                sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        // ---------- 通用小工具 ----------

        /// <summary>创建资讯页表格：白底、灰表头、只读、禁用排序、整行选中。</summary>
        private static DataGridView CreateInfoGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = UiFonts.Get("微软雅黑", 10F),
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 30,
                RowTemplate = { Height = 28 },
                EnableHeadersVisualStyles = false,
                ScrollBars = ScrollBars.Vertical
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(245, 245, 245);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(60, 60, 60);
            grid.ColumnHeadersDefaultCellStyle.Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(245, 245, 245);
            grid.DefaultCellStyle.SelectionForeColor = Color.Black;
            return grid;
        }

        /// <summary>给资讯表格加一列（宽度用 FillWeight 比例，禁用排序）。</summary>
        private static void AddInfoColumn(DataGridView grid, string name, string header, int weight, DataGridViewContentAlignment align)
        {
            var col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.FillWeight = weight;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.DefaultCellStyle.Alignment = align;
            grid.Columns.Add(col);
        }

        /// <summary>清空表格数据行并取消选中。</summary>
        private static void ClearInfoGrid(DataGridView grid)
        {
            if (grid == null) return;
            grid.Rows.Clear();
            grid.ClearSelection();
        }

        /// <summary>把提示文字写到区块说明行。</summary>
        private static void SetSubText(Label sub, string text)
        {
            if (sub != null) sub.Text = "  " + (text ?? "");
        }

        /// <summary>空值显示为“—”。</summary>
        private static string ShowDash(string s)
        {
            return string.IsNullOrWhiteSpace(s) ? "—" : s;
        }

        /// <summary>位置缩写转中文（GK / DF / MF / FW）。</summary>
        private static string FormatPositionCn(string position)
        {
            if (string.IsNullOrWhiteSpace(position)) return "—";
            string p = position.Trim().ToUpperInvariant();
            if (p == "GK" || p == "G" || p == "GOALKEEPER") return "门将";
            if (p == "DF" || p == "D" || p == "DEFENDER") return "后卫";
            if (p == "MF" || p == "M" || p == "MIDFIELDER") return "中场";
            if (p == "FW" || p == "F" || p == "ST" || p == "FORWARD") return "前锋";
            return position;
        }

        /// <summary>比分文本：主客比分齐全时显示“主-客”，否则显示 VS。</summary>
        private static string FormatScore(QiuXiaoCeFormMatch m)
        {
            if (string.IsNullOrEmpty(m.home_score) || string.IsNullOrEmpty(m.away_score)) return "VS";
            return m.home_score + "-" + m.away_score;
        }

        /// <summary>日期统一按“年-月-日”显示，兼容 “2025-12-13T20:00”“2025/12/13”“2025-12-13 20:00” 等写法。</summary>
        private static string FormatFullDate(string d)
        {
            if (string.IsNullOrWhiteSpace(d)) return "";
            string s = d.Trim();
            int t = s.IndexOf('T');
            if (t > 0) s = s.Substring(0, t);
            int sp = s.IndexOf(' ');
            if (sp > 0) s = s.Substring(0, sp);
            System.DateTime dt;
            if (System.DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
                return dt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            return s.Replace("/", "-");
        }

        /// <summary>比赛时间按“年-月-日 周X”显示（用于“分析”提示词里的 [比赛时间]）。</summary>
        private static string FormatMatchDateCn(string ymd)
        {
            if (string.IsNullOrWhiteSpace(ymd)) return "";
            System.DateTime dt;
            if (!System.DateTime.TryParse(ymd.Trim(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
                return ymd.Trim();
            string[] weekDays = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            return dt.ToString("yyyy年MM月dd日", System.Globalization.CultureInfo.InvariantCulture) + " " + weekDays[(int)dt.DayOfWeek];
        }

        /// <summary>汇总可用于匹配的球队名称：简称 / 全称 + “球队匹配”里配置的别名。</summary>
        private string[] GetTeamNameCandidates(string abb, string full)
        {
            var list = new List<string>();
            AddUnique(list, abb);
            AddUnique(list, full);

            foreach (var key in new[] { full, abb })
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                List<string> aliases;
                if (_teamAliasCache.TryGetValue(key.Trim(), out aliases) && aliases != null)
                {
                    foreach (var a in aliases) AddUnique(list, a);
                }
            }
            return list.ToArray();
        }

        /// <summary>去空白后加入候选名，已存在则跳过。</summary>
        private static void AddUnique(List<string> list, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            string v = value.Trim();
            if (!list.Contains(v)) list.Add(v);
        }

        #endregion

        #region 3. 左侧选号面板交互与计算 (金额、过关、倍数)

        // 窗体加载：仅做窗体关闭时的兜底处理；比分订阅交由 SyncScoreSubscription 按需启停。
        private async void MainForm_Load(object sender, EventArgs e)
        {
            splitContainer.SplitterDistance = 730;

            // 【修改】不再在窗体加载时就启动后台定时器：只有打开“选号记录”页面、选中某条“进行中”的记录
            // 并使右侧明细界面显示后，订阅取分才有意义；启停统一交给 SyncScoreSubscription() 按需控制。
            // 这里只保留窗口关闭时的兜底停止。
            this.FormClosing += (s2, e2) => { _scoreHub.Unsubscribe(); _scoreHub.Dispose(); StopRightPanelRevealTimer(); };

            // 【修复】async void 事件处理器统一兜底，避免异常逃逸导致进程崩溃
            try
            {
                // 【新增】首次启动时的初始加载也套上等待层，与点击“竞猜场次”的体验保持一致，
                // 避免启动瞬间先露出空白的场次列表。
                await RunWithLoadingAsync(() => FetchMatchesAsync());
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
                // 【新增】刷新同样显示等待层，重排赔率与卡片完成后才撤下。
                await RunWithLoadingAsync(() => FetchMatchesAsync(preserveSelection: true));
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
                        // 透传任选9场卡片已按竞彩接口补齐的开球时刻（如 22:00），供明细界面显示。
                        MatchTime = m.MatchTime ?? "",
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

            // 【新增】每次打开列表都重载“有票据的记录 Id 集合”，保证新保存/删除票据后“票据”徽章准确。
            RefreshTicketHistoryIdCache();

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

            // 【新增】列表重建后按新的记录顺序刷新导航箭头（“◀/▶”是否可用取决于当前选中记录的位置）。
            UpdateRecordNavButtons();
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
            //    【修复】原判断只处理“变为正式”的情况，一旦由“正式”改回“非正式”（取消修改还原时常见），
            //    缓存与统计仍停留在旧对象上，故改为：只要缓存里存在该记录就替换，并在前后任一为“正式”时重算统计。
            if (_currentRecordList != null)
            {
                int cachedIndex = _currentRecordList.FindIndex(r => r.Id == record.Id);
                if (cachedIndex >= 0)
                {
                    bool wasFinal = _currentRecordList[cachedIndex].IsFinal == true;
                    _currentRecordList[cachedIndex] = record;
                    if (wasFinal || record.IsFinal == true) UpdateStatistics(_currentRecordList);
                }
            }
        }

        // 【新增】判断某条选号记录是否已保存票据（决定列表行是否显示“票据”徽章）。
        // 走缓存的“有票据记录 Id 集合”，集合尚未加载时懒加载一次，避免逐行查库。
        private bool RecordHasTicket(HistoryModel record)
        {
            if (record == null) return false;
            HashSet<long> ids = _historyIdsWithTickets ?? RefreshTicketHistoryIdCache();
            return ids.Contains(record.Id);
        }

        // 【新增】查询“已保存票据”的去重记录 Id 集合并写入缓存；读取失败按“无票据”处理，不抛给调用方。
        private HashSet<long> RefreshTicketHistoryIdCache()
        {
            var ids = new HashSet<long>();
            try
            {
                using var db = new DatabaseHelper<TicketModel>(DbPath);
                foreach (var id in db.Query(
                    "SELECT DISTINCT \"HistoryId\" FROM \"TicketModel\";",
                    reader => reader.IsDBNull(0) ? 0L : reader.GetInt64(0)))
                {
                    if (id > 0) ids.Add(id);
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"读取有票据的记录失败: {ex.Message}");
            }
            _historyIdsWithTickets = ids;
            return ids;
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

            // “正式”徽章：位置固定，不随是否有票据而左右移动（右侧 638 处始终为“票据”预留）。
            Label lblFinalBadge = null;
            if (record.IsFinal == true)
            {
                lblFinalBadge = new Label
                {
                    Text = "正式",
                    Location = new Point(598, 25),
                    Size = new Size(32, 20),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = UiFonts.Get("微软雅黑", 8.5F, FontStyle.Bold),
                    BackColor = Color.Firebrick,
                    ForeColor = Color.White,
                    Cursor = Cursors.Hand
                };
            }

            // “票据”徽章：该记录已保存过票据图片时显示（绿色底、白字），位置固定在行右侧 638 处；
            // 没有票据时不创建徽章，但 638 这个位置始终预留，保证“正式”徽章在所有行都严格对齐。
            Label lblTicketBadge = null;
            if (RecordHasTicket(record))
            {
                lblTicketBadge = new Label
                {
                    Text = "票据",
                    Location = new Point(638, 25),
                    Size = new Size(32, 20),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = UiFonts.Get("微软雅黑", 8.5F, FontStyle.Bold),
                    BackColor = Color.SeaGreen,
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
            if (lblTicketBadge != null) row.Controls.Add(lblTicketBadge);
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
            if (lblTicketBadge != null) lblTicketBadge.Click += onClick;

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

            // 【修改】“票据”复选框的勾选状态跨记录保持：处于勾选态时切换到别的选号记录，
            // 右侧直接进入新记录的票据界面，而不是先显示明细数据再跳转。
            bool keepTicketView = IsTicketCheckboxChecked() && !_isEditingRecord && !_isEditingTicket;

            // 【修改】整条切换过程（先收起旧票据视图 → 再重建 / 切到新视图）统一放在冻结重绘中进行，
            // 最后由 EndDetailBulkUpdate 一次性呈现：点箭头上一条 / 下一条时，
            // 屏幕不会先闪一下明细页（或空白）再显示票据，而是“刷新好了再显示”。
            // Begin/End 支持嵌套，ShowRecordDetail 内部的成对调用会叠加计数，最外层结束时才真正呈现。
            BeginDetailBulkUpdate();
            try
            {
                // 清掉上一条记录的票据视图残留（票据图片、翻页按钮），但不动“票据”复选框的勾选状态。
                ResetTicketPanelsForRecordSwitch(keepTicketView);

                // 【修改】选中记录并显示明细后立即获取一次最新比分（fetchScoresImmediately 控制），随后由定时器按 1 分钟周期更新
                ShowRecordDetail(record, fetchScoresImmediately, keepTicketView);
            }
            finally
            {
                EndDetailBulkUpdate();
            }
        }

        // 【新增】明细顶部左右箭头：按列表顺序切换到上一条（delta=-1）或下一条（delta=+1）选号记录。
        // 直接复用 SelectRecordRow，因此左侧列表的选中高亮会同步跟随；
        // 切到已勾选“票据”的记录时，右侧仍直接显示该记录的票据图片，与手动点击记录的行为完全一致。
        private void NavigateRecord(int delta)
        {
            if (_isEditingRecord || _isEditingTicket) return;
            if (_currentDetailRecord == null || _currentRecordList == null || _currentRecordList.Count == 0) return;

            int idx = _currentRecordList.FindIndex(r => r.Id == _currentDetailRecord.Id);
            if (idx < 0) return;

            int target = idx + delta;
            if (target < 0 || target >= _currentRecordList.Count) return;

            var record = _currentRecordList[target];
            Panel row = FindRecordRowById(record.Id);
            // 列表尚未显示该行（或正在重建）时不做切换，避免选中高亮与明细脱节
            if (row == null) return;

            SelectRecordRow(row, record, true);
        }

        // 【新增】按记录 Id（挂在左侧行 Panel 的 Tag 上）在“选号记录”列表中定位对应的行。
        private Panel FindRecordRowById(long id)
        {
            if (recordsListFlow == null) return null;
            foreach (Control ctrl in recordsListFlow.Controls)
            {
                if (ctrl is Panel p && p.Tag != null && p.Tag.Equals(id)) return p;
            }
            return null;
        }

        // 【新增】刷新顶部两个导航箭头的可用状态：
        //   当前已是列表中第一条 → “◀”置灰；已是最后一条 → “▶”置灰；
        //   处于“修改”或“票据编辑”态时两者都置灰（防止未保存的改动被切换记录丢弃）。
        private void UpdateRecordNavButtons()
        {
            if (_btnPrevRecord == null || _btnNextRecord == null) return;

            bool editing = _isEditingRecord || _isEditingTicket;
            int idx = (!editing && _currentDetailRecord != null && _currentRecordList != null)
                ? _currentRecordList.FindIndex(r => r.Id == _currentDetailRecord.Id)
                : -1;

            // 【修改】不再只切 Enabled：禁用态同时换成明显的“灰底 + 淡灰箭头 + 浅灰边框、默认光标”，
            // 与可用态的“白底 + 黑色箭头 + 深灰边框、手型光标”形成强对比，一眼就能看出“已到首条 / 末条、不能点”。
            ApplyNavButtonState(_btnPrevRecord, !editing && idx > 0);
            ApplyNavButtonState(_btnNextRecord, !editing && idx >= 0 && idx < _currentRecordList.Count - 1);
        }

        // 【新增】统一设置明细顶部左右箭头按钮的可用 / 禁用外观（见 UpdateRecordNavButtons 调用处）。
        private static void ApplyNavButtonState(Button btn, bool enabled)
        {
            if (btn == null || btn.IsDisposed) return;

            btn.Enabled = enabled;
            btn.BackColor = enabled ? Color.White : Color.FromArgb(228, 228, 228);
            btn.ForeColor = enabled ? Color.Black : Color.FromArgb(170, 170, 170);
            btn.FlatAppearance.BorderColor = enabled ? Color.Gray : Color.FromArgb(205, 205, 205);
            btn.Cursor = enabled ? Cursors.Hand : Cursors.Default;
        }

        // 导入截图：选图后立即 OCR 识别→按日期+队名在线查比分→把比分/VS 注入文本→弹窗校对→解析保存。
        /// <summary>
        /// 导入截图并半自动解析。
        /// 比分查询已提前到纠错窗口弹出之前：窗口里球队行中间直接显示查到的比分，
        /// 查不到的比赛显示 VS；点击“解析并保存”时仍保留一次兜底查分。
        /// </summary>
        private async System.Threading.Tasks.Task ImportHistoryFromImage()
        {
            string imagePath;
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                imagePath = ofd.FileName;
            }

            string injectedText;

            // 等待窗：覆盖 OCR（数秒）与在线查分（数秒）两个耗时阶段；无控制框，避免用户中途关闭。
            using (var waiting = new Form())
            {
                waiting.Text = "正在处理";
                waiting.Size = new Size(360, 150);
                waiting.StartPosition = FormStartPosition.CenterScreen;
                waiting.FormBorderStyle = FormBorderStyle.FixedDialog;
                waiting.MaximizeBox = false;
                waiting.MinimizeBox = false;
                waiting.ControlBox = false;
                waiting.TopMost = true;
                waiting.BackColor = Color.White;
                var lblWait = new Label
                {
                    Text = "正在识别图片并查询比分，请稍候…",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = UiFonts.Get("微软雅黑", 10F)
                };
                waiting.Controls.Add(lblWait);
                waiting.Show(this);

                try
                {
                    // 1) OCR 识别 + 清洗 + 初步解析，全部放在后台线程，避免阻塞 UI。
                    //    元组同时带出 cleaned 文本与解析结果，保证只 OCR 一次。
                    var (cleaned, parsed) = await System.Threading.Tasks.Task.Run(() =>
                    {
                        string ocr = OcrHelper.RecognizeText(imagePath)
                                            .Replace("\r\n", "\n")
                                            .Replace("\n", Environment.NewLine);
                        string c = OcrRecordParser.CleanRawOcrText(ocr);
                        var h = OcrRecordParser.ParseOcrText(c);
                        return (c, h);
                    });

                    // 2) 未开赛截图（比分留空）时，按“比赛日期 + 主客队名”在线查询最终比分。
                    //    查不到的场次比分保持 null，随后统一注入为 VS；异常不阻断流程。
                    if (parsed != null && parsed.matchModels.Count > 0)
                    {
                        var needQuery = parsed.matchModels
                            .Where(m => m.HomeScore == null || m.AwayScore == null)
                            .ToList();
                        if (needQuery.Count > 0)
                        {
                            try
                            {
                                await MatchDataService.FillScoresByScheduleAsync(needQuery, _teamAliasCache, useCache: true);
                            }
                            catch
                            {
                                // 查分失败：未命中的场次注入为 VS，不影响后续校对与保存
                            }
                        }

                        // 3) 把查到的比分（或 VS）注入清洗后的 OCR 文本，纠错窗弹出时即为最终形态。
                        injectedText = OcrRecordParser.InjectScoresIntoOcrText(cleaned, parsed.matchModels);
                    }
                    else
                    {
                        injectedText = cleaned;
                    }
                }
                catch (System.Exception ex)
                {
                    waiting.Close();
                    MessageBox.Show($"识别或查询比分失败：{ex.Message}", "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                waiting.Close();
            }

            // 4) 弹出纠错窗口（此时球队行中间已是比分或 VS）。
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
                    Text = injectedText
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

                btnParse.Click += async (s, e) =>
                {
                    try
                    {
                        var history = OcrRecordParser.ParseOcrText(txtOcr.Text);
                        if (history == null || history.matchModels.Count == 0)
                        {
                            MessageBox.Show("未能解析出有效比赛数据，请检查格式。", "解析失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }

                        // 兜底查分：用户在窗口里改过文本、或首次查分未命中（VS 行）时再补查一次；
                        // 已带比分的场次不在此列，查不到的仍保持 null，卡片显示 VS。
                        var needQuery = history.matchModels.Where(m => m.HomeScore == null || m.AwayScore == null).ToList();
                        btnParse.Enabled = false;
                        btnParse.Text = "正在查询比分…";
                        try
                        {
                            if (needQuery.Count > 0)
                            {
                                await MatchDataService.FillScoresByScheduleAsync(needQuery, _teamAliasCache, useCache: true);
                            }
                        }
                        catch
                        {
                            // 查分异常不影响保存：未命中的场次仍以 VS 显示
                        }
                        finally
                        {
                            btnParse.Enabled = true;
                            btnParse.Text = "解析并保存";
                        }

                        // 保存到数据库
                        history.IsFinal = true;
                        long newId = ModelDbHelper<HistoryModel>.Add(history);
                        history.Id = newId;

                        // 【新增】把导入的原始图片一并存为该记录的票据：写入 ticket 目录并按“yyyyMMdd_NN_XX元”命名，
                        // 随后登记一条 TicketModel，使导入记录在“选号记录”里显示“票据”徽章，
                        // 并像手动上传的票据一样可查看 / 编辑 / 删除。失败只记日志，不影响记录本身已保存。 
                        try
                        {
                            SaveImportedImageAsTicket(history, imagePath);
                        }
                        catch (System.Exception tex)
                        {
                            System.Diagnostics.Debug.WriteLine($"导入图片存票据失败: {tex.Message}");
                        }

                        form.DialogResult = DialogResult.OK;
                        form.Close();

                        // 刷新列表并显示明细（已查到比分的场次显示比分，查不到的显示 VS）
                        ShowRecordsList(false);
                        _currentDetailRecord = history;
                        ShowRecordDetail(history);
                    }
                    catch (System.Exception ex)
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
        #endregion

        #region 5. 右侧选号记录明细 (查看、修改比分、保存、删除)

        // 在右侧展示一条记录的明细（重建卡片与汇总栏，并按需启动后台取分）。
        private void ShowRecordDetail(HistoryModel record, bool fetchImmediately = false, bool keepTicketView = false)
        {
            try
            {
                _currentDetailRecord = record;
                _isEditingRecord = false;
                _isEditingTicket = false;

                // 恢复查看状态下的按钮显示
                btnEditRecord.Visible = true;
                _btnEditTicket.Visible = true;
                btnSaveRecord.Visible = false;
                btnCancelRecord.Visible = false;
                btnDeleteRecord.Enabled = true;
                btnDeleteRecord.BackColor = Color.Firebrick;

                // 【修改】切换选号记录时退出票据编辑态，并清掉上一条记录的票据视图残留；
                // keepTicketView 为 true（用户正勾选着“票据”）时保留复选框勾选状态，
                // 待新记录的票据加载完成后直接进入票据界面，不会先闪一下明细数据。
                ExitTicketEditUi(resetCheckbox: !keepTicketView);
                ResetTicketPanelsForRecordSwitch(keepTicketView);

                // 【修复】票据数据单独做异常保护：票据表读取或图片文件异常不得中断当前记录明细数据的加载。
                try
                {
                    LoadTicketsForRecord(record);
                }
                catch (System.Exception tex)
                {
                    _tickets = new List<TicketModel>();
                    _ticketIndex = -1;
                    System.Diagnostics.Debug.WriteLine($"加载选号记录票据失败: {tex.Message}");
                }

                lblRecordDetailTitle.Text = $"{record.SavedTime:yyyy-MM-dd HH:mm}  {record.CurrentPassType}  {record.CurrentMultiplier}倍";

                // 【修复】整块重建明细期间冻结重绘并挂起布局（与 EndDetailBulkUpdate 成对使用）：
                // 卡片与汇总栏全部重建完成后一次性呈现，避免逐帧绘制造成的可见闪烁与卡顿。
                BeginDetailBulkUpdate();

                // 【修改】“票据”视图下切换记录时不重建明细卡片：
                // 卡片流在整个切换过程中始终隐藏、用户根本看不到，重建它只会白耗时间；
                // 更关键的是——不重建就不会有“明细卡片视图”这一帧出现在屏幕上，彻底消除闪一下明细页的现象。
                // 待用户取消勾选“票据”回到明细视图时，ShowDetailCardsView 会依据 _cardsBoundRecordId 按需补建。
                if (keepTicketView)
                {
                    recordDetailCardsFlow.Visible = false;   // 保持卡片隐藏（票据视图使用同一块区域）
                    _cardsBoundRecordId = -1;                // 卡片内容已与当前记录不一致，标记为过期
                }
                else
                {
                    BuildDetailCards(record);
                }

                // 汇总栏只依赖 record 对象（花费、理论最高奖、中奖情况、过关方式均由 BetCalculator 按记录数据计算），
                // 因此票据视图下不重建卡片，汇总栏照样能刷新正确。
                UpdateRecordDetailSummary(record);

                SwitchRightPanel(recordDetailPanel);

                // 【修改】汇总栏重建后“票据”复选框是新控件（默认未勾选）：
                // keepTicketView 为 true 时恢复勾选并直接显示新记录的票据界面；
                // 否则复位为明细卡片视图（保证切换记录后一定先看到明细数据）。
                if (keepTicketView)
                {
                    // 【修改】勾选动作先屏蔽复选框事件，避免 CheckedChanged 里再触发一次 ShowTicketView
                    //（那会让票据图片重复读盘、并多一次整块重绘）。
                    _suppressTicketCheckChanged = true;
                    SetTicketCheckboxChecked(true);
                    _suppressTicketCheckChanged = false;
                    ShowTicketView();
                }
                else
                {
                    ResetTicketViewToDetailCards();
                }

                // 【修复】解除批量刷新冻结：卡片、汇总栏与最终视图全部就绪后，一次性重绘呈现，
                // 实现“刷新好了再显示”，避免切换记录时逐帧闪烁。
                EndDetailBulkUpdate();

                // 【修改】只有“进行中”的记录才需要订阅比分：选中记录后注册订阅并立刻取一次，
                // 之后由订阅中心在比赛时段内按秒级间隔更新；非“进行中”的记录则注销订阅。
                SyncScoreSubscription(fetchImmediately);

                // 【新增】刷新顶部“上一条 / 下一条”箭头的可用状态（首条禁用◀、末条禁用▶）。
                UpdateRecordNavButtons();
            }
            catch (Exception ex)
            {
                // 【保障】异常时强制解除批量刷新冻结，避免明细面板被永久停止重绘。
                ForceResetDetailBulkUpdate();
                MessageBox.Show($"显示记录失败: {ex.Message}", "错误");
            }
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
            SyncScoreSubscription();

            btnEditRecord.Visible = false;
            _btnEditTicket.Visible = false;
            btnSaveRecord.Visible = true;
            btnCancelRecord.Visible = true;
            btnDeleteRecord.Enabled = false;
            btnDeleteRecord.BackColor = Color.Gray;

            // 明细编辑态下“票据”复选框不可用；若正在看票据图，先切回明细卡片。
            SetTicketCheckboxChecked(false);
            ShowDetailCardsView();
            UpdateTicketCheckboxEnabled();

            // 【修复】把卡片切为可编辑会移入/移出若干覆盖输入框，统一冻结重绘并挂起布局，
            // 全部切完后一次性呈现，消除进入编辑态时的闪烁。
            BeginDetailBulkUpdate();
            try
            {
                foreach (Control ctrl in recordDetailCardsFlow.Controls)
                {
                    if (ctrl is MatchCardControl card)
                    {
                        // 刷新卡片显示并切换为可编辑状态（比分数据以当前记录为准）
                        card.RefreshData();
                        card.SetScoreEditable(true);
                        // 【新增】明细编辑态：允许修改比赛时间、让球数、赔率，并显示“删除本场”按钮。
                        card.SetDetailEditable(true);
                    }
                }

                // 编辑态仍按“是否进行中”决定是否显示 Period（进行中可继续看到比赛进程）
                ApplyPeriodBadgesForRecord(_currentDetailRecord);
            }
            finally
            {
                EndDetailBulkUpdate();
            }

            // 【修复】不再重建汇总栏（重建会使整条汇总栏重绘，并让“正式 / 票据”复选框重建跳动而闪烁），
            // 改为就地切换两个复选框的可用状态，金额显示文本保持不变。
            SetSummaryEditState(true);

            // 【新增】进入修改态后两个导航箭头置灰：避免未保存的改动被切换记录丢弃。
            UpdateRecordNavButtons();
        }

        // 取消编辑：从数据库读回原记录覆盖当前显示。
        private void BtnCancelRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            // 取消修改：从数据库重新读取原数据用于还原（读不到时退回当前对象）。
            HistoryModel revert;
            try
            {
                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    revert = db.GetById(_currentDetailRecord.Id) ?? _currentDetailRecord;
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"取消修改时读库失败: {ex.Message}");
                revert = _currentDetailRecord;
            }

            var cards = recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList();
            int targetCount = revert.matchModels?.Count ?? 0;

            if (targetCount > 0 && cards.Count == targetCount)
            {
                // 【修复】卡片数量与原始数据一致时，直接在既有卡片上换绑原始数据（不重建控件），
                // 从根本上消除“取消”时整块重建造成的闪烁与卡顿。
                BeginDetailBulkUpdate();
                try
                {
                    for (int i = 0; i < cards.Count; i++)
                    {
                        // 先退出编辑态（此举会把赔率 Label 放回单元格），再换绑数据，
                        // 否则 BindData 取赔率 Label 时会取到编辑框而抛出类型转换错误。
                        cards[i].SetDetailEditable(false);
                        cards[i].SetScoreEditable(false);
                        cards[i].RebindData(revert.matchModels[i]);
                    }
                }
                finally
                {
                    EndDetailBulkUpdate();
                }

                ApplyRecordEditExitInPlace(revert);
            }
            else
            {
                // 编辑期间删除过场次（卡片数量与库中不一致）等情形，退回整块重建（同样带防闪烁包装）。
                ShowRecordDetail(revert);
            }

            if (recordsListPanel.Visible) UpdateRecordRowInPlace(revert);
        }

        // 保存编辑：写入“正式”标记；全部录完比分时结算奖金，随后更新数据库并刷新界面。
        private void BtnSaveRecord_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            // 【新增】明细编辑态下时间/让球/赔率可能被改动，保存前以当前卡片数据重算花费与理论最高奖。
            RecalcRecordMoneyFromCards(_currentDetailRecord);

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

                // 【修复】保存后不再整块重建右侧明细：把既有卡片就地切回只读并刷新文本与金额显示，
                // 消除重建造成的闪烁与卡顿；左侧仅就地刷新当前记录一行，不重建整个列表。
                ApplyRecordEditExitInPlace(_currentDetailRecord);

                if (recordsListPanel.Visible) UpdateRecordRowInPlace(_currentDetailRecord);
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

            // 【新增】删除前的确认文案按是否“正式”购买记录区分：
            //   正式记录的删除会连带选号记录与购买票据一起消失，故用更明确的文案提醒用户。
            //   状态取“正式”复选框的当前勾选值——查看态下该框已同步为记录中的值，
            //   编辑态下则反映用户此刻的勾选（二者任一情况下都与用户所见一致）；
            //   复选框不存在时回退到记录字段 IsFinal。
            bool isFinalRecord = (chkRecordIsFinal != null && !chkRecordIsFinal.IsDisposed)
                ? chkRecordIsFinal.Checked
                : (_currentDetailRecord.IsFinal == true);

            string deleteConfirmText = isFinalRecord
                ? "该选号记录为正式购买记录，删除会一并删除选号记录以及购买票据，确定删除吗？"
                : "确定删除这条选号记录吗？";

            var result = MessageBox.Show(deleteConfirmText, "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes) return;

            try
            {
                long deletingId = _currentDetailRecord.Id;

                // 关联删除共三部分，缺一不可：
                //   ① 票据表 TicketModel 中该记录的全部行（按 HistoryId 匹配）；
                //   ② 票据对应的图片文件（ticket 文件夹内，按表中 FilePath 逐个删除）；
                //   ③ 选号记录主表 HistoryModel 的这一行——明细比赛列表（matchModels）由反射 ORM
                //      序列化成字符串、与主记录同存一列，删掉该行即连同“记录明细”一起消失，
                //      不需要另建明细表、也不存在需要单独清理的明细行。
                DeleteTicketsOfRecord(deletingId, deleteFiles: true);

                using (var db = new DatabaseHelper<HistoryModel>(DbPath))
                {
                    db.Delete(deletingId);
                }

                // 兜底清理无主票据图片：只删“数据库里已不被任何记录引用、且符合本程序命名格式”的图片，
                // 用于回收上次保存中断等原因留下的残留文件；手工放入 ticket 文件夹的文件不受影响。
                CleanupOrphanTicketFiles();

                // 重置明细/票据相关的缓存引用，避免刚被删除的记录 Id 或票据列表在下次打开明细时被误用。
                _currentDetailRecord = null;
                _tickets = new List<TicketModel>();
                _ticketIndex = -1;
                _cardsBoundRecordId = -1;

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
            if (!_isEditingRecord) return;
            // 【修改】编辑态下比分变化同样只就地刷新金额显示处（中奖情况、实时奖金随之更新），
            // 不再重建整个汇总栏，避免“正式”复选框的勾选状态被重置。
            UpdateRecordDetailMoneyLabels(_currentDetailRecord);
        }

        // 【新增】明细编辑态：比赛时间/让球数/赔率被修改后的回调。
        // 时间改动不影响金额；让球数会改变让球胜平负的赛果判定；赔率改变会同时影响理论最高奖与当前奖金。
        // 因此这里按卡片当前数据重算“花费、理论最高奖”，并刷新汇总栏，实现即时反馈。
        private void Card_OnDetailEdited(MatchCardControl card)
        {
            if (!_isEditingRecord || _currentDetailRecord == null) return;
            RecalcRecordMoneyFromCards(_currentDetailRecord);
            // 【修改】只就地刷新金额显示处（花费金额、理论最高奖/实时奖金、中奖情况），
            // 不再重建整个汇总栏，避免“正式”复选框被反复重建而闪烁或丢失勾选状态。
            UpdateRecordDetailMoneyLabels(_currentDetailRecord);
        }

        // 【新增】明细编辑态：点击某场卡片上的“删除”按钮，二次确认后把该场从记录中移除并重建明细。
        private void Card_OnDeleteMatch(object sender, MatchModel match)
        {
            if (!_isEditingRecord || _currentDetailRecord == null || match == null) return;

            string desc = $"{match.MatchNum} {match.HomeTeamName} VS {match.AwayTeamName}";
            var ok = MessageBox.Show($"确定删除该场次吗？\n{desc}", "确认删除场次",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;

            // 从数据层移除本场。
            _currentDetailRecord.matchModels?.RemoveAll(m => ReferenceEquals(m, match));

            // 重建明细卡片（沿用当前编辑态），并就地刷新金额、过关方式与最顶部标题栏。
            RebuildDetailCards(_currentDetailRecord, keepEditing: true);
            RecalcRecordMoneyFromCards(_currentDetailRecord);
            // 【修改】删除场次只刷新三处：金额显示处、过关方式处、最顶部标题栏；
            // 不重建整个汇总栏，因此“正式”复选框保持原样、不闪烁。
            UpdateRecordDetailMoneyLabels(_currentDetailRecord);
            UpdateRecordDetailPassAndTitle(_currentDetailRecord);
        }

        // 【新增】依据明细页当前卡片重算整条记录的“花费金额、理论最高奖”，写回记录对象。
        // 赔率/让球/删除场次后调用，使汇总栏立即反映新结果；保存时这些值一并持久化。
        private void RecalcRecordMoneyFromCards(HistoryModel record)
        {
            if (record == null) return;
            var cards = recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList();
            var models = cards.Select(c => c.MatchData).Where(m => m != null).ToList();
            try
            {
                var summary = BetCalculator.ComputeBetSummary(models, record.CurrentPassType, record.CurrentMultiplier);
                record.CostMoney = summary.amount;
                record.MaxBonus = summary.maxBonus;
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"编辑态重算金额失败: {ex.Message}");
            }
        }

        // 【新增】按记录数据重建明细卡片：清空原卡片后逐张新建并挂上三个事件，最后按“是否进行中”刷新 Period。
        // 同时记录卡片流当前绑定的记录 Id（_cardsBoundRecordId），供“票据视图下切换记录时不重建卡片、
        // 回到明细视图时按需补建”判断（见 ShowDetailCardsView / ResetTicketViewToDetailCards）。
        private void BuildDetailCards(HistoryModel record)
        {
            recordDetailCardsFlow.Controls.Clear();
            if (record != null && record.matchModels != null)
            {
                foreach (var m in record.matchModels)
                {
                    var card = new MatchCardControl(m, readOnly: true);
                    card.SetScoreEditable(false); // 初始为只读比分
                    card.OnScoreChanged += Card_OnScoreChanged;
                    // 明细编辑态：时间/让球/赔率被修改 → 即时重算；删除按钮 → 删除本场。
                    card.OnDetailEdited += Card_OnDetailEdited;
                    card.OnDeleteMatch += Card_OnDeleteMatch;
                    recordDetailCardsFlow.Controls.Add(card);
                }

                // 仅当整条记录处于“进行中”时，才在每张卡片的主队名之后显示比赛进程（Period）；
                // 已中奖 / 未中奖的记录一律不显示。
                ApplyPeriodBadgesForRecord(record);
            }

            _cardsBoundRecordId = record != null ? record.Id : -1;
        }

        // 【新增】重建右侧明细卡片，可指定是否保持编辑态（删除场次后需要保持在编辑模式）。
        private void RebuildDetailCards(HistoryModel record, bool keepEditing)
        {
            // 【修复】整块重建同样冻结重绘并挂起布局，重建完成后一次性呈现。
            BeginDetailBulkUpdate();
            recordDetailCardsFlow.Controls.Clear();
            if (record.matchModels != null)
            {
                foreach (var m in record.matchModels)
                {
                    var card = new MatchCardControl(m, readOnly: true);
                    card.OnScoreChanged += Card_OnScoreChanged;
                    card.OnDetailEdited += Card_OnDetailEdited;
                    card.OnDeleteMatch += Card_OnDeleteMatch;
                    if (keepEditing)
                    {
                        // 删除场次后保持在编辑模式：开启比分与明细编辑控件。
                        card.RefreshData();
                        card.SetScoreEditable(true);
                        card.SetDetailEditable(true);
                    }
                    else
                    {
                        card.SetScoreEditable(false);
                    }
                    recordDetailCardsFlow.Controls.Add(card);
                }

                if (!keepEditing) ApplyPeriodBadgesForRecord(record);
            }
            _cardsBoundRecordId = record != null ? record.Id : -1;
            EndDetailBulkUpdate();
        }

        // 重建明细顶部汇总栏：花费、理论最高奖、中奖情况、过关方式，以及可编辑的“正式”复选框。
        /// <summary>
        /// 刷新右侧明细顶部的汇总栏（花费、理论最高奖、中奖情况、过关方式）
        /// </summary>
        private void UpdateRecordDetailSummary(HistoryModel record, string forceStatusText = null, Color? forceStatusColor = null)
        {
            recordDetailSummaryPanel.SuspendLayout();
            recordDetailSummaryPanel.Controls.Clear();

            // 【新增】重建前清空“就地刷新”用的 Label 引用，避免残留旧控件引用
            //（任选9场分支不会给全部字段赋值）。
            _sumCostValue = null;
            _sumMaxBonusValue = null;
            _sumStatusValue = null;
            _sumPassTypeValue = null;

            Font titleFont = UiFonts.Get("微软雅黑", 9F);
            Font valueFont = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold);

            // 【修改】增加 out 参数 valueLabel：把“值”Label 交回调用方保存为字段，
            // 供“只刷新金额显示”的就地更新使用（见 UpdateRecordDetailMoneyLabels）。
            Panel MakePanel(int x, string title, string value, Color valueColor, out Label valueLabel, int width = 150)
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
                // 【修改】把“值”Label 交回调用方，供就地刷新金额显示使用
                valueLabel = lblValue;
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

                recordDetailSummaryPanel.Controls.Add(MakePanel(15, "花费金额", $"{record.CostMoney:F2} 元", Color.Red, out _sumCostValue, 140));
                recordDetailSummaryPanel.Controls.Add(MakePanel(165, "单注奖金", "浮动奖(开奖后公布)", Color.DimGray, out _, 215));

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

                recordDetailSummaryPanel.Controls.Add(MakePanel(390, "中奖情况", rx9Status, rx9Color, out _sumStatusValue, 180));

                int rx9Count = record.matchModels?.Count ?? 0;
                recordDetailSummaryPanel.Controls.Add(MakePanel(580, "玩法/期号", $"任选9场 第{record.TermNum}期 ×{record.CurrentMultiplier} (共{rx9Count}场)", Color.Black, out _sumPassTypeValue, 250));

                chkRecordIsFinal = CreateRecordIsFinalCheckbox(record, 845);
                recordDetailSummaryPanel.Controls.Add(chkRecordIsFinal);
                chkRecordIsFinal.BringToFront();
                AddTicketCheckboxAfterFinal();
                recordDetailSummaryPanel.ResumeLayout(false);
                recordDetailSummaryPanel.PerformLayout();
                return;
            }

            // 【修改】“理论最高奖”文本统一由 BuildMaxBonusText 计算，就地刷新时复用同一口径。
            string maxBonusText = BuildMaxBonusText(record, canSettle);

            // 汇总栏整体横向排布：理论最高奖需容纳“理论最高奖/实时奖金”两段文本，故加宽该面板并顺延后续面板
            recordDetailSummaryPanel.Controls.Add(MakePanel(15, "花费金额", $"{record.CostMoney:F2} 元", Color.Red, out _sumCostValue, 140));
            recordDetailSummaryPanel.Controls.Add(MakePanel(165, "理论最高奖", maxBonusText, Color.Red, out _sumMaxBonusValue, 215));

            // 【修改】“中奖情况”文本与颜色统一由 BuildStatusText 计算，就地刷新时复用同一口径。
            // 说明：canSettle（本记录是否已完赛、可以出结果）已在上方“理论最高奖”实时预览处计算，此处直接复用。
            BuildStatusText(record, canSettle, forceStatusText, forceStatusColor, out string statusText, out Color statusColor);

            recordDetailSummaryPanel.Controls.Add(MakePanel(390, "中奖情况", statusText, statusColor, out _sumStatusValue, 160));

            int matchCount = record.matchModels?.Count ?? 0;
            recordDetailSummaryPanel.Controls.Add(MakePanel(560, "过关方式", $"{record.CurrentPassType} × {record.CurrentMultiplier} (共{matchCount}场)", Color.Black, out _sumPassTypeValue, 225));

            chkRecordIsFinal = CreateRecordIsFinalCheckbox(record, 800);
            recordDetailSummaryPanel.Controls.Add(chkRecordIsFinal);
            chkRecordIsFinal.BringToFront();
            AddTicketCheckboxAfterFinal();

            recordDetailSummaryPanel.ResumeLayout(false);
            recordDetailSummaryPanel.PerformLayout();
        }

        // 【新增】在“正式”复选框右侧创建/复位“票据”复选框（汇总栏每次重建后调用）。
        // 勾选切换到票据图片显示，取消回到明细数据；明细编辑态或票据编辑态下禁用。
        private void AddTicketCheckboxAfterFinal()
        {
            // 汇总栏每次重建都是新控件，这里统一新建，保证位置紧贴“正式”复选框右侧。
            _chkRecordTicket = new CheckBox
            {
                Text = "票据",
                AutoSize = true,
                Font = UiFonts.Get("微软雅黑", 9F),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                Checked = false
            };
            recordDetailSummaryPanel.Controls.Add(_chkRecordTicket);
            _chkRecordTicket.BringToFront();

            // 待布局完成后按“正式”复选框的右缘定位，避免 AutoSize 宽度写死。
            recordDetailSummaryPanel.BeginInvoke(new Action(() =>
            {
                if (_chkRecordTicket == null || chkRecordIsFinal == null || _chkRecordTicket.IsDisposed) return;
                int x = chkRecordIsFinal.Right + 12;
                _chkRecordTicket.Location = new Point(x, chkRecordIsFinal.Top);
            }));

            _suppressTicketCheckChanged = true;
            _chkRecordTicket.Checked = false;
            _suppressTicketCheckChanged = false;

            _chkRecordTicket.CheckedChanged += (s, e) =>
            {
                if (_suppressTicketCheckChanged) return;
                if (_isEditingRecord || _isEditingTicket) return;
                if (_currentDetailRecord == null) return;

                if (_chkRecordTicket.Checked)
                {
                    ShowTicketView();
                }
                else
                {
                    ShowDetailCardsView();
                }
            };

            // 【修改】若右侧当前正显示票据界面（例如后台自动取分刷新了汇总栏），
            // 则重建后的“票据”复选框保持勾选，避免复选框与票据界面的显示状态不一致。
            if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed && _ticketViewPanel.Visible && !_isEditingTicket)
            {
                SetTicketCheckboxChecked(true);
            }

            UpdateTicketCheckboxEnabled();
        }

        // 【新增】统一刷新“票据”复选框的可用状态：明细编辑态、票据编辑态下禁用；否则可用。
        private void UpdateTicketCheckboxEnabled()
        {
            if (_chkRecordTicket == null || _chkRecordTicket.IsDisposed) return;
            bool enabled = !_isEditingRecord && !_isEditingTicket;
            _chkRecordTicket.Enabled = enabled;
            _chkRecordTicket.Cursor = enabled ? Cursors.Hand : Cursors.Default;
        }

        // 【新增】程序化设置“票据”复选框勾选状态（不触发切换事件）。
        private void SetTicketCheckboxChecked(bool isChecked)
        {
            if (_chkRecordTicket == null || _chkRecordTicket.IsDisposed) return;
            _suppressTicketCheckChanged = true;
            _chkRecordTicket.Checked = isChecked;
            _suppressTicketCheckChanged = false;
        }

        // 【新增】计算“理论最高奖”显示文本：记录未全部完赛时，追加“按当前比分推算的实时奖金”。
        // 汇总栏整体重建与就地刷新（修改赔率后）共用同一口径，避免两处显示不一致。
        private string BuildMaxBonusText(HistoryModel record, bool canSettle)
        {
            string text = $"{record.MaxBonus:F2} 元";
            if (!canSettle)
            {
                decimal livePrize = BetCalculator.CalculateLivePrize(
                    recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(),
                    record.CurrentPassType, record.CurrentMultiplier);
                text = $"{record.MaxBonus:F2} 元/{livePrize:F2} 元";
            }
            return text;
        }

        // 【新增】计算“中奖情况”显示文本与颜色；forceStatusText/Color 用于保存时强制显示结算结果。
        private void BuildStatusText(HistoryModel record, bool canSettle,
            string forceStatusText, Color? forceStatusColor, out string text, out Color color)
        {
            if (forceStatusText != null && forceStatusColor != null)
            {
                text = forceStatusText;
                color = forceStatusColor.Value;
                return;
            }
            if (!canSettle)
            {
                text = "进行中";
                color = Color.DarkOrange;
                return;
            }
            decimal exactPrize = BetCalculator.CalculateExactPrize(
                recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(),
                record.CurrentPassType, record.CurrentMultiplier);
            if (exactPrize > 0)
            {
                text = $"中奖 {exactPrize:F2} 元";
                color = Color.Red;
            }
            else
            {
                text = "未中奖";
                color = Color.Gray;
            }
        }

        // 【新增】编辑态“就地刷新”明细汇总栏里的金额显示：花费金额、理论最高奖/实时奖金、中奖情况。
        // 不重建整个汇总栏，因此“正式”复选框不会被重建、不闪烁，勾选状态也不会丢。
        // 用于：修改让球数 / 赔率（Card_OnDetailEdited）后即时反馈奖金变化。
        private void UpdateRecordDetailMoneyLabels(HistoryModel record)
        {
            // 注意：不加 _isEditingRecord 判断——退出编辑（保存 / 取消）后同样需要就地刷新金额显示；
            // 调用点（Card_OnScoreChanged / Card_OnDetailEdited / 退出编辑）均已自行确保时机正确。
            if (record == null) return;

            // 花费金额：由过关方式与倍数决定（改赔率不影响），但删除场次会改变总注数，故此处一并刷新。
            if (_sumCostValue != null)
                _sumCostValue.Text = $"{record.CostMoney:F2} 元";

            bool canSettle = IsRecordFinished(record);

            if (record.IsRx9)
            {
                // 任选9场：不展示估算金额，只更新中奖情况（命中场次数 / 中奖注数）。
                if (_sumStatusValue != null)
                {
                    int rx9Selected = record.matchModels?.Count ?? 0;
                    int rx9Hit = CountRx9HitMatches(record);
                    int rx9WinBets = Rx9Calculator.HitCountToWinningBets(rx9Hit);
                    if (!canSettle)
                    {
                        _sumStatusValue.Text = "进行中";
                        _sumStatusValue.ForeColor = Color.DarkOrange;
                    }
                    else if (rx9WinBets > 0)
                    {
                        _sumStatusValue.Text = $"中奖 {rx9WinBets} 注(以公告为准)";
                        _sumStatusValue.ForeColor = Color.Red;
                    }
                    else
                    {
                        _sumStatusValue.Text = $"未中奖(命中{rx9Hit}/{rx9Selected}场)";
                        _sumStatusValue.ForeColor = Color.Gray;
                    }
                }
                return;
            }

            // 普通竞彩：理论最高奖（进行中时含实时奖金）+ 中奖情况
            if (_sumMaxBonusValue != null)
                _sumMaxBonusValue.Text = BuildMaxBonusText(record, canSettle);

            if (_sumStatusValue != null)
            {
                BuildStatusText(record, canSettle, null, null, out string statusText, out Color statusColor);
                _sumStatusValue.Text = statusText;
                _sumStatusValue.ForeColor = statusColor;
            }
        }

        // 【新增】删除场次后“就地刷新”过关方式与最顶部标题栏（同样不重建整个汇总栏）。
        // 删除会改变场次数量，故“共N场”需要重算；标题栏按同一格式重写一次。
        private void UpdateRecordDetailPassAndTitle(HistoryModel record)
        {
            if (record == null) return;
            int matchCount = record.matchModels?.Count ?? 0;

            if (_sumPassTypeValue != null)
            {
                _sumPassTypeValue.Text = record.IsRx9
                    ? $"任选9场 第{record.TermNum}期 ×{record.CurrentMultiplier} (共{matchCount}场)"
                    : $"{record.CurrentPassType} × {record.CurrentMultiplier} (共{matchCount}场)";
            }

            lblRecordDetailTitle.Text = $"{record.SavedTime:yyyy-MM-dd HH:mm}  {record.CurrentPassType}  {record.CurrentMultiplier}倍";
        }

        // ================== 明细刷新防闪烁（冻结重绘 / 就地退出编辑） ==================

        // 【新增】WinForms 批量重建控件时的防闪烁核心：控件每次增删都会各自触发重绘，
        // SuspendLayout 只抑制布局计算、挡不住重绘，因此必须直控窗口重绘（WM_SETREDRAW）。
        // 做法：整块重建前关闭重绘、结束后开启并整块重绘一次，实现“刷新好了再显示”。
        private const int WM_SETREDRAW = 0x000B;

        // 批量刷新嵌套深度：允许 ShowRecordDetail / RebuildDetailCards / 退出编辑等嵌套调用成对使用。
        private int _detailBulkDepth = 0;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern int SendMessage(IntPtr hWnd, int wMsg, bool wParam, IntPtr lParam);

        // 对指定控件发送 WM_SETREDRAW 以开启/关闭重绘（句柄未创建时忽略）。
        private static void SetControlRedraw(Control c, bool enabled)
        {
            if (c == null || c.IsDisposed || !c.IsHandleCreated) return;
            SendMessage(c.Handle, WM_SETREDRAW, enabled, IntPtr.Zero);
        }

        // 开始批量刷新明细（可嵌套）：冻结明细面板与卡片流、汇总栏的重绘，并挂起它们的布局。
        private void BeginDetailBulkUpdate()
        {
            if (++_detailBulkDepth != 1) return;
            recordDetailCardsFlow.SuspendLayout();
            recordDetailSummaryPanel.SuspendLayout();
            // 【修改】票据面板一并挂起布局、冻结重绘：切换记录时“收起旧票据视图”的动作也发生在冻结期内，
            // 屏幕会保持住上一帧，直到 EndDetailBulkUpdate 一次性呈现新视图，中途不会闪出明细页或空白。
            if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed) _ticketViewPanel.SuspendLayout();
            SetControlRedraw(recordDetailPanel, false);
            SetControlRedraw(recordDetailCardsFlow, false);
            SetControlRedraw(recordDetailSummaryPanel, false);
            SetControlRedraw(_ticketViewPanel, false);
        }

        // 结束批量刷新（必须与 BeginDetailBulkUpdate 成对）：恢复布局与重绘，并整块重绘一次。
        private void EndDetailBulkUpdate()
        {
            if (_detailBulkDepth == 0) return;
            if (--_detailBulkDepth != 0) return;

            recordDetailCardsFlow.ResumeLayout(false);
            recordDetailCardsFlow.PerformLayout();
            recordDetailSummaryPanel.ResumeLayout(false);
            recordDetailSummaryPanel.PerformLayout();
            if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed)
            {
                // 【修复】票据面板与其内图片框均为 Dock=Fill：仅 ResumeLayout(false) 不会补跑挂起的布局，
                // 此时面板往往还不可见、尺寸未变，之后勾选“票据”置为可见时不再触发尺寸变更，
                // 图片框尺寸就停留在挂起前的小尺寸（图片缩在左上角）。这里强制重算一次，保证图片框铺满。
                _ticketViewPanel.ResumeLayout(false);
                _ticketViewPanel.PerformLayout();
            }

            SetControlRedraw(recordDetailCardsFlow, true);
            SetControlRedraw(recordDetailSummaryPanel, true);
            SetControlRedraw(_ticketViewPanel, true);
            SetControlRedraw(recordDetailPanel, true);

            if (recordDetailCardsFlow != null && !recordDetailCardsFlow.IsDisposed) recordDetailCardsFlow.Invalidate(true);
            if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed) _ticketViewPanel.Invalidate(true);
            if (recordDetailPanel != null && !recordDetailPanel.IsDisposed) recordDetailPanel.Invalidate(true);
        }

        // 【保障】批量刷新过程中抛异常导致 Begin/End 不成对时，强制解除冻结，
        // 避免明细面板被永久停止重绘（表现为整块区域不再刷新）。
        private void ForceResetDetailBulkUpdate()
        {
            if (_detailBulkDepth == 0) return;
            _detailBulkDepth = 0;
            try
            {
                recordDetailCardsFlow?.ResumeLayout(false);
                recordDetailCardsFlow?.PerformLayout();
                recordDetailSummaryPanel?.ResumeLayout(false);
                recordDetailSummaryPanel?.PerformLayout();
                if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed)
                {
                    _ticketViewPanel.ResumeLayout(false);
                    _ticketViewPanel.PerformLayout();
                }
                SetControlRedraw(recordDetailCardsFlow, true);
                SetControlRedraw(recordDetailSummaryPanel, true);
                SetControlRedraw(_ticketViewPanel, true);
                SetControlRedraw(recordDetailPanel, true);
                recordDetailPanel?.Invalidate(true);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"解除明细刷新冻结失败: {ex.Message}");
            }
        }

        // 【新增】就地切换顶部汇总栏的“编辑 / 查看”状态：只改“正式”“票据”两个复选框的可用性，
        // 不重建汇总栏控件，因此面板不闪烁、复选框不跳动、勾选状态也不会被重置。
        private void SetSummaryEditState(bool editing)
        {
            if (chkRecordIsFinal != null && !chkRecordIsFinal.IsDisposed)
            {
                chkRecordIsFinal.Enabled = editing;
                chkRecordIsFinal.Cursor = editing ? Cursors.Hand : Cursors.Default;
                // 就地同步勾选状态：读取记录里的“正式”标记（查看态下 Setter 不会回写数据）
                chkRecordIsFinal.Checked = _currentDetailRecord?.IsFinal == true;
            }

            UpdateTicketCheckboxEnabled();
        }

        // 【新增】退出明细编辑态并“就地”刷新（保存 / 取消共用）：
        // 不重建右侧卡片与汇总栏，只把既有卡片切回只读并刷新文本、金额显示、过关方式与标题栏，
        // 从根本上消除保存 / 取消时整块重建造成的闪烁与卡顿。
        private void ApplyRecordEditExitInPlace(HistoryModel record)
        {
            if (record == null) return;

            _currentDetailRecord = record;
            _isEditingRecord = false;

            // 顶部按钮回到查看态
            btnEditRecord.Visible = true;
            _btnEditTicket.Visible = true;
            btnSaveRecord.Visible = false;
            btnCancelRecord.Visible = false;
            btnDeleteRecord.Enabled = true;
            btnDeleteRecord.BackColor = Color.Firebrick;

            // 卡片就地切回只读（复用既有控件实例，不重建）
            BeginDetailBulkUpdate();
            try
            {
                foreach (var card in recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList())
                {
                    card.SetDetailEditable(false);
                    card.SetScoreEditable(false);
                    card.RefreshData();
                }
                ApplyPeriodBadgesForRecord(record);
            }
            finally
            {
                EndDetailBulkUpdate();
            }

            // 就地刷新金额显示、过关方式与最顶部标题栏
            UpdateRecordDetailMoneyLabels(record);
            UpdateRecordDetailPassAndTitle(record);

            // 汇总栏复选框回到查看态（就地切换，不重建）
            SetSummaryEditState(false);

            // 恢复后台自动取分的按需启停
            SyncScoreSubscription(false);

            // 【新增】退出编辑态后按当前位置恢复两个导航箭头的可用状态。
            UpdateRecordNavButtons();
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

        #region 票据图片（编辑票据 / 票据查看）

        // 票据保存目录的绝对路径：可执行程序同目录下的 ticket 文件夹。
        private static string TicketFolderFullPath =>
            System.IO.Path.Combine(AppContext.BaseDirectory, TicketFolderName);

        // 相对路径（存库用）统一用正斜杠，跨环境读取时再还原。
        private static string BuildTicketRelativePath(string fileName) => TicketFolderName + "/" + fileName;

        // 查询某条选号记录关联的全部票据（按 Id 升序）。泛型 ORM 无外键条件查询，这里直接用参数化 SQL。
        private List<TicketModel> GetTicketsByHistoryId(long historyId)
        {
            // 【修复】票据读取失败（与后台取分并发写库触发锁超时、表结构异常等）不抛出到调用方：
            // 记录切换、明细刷新都以“无票据”继续，避免整条明细加载被中断而停留在票据界面。
            try
            {
                using var db = new DatabaseHelper<TicketModel>(DbPath);
                return db.Query(
                    "SELECT \"Id\", \"HistoryId\", \"FilePath\", \"TicketDate\", \"SavedTime\" FROM \"TicketModel\" WHERE \"HistoryId\" = $hid ORDER BY \"Id\";",
                    reader => new TicketModel
                    {
                        Id = reader.GetInt64(0),
                        HistoryId = reader.GetInt64(1),
                        FilePath = reader.IsDBNull(2) ? null : reader.GetString(2),
                        TicketDate = reader.IsDBNull(3) ? null : reader.GetString(3),
                        SavedTime = reader.IsDBNull(4) ? System.DateTime.Now : System.DateTime.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal)
                    },
                    ("$hid", historyId));
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"读取选号记录票据失败: {ex.Message}");
                return new List<TicketModel>();
            }
        }

        // 删除某条记录的全部票据数据；deleteFiles 为 true 时同时删除图片文件（删除整条记录时用）。
        private void DeleteTicketsOfRecord(long historyId, bool deleteFiles)
        {
            var tickets = GetTicketsByHistoryId(historyId);
            if (deleteFiles)
            {
                foreach (var t in tickets)
                {
                    TryDeleteTicketFile(t.FilePath);
                }
            }
            using var db = new DatabaseHelper<TicketModel>(DbPath);
            db.ExecuteNonQuery("DELETE FROM \"TicketModel\" WHERE \"HistoryId\" = $hid;", ("$hid", historyId));
        }

        // 按相对路径删除票据图片文件，文件不存在等异常一律吞掉，避免阻断主流程。
        private static void TryDeleteTicketFile(string relativePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(relativePath)) return;
                string fileName = System.IO.Path.GetFileName(relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
                string full = System.IO.Path.Combine(TicketFolderFullPath, fileName);
                if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"删除票据图片失败: {ex.Message}");
            }
        }

        // 【修复】强制复位到明细卡片视图：隐藏票据面板与票据编辑工具条、清空票据图片显示、
        // 显示卡片流并置前、复位“票据”复选框；切换选号记录时调用，保证一定先展示明细数据。
        // 与 ShowDetailCardsView 的区别在于本方法同时复位复选框与残留图片，可幂等重复调用。
        private void ResetTicketViewToDetailCards()
        {
            try
            {
                if (_ticketEditBar != null && !_ticketEditBar.IsDisposed) _ticketEditBar.Visible = false;
                if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed) _ticketViewPanel.Visible = false;
                // 【新增】若卡片流还停留在别的记录（票据视图下切换过来、尚未补建），先补建再显示，
                // 避免显示出上一条记录的卡片数据。
                if (_currentDetailRecord != null && _cardsBoundRecordId != _currentDetailRecord.Id)
                {
                    BeginDetailBulkUpdate();
                    try
                    {
                        BuildDetailCards(_currentDetailRecord);
                        UpdateRecordDetailSummary(_currentDetailRecord);
                    }
                    finally
                    {
                        EndDetailBulkUpdate();
                    }
                }

                if (recordDetailCardsFlow != null && !recordDetailCardsFlow.IsDisposed)
                {
                    recordDetailCardsFlow.Visible = true;
                    recordDetailCardsFlow.BringToFront();
                }

                // 释放查看态残留的票据图片，避免下一条记录勾选票据时短暂闪现上一条记录的图。
                ShowTicketImage(null);
                RefreshTicketNav();

                SetTicketCheckboxChecked(false);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"复位票据视图失败: {ex.Message}");
            }
        }

        // 【新增】读取“票据”复选框当前是否处于勾选态（控件可能尚未创建或已被重建释放）。
        private bool IsTicketCheckboxChecked()
        {
            return _chkRecordTicket != null && !_chkRecordTicket.IsDisposed && _chkRecordTicket.Checked;
        }

        // 【新增】切换选号记录时清理上一条记录的票据视图：隐藏票据面板与票据编辑工具条、
        // 清掉残留的票据图片与翻页状态；不清除“票据”复选框的勾选状态（勾选态跨记录保持）。
        // hideCardsWhenKeepingTicket 为 true（保持票据界面）时一并收起明细卡片流，
        // 避免切换过程中先闪出明细数据，最终由 ShowTicketView() 呈现新记录的票据。
        private void ResetTicketPanelsForRecordSwitch(bool hideCardsWhenKeepingTicket)
        {
            try
            {
                if (_ticketEditBar != null && !_ticketEditBar.IsDisposed) _ticketEditBar.Visible = false;
                if (_ticketViewPanel != null && !_ticketViewPanel.IsDisposed) _ticketViewPanel.Visible = false;

                if (hideCardsWhenKeepingTicket && recordDetailCardsFlow != null && !recordDetailCardsFlow.IsDisposed)
                {
                    recordDetailCardsFlow.Visible = false;
                }

                ShowTicketImage(null);
                RefreshTicketNav();
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"切换记录时清理票据视图失败: {ex.Message}");
            }
        }

        // 切换到明细卡片视图（隐藏票据面板，显示卡片流），不改变“票据”复选框本身。
        private void ShowDetailCardsView()
        {
            bool needBuild = _currentDetailRecord != null && _cardsBoundRecordId != _currentDetailRecord.Id;

            // 【修改】“收起票据面板 + 显示卡片流（必要时补建卡片与汇总栏）”整个过程放在冻结重绘里，
            // 结束时一次性呈现：取消勾选“票据”回到明细数据时，不会先闪一下空白或上一条记录的卡片。
            BeginDetailBulkUpdate();
            try
            {
                // 必须先收起票据面板：否则随后重建汇总栏时，会因“票据面板仍可见”又把“票据”复选框勾上，
                // 立刻回弹到票据视图，形成来回闪烁。
                _ticketViewPanel.Visible = false;

                // 【新增】票据视图下切换过来的记录还没建过卡片（_cardsBoundRecordId 与当前记录不一致）时按需补建，
                // 否则会看到上一条记录的卡片数据。
                if (needBuild)
                {
                    BuildDetailCards(_currentDetailRecord);
                    UpdateRecordDetailSummary(_currentDetailRecord);
                }

                recordDetailCardsFlow.Visible = true;
                recordDetailCardsFlow.BringToFront();
            }
            finally
            {
                EndDetailBulkUpdate();
            }
        }

        // 切换到票据查看视图：加载并展示当前记录已保存的第一张/当前票据。
        private void ShowTicketView()
        {
            recordDetailCardsFlow.Visible = false;
            _ticketViewPanel.Visible = true;
            _ticketEditBar.Visible = false;
            _ticketViewPanel.BringToFront();
            PositionTicketNavButtons();

            if (_tickets.Count == 0)
            {
                _ticketIndex = -1;
                ShowTicketImage(null);
            }
            else
            {
                if (_ticketIndex < 0 || _ticketIndex >= _tickets.Count) _ticketIndex = 0;
                ShowTicketImage(LoadTicketImage(_tickets[_ticketIndex]));
            }
            RefreshTicketNav();
        }

        // 从相对路径安全加载票据图片；失败返回 null（显示占位提示）。
        private static Image LoadTicketImage(TicketModel ticket)
        {
            try
            {
                if (ticket == null || string.IsNullOrWhiteSpace(ticket.FilePath)) return null;
                string fileName = System.IO.Path.GetFileName(ticket.FilePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
                string full = System.IO.Path.Combine(TicketFolderFullPath, fileName);
                if (!System.IO.File.Exists(full)) return null;
                using var fs = new System.IO.FileStream(full, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite);
                using var raw = Image.FromStream(fs);
                // 复制成独立位图，避免 FileStream 关闭后 GDI+ 延迟解码导致图片失效（显示红叉）。
                return new Bitmap(raw);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载票据图片失败: {ex.Message}");
                return null;
            }
        }

        // 把图片显示到 PictureBox（null 时显示空提示），并管理旧图资源释放。
        private void ShowTicketImage(Image img)
        {
            var old = _ticketPictureBox.Image;
            _ticketPictureBox.Image = img;
            _ticketPictureBox.Visible = img != null;
            _lblTicketEmpty.Visible = img == null;
            old?.Dispose();
        }

        // 刷新查看态的上一张/下一张/页码可见性。
        private void RefreshTicketNav()
        {
            bool has = _ticketIndex >= 0 && _ticketIndex < _tickets.Count;
            bool multi = _tickets.Count > 1;
            _btnPrevTicket.Visible = multi;
            _btnNextTicket.Visible = multi;
            _lblTicketIndex.Visible = has;
            _lblTicketIndex.Text = has ? $"{_ticketIndex + 1}/{_tickets.Count}" : "";
        }

        // 查看态翻页（delta 为 +1/-1）。
        private void NavigateTicket(int delta)
        {
            if (_tickets.Count == 0) return;
            _ticketIndex = (_ticketIndex + delta + _tickets.Count) % _tickets.Count;
            ShowTicketImage(LoadTicketImage(_tickets[_ticketIndex]));
            RefreshTicketNav();
        }

        // 翻页统一分发：编辑态操作暂存列表，查看态操作已保存票据列表。
        private void TicketNavigate(int delta)
        {
            if (_isEditingTicket) NavigateTicketEdit(delta);
            else NavigateTicket(delta);
        }

        // 选中记录时加载其票据并复位查看下标。
        private void LoadTicketsForRecord(HistoryModel record)
        {
            _tickets = record == null ? new List<TicketModel>() : GetTicketsByHistoryId(record.Id);
            _ticketIndex = _tickets.Count > 0 ? 0 : -1;
        }

        // ---- “编辑票据”按钮：进入票据编辑态 ----
        private void BtnEditTicket_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null || _isEditingRecord) return;
            EnterTicketEdit();
        }

        private void EnterTicketEdit()
        {
            // 先把该记录名下的旧命名票据（无序号 20261219.png、早期 2026121901.jpg、20261219_01.png 等）
            // 统一重命名为 {日期}_{序号}_{金额}元 并同步数据库，再清理无主残留文件，
            // 使编辑态看到的就是当前命名规则下的文件；随后刷新票据列表（FilePath 可能已变化）。
            if (_currentDetailRecord != null)
            {
                RenameLegacyTicketFiles(_currentDetailRecord.Id, ResolveTicketDate(),
                    FormatTicketCostText(_currentDetailRecord.CostMoney));
                CleanupOrphanTicketFiles();
                LoadTicketsForRecord(_currentDetailRecord);
            }

            _isEditingTicket = true;
            UpdateTicketCheckboxEnabled();

            // 顶部明细按钮条整体让位：票据编辑的“保存/取消/删除”在票据工具条上，这里的按钮全部隐藏。
            btnEditRecord.Visible = false;
            _btnEditTicket.Visible = false;
            btnSaveRecord.Visible = false;
            btnCancelRecord.Visible = false;
            btnDeleteRecord.Visible = false;
            // 【新增】编辑票据时一并隐藏“◀ / ▶”记录切换箭头：票据编辑区有自己的图片翻页箭头，
            // 两组箭头并存容易混淆，且编辑中本就不允许切换记录（按钮 VisibleChanged 会自动触发重排）。
            _btnPrevRecord.Visible = false;
            _btnNextRecord.Visible = false;
            _btnSaveTicket.Visible = true;
            _btnCancelTicket.Visible = true;
            _btnDeleteTicket.Visible = true;

            // 暂存已保存票据的图片，标记为“非新增”；新粘贴的图片标记为新增。
            _ticketEditImages.Clear();
            _ticketEditIsNew.Clear();
            _ticketEditPaths.Clear();                // 【新增】路径列表与图片列表同步重建
            foreach (var t in _tickets)
            {
                var img = LoadTicketImage(t);
                _ticketEditImages.Add(img);          // 图片丢失也保留占位（与数据一致，由删除清理）
                _ticketEditIsNew.Add(false);
                _ticketEditPaths.Add(t.FilePath);    // 【新增】记住该票据的落盘路径，供 ticket 链接定位
            }
            _ticketEditIndex = _ticketEditImages.Count > 0 ? 0 : -1;

            // 显示票据面板与编辑工具条，隐藏卡片流。
            recordDetailCardsFlow.Visible = false;
            _ticketViewPanel.Visible = true;
            _ticketEditBar.Visible = true;
            _ticketViewPanel.BringToFront();
            PositionTicketNavButtons();
            RenderTicketEdit();
            SyncScoreSubscription();
        }

        // 渲染票据编辑态当前图片与导航/删除按钮状态。
        private void RenderTicketEdit()
        {
            bool has = _ticketEditIndex >= 0 && _ticketEditIndex < _ticketEditImages.Count;
            ShowTicketImage(has ? _ticketEditImages[_ticketEditIndex] : null);

            bool multi = _ticketEditImages.Count > 1;
            _btnPrevTicket.Visible = multi;
            _btnNextTicket.Visible = multi;
            _lblTicketIndex.Visible = has;
            _lblTicketIndex.Text = has
                ? $"{_ticketEditIndex + 1}/{_ticketEditImages.Count}{(_ticketEditIsNew[_ticketEditIndex] ? "(新)" : "")}"
                : "";
            _lblTicketEmpty.Text = "暂无票据图片，点击“粘贴图片”或按 Ctrl+V";
            _btnDeleteTicket.Enabled = has;
        }

        // 编辑态翻页。
        // （查看态 NavigateTicket 只处理已保存票据；编辑态需操作暂存列表，故单独实现。）

        // 从剪贴板粘贴一张图片到暂存列表末尾并切到该图。
        private void PasteTicketImageFromClipboard()
        {
            if (!_isEditingTicket) return;
            try
            {
                if (!Clipboard.ContainsImage())
                {
                    MessageBox.Show("剪贴板中没有图片，请先截图或复制图片后再粘贴。", "提示");
                    return;
                }
                using var src = Clipboard.GetImage();
                if (src == null)
                {
                    MessageBox.Show("未能从剪贴板读取图片。", "提示");
                    return;
                }
                // 复制一份独立位图，避免与剪贴板/OLE 句柄绑定导致后续失效。
                var copy = new Bitmap(src);
                _ticketEditImages.Add(copy);
                _ticketEditIsNew.Add(true);
                _ticketEditPaths.Add(null);          // 【新增】新粘贴的图片尚未落盘，路径记 null
                _ticketEditIndex = _ticketEditImages.Count - 1;
                RenderTicketEdit();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"粘贴图片失败: {ex.Message}", "错误");
            }
        }

        // 决定票据命名用的比赛日期（yyyy-MM-dd）：取记录里最早的比赛日期；缺失则退回记录保存日期。
        private string ResolveTicketDate()
        {
            var dates = (_currentDetailRecord?.matchModels ?? new List<MatchModel>())
                .Where(m => !string.IsNullOrWhiteSpace(m.MatchDate))
                .Select(m => m.MatchDate)
                .OrderBy(d => d)
                .ToList();
            if (dates.Count > 0 && System.DateTime.TryParseExact(dates[0], "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var md))
            {
                return md.ToString("yyyyMMdd");
            }
            return _currentDetailRecord.SavedTime.ToString("yyyyMMdd");
        }

        // 【新增】把导入的原始图片作为一条票据保存：沿用与手动上传完全相同的命名（yyyyMMdd_NN_XX元）
        // 与压缩落盘规则，写入程序同目录的 ticket 文件夹，并登记一条 TicketModel（外键指向该记录）。
        // 记录 Id 已由调用方在入库后回填，故这里可直接落库；失败由调用方捕获，不阻断导入流程。
        private void SaveImportedImageAsTicket(HistoryModel record, string imagePath)
        {
            if (record == null || record.Id <= 0) return;
            if (string.IsNullOrWhiteSpace(imagePath) || !System.IO.File.Exists(imagePath)) return;

            System.IO.Directory.CreateDirectory(TicketFolderFullPath);

            // 图片先整块读入内存再解码：Image.FromStream 需要流在其生命周期内保持打开，
            // 复制成独立位图后立即释放流与文件，避免长期占用用户那张原始图片。
            using var isolated = LoadDetachedBitmap(imagePath);

            string dateYmd = ResolveTicketDateForRecord(record);                        // yyyyMMdd
            string dateIso = dateYmd.Insert(6, "-").Insert(4, "-");                     // yyyy-MM-dd
            string costText = FormatTicketCostText(record.CostMoney);

            var (baseName, _) = AllocateTicketFileName(dateYmd, costText, 1);
            string fileName = SaveTicketImage(isolated, baseName);                      // 压缩后落盘，返回实际文件名
            string rel = BuildTicketRelativePath(fileName);

            using var db = new DatabaseHelper<TicketModel>(DbPath);
            db.Add(new TicketModel
            {
                HistoryId = record.Id,
                FilePath = rel,
                TicketDate = dateIso,
                SavedTime = System.DateTime.Now
            });

            // 同步“票据”徽章缓存（导入后列表会整体重建，这里先补上以保证即时正确）。
            _historyIdsWithTickets?.Add(record.Id);
        }

        // 【新增】与 ResolveTicketDate 规则一致、但作用于指定记录：优先取该记录最早一场比赛日期，
        // 无有效比赛日期时退回记录的保存时间；两者都输出 yyyyMMdd。
        private static string ResolveTicketDateForRecord(HistoryModel record)
        {
            var dates = (record?.matchModels ?? new List<MatchModel>())
                .Where(m => !string.IsNullOrWhiteSpace(m.MatchDate))
                .Select(m => m.MatchDate)
                .OrderBy(d => d)
                .ToList();
            if (dates.Count > 0 && System.DateTime.TryParseExact(dates[0], "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var md))
            {
                return md.ToString("yyyyMMdd");
            }
            return (record?.SavedTime ?? System.DateTime.Now).ToString("yyyyMMdd");
        }

        // 【新增】把磁盘图片读成一张脱离文件句柄的独立位图，供票据压缩落盘使用。
        private static Bitmap LoadDetachedBitmap(string path)
        {
            byte[] bytes = System.IO.File.ReadAllBytes(path);
            using var ms = new System.IO.MemoryStream(bytes);
            using var source = Image.FromStream(ms, false, false);
            return new Bitmap(source);
        }

        // 为一天的票据文件名维护“下一个可用序号”，保证一次保存多张时不重名。
        // 基名统一为 yyyyMMdd_NN_XX元（NN 为从 01 起的两位序号，XX 为购买金额：
        // 20261219_01_128元、20261219_02_128元…），后缀由实际采用的编码决定（JPEG 为 .jpg，PNG 为 .png）。
        private (string baseName, int nextSeq) AllocateTicketFileName(string dateYmd, string costText, int startSeq)
        {
            System.IO.Directory.CreateDirectory(TicketFolderFullPath);

            // 判断某个基名（不含后缀）是否已被任一可能后缀占用，避免新旧文件撞名。
            bool BaseNameExists(string baseName)
            {
                foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".bmp" })
                {
                    if (System.IO.File.Exists(System.IO.Path.Combine(TicketFolderFullPath, baseName + ext))) return true;
                }
                return false;
            }

            // 从 startSeq 起找一个目录中未占用的两位序号，避免与历史文件冲突。
            int seq = Math.Max(1, startSeq);
            while (BaseNameExists($"{dateYmd}_{seq:D2}_{costText}元"))
            {
                seq++;
            }
            return ($"{dateYmd}_{seq:D2}_{costText}元", seq + 1);
        }

        // 把购买金额格式化成票据文件名里的“XX元”文本：整数不带小数（128 元），
        // 非整数最多保留两位（128.5 元）。用不变文化格式，避免不同区域设置下出现逗号分隔。
        private static string FormatTicketCostText(decimal cost)
        {
            var text = cost.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(text) ? "0" : text;
        }

        // 判断文件名是否已符合当前命名规则（{日期}_{两位序号}_{金额}元.{后缀}）。
        private static bool IsTicketFileNameUpToDate(string fileName, string dateYmd, string costText)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            string name = System.IO.Path.GetFileNameWithoutExtension(fileName);
            string prefix = dateYmd + "_";
            string suffix = "_" + costText + "元";
            return name.StartsWith(prefix, StringComparison.Ordinal)
                && name.EndsWith(suffix, StringComparison.Ordinal)
                && name.Length > prefix.Length + suffix.Length;   // 前缀与后缀之间至少还有两位序号
        }

        // 判断某文件名是否为本程序生成的票据图片：去扩展名后首 8 位为日期数字，且扩展名属常见图片格式。
        // 用于把“程序生成的文件”与用户手工放进 ticket 目录的其他文件区分开，清理时不误删。
        private static bool LooksLikeTicketImageFile(string fileName)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(fileName);
            if (name.Length < 8) return false;
            for (int i = 0; i < 8; i++)
            {
                if (!char.IsDigit(name[i])) return false;
            }
            string ext = System.IO.Path.GetExtension(fileName);
            return ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase);
        }

        // 把某条选号记录名下的旧格式票据文件（无序号 20261219.png、早期 2026121901.jpg、
        // 20261219_01.png 等）统一重命名为当前规则 {日期}_{序号}_{金额}元.{后缀}，
        // 并同步更新数据库中该票据的 FilePath —— 这样不必等用户点“保存”，
        // 进入“编辑票据”时磁盘上的文件就已经是当前命名。
        // 文件在磁盘上已丢失（票据图丢失）时跳过，保持记录原样，交由正常保存流程处理。
        // 全程异常吞掉，不影响进入票据编辑态。
        private void RenameLegacyTicketFiles(long historyId, string dayYmd, string costText)
        {
            try
            {
                System.IO.Directory.CreateDirectory(TicketFolderFullPath);

                var tickets = GetTicketsByHistoryId(historyId);
                if (tickets.Count == 0) return;

                int nextSeq = 1;
                using var db = new DatabaseHelper<TicketModel>(DbPath);
                foreach (var t in tickets)
                {
                    string oldRel = t.FilePath;
                    if (string.IsNullOrWhiteSpace(oldRel)) continue;

                    string oldName = System.IO.Path.GetFileName(oldRel.Replace('/', System.IO.Path.DirectorySeparatorChar));
                    if (IsTicketFileNameUpToDate(oldName, dayYmd, costText)) continue;   // 已是新命名

                    string oldFull = System.IO.Path.Combine(TicketFolderFullPath, oldName);
                    if (!System.IO.File.Exists(oldFull)) continue;                      // 文件丢失，保持记录原样

                    // 旧名里的日期可能与当前记录日期不一致，统一按记录的比赛日归档。
                    var (baseName, seq) = AllocateTicketFileName(dayYmd, costText, nextSeq);
                    nextSeq = seq;

                    string ext = System.IO.Path.GetExtension(oldName);
                    string newName = baseName + ext;
                    if (string.Equals(newName, oldName, StringComparison.OrdinalIgnoreCase)) continue;

                    string newFull = System.IO.Path.Combine(TicketFolderFullPath, newName);
                    if (System.IO.File.Exists(newFull)) continue;                       // 目标名已被占用，跳过

                    System.IO.File.Move(oldFull, newFull);

                    string newRel = BuildTicketRelativePath(newName);
                    db.ExecuteNonQuery(
                        "UPDATE \"TicketModel\" SET \"FilePath\" = $p WHERE \"Id\" = $id;",
                        ("$p", newRel), ("$id", t.Id));
                    t.FilePath = newRel;
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"重命名旧票据文件失败: {ex.Message}");
            }
        }

        // 清理 ticket 文件夹里不再被任何票据记录引用、且属于本程序命名格式的图片文件，
        // 包括历史遗留的旧命名（20261219.png、2026121901.jpg、20261219_01.png 等）。
        // 只处理文件名以 8 位日期开头的图片，用户手工放入的其他文件一概不动。
        private void CleanupOrphanTicketFiles()
        {
            try
            {
                if (!System.IO.Directory.Exists(TicketFolderFullPath)) return;

                // 收集数据库中所有票据记录引用的“文件名”（只比对文件名，避免路径写法差异）。
                var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var db = new DatabaseHelper<TicketModel>(DbPath))
                {
                    foreach (var rel in db.Query(
                        "SELECT \"FilePath\" FROM \"TicketModel\";",
                        reader => reader.IsDBNull(0) ? null : reader.GetString(0)))
                    {
                        if (string.IsNullOrWhiteSpace(rel)) continue;
                        referenced.Add(System.IO.Path.GetFileName(rel.Replace('/', System.IO.Path.DirectorySeparatorChar)));
                    }
                }

                foreach (var full in System.IO.Directory.GetFiles(TicketFolderFullPath))
                {
                    string name = System.IO.Path.GetFileName(full);
                    if (referenced.Contains(name)) continue;          // 仍被引用，保留
                    if (!LooksLikeTicketImageFile(name)) continue;    // 非本程序生成的图片，保留
                    System.IO.File.Delete(full);
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"清理无主票据文件失败: {ex.Message}");
            }
        }

        // “保存”：把本次编辑结果落库并写文件（旧票据按编辑后列表重建，新增图片写盘）。
        private void BtnSaveTicket_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;

            try
            {
                System.IO.Directory.CreateDirectory(TicketFolderFullPath);
                string dateYmd = ResolveTicketDate();
                string dateIso = dateYmd.Insert(6, "-").Insert(4, "-"); // yyyyMMdd -> yyyy-MM-dd

                // 简化且保证一致：删除该记录原有票据数据（文件稍后清），按当前暂存列表整体重建。
                var oldTickets = GetTicketsByHistoryId(_currentDetailRecord.Id);
                var oldFiles = oldTickets.Select(t => t.FilePath).ToList();

                using var db = new DatabaseHelper<TicketModel>(DbPath);
                db.ExecuteNonQuery("DELETE FROM \"TicketModel\" WHERE \"HistoryId\" = $hid;",
                    ("$hid", _currentDetailRecord.Id));

                var newRelPaths = new List<string>();
                string costText = FormatTicketCostText(_currentDetailRecord.CostMoney);   // 文件名里的“XX元”取购买金额
                int nextSeq = 1;       // 下一个待分配的序号，默认从 01 开始
                for (int i = 0; i < _ticketEditImages.Count; i++)
                {
                    Image img = _ticketEditImages[i];
                    if (img == null) continue;

                    var (baseName, seq) = AllocateTicketFileName(dateYmd, costText, nextSeq);
                    nextSeq = seq;
                    // 编码与写盘都在 SaveTicketImage 内完成，返回带后缀的实际文件名。
                    string fileName = SaveTicketImage(img, baseName);

                    string rel = BuildTicketRelativePath(fileName);
                    newRelPaths.Add(rel);

                    var ticket = new TicketModel
                    {
                        HistoryId = _currentDetailRecord.Id,
                        FilePath = rel,
                        TicketDate = dateIso,
                        SavedTime = System.DateTime.Now
                    };
                    db.Add(ticket);
                }

                // 删除本次编辑后不再引用的旧文件（仍被新列表引用的保留）。
                foreach (var oldRel in oldFiles)
                {
                    if (!newRelPaths.Contains(oldRel, StringComparer.OrdinalIgnoreCase))
                    {
                        TryDeleteTicketFile(oldRel);
                    }
                }

                // 退出编辑态并以查看态展示最新结果，自动勾选“票据”复选框。
                CleanupOrphanTicketFiles();      // 顺手清掉旧命名遗留的无主文件
                LoadTicketsForRecord(_currentDetailRecord);
                ExitTicketEditUi(resetCheckbox: false);
                SetTicketCheckboxChecked(true);
                ShowTicketView();

                // 【新增】保存后同步“票据”徽章：更新缓存集合，并就地刷新左侧该行（不整表重建，避免闪烁）。
                if (_historyIdsWithTickets != null)
                {
                    if (newRelPaths.Count > 0) _historyIdsWithTickets.Add(_currentDetailRecord.Id);
                    else _historyIdsWithTickets.Remove(_currentDetailRecord.Id);
                }
                if (recordsListPanel != null && recordsListPanel.Visible) UpdateRecordRowInPlace(_currentDetailRecord);
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"保存票据失败: {ex.Message}", "错误");
            }
        }

        // 把一张票据图片压缩写盘，返回实际文件名（含后缀）。
        // 做法：先按最长边上限等比缩小、并合成白底 24 位位图，再分别用 JPEG(质量 85) 与 PNG 编码，
        // 取体积更小的一种落盘 —— 拍照/带噪点类内容 JPEG 通常远小于 PNG，纯净白底图则 PNG 更小，
        // 因此无论票据来自哪种来源，保存后的体积都不会比原来更大。
        private static string SaveTicketImage(Image img, string baseName)
        {
            using var prepared = PrepareTicketBitmap(img);

            byte[] asJpeg = EncodeTicketBytes(prepared, System.Drawing.Imaging.ImageFormat.Jpeg, TicketJpegQuality);
            byte[] asPng = EncodeTicketBytes(prepared, System.Drawing.Imaging.ImageFormat.Png, 0);

            bool useJpeg = asJpeg.Length <= asPng.Length;
            string fileName = baseName + (useJpeg ? ".jpg" : ".png");
            string full = System.IO.Path.Combine(TicketFolderFullPath, fileName);
            System.IO.File.WriteAllBytes(full, useJpeg ? asJpeg : asPng);
            return fileName;
        }

        // 把位图编码成字节数组；format 为 JPEG 时按 jpegQuality 指定质量。
        private static byte[] EncodeTicketBytes(Bitmap bmp, System.Drawing.Imaging.ImageFormat format, long jpegQuality)
        {
            using var ms = new System.IO.MemoryStream();
            var encoder = format == System.Drawing.Imaging.ImageFormat.Jpeg ? TicketJpegEncoder : null;
            if (encoder != null)
            {
                using var ep = new System.Drawing.Imaging.EncoderParameters(1);
                ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, jpegQuality);
                bmp.Save(ms, encoder, ep);
            }
            else
            {
                bmp.Save(ms, format);
            }
            return ms.ToArray();
        }

        // 系统的 JPEG 编码器（用于按质量参数编码）；取不到时返回 null。
        private static System.Drawing.Imaging.ImageCodecInfo TicketJpegEncoder
        {
            get
            {
                foreach (var codec in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders())
                {
                    if (codec.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid) return codec;
                }
                return null;
            }
        }

        // 把源图等比缩放到最长边不超过 TicketMaxEdge，并绘制到白底 24 位位图上。
        // 合成白底是为了防止带透明通道的截图（RGBA）在 JPEG 中把透明像素编成黑块。
        private static Bitmap PrepareTicketBitmap(Image img)
        {
            int srcW = img.Width;
            int srcH = img.Height;
            int maxEdge = Math.Max(srcW, srcH);

            double scale = maxEdge > TicketMaxEdge ? (double)TicketMaxEdge / maxEdge : 1.0;
            int w = Math.Max(1, (int)Math.Round(srcW * scale));
            int h = Math.Max(1, (int)Math.Round(srcH * scale));

            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                using var attrs = new System.Drawing.Imaging.ImageAttributes();
                attrs.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                g.DrawImage(img, new Rectangle(0, 0, w, h), 0, 0, srcW, srcH, GraphicsUnit.Pixel, attrs);
            }
            return bmp;
        }

        // “取消”：放弃未保存改动，从数据库重新读取票据，退回查看态（复选框取消勾选、显示明细）。
        private void BtnCancelTicket_Click(object sender, EventArgs e)
        {
            if (_currentDetailRecord == null) return;
            LoadTicketsForRecord(_currentDetailRecord);
            ExitTicketEditUi(resetCheckbox: true);
            ShowDetailCardsView();
        }

        // “删除”：删除当前正在查看的这一张票据（编辑态先从暂存列表移除，保存后才真正落库删文件）。
        private void BtnDeleteTicket_Click(object sender, EventArgs e)
        {
            if (!_isEditingTicket) return;
            if (_ticketEditIndex < 0 || _ticketEditIndex >= _ticketEditImages.Count)
            {
                MessageBox.Show("当前没有可删除的票据图片。", "提示");
                return;
            }

            var ok = MessageBox.Show("确定删除当前这张票据图片吗？\n点击“保存”后才会真正删除文件。",
                "确认删除票据", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;

            // 新增未保存的图片直接释放；已保存的旧图片在“保存”时统一按引用情况删文件。
            if (_ticketEditIsNew[_ticketEditIndex] && _ticketEditImages[_ticketEditIndex] != null)
            {
                _ticketEditImages[_ticketEditIndex].Dispose();
            }
            _ticketEditImages.RemoveAt(_ticketEditIndex);
            _ticketEditIsNew.RemoveAt(_ticketEditIndex);
            _ticketEditPaths.RemoveAt(_ticketEditIndex);   // 【新增】路径同步移除，保证三者下标始终对齐

            if (_ticketEditImages.Count == 0) _ticketEditIndex = -1;
            else if (_ticketEditIndex >= _ticketEditImages.Count) _ticketEditIndex = _ticketEditImages.Count - 1;
            RenderTicketEdit();
        }

        // 退出票据编辑态：恢复顶部按钮、释放编辑暂存、复位复选框可用性。
        private void ExitTicketEditUi(bool resetCheckbox)
        {
            _isEditingTicket = false;

            _btnSaveTicket.Visible = false;
            _btnCancelTicket.Visible = false;
            _btnDeleteTicket.Visible = false;
            _ticketEditBar.Visible = false;

            // 查看态恢复顶部按钮（仅当当前不是明细编辑态，避免覆盖明细编辑按钮状态）。
            if (!_isEditingRecord)
            {
                btnEditRecord.Visible = true;
                _btnEditTicket.Visible = true;
                btnSaveRecord.Visible = false;
                btnCancelRecord.Visible = false;
                btnDeleteRecord.Visible = true;
                btnDeleteRecord.Enabled = true;
                btnDeleteRecord.BackColor = Color.Firebrick;

                // 【新增】恢复被隐藏的“◀ / ▶”记录切换箭头（明细编辑态下箭头保持可见但置灰，不在此处理）。
                _btnPrevRecord.Visible = true;
                _btnNextRecord.Visible = true;
            }

            // 释放编辑暂存的新增图片；已保存票据的图片引用同样释放（查看态会重新从磁盘加载）。
            foreach (var img in _ticketEditImages) img?.Dispose();
            _ticketEditImages.Clear();
            _ticketEditIsNew.Clear();
            _ticketEditPaths.Clear();        // 【新增】退出编辑态一并清空路径缓存
            _ticketEditIndex = -1;

            UpdateTicketCheckboxEnabled();
            if (resetCheckbox) SetTicketCheckboxChecked(false);
            SyncScoreSubscription();

            // 【新增】退出票据编辑态后按当前位置恢复两个导航箭头的可用状态。
            UpdateRecordNavButtons();
        }

        // 编辑态翻页（与查看态区分，操作暂存列表）。
        private void NavigateTicketEdit(int delta)
        {
            if (_ticketEditImages.Count == 0) return;
            _ticketEditIndex = (_ticketEditIndex + delta + _ticketEditImages.Count) % _ticketEditImages.Count;
            RenderTicketEdit();
        }

        // 【新增】票据面板快捷键：Ctrl+V 粘贴图片；左/右方向键翻页（仅明细面板可见且票据视图激活时）。
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (recordDetailPanel != null && recordDetailPanel.Visible && _ticketViewPanel != null && _ticketViewPanel.Visible)
            {
                if (keyData == (Keys.Control | Keys.V))
                {
                    if (_isEditingTicket)
                    {
                        PasteTicketImageFromClipboard();
                        return true;
                    }
                }
                else if (keyData == Keys.Left)
                {
                    if (_isEditingTicket) NavigateTicketEdit(-1);
                    else NavigateTicket(-1);
                    return true;
                }
                else if (keyData == Keys.Right)
                {
                    if (_isEditingTicket) NavigateTicketEdit(1);
                    else NavigateTicket(1);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        #endregion


        // 按需同步比分订阅（统一入口）：条件满足才订阅（订阅后立即取一轮），否则注销；订阅数为 0 时不发任何请求。
        /// <summary>
        /// 按需同步比分订阅（统一入口），取代原先“每 1 分钟盲轮询整日列表”的定时器：
        /// 满足条件才订阅，不满足即注销；闲置（切页/完赛/编辑态）时零请求、零占用。
        /// </summary>
        /// <param name="fetchImmediately">
        /// 兼容既有调用点保留的参数：订阅中心在 Subscribe 后本身会立即取一轮，故此处不再单独触发。
        /// </param>
        private void SyncScoreSubscription(bool fetchImmediately = false)
        {
            if (!ShouldAutoFetchScores())
            {
                _scoreHub.Unsubscribe();
                return;
            }

            _scoreHub.Subscribe(
                _currentDetailRecord.Id,
                ComputeScoreWindowStart(_currentDetailRecord),
                ComputeScoreWindowEnd(_currentDetailRecord),
                BuildScoreSubscriptionItems(_currentDetailRecord));
        }

        // 订阅时段起点：记录中各场最早开球时刻向前 5 分钟；无法解析开球时刻则退回兜底时段。
        private static DateTime ComputeScoreWindowStart(HistoryModel record)
        {
            DateTime? earliest = GetEarliestKickoff(record);
            if (earliest.HasValue) return earliest.Value.AddMinutes(-ScoreWindowLeadMinutes);
            return GetRecordBaseDate(record).AddHours(ScoreWindowFallbackStartHour);
        }

        // 订阅时段终点：记录中各场最晚开球时刻向后 135 分钟（覆盖下半场与补时）；无法解析则退回兜底时段。
        private static DateTime ComputeScoreWindowEnd(HistoryModel record)
        {
            DateTime? latest = GetLatestKickoff(record);
            if (latest.HasValue) return latest.Value.AddMinutes(ScoreWindowTailMinutes);
            return GetRecordBaseDate(record).AddHours(ScoreWindowFallbackStartHour).Add(ScoreWindowFallbackSpan);
        }

        // 记录中最早的开球时刻：任一解析失败只忽略该场。
        private static DateTime? GetEarliestKickoff(HistoryModel record)
        {
            DateTime? best = null;
            if (record?.matchModels == null) return null;
            foreach (var m in record.matchModels)
            {
                DateTime? k = ParseKickoff(m);
                if (k.HasValue && (!best.HasValue || k.Value < best.Value)) best = k;
            }
            return best;
        }

        // 记录中最晚的开球时刻：任一解析失败只忽略该场。
        private static DateTime? GetLatestKickoff(HistoryModel record)
        {
            DateTime? best = null;
            if (record?.matchModels == null) return null;
            foreach (var m in record.matchModels)
            {
                DateTime? k = ParseKickoff(m);
                if (k.HasValue && (!best.HasValue || k.Value > best.Value)) best = k;
            }
            return best;
        }

        // 解析单场开球时刻：日期串自带时分则直接采用，否则取 MatchTime（形如 "22:00"）；两者都无返回 null。
        private static DateTime? ParseKickoff(MatchModel m)
        {
            if (m == null) return null;

            DateTime parsed;
            if (!TryParseMatchDate(m.MatchDate, out parsed)) return null;

            // 日期串本身已含时分（如 "2025-12-13T20:00"），直接采用
            if (parsed.TimeOfDay > TimeSpan.Zero) return parsed;

            string t = (m.MatchTime ?? string.Empty).Trim();
            if (t.Length == 0) return null;

            TimeSpan ts;
            if (!TimeSpan.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out ts)) return null;
            if (ts < TimeSpan.Zero || ts >= TimeSpan.FromHours(48)) return null;   // 非法的“时刻”值一律忽略
            return parsed.Date.Add(ts);
        }

        // 解析比赛日期：兼容 "2025-12-13"、"2025/12/13"、"2025-12-13 20:00" 等写法。
        private static bool TryParseMatchDate(string raw, out DateTime date)
        {
            date = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return DateTime.TryParse(
                raw.Trim().Replace('/', '-'),
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out date);
        }

        // 兜底基准日：记录内任一可解析的比赛日期；都不可解析则退回记录的保存日。
        private static DateTime GetRecordBaseDate(HistoryModel record)
        {
            if (record?.matchModels != null)
            {
                foreach (var m in record.matchModels)
                {
                    DateTime d;
                    if (TryParseMatchDate(m.MatchDate, out d)) return d.Date;
                }
            }
            if (record != null) return record.SavedTime.Date;
            return DateTime.Today;
        }

        // 构建订阅项：把记录内场次转成“日期 + 主客队名”，同一场只订阅一次。
        private static List<ScoreSubscriptionItem> BuildScoreSubscriptionItems(HistoryModel record)
        {
            var list = new List<ScoreSubscriptionItem>();
            if (record?.matchModels == null) return list;

            foreach (var m in record.matchModels)
            {
                DateTime d;
                if (!TryParseMatchDate(m.MatchDate, out d)) continue;

                string dateKey = d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                string home = m.HomeTeamName ?? string.Empty;
                string away = m.AwayTeamName ?? string.Empty;
                if (list.Any(x => x.Date == dateKey && x.Home == home && x.Away == away)) continue;

                list.Add(new ScoreSubscriptionItem { Date = dateKey, Home = home, Away = away });
            }
            return list;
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
            if (_isEditingTicket) return false;                                          // 编辑票据时不自动获取，避免汇总栏重建
            if (_currentDetailRecord == null) return false;                              // 当前没有选中的记录
            if (!IsRecordsOrRx9PageVisible()) return false;                              // 左侧已切离“选号记录/任选9场”页面
            if (recordDetailPanel == null || !recordDetailPanel.Visible) return false;   // 右侧明细界面未显示
            if (!IsRecordInProgress(_currentDetailRecord)) return false;                 // 只处理“进行中”的记录
            return true;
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

        // 进程文本归一化：纯数字分钟数补撇号（与既有比分获取口径一致），其它原样返回。
        private static string NormalizePeriodText(string period)
        {
            if (string.IsNullOrEmpty(period)) return string.Empty;
            int minutes;
            if (int.TryParse(period, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minutes) && minutes >= 0)
                return minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\u2032";
            return period;
        }

        // 比分变化后的统一收尾：按“全部场次完赛才结算”的口径计提奖金、写库、刷新右侧明细与左侧列表。
        /// <summary>
        /// 比分变化后的统一收尾：结算奖金（仅全部完赛才计提）、保存到数据库，并就地刷新右侧明细与左侧列表。
        /// “选取记录后首轮取分”与“订阅回调”两条路径共用，保证结算口径完全一致。
        /// </summary>
        private void ApplyScoresAndSettle(HistoryModel target)
        {
            if (target == null) return;

            // 【口径一致】仅当所有场次都已“完赛”（有比分且进程为完场/完赛）才结算奖金。
            if (IsRecordFinished(target))
            {
                // 任选9场为浮动奖、以开奖公告为准，这里不写虚构金额；竞彩按固定赔率精算。
                decimal prize = target.IsRx9
                    ? 0m
                    : BetCalculator.CalculateExactPrize(recordDetailCardsFlow.Controls.OfType<MatchCardControl>().ToList(), target.CurrentPassType, target.CurrentMultiplier);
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

            // 左侧列表若可见，做“就地刷新”：只替换发生变化的这一行并重算统计栏，避免整表重建导致闪烁
            UpdateRecordRowInPlace(target);
        }

        // 订阅回调（可能来自后台线程）：把变化比分按主客队名写回模型，再回到 UI 线程结算与刷新。
        /// <summary>
        /// 订阅中心回调：仅在比分或进程确实发生变化时被调用。
        /// 回调可能来自后台线程，统一通过 BeginInvoke 回到 UI 线程后再写模型与刷新界面；
        /// 若期间用户已切走记录或进入编辑态，则直接丢弃本轮变化。
        /// </summary>
        private void OnScoreBatch(ScoreBatch batch)
        {
            if (batch == null || batch.Items == null || batch.Items.Count == 0) return;
            if (!IsHandleCreated) return;

            BeginInvoke(new Action(() =>
            {
                HistoryModel target = _currentDetailRecord;
                if (target == null || target.Id != batch.HistoryId) return;          // 已切到别的记录
                if (_isEditingRecord || _isEditingTicket) return;                     // 编辑态不自动回填
                if (recordDetailPanel == null || !recordDetailPanel.Visible) return;  // 明细界面未显示

                // 按“主客队名”匹配写回（只改比分与进程，其余字段不动）
                bool changed = false;
                foreach (var item in batch.Items)
                {
                    var m = target.matchModels?.FirstOrDefault(x =>
                    {
                        bool homeOk = MatchDataService.IsTeamNameMatch(item.Home, x.HomeTeamName ?? string.Empty)
                                   || MatchDataService.IsTeamNameMatch(item.Home, x.HomeTeamAbbName ?? string.Empty);
                        bool awayOk = MatchDataService.IsTeamNameMatch(item.Away, x.AwayTeamName ?? string.Empty)
                                   || MatchDataService.IsTeamNameMatch(item.Away, x.AwayTeamAbbName ?? string.Empty);
                        return homeOk && awayOk;
                    });
                    if (m == null) continue;

                    string period = NormalizePeriodText(item.Period);
                    if (m.HomeScore != item.HomeScore || m.AwayScore != item.AwayScore || (m.Period ?? string.Empty) != period)
                    {
                        m.HomeScore = item.HomeScore;
                        m.AwayScore = item.AwayScore;
                        m.Period = period;
                        changed = true;
                    }
                }
                if (!changed) return;

                ApplyScoresAndSettle(target);

                // 记录已完赛（或明细不再显示）后不再需要订阅，及时注销释放
                if (!ShouldAutoFetchScores()) _scoreHub.Unsubscribe();
            }));
        }

        // “选号记录”页面首轮取分：在等待层下同步取一次当前记录的比分（仅“进行中”的记录需要）。
        /// <summary>
        /// “选号记录”页面的首轮取分：保留一次同步取分，用于等待层期间先把最新比分取回；
        /// 之后的实时更新由订阅中心按场负责。
        /// </summary>
        private async Task FetchScoresOnceForRecordsAsync()
        {
            if (!ShouldAutoFetchScores()) return;

            HistoryModel target = _currentDetailRecord;
            if (target == null) return;

            try
            {
                // 取分前的比分快照，用于判断本次是否取到新数据
                var before = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList();

                // 首轮取分强制拉最新数据（不使用本地当日缓存）
                await MatchDataService.FetchScoresForCurrentRecordAsync(target, _teamAliasCache, useCache: false);

                if (_currentDetailRecord != target) return;

                // 比分与进程都没有变化时无需保存与刷新
                var after = target.matchModels.Select(m => (m.HomeScore, m.AwayScore, m.Period)).ToList();
                if (before.SequenceEqual(after)) return;

                ApplyScoresAndSettle(target);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"首轮获取比分失败: {ex.Message}");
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
                            ? $"{group.Date.Value:yyyy-MM-dd} {weekDayStr}"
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

                            // 【新增】分批让出消息循环：数百张卡片是同步创建的，若一口气建完，
                            // UI 线程会长时间无暇处理定时器消息，等待层的滚动动画就会停摆；
                            // 每创建若干张让出一拍，动画即可全程连贯（对总耗时的影响可忽略）。
                            // 此时列表被等待层完全遮挡，让出消息循环不会造成可见的布局跳动。
                            if (_allCards.Count % CardsPerYield == 0) await Task.Yield();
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
                string dateStr = FormatMatchDateCn(match.MatchDate); // 格式如：2025年12月04日 周五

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
