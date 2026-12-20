namespace SporteryForFun
{
    // 任选9场整页选号面板：期号下拉、截止时间、14 场对阵列表与底部金色操作栏。
    // 用法：作为右侧内容面板加入主界面；点“确定”后通过 OnConfirm 事件把方案交给主界面保存。
    /// <summary>
    /// 任选9场选号界面（布局对齐官方 App：顶部期号切换、中部 14 场三选一、底部金色汇总栏）。
    /// </summary>
    public class Rx9PickPanel : UserControl
    {
        // 点“确定”提交方案时触发，参数为 (期号, 已选比赛的深拷贝, 倍数, 注数, 金额)。
        public event Action<string, List<Rx9MatchModel>, int, int, decimal> OnConfirm;

        // 金色底栏配色（取自截图）。
        // 【修改】底栏底色由偏深的 #7A6112 调浅为 #8F7420（同色相、明度略高，白字与黄标对比仍够）。
        private static readonly Color BarBackColor = ColorTranslator.FromHtml("#5B5B5B");
        private static readonly Color BadgeBackColor = ColorTranslator.FromHtml("#F5C518");

        private ComboBox _cmbTerms;
        private Label _lblDeadline;
        private FlowLayoutPanel _cardsFlow;
        private Label _lblLoading;

        private Label _badgeCount;        // 左侧黄色圆标内的场次数
        private Label _lblSummary;        // 共计:X注 X元 / 提示
        private Button _btnMinus, _btnPlus;
        private Label _lblMultiplier;
        private Button _btnConfirm, _btnClear;

        // 期号->期次数据缓存（切换期号时不必重复请求）。
        private readonly Dictionary<string, Rx9Term> _termCache = new Dictionary<string, Rx9Term>();
        // 下拉里的期号顺序。
        private readonly List<string> _termNums = new List<string>();
        // 当前期。
        private Rx9Term _currentTerm;
        private int _multiplier = 1;
        private bool _loading;

        public Rx9PickPanel()
        {
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(245, 245, 245);
            BuildUi();
            EnableDoubleBuffer();
        }

        private void BuildUi()
        {
            // ===== 顶部栏 =====
            // 【修改】顶部栏不再分两行（期号行 + 截止时间行），高度由 70 收缩为 48。
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Color.White };

            Panel termRow = new Panel { Dock = DockStyle.Top, Height = 48 };
            _cmbTerms = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold),
                Size = new Size(190, 30),
                Location = new Point(16, 8),
                Cursor = Cursors.Hand
            };
            _cmbTerms.SelectedIndexChanged += async (s, e) =>
            {
                if (_cmbTerms.SelectedItem is string term && term != _currentTerm?.TermNum)
                    await LoadTermAsync(term);
            };

            Button btnRules = new Button
            {
                Text = "游戏规则",
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 11F),
                Size = new Size(96, 34),
                Location = new Point(16, 7),
                Cursor = Cursors.Hand,
                BackColor = Color.White
            };
            btnRules.FlatAppearance.BorderSize = 0;
            btnRules.Click += (s, e) =>
                MessageBox.Show(
                    "任选9场规则：\n" +
                    "1. 从当期 14 场胜负彩比赛中任选至少 9 场投注;\n" +
                    "2. 每场可在 胜(3)/平(1)/负(0) 中选择，每场可多选（复式）;\n" +
                    "3. 每注 2 元。注数按“从所选场次中任取 9 场”的组合展开：\n" +
                    "    只选 9 场时为各场选法数连乘（如 9 场中 1 场双选 = 2 注）;\n" +
                    "    选 10/11/12 场且每场单选时分别为 10/55/220 注；\n" +
                    "4. 命中至少 9 场即中奖（选超过 9 场可容错），中奖注数 = C(命中场次数, 9);\n" +
                    "5. 只设一个浮动奖级（一等奖均分当期奖池），单注奖金以开奖公告为准。",
                    "任选9场游戏规则", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // 【新增】“截止投注”标签改为与期号下拉框同一行、紧贴其右侧显示。
            // 固定宽度 230 足以容纳 “截止投注：2026-12-10 22:00:00” 这类最长文本；
            // 垂直方向与下拉框同高（y=8、高 30），保证两者视觉基线一致。
            _lblDeadline = new Label
            {
                Text = "截止投注：--",
                AutoSize = false,
                Location = new Point(_cmbTerms.Right + 14, 8),
                Size = new Size(230, 30),
                Font = UiFonts.Get("微软雅黑", 9F),
                ForeColor = Color.FromArgb(80, 80, 80),
                TextAlign = ContentAlignment.MiddleLeft
            };

            termRow.Controls.Add(_cmbTerms);
            termRow.Controls.Add(_lblDeadline);
            termRow.Controls.Add(btnRules);

            // 【新增】“游戏规则”始终贴右上角，随面板宽度自适应（面板改到左侧较窄区域后仍不被裁剪）。
            Action layoutRules = () =>
            {
                // 【修改】“游戏规则”的最左边界改为跟随“截止投注”标签的右缘，
                // 否则它会覆盖到下拉框右侧的截止时间文本。
                int maxLeft = _lblDeadline.Right + 12;
                int left = termRow.ClientSize.Width - btnRules.Width - 16;
                btnRules.Location = new Point(Math.Max(maxLeft, left), 7);
            };
            termRow.Resize += (s, e) => layoutRules();
            layoutRules();

            // 【修改】“截止投注”已移入 termRow 与下拉框同行显示，
            // 原来承载它的独立行面板（deadlineRow）不再需要，故整段移除。
            topBar.Controls.Add(termRow);

            // ===== 中部卡片列表 =====
            _cardsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(6, 8, 6, 12),
                BackColor = Color.FromArgb(245, 245, 245)
            };

            _lblLoading = new Label
            {
                Text = "正在获取任选9场数据...",
                AutoSize = true,
                Font = UiFonts.Get("微软雅黑", 12F),
                Padding = new Padding(16),
                Visible = false
            };

            // ===== 底部金色操作栏 =====
            // 【修改】底栏高度由 100 收缩为 90，内部控件按新高度重新居中。
            Panel bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 90, BackColor = BarBackColor };
            BuildBottomBar(bottomBar);

            this.Controls.Add(_cardsFlow);
            this.Controls.Add(_lblLoading);
            this.Controls.Add(bottomBar);
            this.Controls.Add(topBar);
        }

        // 构建底部金色栏：左侧黄色场次数圆标、注数金额与提示、清空、倍数步进、确定。
        private void BuildBottomBar(Panel bar)
        {
            // 左侧黄色圆标
            _badgeCount = new Label
            {
                Text = "0\r\n场次",
                Location = new Point(18, 13),
                Size = new Size(65, 65),
                BackColor = BadgeBackColor,
                ForeColor = Color.Black,
                Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };
            _badgeCount.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Brush b = new SolidBrush(BadgeBackColor))
                    e.Graphics.FillEllipse(b, 0, 0, _badgeCount.Width - 1, _badgeCount.Height - 1);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using var tb = new SolidBrush(Color.Black);
                // 【重要】UiFonts.Get 返回全局共享缓存字体，只能借用、不能 Dispose，
                // 否则下次重绘再用该字体时 GDI+ 会抛 “Parameter is not valid.”。
                Font fBig = UiFonts.Get("微软雅黑", 17F, FontStyle.Bold);
                Font fSmall = UiFonts.Get("微软雅黑", 9F, FontStyle.Bold);
                e.Graphics.DrawString(_badgeCount.Tag?.ToString() ?? "0", fBig, tb, new RectangleF(0, 8, _badgeCount.Width, 30), sf);
                e.Graphics.DrawString("场次", fSmall, tb, new RectangleF(0, 40, _badgeCount.Width, 22), sf);
            };
            _badgeCount.Tag = "0";

            _lblSummary = new Label
            {
                Location = new Point(108, 12),
                Size = new Size(360, 66),
                Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold),
                ForeColor = Color.White,
                Text = "共计:0注 0元\r\n请至少选择9场比赛"
            };

            _btnClear = new Button
            {
                Text = "清空",
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold),
                Size = new Size(70, 40),
                Location = new Point(470, 25),
                ForeColor = Color.White,
                BackColor = BarBackColor,
                Cursor = Cursors.Hand
            };
            _btnClear.FlatAppearance.BorderSize = 0;
            _btnClear.Click += (s, e) => ClearSelection();

            // 倍数：－ 1 ＋
            Label lblMultTitle = new Label
            {
                Text = "倍数",
                Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(560, 33),
                Size = new Size(46, 30),
                TextAlign = ContentAlignment.MiddleCenter
            };
            _btnMinus = MakeStepButton("－", 606);
            _btnMinus.Click += (s, e) => ChangeMultiplier(_multiplier - 1);
            _lblMultiplier = new Label
            {
                Text = "1",
                Location = new Point(648, 25),
                Size = new Size(50, 44),
                Font = UiFonts.Get("微软雅黑", 16F, FontStyle.Bold),
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleCenter
            };
            _btnPlus = MakeStepButton("＋", 702);
            _btnPlus.Click += (s, e) => ChangeMultiplier(_multiplier + 1);

            _btnConfirm = new Button
            {
                Text = "确定",
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 15F, FontStyle.Bold),
                Size = new Size(120, 56),
                Location = new Point(bar.Width - 150, 25),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = BadgeBackColor,
                ForeColor = Color.Black,
                Cursor = Cursors.Hand
            };
            _btnConfirm.FlatAppearance.BorderSize = 0;
            _btnConfirm.Click += BtnConfirm_Click;

            bar.Controls.Add(_badgeCount);
            bar.Controls.Add(_lblSummary);
            bar.Controls.Add(_btnClear);
            bar.Controls.Add(lblMultTitle);
            bar.Controls.Add(_btnMinus);
            bar.Controls.Add(_lblMultiplier);
            bar.Controls.Add(_btnPlus);
            bar.Controls.Add(_btnConfirm);

            // 【新增】底部金色栏随宽度自适应重排：
            // 右侧“清空 / 倍数－ 1 ＋ / 确定”整体靠右依次排列，中间汇总文字自动伸缩。
            // 这样本面板无论放在右侧宽区域还是左侧较窄区域，控件都不会越界或被裁剪。
            Action relayout = () =>
            {
                int w = bar.ClientSize.Width;
                if (w < 360) return;                       // 尚未真实布局时不重排，避免算出负坐标
                int y1 = 25;
                _btnConfirm.Location = new Point(w - 14 - _btnConfirm.Width, y1);
                _btnPlus.Location = new Point(_btnConfirm.Left - 14 - _btnPlus.Width, y1);
                _lblMultiplier.Location = new Point(_btnPlus.Left - 8 - _lblMultiplier.Width, y1);
                _btnMinus.Location = new Point(_lblMultiplier.Left - 8 - _btnMinus.Width, y1);
                lblMultTitle.Location = new Point(_btnMinus.Left - 6 - lblMultTitle.Width, y1 + 8);
                _btnClear.Location = new Point(lblMultTitle.Left - 14 - _btnClear.Width, y1);
                _lblSummary.Width = Math.Max(120, _btnClear.Left - _lblSummary.Left - 10);
            };
            bar.Resize += (s, e) => relayout();
            relayout();
        }

        private Button MakeStepButton(string text, int x)
        {
            var btn = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 20F, FontStyle.Bold),
                Size = new Size(38, 44),
                Location = new Point(x, 25),
                ForeColor = Color.White,
                BackColor = BarBackColor,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(150, 130, 40);
            return btn;
        }

        // 首次显示时加载数据（主界面在切换到本面板时调用）。
        public async Task EnsureLoadedAsync(bool force = false)
        {
            if (!force && _termNums.Count > 0) return;
            await LoadInitialAsync();
        }

        // 初始加载：请求当前销售期及可选期号列表。
        private async Task LoadInitialAsync()
        {
            if (_loading) return;
            _loading = true;
            ShowLoading(true);
            try
            {
                var terms = await Rx9DataService.FetchTermsAsync(5);
                _termCache.Clear();
                _termNums.Clear();
                _cmbTerms.Items.Clear();

                Rx9Term current = terms.FirstOrDefault();
                if (current != null)
                {
                    _termCache[current.TermNum] = current;
                    _termNums.Add(current.TermNum);
                    _cmbTerms.Items.Add(current.TermNum);
                }

                // 接口的 sfclist 给出了相邻期号；逐个补进下拉（去重），切换时按指定期号再请求。
                foreach (var t in await FetchTermNumsAsync())
                {
                    if (!_termNums.Contains(t))
                    {
                        _termNums.Add(t);
                        _cmbTerms.Items.Add(t);
                    }
                }

                if (_cmbTerms.Items.Count > 0)
                {
                    _cmbTerms.SelectedIndex = 0;
                    await RenderTermAsync(current);
                }
                else
                {
                    _lblLoading.Text = "暂无可售的任选9场期次";
                }
            }
            catch (Exception ex)
            {
                _lblLoading.Text = "数据加载失败：" + ex.Message;
            }
            finally
            {
                _loading = false;
                ShowLoading(false);
            }
        }

        // 拉取可选期号（直接解析 sfclist；一次轻量请求）。
        private async Task<List<string>> FetchTermNumsAsync()
        {
            var result = new List<string>();
            try
            {
                // 复用一次当前期请求的原始 sfclist：通过再请求当前期成本较高，
                // 这里直接在数据服务取数时已经拿到第一期；其余期号用单独的轻量 HTTP 取 sfclist。
                var raw = await Rx9DataService.FetchTermNumListAsync();
                result.AddRange(raw);
            }
            catch { /* 期号列表失败不影响当前期选号 */ }
            return result;
        }

        // 切换/加载某一期。
        private async Task LoadTermAsync(string termNum)
        {
            if (string.IsNullOrEmpty(termNum)) return;
            ShowLoading(true);
            try
            {
                if (!_termCache.TryGetValue(termNum, out var term))
                {
                    term = await Rx9DataService.FetchTermByNumAsync(termNum);
                    if (term != null) _termCache[termNum] = term;
                }
                await RenderTermAsync(term);
            }
            catch (Exception ex)
            {
                MessageBox.Show("加载期次失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                ShowLoading(false);
            }
        }

        // 渲染某一期：截止时间 + 14 张卡片。
        private Task RenderTermAsync(Rx9Term term)
        {
            _currentTerm = term;
            _cardsFlow.SuspendLayout();
            _cardsFlow.Controls.Clear();

            if (term == null)
            {
                _lblDeadline.Text = "截止投注：--";
                UpdateSummary();
                _cardsFlow.ResumeLayout();
                return Task.CompletedTask;
            }

            _lblDeadline.Text = "截止投注：" + FormatTime(term.SaleEndTime);

            foreach (var m in term.Matches)
            {
                // 【修改】卡片使用固定设计宽度 680：卡片内部为固定坐标布局，
                // 此前按列表宽度拉伸，在左侧较窄区域会把右上角赛果角标裁掉。
                var card = new Rx9MatchCardControl(m, readOnly: false) { Width = 680 };
                card.SelectionChanged += (s, e) => UpdateSummary();
                _cardsFlow.Controls.Add(card);
            }

            _multiplier = 1;
            _lblMultiplier.Text = "1";
            UpdateSummary();

            _cardsFlow.ResumeLayout();
            _cardsFlow.PerformLayout();
            return Task.CompletedTask;
        }

        // 接口时间 "2026-12-10 22:00:00" 规范化显示。
        private static string FormatTime(string raw)
        {
            if (DateTime.TryParse(raw, out var dt)) return dt.ToString("yyyy-MM-dd HH:mm:ss");
            return raw ?? "--";
        }

        // 清空当前期所有已选结果。
        private void ClearSelection()
        {
            if (_currentTerm == null) return;
            foreach (var m in _currentTerm.Matches) m.SelectedHad?.Clear();
            foreach (var c in _cardsFlow.Controls.OfType<Rx9MatchCardControl>()) c.RefreshView();
            UpdateSummary();
        }

        // 保存成功后由主界面调用：清空当前选号并把倍数复位为 1，便于继续投下一张。
        public void ResetAfterSaved()
        {
            _multiplier = 1;
            _lblMultiplier.Text = "1";
            ClearSelection();
        }

        // 修改倍数（1~99）。
        private void ChangeMultiplier(int value)
        {
            if (value < 1) value = 1;
            if (value > 99) value = 99;
            _multiplier = value;
            _lblMultiplier.Text = value.ToString();
            UpdateSummary();
        }

        // 刷新底部场次数、注数、金额与提示语。
        private void UpdateSummary()
        {
            if (_currentTerm == null)
            {
                _badgeCount.Tag = "0";
                _badgeCount.Invalidate();
                _lblSummary.Text = "共计: 0注 0元\r\n请至少选择9场比赛";
                return;
            }

            var (count, bets, amount) = Rx9Calculator.ComputeSummary(_currentTerm.Matches, _multiplier);
            _badgeCount.Tag = count.ToString();
            _badgeCount.Invalidate();

            string tip = count < Rx9Calculator.MinMatches
                ? $"请至少选择{Rx9Calculator.MinMatches}场比赛\r\n（还差{Rx9Calculator.MinMatches - count}场）"
                : (count == Rx9Calculator.MinMatches
                    ? "已选9场，可以投注"
                    : $"已选{count}场，任取9场组合投注");

            _lblSummary.Text = $"共计: {bets}注 {amount:0}元\r\n{tip}";
        }

        // 点击“确定”：校验后提交。
        private void BtnConfirm_Click(object sender, EventArgs e)
        {
            if (_currentTerm == null) { MessageBox.Show("当前没有可投注的期次", "提示"); return; }

            var (count, bets, amount) = Rx9Calculator.ComputeSummary(_currentTerm.Matches, _multiplier);
            if (count < Rx9Calculator.MinMatches)
            {
                MessageBox.Show($"任选9场至少选择 {Rx9Calculator.MinMatches} 场比赛，当前仅选 {count} 场。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // 深拷贝已选比赛，避免后续继续改选号影响已保存记录。
            var picked = _currentTerm.Matches
                .Where(m => m.SelectedHad != null && m.SelectedHad.Count > 0)
                .Select(m => new Rx9MatchModel
                {
                    TermNum = m.TermNum,
                    MatchNum = m.MatchNum,
                    LeagueAbbName = m.LeagueAbbName,
                    HomeTeamName = m.HomeTeamName,
                    AwayTeamName = m.AwayTeamName,
                    HomeTeamAbbName = m.HomeTeamAbbName,
                    AwayTeamAbbName = m.AwayTeamAbbName,
                    MatchDate = m.MatchDate,
                    MatchTime = m.MatchTime,
                    InfohubMatchId = m.InfohubMatchId,
                    HadWin = m.HadWin,
                    HadDraw = m.HadDraw,
                    HadLose = m.HadLose,
                    SelectedHad = new List<string>(m.SelectedHad),
                    HomeScore = m.HomeScore,
                    AwayScore = m.AwayScore,
                    ActualResult = m.ActualResult
                })
                .ToList();

            OnConfirm?.Invoke(_currentTerm.TermNum, picked, _multiplier, bets, amount);
        }

        private void ShowLoading(bool show)
        {
            if (show)
            {
                _lblLoading.Text = "正在获取任选9场数据...";
                _lblLoading.Visible = true;
                _lblLoading.BringToFront();
            }
            else
            {
                _lblLoading.Visible = false;
            }
        }

        private void EnableDoubleBuffer()
        {
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(this, true, null);
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(_cardsFlow, true, null);
        }
    }
}
