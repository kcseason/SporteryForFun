namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    // 【新增】引入该命名空间以使用 Browsable / DesignerSerializationVisibility 特性，
    // 用于阻止 WinForms 设计器序列化委托类型的公共属性（见下方 BeforeAddSelection）。
    using System.ComponentModel;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Windows.Forms;

    // 单场比赛卡片：展示编号/联赛/时间、球队排名与比分、胜平负与让球赔率，并支持只读模式（历史明细用）。
    /// <summary>
    /// 比赛卡片控件。用于显示单场比赛的赔率、比分输入以及选中状态。
    /// 支持只读模式（用于查看历史记录明细）。
    /// </summary>
    public class MatchCardControl : UserControl
    {
        #region 1. 属性、事件与字段

        // 本卡片对应的比赛数据模型。
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MatchModel MatchData { get; set; }
        // 是否为只读模式（历史记录明细中不允许改赔率选择）。
        public bool IsReadOnly { get; private set; }

        // 当前是否允许编辑比分（决定显示输入框还是只读文本）。
        private bool _isScoreEditable = false; // 标记当前是否允许修改比分
        // UI 更新中标记：代码写值时抑制 TextChanged 联动，防止递归触发。
        private bool _isUpdatingUI = false;    // 防止代码触发 TextChanged 导致的死循环

        // 事件定义
        // 点击“分析”时触发，携带本场数据。
        public event EventHandler<MatchModel> OnMatchClicked;       // 点击“分析”事件
        // 赔率选中状态改变时触发，供主窗体刷新底部统计。
        public event EventHandler<MatchModel> OnSelectionChanged;   // 赔率选择改变事件
        // 点击“资讯”时触发。
        public event EventHandler<MatchModel> OnInfoClicked;        // 点击“资讯”事件
        // 比分输入变化时触发，携带本卡片。
        public event Action<MatchCardControl> OnScoreChanged;       // 比分改变事件
        // 【新增】“新增选中”前的校验回调：当本卡片由“未选中任意结果”变为“选中”时调用。
        // 返回 true 允许选中、false 阻止本次选中（由主窗体实现“最多可选 N 场”等限制）。
        // 参数为触发本次判断的卡片自身；为 null 时不作限制。
        // 【修复】该属性为“选号前校验回调”，仅供主窗体在运行时用代码赋值，不需要出现在设计器里。
        // 由于 Func<MatchCardControl, bool> 是委托类型，WinForms 设计器无法为其生成序列化代码，
        // 若不加以下两个特性，打开窗体设计器时会报：
        // “属性 BeforeAddSelection 没有为其属性内容配置代码序列化”。
        //   Browsable(false)                       —— 不在设计器属性窗口显示；
        //   DesignerSerializationVisibility.Hidden —— 禁止设计器对属性内容做代码序列化。
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<MatchCardControl, bool> BeforeAddSelection { get; set; }

        // 【新增】明细编辑态下，点击“删除”按钮时触发，由主窗体删除本场卡片及其比赛数据。
        public event EventHandler<MatchModel> OnDeleteMatch;
        // 【新增】明细编辑态下，时间/让球/赔率任一被修改时触发，主窗体据此即时重算理论奖与当前奖金。
        public event Action<MatchCardControl> OnDetailEdited;

        // 【新增】明细记录是否处于编辑态（区别于 IsReadOnly：明细卡片始终只读选择，但编辑态可改时间/让球/赔率/删除）。
        private bool _isDetailEditable = false;
        // 【新增】明细编辑态的覆盖输入框：比赛时间（父容器为 leftPanel）、让球数（父容器为让球单元格）。
        private TextBox _txtEditTime, _txtEditGoalLine;
        // 【新增】明细编辑态覆盖在 6 个赔率值上的输入框，顺序与 6 个赔率面板一一对应。
        // 每个框直接加入对应赔率格子的 innerLayout（右列），用 Dock=Right 定位，避免跨容器坐标换算。
        private readonly List<TextBox> _editOddsBoxes = new List<TextBox>();
        // 【新增】记录每个赔率编辑框所在的 innerLayout（赔率格右列表格），退出编辑时把 Label 放回原格。
        private readonly Dictionary<string, TableLayoutPanel> _boxParent = new Dictionary<string, TableLayoutPanel>();
        // 【新增】明细编辑态显示在让球行最右侧（赔率表格右缘外）的删除按钮；父容器为 bodyPanel。
        private RoundedButton _btnDeleteMatch;
        // 【新增】标记当前正在用代码给编辑框赋值，抑制 TextChanged 联动，避免初始化/刷新时误触发重算。
        private bool _isLoadingEditValues = false;
        // 【新增】让球圆圈所在单元格缓存（编辑态在其上覆盖输入框，并临时隐藏圆圈）。
        private Panel _pnlGoalCell;
        // 【新增】编辑态是否隐藏让球圆圈绘制（输入框接管显示），单元格本身仍可见。
        private bool _goalCircleHidden = false;
        // 【新增】承载赔率表格与（只读模式下）操作按钮的主体面板缓存；删除按钮按其右缘定位。
        private Panel _bodyPanel;
        // 【新增】赔率表格容器缓存（宽 520）；删除按钮放在它右缘之外。
        private Panel _tableContainer;

        // --- 控件引用缓存 (优化点：避免使用 Controls.Find 导致性能低下) ---
        // 编号/联赛/时间标签缓存（避免用 Controls.Find 查找）。
        private Label _lblMatchNum, _lblLeague, _lblTime;
        // 球队信息区（排名、队名、比分/进程）容器。
        private Panel _pnlTeams;
        // 球队区各元素标签缓存（主队排名/主队名/VS/比分/冒号/客队名/客队排名）。
        private Label _lblHomeRank, _lblHomeTeam, _lblVs, _lblScoreDisplay, _lblColon, _lblAwayTeam, _lblAwayRank;
        // 比赛进程标签（如 "43′"、"中场"）。
        private Label _lblPeriod; // 【新增】比赛状态（如：完赛、中场、未开始等）
        // 进程显示文本；空串表示隐藏（由主窗体 SetPeriodText 按“是否进行中”驱动）。
        private string _periodText = string.Empty; // 由主窗体按记录是否进行中设置；为空则不显示进程
        // 主/客队比分输入框。
        private TextBox _txtHomeScore, _txtAwayScore;

        // 胜平负三个选项面板。
        private Panel _pnlHadWin, _pnlHadDraw, _pnlHadLose;
        // 让球胜平负三个选项面板。
        private Panel _pnlHhadWin, _pnlHhadDraw, _pnlHhadLose;

        // --- 字体缓存 (优化点：避免高频 new Font 导致 GDI 句柄泄漏) ---
        // 常规文本字体缓存。
        private readonly Font _textFont = UiFonts.Get("微软雅黑", 10F);
        // 赔率字体缓存。
        private readonly Font _oddsFont = UiFonts.Get("微软雅黑", 11F);
        // 赔率加粗字体缓存（选中态）。
        private readonly Font _oddsFontBold = new Font("微软雅黑", 11F, FontStyle.Bold);
        // 文本加粗字体缓存。
        private readonly Font _textFontBold = new Font("微软雅黑", 10F, FontStyle.Bold);

        #endregion

        // 构造：开启双缓冲防闪烁，初始化界面并绑定数据。
        public MatchCardControl(MatchModel match, bool readOnly = false)
        {
            // 【核心优化】开启双缓冲和优化绘制，防止动态加载时闪烁
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.UpdateStyles();

            this.MatchData = match;
            this.IsReadOnly = readOnly;
            _periodText = (match?.Period ?? string.Empty).Trim(); // 默认沿用数据里的进程值，主窗体可再覆盖

            InitializeUI();
            BindData();

            // 【新增】明细编辑态的覆盖控件依赖最终布局坐标，尺寸变化后重新定位一次。
            this.Resize += (s, e) => { if (_isDetailEditable) PositionEditOverlays(); };
        }

        // 设置比分是否可编辑：可编辑时显示输入框，否则显示只读文本。
        /// <summary>
        /// 设置比分是否可编辑。如果是，则显示输入框；否则显示文本。
        /// </summary>
        public void SetScoreEditable(bool editable)
        {
            _isScoreEditable = editable;
            ArrangeTeams(_pnlTeams);
        }

        // 【新增】明细记录编辑态开关：开启后允许修改比赛时间、让球数、赔率，并显示“删除”按钮；
        // 关闭后移除这些覆盖输入框与删除按钮，恢复纯只读明细。
        // 说明：明细卡片 IsReadOnly 恒为 true（不允许点选赔率），本方法在其之上额外开放“改值”能力。
        public void SetDetailEditable(bool editable)
        {
            _isDetailEditable = editable;

            // 比赛时间：编辑态在左侧 leftPanel 上、时间标签位置覆盖一个输入框，非编辑态隐藏。
            if (editable && _txtEditTime == null)
            {
                _txtEditTime = new TextBox
                {
                    Name = "txtEditTime",
                    Font = UiFonts.Get("微软雅黑", 9F),
                    BorderStyle = BorderStyle.FixedSingle,
                    // 【修改】编辑态输入框统一为系统默认底色（白底黑字），不跟随单元格底色
                    BackColor = SystemColors.Window,
                    ForeColor = SystemColors.WindowText,
                    Visible = false
                };
                _txtEditTime.TextChanged += (s, e) =>
                {
                    if (_isLoadingEditValues) return;
                    MatchData.MatchTime = _txtEditTime.Text.Trim();
                    OnDetailEdited?.Invoke(this);
                };
                // 直接放进时间标签所在的 leftPanel，避免跨容器坐标换算。
                _lblTime.Parent.Controls.Add(_txtEditTime);
            }
            if (_txtEditTime != null)
            {
                if (editable) _txtEditTime.Text = FormatTimeForEdit(MatchData.MatchTime);
                _txtEditTime.Visible = editable;
            }
            // 编辑态用输入框覆盖时间，同时隐藏底层时间文字，避免白底透字形成叠影。
            _lblTime.Visible = !editable;

            // 让球数：编辑态在让球单元格上覆盖一个输入框（圆圈同时隐藏，避免叠影）。
            if (editable && _txtEditGoalLine == null)
            {
                _txtEditGoalLine = new TextBox
                {
                    Name = "txtEditGoalLine",
                    Font = UiFonts.Get("微软雅黑", 9F),
                    TextAlign = HorizontalAlignment.Center,
                    BorderStyle = BorderStyle.FixedSingle,
                    // 【修改】编辑态输入框统一为系统默认底色（白底黑字），不跟随单元格底色
                    BackColor = SystemColors.Window,
                    ForeColor = SystemColors.WindowText,
                    Visible = false
                };
                _txtEditGoalLine.KeyPress += (s, e) =>
                {
                    // 仅允许数字、负号、加号、小数点与控制键（退格等）。
                    if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)
                        && e.KeyChar != '-' && e.KeyChar != '+' && e.KeyChar != '.')
                    {
                        e.Handled = true;
                    }
                };
                _txtEditGoalLine.TextChanged += (s, e) =>
                {
                    if (_isLoadingEditValues) return;
                    MatchData.GoalLine = _txtEditGoalLine.Text.Trim();
                    // 让球圆圈上的数字也同步（输入框移走后能看到新值）。
                    _pnlGoalCell?.Invalidate();
                    OnDetailEdited?.Invoke(this);
                };
                // 直接放进让球圆圈所在单元格，相对坐标定位。
                _pnlGoalCell?.Controls.Add(_txtEditGoalLine);
            }
            if (_txtEditGoalLine != null)
            {
                if (editable) _txtEditGoalLine.Text = MatchData.GoalLine;
                _txtEditGoalLine.Visible = editable;
            }
            if (_pnlGoalCell != null) _pnlGoalCell.Visible = true; // 单元格始终可见，仅隐藏其圆圈绘制
            _goalCircleHidden = editable;
            _pnlGoalCell?.Invalidate();

            // 6 个赔率值：首次进入编辑态时惰性创建输入框（先挂卡片根并隐藏，不参与表格布局）。
            if (editable && _editOddsBoxes.Count == 0)
            {
                CreateOddsEditBoxes();
            }
            if (editable)
            {
                // 进入编辑：把赔率数字 Label 移出格子，再把输入框移入右列独占，行高与底色保持不变。
                DetachOddsLabels();
                foreach (var box in _editOddsBoxes)
                {
                    _isLoadingEditValues = true;
                    box.Text = ReadOddsValue(box.Tag as string);
                    _isLoadingEditValues = false;
                    MoveOddsBoxToCell(box, show: true);
                }
                // 编辑态输入框统一使用系统默认底色（白底黑字），不跟随单元格底色
                ApplyEditBoxDefaultColors();
            }
            else
            {
                // 退出编辑：输入框移回卡片根隐藏，赔率 Label 放回原格。
                foreach (var box in _editOddsBoxes) MoveOddsBoxToCell(box, show: false);
                RestoreOddsLabels();
            }

            // “删除”按钮：编辑态显示在赔率表格右缘外、垂直对齐第二行（让球行）。
            EnsureDeleteButton();
            if (_btnDeleteMatch != null)
            {
                _btnDeleteMatch.Visible = editable;
                if (editable) _btnDeleteMatch.BringToFront();
            }

            if (editable)
            {
                // 依赖布局完成后再定位覆盖控件；首次构造时表格尺寸尚未就绪，延迟一拍并在布局后再定位。
                PositionEditOverlays();
                this.BeginInvoke(new Action(PositionEditOverlays));
            }
        }

        // 【新增】把比赛时间格式化为编辑框里显示的 HH:mm（无法解析时原样返回）。
        private static string FormatTimeForEdit(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            if (DateTime.TryParse(raw, out var t)) return t.ToString("HH:mm");
            var parts = raw.Split(':');
            return parts.Length >= 2 ? $"{parts[0]}:{parts[1]}" : raw;
        }

        // 【新增】按标签名读取当前赔率值（写回 MatchData 的 Had*/Hhad* 字段后用于回填编辑框）。
        private string ReadOddsValue(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "-";
            return tag switch
            {
                "lblHadWin" => MatchData.HadWin,
                "lblHadDraw" => MatchData.HadDraw,
                "lblHadLose" => MatchData.HadLose,
                "lblHhadWin" => MatchData.HhadWin,
                "lblHhadDraw" => MatchData.HhadDraw,
                "lblHhadLose" => MatchData.HhadLose,
                _ => "-"
            };
        }

        // 【新增】创建 6 个替换赔率值的编辑框。
        // 关键：赔率格 innerLayout 是 2 列(标题列+60px赔率列)的 TableLayoutPanel，同一单元格里放两个
        // 子控件会被【垂直排列】而不是重叠，因此不能把输入框与赔率 Label 同格叠放（会把行撑高）。
        // 这里让输入框创建后直接独占赔率列单元格；赔率 Label 在进入编辑态时由 SetDetailEditable
        // 临时移出单元格（DetachOddsLabel），退出编辑时再放回（RestoreOddsLabels），保证行高不变。
        private void CreateOddsEditBoxes()
        {
            string[] tags = { "lblHadWin", "lblHadDraw", "lblHadLose", "lblHhadWin", "lblHhadDraw", "lblHhadLose" };
            foreach (var tag in tags)
            {
                var box = new TextBox
                {
                    Name = "editOdds_" + tag,
                    Tag = tag,
                    Font = UiFonts.Get("微软雅黑", 10F),
                    // 右对齐并留出与原赔率文字一致的右侧空隙
                    TextAlign = HorizontalAlignment.Right,
                    // 显示实线边框（原来用 None 导致编辑框无边框）
                    BorderStyle = BorderStyle.FixedSingle,
                    Visible = false,
                    // 右边距 8：编辑框在赔率列单元格内由表格布局引擎拉伸，
                    // Margin.Right 会让它自动收缩到“赔率列宽 - 8”，与右边框隔开一点距离。
                    Margin = new Padding(0, 0, 4, 0),
                    // 不用 Dock=Fill：原生单行 TextBox 文字基线天然偏上、无法垂直居中，
                    // 改为固定高度 + 左右锚定，在单元格内垂直居中，宽度仍随格子伸缩。
                    Anchor = AnchorStyles.Left | AnchorStyles.Right
                };
                // 赔率只允许数字与小数点。
                box.KeyPress += (s, e) =>
                {
                    if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '.') e.Handled = true;
                };
                box.TextChanged += (s, e) =>
                {
                    if (_isLoadingEditValues) return;
                    WriteOddsValue(tag, box.Text.Trim());
                    // 同步赔率 Label 的显示（退出编辑后仍显示新赔率）。
                    var lbl = this.Controls.Find(tag, true).FirstOrDefault() as Label;
                    if (lbl != null) lbl.Text = string.IsNullOrWhiteSpace(box.Text) ? "-" : box.Text.Trim();
                    OnDetailEdited?.Invoke(this);
                };
                _editOddsBoxes.Add(box);

                // 创建时统一挂到卡片根并隐藏，不放进赔率表格（隐藏的 TextBox 若在表格单元格内
                // 仍可能参与行高计算）。进入编辑态时再由 MoveOddsBoxToCell 移入对应右列单元格。
                box.Visible = false;
                this.Controls.Add(box);

                // 记录该输入框对应的赔率格 innerLayout（右列宿主），供进入/退出编辑时搬运。
                var lbl = this.Controls.Find(tag, true).FirstOrDefault();
                if (lbl?.Parent is TableLayoutPanel inner)
                {
                    _boxParent[tag] = inner;
                }
            }
        }

        // 【新增】把赔率编辑框在“卡片根（隐藏暂存）”与“赔率格右列单元格（显示编辑）”之间搬运。
        private void MoveOddsBoxToCell(TextBox box, bool show)
        {
            string tag = box.Tag as string;
            if (string.IsNullOrEmpty(tag)) return;
            if (show && _boxParent.TryGetValue(tag, out var inner))
            {
                if (box.Parent != inner)
                {
                    if (box.Parent != null) box.Parent.Controls.Remove(box);
                    inner.Controls.Add(box, 1, 0);
                }
                box.Visible = true;
                LayoutOddsBox(box, inner);
                box.BringToFront();
            }
            else
            {
                box.Visible = false;
                if (box.Parent != this)
                {
                    if (box.Parent != null) box.Parent.Controls.Remove(box);
                    this.Controls.Add(box);
                }
            }
        }

        // 【新增】在赔率右列单元格内布局编辑框：固定为 TextBox 推荐高度并垂直居中，
        // 右侧留 6px 与原赔率文字的右边距对齐；宽度随单元格伸缩（配合左右锚定）。
        private void LayoutOddsBox(TextBox box, TableLayoutPanel inner)
        {
            const int rightGap = 8;
            // inner 是“标题列(100%) + 赔率列(绝对宽)”的两列布局，编辑框独占赔率列(第 1 列)。
            // 必须取赔率列自身的宽度与左缘，直接用 inner 总宽会把标题列也算进去。
            int col = box.Parent == inner ? inner.GetColumn(box) : 1;
            if (col < 0) col = 1;
            int[] widths = inner.GetColumnWidths();
            int cellW = (widths != null && col < widths.Length) ? widths[col] : 78;
            int cellLeft = 0;
            for (int i = 0; i < col && i < widths.Length; i++) cellLeft += widths[i];
            int cellH = inner.ClientSize.Height > 0 ? inner.ClientSize.Height : inner.Height;
            int h = box.PreferredHeight > 0 ? box.PreferredHeight : 20;
            box.Left = cellLeft;
            box.Width = Math.Max(20, cellW - rightGap);
            box.Top = Math.Max(0, (cellH - h) / 2);
            box.Height = h;
        }

        // 【新增】进入编辑态：把 6 个赔率 Label 从各自表格单元格移出并暂存，让编辑框独占赔率列。
        // 移出后由 SetDetailEditable 统一显示输入框，从而保留“胜/平/负”标题、行高与选中底色不变。
        private void DetachOddsLabels()
        {
            foreach (var box in _editOddsBoxes)
            {
                string tag = box.Tag as string;
                if (string.IsNullOrEmpty(tag)) continue;
                if (!_boxParent.TryGetValue(tag, out var inner) || inner == null) continue;
                var lbl = this.Controls.Find(tag, true).FirstOrDefault() as Label;
                if (lbl == null) continue;
                // 仅从表格单元格移除，控件实例保留并挂到卡片根隐藏，退出时原样放回右列(1,0)
                if (lbl.Parent != null) lbl.Parent.Controls.Remove(lbl);
                lbl.Visible = false;
                this.Controls.Add(lbl);
            }
        }

        // 【新增】退出编辑态：把赔率 Label 放回原单元格右列，并隐藏编辑框，恢复纯只读明细。
        private void RestoreOddsLabels()
        {
            foreach (var box in _editOddsBoxes)
            {
                string tag = box.Tag as string;
                if (string.IsNullOrEmpty(tag)) continue;
                box.Visible = false;
                if (!(_boxParent.TryGetValue(tag, out var inner)) || inner == null) continue;
                var lbl = this.Controls.Find(tag, true).FirstOrDefault() as Label;
                if (lbl == null) continue;
                // 从暂存父容器（卡片根）取下，放回 innerLayout 右列(1,0)
                if (lbl.Parent != null) lbl.Parent.Controls.Remove(lbl);
                inner.Controls.Add(lbl, 1, 0);
                lbl.Visible = true;
            }
            // 注意：不清空 _boxParent，供后续再次进入/退出编辑复用
        }

        // 【修改】编辑态下所有可编辑输入框统一使用系统默认底色（白底黑字），
        // 不再跟随单元格的选中红底 / 置灰底色。退出编辑（保存或取消）后输入框被移走、
        // 赔率 Label 放回原格，底色自然恢复为原来的单元格背景色。
        private void ApplyEditBoxDefaultColors()
        {
            foreach (var box in _editOddsBoxes)
            {
                box.BackColor = SystemColors.Window;
                box.ForeColor = SystemColors.WindowText;
            }
            if (_txtEditTime != null)
            {
                _txtEditTime.BackColor = SystemColors.Window;
                _txtEditTime.ForeColor = SystemColors.WindowText;
            }
            if (_txtEditGoalLine != null)
            {
                _txtEditGoalLine.BackColor = SystemColors.Window;
                _txtEditGoalLine.ForeColor = SystemColors.WindowText;
            }
        }

        // 【新增】把编辑后的赔率写回 MatchData 对应字段。
        private void WriteOddsValue(string tag, string value)
        {
            string v = string.IsNullOrWhiteSpace(value) ? "-" : value;
            switch (tag)
            {
                case "lblHadWin": MatchData.HadWin = v; break;
                case "lblHadDraw": MatchData.HadDraw = v; break;
                case "lblHadLose": MatchData.HadLose = v; break;
                case "lblHhadWin": MatchData.HhadWin = v; break;
                case "lblHhadDraw": MatchData.HhadDraw = v; break;
                case "lblHhadLose": MatchData.HhadLose = v; break;
            }
        }

        // 【新增】惰性创建“删除本场”按钮（挂到主体面板，位于赔率表格右缘外、对齐让球行）。
        private void EnsureDeleteButton()
        {
            if (_btnDeleteMatch != null) return;
            _btnDeleteMatch = new RoundedButton
            {
                Text = "删除",
                Font = UiFonts.Get("微软雅黑", 9F),
                ForeColor = Color.White,
                BackColor = Color.Firebrick,
                Cursor = Cursors.Hand,
                Visible = false
            };
            _btnDeleteMatch.FlatAppearance.BorderSize = 0;
            _btnDeleteMatch.Click += (s, e) => OnDeleteMatch?.Invoke(this, MatchData);
            // 挂到 bodyPanel：它与赔率表格(tableContainer)是同一坐标系兄弟控件，右缘外约 70px 空隙可容纳。
            _bodyPanel.Controls.Add(_btnDeleteMatch);
            _btnDeleteMatch.BringToFront();
        }

        // 【新增】设置时间框、让球框、删除按钮的位置与大小。
        // 赔率输入框已通过 Dock=Fill 放进各自格子，随表格自动伸缩，无需在此定位。
        private void PositionEditOverlays()
        {
            if (!_isDetailEditable) return;

            // 时间输入框：父容器即时间标签所在的 leftPanel，按标签相对坐标贴合覆盖。
            if (_txtEditTime != null && _lblTime != null && _txtEditTime.Parent == _lblTime.Parent)
            {
                _txtEditTime.Location = new Point(_lblTime.Left - 2, _lblTime.Top - 2);
                _txtEditTime.Size = new Size(60, 24);
            }

            // 让球输入框：父容器即让球单元格，居中覆盖。
            if (_txtEditGoalLine != null && _pnlGoalCell != null && _txtEditGoalLine.Parent == _pnlGoalCell)
            {
                int w = Math.Min(32, _pnlGoalCell.Width - 4);
                int h = 22;
                _txtEditGoalLine.Location = new Point((_pnlGoalCell.Width - w) / 2, (_pnlGoalCell.Height - h) / 2);
                _txtEditGoalLine.Size = new Size(w, h);
                _txtEditGoalLine.BringToFront();
            }

            // 删除按钮：放在赔率表格右缘之外，垂直对齐第二行（让球行）。
            // 明细只读时 bodyPanel 内只有 tableContainer(Dock=Left,宽520)，其右侧到卡片边约 70px。
            if (_btnDeleteMatch != null && _tableContainer != null)
            {
                int rowH = _bodyPanel.Height / 2;
                _btnDeleteMatch.Location = new Point(_tableContainer.Bounds.Right + 3, rowH + 2);
                _btnDeleteMatch.Size = new Size(58, rowH - 4);
                _btnDeleteMatch.BringToFront();
            }

            // 赔率编辑框：行高可能随卡片高度变化，重新垂直居中（宽度由左右锚定自动伸缩）。
            foreach (var box in _editOddsBoxes)
            {
                if (box.Visible && box.Parent is TableLayoutPanel oddsInner)
                {
                    LayoutOddsBox(box, oddsInner);
                }
            }
        }

        // 设置比赛进程文本；由主窗体按“记录是否进行中”传入，空串即隐藏。
        /// <summary>
        /// 设置要显示的比赛进程文本（如 42′ 、中场、完赛）。
        /// 由主窗体按“记录是否进行中”决定：进行中传入进程文本即显示，
        /// 已中奖 / 未中奖等其余状态传入空串即隐藏。
        /// </summary>
        public void SetPeriodText(string period)
        {
            _periodText = (period ?? string.Empty).Trim();
            ArrangeTeams(_pnlTeams);
        }

        // 依据最新数据刷新界面（比分文本、布局与未中赔率的置灰），并避免触发联动事件。
        /// <summary>
        /// 刷新卡片的界面数据（用于比分拉取下来后，更新UI文本框显示）
        /// </summary>
        public void RefreshData()
        {
            // 借助 _isUpdatingUI 防止触发 TextChanged 联动
            _isUpdatingUI = true;
            _txtHomeScore.Text = MatchData.HomeScore?.ToString() ?? "";
            _txtAwayScore.Text = MatchData.AwayScore?.ToString() ?? "";
            _isUpdatingUI = false;

            // 【新增】时间文本同步：明细编辑态下比赛时间由覆盖输入框就地改写 MatchData.MatchTime，
            // 退出编辑（保存 / 取消）后必须把新值回写到只读时间标签，否则界面上仍是编辑前的旧时间。
            _lblTime.Text = FormatTimeForEdit(MatchData.MatchTime);

            // 更新布局和未中赔率的置灰状态
            ArrangeTeams(_pnlTeams);
            UpdateOddsGreyedOutState();

            // 【新增】若处于明细编辑态，同步刷新时间/让球/赔率覆盖输入框的显示值。
            if (_isDetailEditable) SyncEditBoxesFromData();
        }

        // 【新增】在既有卡片实例上换绑一条比赛数据并整体刷新显示。
        // 供主窗体“取消修改”使用：把卡片换回数据库里的原始数据即可，无需销毁并重建卡片控件，
        // 从而避免整块重建造成的闪烁与卡顿。
        // 注意：必须在 SetDetailEditable(false) 之后调用——编辑态下 6 个赔率 Label 被移出单元格，
        // BindData 会按格子取 Label，若仍处于编辑态会取到编辑框而抛出类型转换错误。
        public void RebindData(MatchModel match)
        {
            if (match == null) return;

            MatchData = match;
            _periodText = (match.Period ?? string.Empty).Trim();

            // 先清空比分文本，避免新数据比分为空时残留上一场的比分。
            _isUpdatingUI = true;
            _txtHomeScore.Text = string.Empty;
            _txtAwayScore.Text = string.Empty;
            _isUpdatingUI = false;

            // 重新绑定队名/排名/时间/联赛底色/比分/6 个赔率与未中赔率置灰状态。
            BindData();

            // 让球圆圈按新数据重绘（圆圈文字为延迟读取，见 drawCircle）。
            _pnlGoalCell?.Invalidate();
        }

        // 【新增】把 MatchData 的时间/让球/6 个赔率回填到编辑框（用 _isLoadingEditValues 抑制联动）。
        private void SyncEditBoxesFromData()
        {
            _isLoadingEditValues = true;
            try
            {
                if (_txtEditTime != null) _txtEditTime.Text = FormatTimeForEdit(MatchData.MatchTime);
                if (_txtEditGoalLine != null) _txtEditGoalLine.Text = MatchData.GoalLine;
                foreach (var box in _editOddsBoxes)
                {
                    box.Text = ReadOddsValue(box.Tag as string);
                }
            }
            finally
            {
                _isLoadingEditValues = false;
            }
            ApplyEditBoxDefaultColors();
            PositionEditOverlays();
        }

        #region 2. UI 初始化与布局构建

        // 构建卡片整体界面：左侧编号/联赛/时间、中部赔率表格、顶部球队与比分区。
        private void InitializeUI()
        {
            this.Size = new Size(680, 120);
            this.BackColor = ColorTranslator.FromHtml("#EDEDED");
            this.BorderStyle = BorderStyle.None;
            this.Margin = new Padding(0, 0, 0, 10);
            this.Cursor = Cursors.Default;

            // ---------- 1. 左侧：比赛编号、联赛、时间 ----------
            Panel leftPanel = new Panel { Dock = DockStyle.Left, Width = 80 };
            _lblMatchNum = new Label { Name = "lblMatchNum", Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), Location = new Point(10, 20), AutoSize = true };
            _lblLeague = new Label { Name = "lblLeague", BackColor = Color.Maroon, ForeColor = Color.White, Font = UiFonts.Get("微软雅黑", 9F), Location = new Point(10, 45), AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
            _lblTime = new Label { Name = "lblTime", Font = UiFonts.Get("微软雅黑", 10F), Location = new Point(10, 70), AutoSize = true };
            leftPanel.Controls.AddRange(new Control[] { _lblMatchNum, _lblLeague, _lblTime });

            // ---------- 2. 中间主体区域 ----------
            Panel centerPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(5, 0, 0, 0) };
            _bodyPanel = new Panel { Dock = DockStyle.Fill };

            // 2.1 右侧操作按钮（只在非只读模式下显示）
            if (!IsReadOnly)
            {
                Panel rightPanel = new Panel { Dock = DockStyle.Left, Width = 60, BackColor = Color.Transparent, Padding = new Padding(2, 0, 0, 0) };
                TableLayoutPanel rightBtnLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
                rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
                rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

                RoundedButton btnInfo = new RoundedButton { Text = "资讯   ", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Font = UiFonts.Get("微软雅黑", 9F), Cursor = Cursors.Hand };
                btnInfo.Click += (s, e) => OnInfoClicked?.Invoke(this, this.MatchData);

                RoundedButton btnAnalysis = new RoundedButton { Text = "分析   ", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Font = UiFonts.Get("微软雅黑", 9F), Cursor = Cursors.Hand };
                btnAnalysis.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);

                rightBtnLayout.Controls.Add(btnInfo, 0, 0);
                rightBtnLayout.Controls.Add(btnAnalysis, 0, 1);
                rightPanel.Controls.Add(rightBtnLayout);
                _bodyPanel.Controls.Add(rightPanel);
            }

            // 2.2 赔率表格
            _tableContainer = new Panel { Name = "tableContainer", Dock = DockStyle.Left, Width = 520, BackColor = Color.Transparent };
            TableLayoutPanel oddsTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, CellBorderStyle = TableLayoutPanelCellBorderStyle.Single, Margin = new Padding(0), BackColor = ColorTranslator.FromHtml("#EDEDED") };

            // 绘制表格左侧的特殊背景线
            oddsTable.Paint += (s, e) =>
            {
                var table = (TableLayoutPanel)s;
                int colWidth = table.GetColumnWidths()[0];
                int[] rowHeights = table.GetRowHeights();
                using (Pen bgPen = new Pen(table.BackColor, 3))
                {
                    e.Graphics.DrawLine(bgPen, 1, 0, 1, table.Height);
                    e.Graphics.DrawLine(bgPen, 0, 1, colWidth, 1);
                    e.Graphics.DrawLine(bgPen, 0, table.Height - 1, colWidth, table.Height - 1);
                    if (rowHeights.Length > 1) e.Graphics.DrawLine(bgPen, 0, rowHeights[0], colWidth, rowHeights[0]);
                }
            };

            oddsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            oddsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 35F));
            oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));

            // 绘制“0”和“让球数”圆圈的方法；hiddenFunc 返回 true 时跳过绘制（编辑态由输入框接管）。
            // 【修改】圆圈文字改为延迟读取（Func<string>）：编辑态改过的让球数退出编辑后能立即显示，
            // 不再停留在初始化时的旧文本；字体改用 UiFonts 缓存，避免每次重绘都新建 Font 句柄。
            Font circleFont = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold);
            Action<Panel, Func<string>, Func<Color>, Func<bool>> drawCircle = (p, getText, getBgColor, hiddenFunc) =>
            {
                p.Paint += (s, e) =>
                {
                    if (hiddenFunc != null && hiddenFunc()) return;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    int circleSize = 24;
                    Rectangle rect = new Rectangle((p.Width - circleSize) / 2, (p.Height - circleSize) / 2, circleSize, circleSize);
                    using (Brush bgBrush = new SolidBrush(getBgColor())) e.Graphics.FillEllipse(bgBrush, rect);
                    using (Brush textBrush = new SolidBrush(Color.White))
                    {
                        StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        e.Graphics.DrawString(getText() ?? string.Empty, circleFont, textBrush, new RectangleF(0, 0, p.Width, p.Height), sf);
                    }
                };
            };

            // 第一行左侧 "0"
            Panel pnlZero = new Panel { Name = "pnlZero", Dock = DockStyle.Fill, BackColor = ColorTranslator.FromHtml("#EDEDED") };
            drawCircle(pnlZero, () => "0", () => Color.Gray, null);
            oddsTable.Controls.Add(pnlZero, 0, 0);

            // 第一行胜平负
            _pnlHadWin = CreateOptionPanel("胜", "lblHadWin", "h", false, _textFont, _oddsFont);
            _pnlHadWin.Name = "pnlHadWin"; oddsTable.Controls.Add(_pnlHadWin, 1, 0);
            _pnlHadDraw = CreateOptionPanel("平", "lblHadDraw", "d", false, _textFont, _oddsFont);
            _pnlHadDraw.Name = "pnlHadDraw"; oddsTable.Controls.Add(_pnlHadDraw, 2, 0);
            _pnlHadLose = CreateOptionPanel("负", "lblHadLose", "a", false, _textFont, _oddsFont);
            _pnlHadLose.Name = "pnlHadLose"; oddsTable.Controls.Add(_pnlHadLose, 3, 0);

            // 第二行左侧 "让球数"
            _pnlGoalCell = new Panel { Name = "pnlGoalContainer", Dock = DockStyle.Fill, BackColor = ColorTranslator.FromHtml("#EDEDED") };
            drawCircle(_pnlGoalCell, () => MatchData.GoalLine, () =>
            {
                if (string.IsNullOrEmpty(MatchData.GoalLine) || MatchData.GoalLine == "0" || MatchData.GoalLine == "-") return Color.Silver;
                if (MatchData.GoalLine.StartsWith("-")) return Color.DeepPink;
                return Color.LimeGreen;
            }, () => _goalCircleHidden);
            oddsTable.Controls.Add(_pnlGoalCell, 0, 1);

            // 第二行让球胜平负
            _pnlHhadWin = CreateOptionPanel("胜", "lblHhadWin", "h", true, _textFont, _oddsFont);
            _pnlHhadWin.Name = "pnlHhadWin"; oddsTable.Controls.Add(_pnlHhadWin, 1, 1);
            _pnlHhadDraw = CreateOptionPanel("平", "lblHhadDraw", "d", true, _textFont, _oddsFont);
            _pnlHhadDraw.Name = "pnlHhadDraw"; oddsTable.Controls.Add(_pnlHhadDraw, 2, 1);
            _pnlHhadLose = CreateOptionPanel("负", "lblHhadLose", "a", true, _textFont, _oddsFont);
            _pnlHhadLose.Name = "pnlHhadLose"; oddsTable.Controls.Add(_pnlHhadLose, 3, 1);

            // 单关红框和“单”字角标绘制逻辑
            Action<Control, Func<bool>, bool> addBorderAndTagPaint = (pnl, isSingleFunc, isWinCell) =>
            {
                pnl.Paint += (s, e) =>
                {
                    if (this.MatchData == null || !isSingleFunc()) return;
                    var p = (Panel)s;
                    using (Pen pen = new Pen(Color.Red, 2))
                    {
                        pen.Alignment = PenAlignment.Inset;
                        string name = p.Name;
                        // 只给胜平负的单元格画红框
                        if (name == "pnlHadWin" || name == "pnlHhadWin" || name == "pnlHadDraw" || name == "pnlHhadDraw" || name == "pnlHadLose" || name == "pnlHhadLose")
                        {
                            e.Graphics.DrawLine(pen, 1, 1, p.Width - 1, 1);
                            e.Graphics.DrawLine(pen, 1, p.Height - 1, p.Width - 1, p.Height - 1);
                            e.Graphics.DrawLine(pen, 1, 1, 1, p.Height - 1);
                            e.Graphics.DrawLine(pen, p.Width - 1, 1, p.Width - 1, p.Height - 1);
                        }
                    }
                    if (isWinCell)
                    {
                        using (Brush bgBrush = new SolidBrush(Color.DeepPink))
                        using (Brush textBrush = new SolidBrush(Color.White))
                        using (Font font = new Font("微软雅黑", 8F, FontStyle.Bold))
                        {
                            SizeF textSize = e.Graphics.MeasureString("单", font);
                            e.Graphics.FillRectangle(bgBrush, 1, 1, textSize.Width + 2, textSize.Height);
                            e.Graphics.DrawString("单", font, textBrush, 2, 1);
                        }
                    }
                };
            };

            addBorderAndTagPaint(pnlZero, () => MatchData.HadIsSingle, false);
            addBorderAndTagPaint(_pnlHadWin, () => MatchData.HadIsSingle, true);
            addBorderAndTagPaint(_pnlHadDraw, () => MatchData.HadIsSingle, false);
            addBorderAndTagPaint(_pnlHadLose, () => MatchData.HadIsSingle, false);

            addBorderAndTagPaint(_pnlGoalCell, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(_pnlHhadWin, () => MatchData.HhadIsSingle, true);
            addBorderAndTagPaint(_pnlHhadDraw, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(_pnlHhadLose, () => MatchData.HhadIsSingle, false);

            _tableContainer.Controls.Add(oddsTable);
            _bodyPanel.Controls.Add(_tableContainer);

            // 2.3 顶部：球队信息、比分控件
            _pnlTeams = new Panel { Name = "pnlTeams", Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };
            _lblHomeRank = new Label { Name = "lblHomeRank", AutoSize = true, Font = UiFonts.Get("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };
            _lblHomeTeam = new Label { Name = "lblHomeTeam", AutoSize = true, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };

            _lblVs = new Label { Name = "lblVs", AutoSize = true, Text = " VS ", Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };

            // 比赛进程/完赛标签（字号 9F，蓝色，位于比分左侧）
            _lblPeriod = new Label { Name = "lblPeriod", AutoSize = true, Text = "", Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold), ForeColor = Color.RoyalBlue, BackColor = Color.Transparent, Visible = false };

            // 将比分显示、输入框、冒号的字体调整为 14F 并加粗
            _lblScoreDisplay = new Label { Name = "lblScoreDisplay", AutoSize = true, Text = "", Font = UiFonts.Get("微软雅黑", 14F, FontStyle.Bold), ForeColor = Color.Red, BackColor = Color.Transparent, Visible = false };
            _txtHomeScore = new TextBox { Name = "txtHomeScore", Width = 42, Font = UiFonts.Get("微软雅黑", 14F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Visible = false, BorderStyle = BorderStyle.FixedSingle };
            _lblColon = new Label { Name = "lblColon", AutoSize = true, Text = " : ", Font = UiFonts.Get("微软雅黑", 14F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent, Visible = false };
            _txtAwayScore = new TextBox { Name = "txtAwayScore", Width = 42, Font = UiFonts.Get("微软雅黑", 14F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Visible = false, BorderStyle = BorderStyle.FixedSingle };

            _lblAwayTeam = new Label { Name = "lblAwayTeam", AutoSize = true, Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            _lblAwayRank = new Label { Name = "lblAwayRank", AutoSize = true, Font = UiFonts.Get("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };

            // 限制只能输入数字
            KeyPressEventHandler onlyDigits = (s, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            _txtHomeScore.KeyPress += onlyDigits;
            _txtAwayScore.KeyPress += onlyDigits;

            // 比分输入框内容改变事件
            EventHandler scoreChanged = (s, e) =>
            {
                if (_isUpdatingUI) return; // 防止初始化时触发
                _isUpdatingUI = true;
                _txtHomeScore.Text = _txtHomeScore.Text.Trim();
                _txtAwayScore.Text = _txtAwayScore.Text.Trim();

                MatchData.HomeScore = int.TryParse(_txtHomeScore.Text, out int h) ? h : null;
                MatchData.AwayScore = int.TryParse(_txtAwayScore.Text, out int a) ? a : null;
                _isUpdatingUI = false;

                UpdateOddsGreyedOutState(); // 更新置灰状态
                OnScoreChanged?.Invoke(this);
            };
            _txtHomeScore.TextChanged += scoreChanged;
            _txtAwayScore.TextChanged += scoreChanged;

            // 将 _lblPeriod 加入到头部布局中
            _pnlTeams.Controls.AddRange(new Control[] { _lblHomeRank, _lblHomeTeam, _lblVs, _lblScoreDisplay, _txtHomeScore, _lblColon, _txtAwayScore, _lblAwayTeam, _lblAwayRank, _lblPeriod });
            _pnlTeams.Resize += (s, e) => ArrangeTeams(_pnlTeams);

            centerPanel.Controls.Add(_bodyPanel);
            centerPanel.Controls.Add(_pnlTeams);

            this.Controls.Add(centerPanel);
            this.Controls.Add(leftPanel);

            // 【新增】编辑覆盖控件随容器布局变化重新定位（赔率框用 Dock=Fill 自动跟随，无需在此处理）。
            _bodyPanel.Resize += (s, e) => { if (_isDetailEditable) PositionEditOverlays(); };
            if (_pnlGoalCell != null) _pnlGoalCell.Resize += (s, e) => { if (_isDetailEditable) PositionEditOverlays(); };
        }

        // 创建单个赔率选项面板（左侧文字 + 右侧赔率），并绑定点击以切换选中。
        /// <summary>
        /// 创建单个赔率选项面板（包含左侧文字和右侧赔率）
        /// </summary>
        private Panel CreateOptionPanel(string title, string labelName, string optionCode, bool isHhad, Font textFont, Font oddsFont)
        {
            Panel pnl = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Cursor = IsReadOnly ? Cursors.Default : Cursors.Hand, Margin = new Padding(0) };
            TableLayoutPanel innerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.Transparent };
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            // 赔率列由 60 加宽到 78：编辑态的赔率输入框独占该列，列宽即编辑框的最大可用宽度
            // （再减去 Margin.Right 8px 的右边距）。
            // 只读态赔率文字右对齐、右边距 10px，位置不受列宽变化影响。
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78F));

            Label lblTitle = new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = textFont, ForeColor = Color.Black, BackColor = Color.Transparent, Padding = new Padding(15, 0, 0, 0), AutoSize = false, Margin = new Padding(0) };
            Label lblOdds = new Label { Name = labelName, Text = "-", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = oddsFont, ForeColor = Color.Black, BackColor = Color.Transparent, Padding = new Padding(0, 0, 10, 0), AutoSize = false, Margin = new Padding(0) };

            innerLayout.Controls.Add(lblTitle, 0, 0);
            innerLayout.Controls.Add(lblOdds, 1, 0);
            pnl.Controls.Add(innerLayout);

            if (!IsReadOnly)
            {
                // 点击事件：切换选中状态
                EventHandler cellClick = (s, e) =>
                {
                    if (lblOdds.Text == "-" || string.IsNullOrEmpty(lblOdds.Text)) return;

                    // 【修复】先只读取当前集合、判断本次点击是“取消已有选择”还是“新增选择”，
                    // 不在这个阶段就把 SelectedHad / SelectedHhad 置为 null。
                    // Model 的约定是这两个集合恒为非 null 的 List（默认 new List<string>()），
                    // 一旦被置 null，UpdateBottomPanel 等处的 .Count 会抛 NullReferenceException。
                    List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
                    bool alreadySelected = selectedList != null && selectedList.Contains(optionCode);

                    if (!alreadySelected)
                    {
                        // 本次为“新增选中”：若本卡片此前没有任何选中结果，说明选号场次数将 +1，
                        // 需要先询问外部是否允许（例如“最多 8 场”限制）。
                        // 【修复】校验放在改动任何数据之前；被拒绝时直接返回：
                        // 既不写入选择、也不把集合置为 null（保持“未选中”时的空集合状态）。
                        bool cardHasAnySelection =
                            (MatchData.SelectedHad != null && MatchData.SelectedHad.Count > 0) ||
                            (MatchData.SelectedHhad != null && MatchData.SelectedHhad.Count > 0);
                        if (!cardHasAnySelection && BeforeAddSelection != null && !BeforeAddSelection(this))
                            return;
                    }

                    // 兜底：集合为 null 时补建，确保后续始终按“非 null 集合”使用
                    if (selectedList == null)
                    {
                        selectedList = new List<string>();
                        if (isHhad) MatchData.SelectedHhad = selectedList;
                        else MatchData.SelectedHad = selectedList;
                    }

                    if (alreadySelected) selectedList.Remove(optionCode);
                    else selectedList.Add(optionCode);

                    BindOptionData(lblOdds.Name, optionCode, isHhad, lblOdds.Text);
                    UpdateOddsGreyedOutState(); // 选中状态改变后，重新评估是否需要置灰
                    OnSelectionChanged?.Invoke(this, this.MatchData);
                };
                pnl.Click += cellClick;
                innerLayout.Click += cellClick;
                lblTitle.Click += cellClick;
                lblOdds.Click += cellClick;
            }
            return pnl;
        }

        #endregion

        #region 3. 状态更新与逻辑判定

        // 清空所有赔率块的选中高亮（外部已先清空数据层 SelectedHad/SelectedHhad 后调用）。
        // 比分未录入时 UpdateOddsGreyedOutState 仅按选中集合复位颜色即可；这里直接复用，
        // 保证“清空”后界面与数据一致地回到全部白底、无置灰的初始状态。
        /// <summary>
        /// 清空赔率块的选中视觉状态（红底白字复位为白底黑字），不修改任何数据。
        /// 数据层的 SelectedHad / SelectedHhad 由调用方负责清空。
        /// </summary>
        public void ClearSelectionVisual()
        {
            // 复位基础颜色：选中集合已被外部清空，六个赔率块都会回到白底；
            // 此时不应再按比分置灰（因为已无任何选中项需要标错），故只复位、不执行置灰判定。
            ResetAllPanelColors();
        }

        // 更新置灰状态：先复位颜色；比分录满后把“已选但未猜中”的选项置灰。
        /// <summary>
        /// 更新置灰状态。
        /// 逻辑：先重置所有选项为原始颜色。如果已经填入了完整比分，对于用户【选中但未猜中】的选项进行置灰操作。
        /// </summary>
        public void UpdateOddsGreyedOutState()
        {
            // 1. 恢复基础颜色（选中的红底，未选的白底）
            ResetAllPanelColors();

            // 2. 比分未填全，不需要置灰
            if (MatchData.HomeScore == null || MatchData.AwayScore == null) return;

            int home = MatchData.HomeScore.Value;
            int away = MatchData.AwayScore.Value;
            int goal = ParseGoalLine(MatchData.GoalLine);

            string hadResult = home > away ? "h" : (home == away ? "d" : "a");
            string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

            // 3. 对猜错的、且已经选中的选项进行置灰
            ApplyGreyIfWrong(_pnlHadWin, "h", MatchData.SelectedHad, hadResult);
            ApplyGreyIfWrong(_pnlHadDraw, "d", MatchData.SelectedHad, hadResult);
            ApplyGreyIfWrong(_pnlHadLose, "a", MatchData.SelectedHad, hadResult);

            ApplyGreyIfWrong(_pnlHhadWin, "h", MatchData.SelectedHhad, hhadResult);
            ApplyGreyIfWrong(_pnlHhadDraw, "d", MatchData.SelectedHhad, hhadResult);
            ApplyGreyIfWrong(_pnlHhadLose, "a", MatchData.SelectedHhad, hhadResult);
        }

        // 把所有赔率面板颜色复位为初始状态（选中红底、未选白底）。
        /// <summary>
        /// 重置所有赔率方块的颜色到初始状态
        /// </summary>
        private void ResetAllPanelColors()
        {
            SetPanelColor(_pnlHadWin, "h", false);
            SetPanelColor(_pnlHadDraw, "d", false);
            SetPanelColor(_pnlHadLose, "a", false);
            SetPanelColor(_pnlHhadWin, "h", true);
            SetPanelColor(_pnlHhadDraw, "d", true);
            SetPanelColor(_pnlHhadLose, "a", true);
        }

        // 若该选项被选中却与真实赛果不符，则把该面板置灰。
        /// <summary>
        /// 如果选中了且没有猜中，将选项置灰
        /// </summary>
        private void ApplyGreyIfWrong(Panel pnl, string code, List<string> selectedList, string actualResult)
        {
            bool isSelected = selectedList != null && selectedList.Contains(code);
            if (isSelected && code != actualResult)
            {
                // 取得内部的标题Label和赔率Label
                var lblTitle = (Label)pnl.Controls[0].Controls[0];
                var lblOdds = (Label)pnl.Controls[0].Controls[1];

                // 置灰背景与文字
                pnl.BackColor = Color.FromArgb(200, 200, 200);
                lblTitle.ForeColor = Color.DimGray;
                lblOdds.ForeColor = Color.DimGray;
            }
        }

        // 根据选中状态设置单个赔率面板的背景与文字颜色（复用缓存字体）。
        /// <summary>
        /// 根据选中状态，设置单个面板的背景与文字颜色
        /// </summary>
        private void SetPanelColor(Panel pnl, string code, bool isHhad)
        {
            var lblTitle = (Label)pnl.Controls[0].Controls[0];
            var lblOdds = (Label)pnl.Controls[0].Controls[1];
            List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
            bool isSelected = selectedList != null && selectedList.Contains(code);

            pnl.BackColor = isSelected ? ColorTranslator.FromHtml("#DC143C") : Color.White;
            lblTitle.ForeColor = isSelected ? Color.White : Color.Black;
            lblOdds.ForeColor = isSelected ? Color.White : Color.Black;

            // 使用缓存的字体，避免高频 GC
            lblTitle.Font = isSelected ? _textFontBold : _textFont;
            lblOdds.Font = isSelected ? _oddsFontBold : _oddsFont;
        }

        // 解析让球数：兼容 "+1"、"-2.0" 等写法，返回整数（无效时按 0 处理）。
        /// <summary>
        /// 安全解析让球数（兼容带加号、带小数点的负数情况，例如 "-2.0", "+1"）
        /// </summary>
        private int ParseGoalLine(string goalLine)
        {
            if (string.IsNullOrWhiteSpace(goalLine) || goalLine == "-" || goalLine == "0") return 0;
            string gStr = goalLine.Replace("+", "").Trim();
            if (int.TryParse(gStr, out int g)) return g;
            if (decimal.TryParse(gStr, out decimal gd)) return (int)gd;
            return 0;
        }

        #endregion

        #region 4. 数据绑定与布局重排

        // 重排顶部球队信息：以中间 VS/比分为轴心向两侧依次排布，并把进程文本纳入同一布局。
        /// <summary>
        /// 重新排列顶部“球队信息”的行。
        /// 以中间的 VS 或 比分为绝对中心轴，两边球队信息分别向外延展。
        /// </summary>
        private void ArrangeTeams(Panel pnlTeams)
        {
            // 控件数量增加到 10 个（加入了 _lblPeriod）
            if (pnlTeams.Controls.Count < 10) return;

            bool hasScore = MatchData.HomeScore != null && MatchData.AwayScore != null;

            // 决定显示哪些元素
            _txtHomeScore.Visible = _isScoreEditable;
            _txtAwayScore.Visible = _isScoreEditable;
            _lblColon.Visible = _isScoreEditable;
            _lblScoreDisplay.Visible = !_isScoreEditable && hasScore;
            _lblVs.Visible = !_isScoreEditable && !hasScore;

            // 【新增】控制 Period 的显示：文本由主窗体通过 SetPeriodText 统一驱动
            string periodStr = _periodText;
            _lblPeriod.Text = periodStr;
            _lblPeriod.Visible = !_isScoreEditable && hasScore && !string.IsNullOrEmpty(periodStr);

            if (hasScore && !_isScoreEditable)
                _lblScoreDisplay.Text = $"{MatchData.HomeScore} : {MatchData.AwayScore}";

            // 【核心修复】将中心点整体向左偏移 40 像素，使其与下方的赔率表格完美居中对齐
            int centerX = (pnlTeams.Width / 2) - 40;
            int centerY = pnlTeams.Height / 2;

            // 定义中间元素的左边界和右边界
            int midLeft = centerX;
            int midRight = centerX;

            // ================= 1. 计算并放置中间元素 =================
            if (_txtHomeScore.Visible)
            {
                // 如果是输入模式，中间是 输入框 + 冒号 + 输入框
                int inputGroupWidth = _txtHomeScore.Width + _lblColon.Width + _txtAwayScore.Width;
                int groupStartX = centerX - inputGroupWidth / 2;

                _txtHomeScore.Location = new Point(groupStartX, centerY - _txtHomeScore.Height / 2);
                _lblColon.Location = new Point(groupStartX + _txtHomeScore.Width, centerY - _lblColon.Height / 2 + 3);
                _txtAwayScore.Location = new Point(groupStartX + _txtHomeScore.Width + _lblColon.Width, centerY - _txtAwayScore.Height / 2);

                midLeft = groupStartX;
                midRight = groupStartX + inputGroupWidth;
            }
            else if (_lblScoreDisplay.Visible)
            {
                // 如果是已出比分的显示模式
                if (_lblPeriod.Visible)
                {
                    // 【核心修改】如果带状态（如完赛），把 状态 + 比分 当作一个整体居中
                    int gap = 6; // 完赛与比分之间的间距
                    int totalWidth = _lblPeriod.Width + gap + _lblScoreDisplay.Width;
                    int groupStartX = centerX - totalWidth / 2;

                    _lblPeriod.Location = new Point(groupStartX, centerY - _lblPeriod.Height / 2 + 2); // +5是为了和比分文字对齐
                    _lblScoreDisplay.Location = new Point(groupStartX + _lblPeriod.Width + gap, centerY - _lblScoreDisplay.Height / 2 + 3);

                    midLeft = groupStartX;
                    midRight = groupStartX + totalWidth;
                }
                else
                {
                    // 没有状态时，单纯比分居中
                    _lblScoreDisplay.Location = new Point(centerX - _lblScoreDisplay.Width / 2, centerY - _lblScoreDisplay.Height / 2 + 3);
                    midLeft = _lblScoreDisplay.Left;
                    midRight = _lblScoreDisplay.Right;
                }
            }
            else
            {
                // 如果没有比分，显示 VS
                _lblVs.Location = new Point(centerX - _lblVs.Width / 2, centerY - _lblVs.Height / 2 + 3);
                midLeft = _lblVs.Left;
                midRight = _lblVs.Right;
            }

            // ================= 2. 排布左侧（主队信息，靠右对齐） =================
            int spacing = 5; // 球队名称与中间 VS 的间距

            // 主队名称紧贴着中心左边界
            _lblHomeTeam.Location = new Point(midLeft - _lblHomeTeam.Width - spacing, centerY - _lblHomeTeam.Height / 2 + 3);
            // 主队排名紧贴着主队名称
            _lblHomeRank.Location = new Point(_lblHomeTeam.Left - _lblHomeRank.Width - 2, centerY - _lblHomeRank.Height / 2 + 3);

            // ================= 3. 排布右侧（客队信息，靠左对齐） =================
            // 客队名称紧贴着中心右边界
            _lblAwayTeam.Location = new Point(midRight + spacing, centerY - _lblAwayTeam.Height / 2 + 3);
            // 客队排名紧贴着客队名称
            _lblAwayRank.Location = new Point(_lblAwayTeam.Right + 2, centerY - _lblAwayRank.Height / 2 + 3);
        }

        // 绑定初始数据：队名、排名、联赛底色、比分初值与各赔率。
        /// <summary>
        /// 初始化绑定数据（由构造函数调用）
        /// </summary>
        private void BindData()
        {
            _lblMatchNum.Text = MatchData.MatchNum;
            _lblLeague.Text = MatchData.LeagueAbbName;

            var timeStr = MatchData.MatchTime;
            if (DateTime.TryParse(timeStr, out var time)) timeStr = time.ToString("HH:mm");
            else
            {
                var parts = timeStr?.Split(':');
                if (parts != null && parts.Length >= 2) timeStr = $"{parts[0]}:{parts[1]}";
            }
            _lblTime.Text = timeStr;

            _lblHomeRank.Text = MatchData.HomeRank;
            _lblHomeTeam.Text = MatchData.HomeTeamAbbName;
            _lblAwayTeam.Text = MatchData.AwayTeamAbbName;
            _lblAwayRank.Text = MatchData.AwayRank;

            // 初始化比分输入框的值
            _isUpdatingUI = true;
            if (MatchData.HomeScore != null) _txtHomeScore.Text = MatchData.HomeScore.ToString();
            if (MatchData.AwayScore != null) _txtAwayScore.Text = MatchData.AwayScore.ToString();
            _isUpdatingUI = false;

            ArrangeTeams(_pnlTeams);

            // 联赛背景颜色
            try { _lblLeague.BackColor = ColorTranslator.FromHtml("#" + MatchData.BackColor); }
            catch { _lblLeague.BackColor = Color.Maroon; }

            // 绑定赔率数据
            BindOptionData("lblHadWin", "h", false, MatchData.HadWin);
            BindOptionData("lblHadDraw", "d", false, MatchData.HadDraw);
            BindOptionData("lblHadLose", "a", false, MatchData.HadLose);

            BindOptionData("lblHhadWin", "h", true, MatchData.HhadWin);
            BindOptionData("lblHhadDraw", "d", true, MatchData.HhadDraw);
            BindOptionData("lblHhadLose", "a", true, MatchData.HhadLose);

            UpdateOddsGreyedOutState();
        }

        // 给指定赔率 Label 设置文本并刷新颜色（经缓存面板反查 Label）。
        /// <summary>
        /// 设置单个赔率 Label 的文本并触发颜色刷新
        /// </summary>
        private void BindOptionData(string lblName, string optionCode, bool isHhad, string oddsValue)
        {
            // 通过缓存好的 Panel 反向获取 Label，避免 this.Controls.Find
            Panel pnl = null;
            if (lblName == "lblHadWin") pnl = _pnlHadWin;
            else if (lblName == "lblHadDraw") pnl = _pnlHadDraw;
            else if (lblName == "lblHadLose") pnl = _pnlHadLose;
            else if (lblName == "lblHhadWin") pnl = _pnlHhadWin;
            else if (lblName == "lblHhadDraw") pnl = _pnlHhadDraw;
            else if (lblName == "lblHhadLose") pnl = _pnlHhadLose;

            if (pnl != null)
            {
                var lblOdds = (Label)pnl.Controls[0].Controls[1];
                lblOdds.Text = string.IsNullOrEmpty(oddsValue) ? "-" : oddsValue;
                SetPanelColor(pnl, optionCode, isHhad);
            }
        }

        #endregion
    }

    /// <summary>
    /// 原生圆角按钮
    /// </summary>
    public class RoundedButton : Button
    {
        // 圆角半径（像素）。
        public int CornerRadius = 6;

        // 构造：启用双缓冲并绑定尺寸变化以更新圆角区域。
        public RoundedButton()
        {
            this.FlatStyle = FlatStyle.Flat;
            this.FlatAppearance.BorderColor = Color.FromArgb(220, 220, 220);
            this.FlatAppearance.BorderSize = 1;
            this.BackColor = Color.White;
            this.ForeColor = Color.Black;
            this.Cursor = Cursors.Hand;
            this.Font = UiFonts.Get("微软雅黑", 9F);

            this.SizeChanged += (s, e) => UpdateRegion();
        }

        // 按当前尺寸与圆角半径重建按钮的 Region（圆角外形）。
        private void UpdateRegion()
        {
            if (this.Width > 0 && this.Height > 0)
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    int r = CornerRadius * 2;
                    if (this.Width < r) r = this.Width;
                    if (this.Height < r) r = this.Height;

                    path.AddArc(0, 0, r, r, 180, 90);
                    path.AddArc(this.Width - r, 0, r, r, 270, 90);
                    path.AddArc(this.Width - r, this.Height - r, r, r, 0, 90);
                    path.AddArc(0, this.Height - r, r, r, 90, 90);
                    path.CloseFigure();

                    this.Region = new Region(path);
                }
            }
        }
    }
}
