namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Linq;
    using System.Windows.Forms;

    public class MatchCardControl : UserControl
    {
        public MatchModel MatchData { get; private set; }
        public bool IsReadOnly { get; private set; }
        private bool _isScoreEditable = false;
        private bool _isUpdatingUI = false;

        public event EventHandler<MatchModel> OnMatchClicked;
        public event EventHandler<MatchModel> OnSelectionChanged;
        public event EventHandler<MatchModel> OnInfoClicked;
        public event Action<MatchCardControl> OnScoreChanged;

        private Panel _pnlHadWin, _pnlHadDraw, _pnlHadLose;
        private Panel _pnlHhadWin, _pnlHhadDraw, _pnlHhadLose;

        public MatchCardControl(MatchModel match, bool readOnly = false)
        {
            // 【新增】开启双缓冲和优化绘制
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.UpdateStyles();

            this.MatchData = match;
            this.IsReadOnly = readOnly;
            InitializeUI();
            BindData();
        }

        public void SetScoreEditable(bool editable)
        {
            _isScoreEditable = editable;
            var pnlTeams = (Panel)this.Controls.Find("pnlTeams", true)[0];
            ArrangeTeams(pnlTeams);
        }

        private void InitializeUI()
        {
            this.Size = new Size(680, 120);
            this.BackColor = ColorTranslator.FromHtml("#EDEDED");
            this.BorderStyle = BorderStyle.None;
            this.Margin = new Padding(0, 0, 0, 10);
            this.Cursor = IsReadOnly ? Cursors.Default : Cursors.Hand;

            Panel leftPanel = new Panel { Dock = DockStyle.Left, Width = 80 };
            Label lblMatchNum = new Label { Name = "lblMatchNum", Font = new Font("微软雅黑", 12F, FontStyle.Bold), Location = new Point(10, 20), AutoSize = true };
            Label lblLeague = new Label { Name = "lblLeague", BackColor = Color.Maroon, ForeColor = Color.White, Font = new Font("微软雅黑", 9F), Location = new Point(10, 45), AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
            Label lblTime = new Label { Name = "lblTime", Font = new Font("微软雅黑", 10F), Location = new Point(10, 70), AutoSize = true };
            leftPanel.Controls.AddRange(new Control[] { lblMatchNum, lblLeague, lblTime });

            Panel centerPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(5, 0, 0, 0) };
            Panel bodyPanel = new Panel { Dock = DockStyle.Fill };

            if (!IsReadOnly)
            {
                Panel rightPanel = new Panel { Dock = DockStyle.Left, Width = 60, BackColor = Color.Transparent, Padding = new Padding(2, 0, 0, 0) };
                TableLayoutPanel rightBtnLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0) };
                rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
                rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

                RoundedButton btnInfo = new RoundedButton { Text = "资讯   ", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Font = new Font("微软雅黑", 9F), Cursor = Cursors.Hand };
                btnInfo.Click += (s, e) => OnInfoClicked?.Invoke(this, this.MatchData);

                RoundedButton btnAnalysis = new RoundedButton { Text = "分析   ", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Font = new Font("微软雅黑", 9F), Cursor = Cursors.Hand };
                btnAnalysis.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);

                rightBtnLayout.Controls.Add(btnInfo, 0, 0);
                rightBtnLayout.Controls.Add(btnAnalysis, 0, 1);
                rightPanel.Controls.Add(rightBtnLayout);
                bodyPanel.Controls.Add(rightPanel);
            }

            Panel tableContainer = new Panel { Dock = DockStyle.Left, Width = 520, BackColor = Color.Transparent };
            TableLayoutPanel oddsTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, CellBorderStyle = TableLayoutPanelCellBorderStyle.Single, Margin = new Padding(0), BackColor = ColorTranslator.FromHtml("#EDEDED") };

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

            Font textFont = new Font("微软雅黑", 10F);
            Font oddsFont = new Font("微软雅黑", 11F);

            Panel pnlZero = new Panel { Name = "pnlZero", Dock = DockStyle.Fill, BackColor = ColorTranslator.FromHtml("#EDEDED") };
            pnlZero.Paint += (s, e) =>
            {
                var p = (Panel)s;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int circleSize = 24;
                Rectangle rect = new Rectangle((p.Width - circleSize) / 2, (p.Height - circleSize) / 2, circleSize, circleSize);
                using (Brush bgBrush = new SolidBrush(Color.Gray)) e.Graphics.FillEllipse(bgBrush, rect);
                using (Font f = new Font("微软雅黑", 11F, FontStyle.Bold))
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    e.Graphics.DrawString("0", f, textBrush, new RectangleF(0, 0, p.Width, p.Height), sf);
                }
            };
            oddsTable.Controls.Add(pnlZero, 0, 0);

            _pnlHadWin = CreateOptionPanel("胜", "lblHadWin", "h", false, textFont, oddsFont);
            _pnlHadWin.Name = "pnlHadWin"; oddsTable.Controls.Add(_pnlHadWin, 1, 0);
            _pnlHadDraw = CreateOptionPanel("平", "lblHadDraw", "d", false, textFont, oddsFont);
            _pnlHadDraw.Name = "pnlHadDraw"; oddsTable.Controls.Add(_pnlHadDraw, 2, 0);
            _pnlHadLose = CreateOptionPanel("负", "lblHadLose", "a", false, textFont, oddsFont);
            _pnlHadLose.Name = "pnlHadLose"; oddsTable.Controls.Add(_pnlHadLose, 3, 0);

            Panel pnlGoalContainer = new Panel { Name = "pnlGoalContainer", Dock = DockStyle.Fill, BackColor = ColorTranslator.FromHtml("#EDEDED") };
            pnlGoalContainer.Paint += (s, e) =>
            {
                var p = (Panel)s;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                string text = MatchData.GoalLine;
                Color bgColor = Color.LimeGreen;
                if (string.IsNullOrEmpty(text) || text == "0" || text == "-") { text = "-"; bgColor = Color.Silver; }
                else if (text.StartsWith("-")) { bgColor = Color.DeepPink; }
                int circleSize = 24;
                Rectangle rect = new Rectangle((p.Width - circleSize) / 2, (p.Height - circleSize) / 2, circleSize, circleSize);
                using (Brush bgBrush = new SolidBrush(bgColor)) e.Graphics.FillEllipse(bgBrush, rect);
                using (Font f = new Font("微软雅黑", 10F, FontStyle.Bold))
                using (Brush textBrush = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    e.Graphics.DrawString(text, f, textBrush, new RectangleF(0, 0, p.Width, p.Height), sf);
                }
            };
            oddsTable.Controls.Add(pnlGoalContainer, 0, 1);

            _pnlHhadWin = CreateOptionPanel("胜", "lblHhadWin", "h", true, textFont, oddsFont);
            _pnlHhadWin.Name = "pnlHhadWin"; oddsTable.Controls.Add(_pnlHhadWin, 1, 1);
            _pnlHhadDraw = CreateOptionPanel("平", "lblHhadDraw", "d", true, textFont, oddsFont);
            _pnlHhadDraw.Name = "pnlHhadDraw"; oddsTable.Controls.Add(_pnlHhadDraw, 2, 1);
            _pnlHhadLose = CreateOptionPanel("负", "lblHhadLose", "a", true, textFont, oddsFont);
            _pnlHhadLose.Name = "pnlHhadLose"; oddsTable.Controls.Add(_pnlHhadLose, 3, 1);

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

            addBorderAndTagPaint(pnlGoalContainer, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(_pnlHhadWin, () => MatchData.HhadIsSingle, true);
            addBorderAndTagPaint(_pnlHhadDraw, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(_pnlHhadLose, () => MatchData.HhadIsSingle, false);

            tableContainer.Controls.Add(oddsTable);
            bodyPanel.Controls.Add(tableContainer);

            Panel pnlTeams = new Panel { Name = "pnlTeams", Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };
            Label lblHomeRank = new Label { Name = "lblHomeRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };
            Label lblHomeTeam = new Label { Name = "lblHomeTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };

            Label lblVs = new Label { Name = "lblVs", AutoSize = true, Text = " VS ", Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            Label lblScoreDisplay = new Label { Name = "lblScoreDisplay", AutoSize = true, Text = "", Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Red, BackColor = Color.Transparent, Visible = false };
            TextBox txtHomeScore = new TextBox { Name = "txtHomeScore", Width = 35, Font = new Font("微软雅黑", 12F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Visible = false, BorderStyle = BorderStyle.FixedSingle };
            Label lblColon = new Label { Name = "lblColon", AutoSize = true, Text = " : ", Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent, Visible = false };
            TextBox txtAwayScore = new TextBox { Name = "txtAwayScore", Width = 35, Font = new Font("微软雅黑", 12F, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, Visible = false, BorderStyle = BorderStyle.FixedSingle };

            Label lblAwayTeam = new Label { Name = "lblAwayTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            Label lblAwayRank = new Label { Name = "lblAwayRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };

            KeyPressEventHandler onlyDigits = (s, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            txtHomeScore.KeyPress += onlyDigits;
            txtAwayScore.KeyPress += onlyDigits;

            EventHandler scoreChanged = (s, e) =>
            {
                if (_isUpdatingUI) return;
                _isUpdatingUI = true;
                if (int.TryParse(txtHomeScore.Text, out int h)) MatchData.HomeScore = h;
                else MatchData.HomeScore = null;
                if (int.TryParse(txtAwayScore.Text, out int a)) MatchData.AwayScore = a;
                else MatchData.AwayScore = null;
                _isUpdatingUI = false;

                UpdateOddsGreyedOutState();
                OnScoreChanged?.Invoke(this);
            };
            txtHomeScore.TextChanged += scoreChanged;
            txtAwayScore.TextChanged += scoreChanged;

            pnlTeams.Controls.AddRange(new Control[] { lblHomeRank, lblHomeTeam, lblVs, lblScoreDisplay, txtHomeScore, lblColon, txtAwayScore, lblAwayTeam, lblAwayRank });
            pnlTeams.Resize += (s, e) => ArrangeTeams(pnlTeams);

            centerPanel.Controls.Add(bodyPanel);
            centerPanel.Controls.Add(pnlTeams);

            this.Controls.Add(centerPanel);
            this.Controls.Add(leftPanel);
        }

        private Panel CreateOptionPanel(string title, string labelName, string optionCode, bool isHhad, Font textFont, Font oddsFont)
        {
            Panel pnl = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Cursor = IsReadOnly ? Cursors.Default : Cursors.Hand, Margin = new Padding(0) };
            TableLayoutPanel innerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.Transparent };
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60F));

            Label lblTitle = new Label { Text = title, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = textFont, ForeColor = Color.Black, BackColor = Color.Transparent, Padding = new Padding(15, 0, 0, 0), AutoSize = false, Margin = new Padding(0) };
            Label lblOdds = new Label { Name = labelName, Text = "-", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = oddsFont, ForeColor = Color.Black, BackColor = Color.Transparent, Padding = new Padding(0, 0, 10, 0), AutoSize = false, Margin = new Padding(0) };

            innerLayout.Controls.Add(lblTitle, 0, 0);
            innerLayout.Controls.Add(lblOdds, 1, 0);
            pnl.Controls.Add(innerLayout);

            if (!IsReadOnly)
            {
                EventHandler cellClick = (s, e) =>
                {
                    if (lblOdds.Text == "-" || string.IsNullOrEmpty(lblOdds.Text)) return;
                    List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
                    if (selectedList == null)
                    {
                        selectedList = new List<string>();
                        if (isHhad) MatchData.SelectedHhad = selectedList;
                        else MatchData.SelectedHad = selectedList;
                    }
                    bool isSelected = selectedList.Contains(optionCode);
                    if (isSelected) selectedList.Remove(optionCode);
                    else selectedList.Add(optionCode);

                    BindOptionData(lblOdds.Name, optionCode, isHhad, lblOdds.Text);
                    UpdateOddsGreyedOutState();
                    OnSelectionChanged?.Invoke(this, this.MatchData);
                };
                pnl.Click += cellClick;
                innerLayout.Click += cellClick;
                lblTitle.Click += cellClick;
                lblOdds.Click += cellClick;
            }
            return pnl;
        }

        // 更新置灰状态（核心修改点）
        public void UpdateOddsGreyedOutState()
        {
            // 1. 先重置所有选项为初始底色（选中的红，未选的白）
            ResetAllPanelColors();

            // 2. 如果比分没填全，直接返回
            if (MatchData.HomeScore == null || MatchData.AwayScore == null) return;

            int home = MatchData.HomeScore.Value;
            int away = MatchData.AwayScore.Value;
            int goal = 0;
            int.TryParse(MatchData.GoalLine, out goal);

            string hadResult = home > away ? "h" : (home == away ? "d" : "a");
            string hhadResult = (home + goal) > away ? "h" : ((home + goal) == away ? "d" : "a");

            // 3. 只有选中的，并且猜错的，才置灰
            ApplyGreyIfWrong(_pnlHadWin, "h", MatchData.SelectedHad, hadResult);
            ApplyGreyIfWrong(_pnlHadDraw, "d", MatchData.SelectedHad, hadResult);
            ApplyGreyIfWrong(_pnlHadLose, "a", MatchData.SelectedHad, hadResult);

            ApplyGreyIfWrong(_pnlHhadWin, "h", MatchData.SelectedHhad, hhadResult);
            ApplyGreyIfWrong(_pnlHhadDraw, "d", MatchData.SelectedHhad, hhadResult);
            ApplyGreyIfWrong(_pnlHhadLose, "a", MatchData.SelectedHhad, hhadResult);
        }

        private void ResetAllPanelColors()
        {
            SetPanelColor(_pnlHadWin, "h", false);
            SetPanelColor(_pnlHadDraw, "d", false);
            SetPanelColor(_pnlHadLose, "a", false);
            SetPanelColor(_pnlHhadWin, "h", true);
            SetPanelColor(_pnlHhadDraw, "d", true);
            SetPanelColor(_pnlHhadLose, "a", true);
        }

        private void ApplyGreyIfWrong(Panel pnl, string code, List<string> selectedList, string actualResult)
        {
            bool isSelected = selectedList != null && selectedList.Contains(code);
            // 如果选中了，且没中，置灰
            if (isSelected && code != actualResult)
            {
                var lblTitle = (Label)pnl.Controls[0].Controls[0];
                var lblOdds = (Label)pnl.Controls[0].Controls[1];

                // 【修改点】加深背景颜色
                pnl.BackColor = Color.FromArgb(200, 200, 200);
                // 【修改点】加深文字颜色（深灰）
                lblTitle.ForeColor = Color.DimGray;
                lblOdds.ForeColor = Color.DimGray;
            }
        }

        private void SetPanelColor(Panel pnl, string code, bool isHhad)
        {
            var lblTitle = (Label)pnl.Controls[0].Controls[0];
            var lblOdds = (Label)pnl.Controls[0].Controls[1];
            List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
            bool isSelected = selectedList != null && selectedList.Contains(code);

            pnl.BackColor = isSelected ? ColorTranslator.FromHtml("#DC143C") : Color.White;
            lblTitle.ForeColor = isSelected ? Color.White : Color.Black;
            lblOdds.ForeColor = isSelected ? Color.White : Color.Black;
            lblTitle.Font = new Font(lblTitle.Font, isSelected ? FontStyle.Bold : FontStyle.Regular);
            lblOdds.Font = new Font(lblOdds.Font, isSelected ? FontStyle.Bold : FontStyle.Regular);
        }

        private void ArrangeTeams(Panel pnlTeams)
        {
            if (pnlTeams.Controls.Count < 9) return;
            Label lblHomeRank = (Label)pnlTeams.Controls["lblHomeRank"];
            Label lblHomeTeam = (Label)pnlTeams.Controls["lblHomeTeam"];
            Label lblVs = (Label)pnlTeams.Controls["lblVs"];
            Label lblScoreDisplay = (Label)pnlTeams.Controls["lblScoreDisplay"];
            TextBox txtHomeScore = (TextBox)pnlTeams.Controls["txtHomeScore"];
            Label lblColon = (Label)pnlTeams.Controls["lblColon"];
            TextBox txtAwayScore = (TextBox)pnlTeams.Controls["txtAwayScore"];
            Label lblAwayTeam = (Label)pnlTeams.Controls["lblAwayTeam"];
            Label lblAwayRank = (Label)pnlTeams.Controls["lblAwayRank"];

            bool hasScore = MatchData.HomeScore != null && MatchData.AwayScore != null;
            txtHomeScore.Visible = _isScoreEditable;
            txtAwayScore.Visible = _isScoreEditable;
            lblColon.Visible = _isScoreEditable;
            lblScoreDisplay.Visible = !_isScoreEditable && hasScore;
            lblVs.Visible = !_isScoreEditable && !hasScore;

            if (hasScore && !_isScoreEditable)
                lblScoreDisplay.Text = $"{MatchData.HomeScore} : {MatchData.AwayScore}";

            int totalWidth = lblHomeRank.Width + lblHomeTeam.Width + lblAwayTeam.Width + lblAwayRank.Width;

            if (lblVs.Visible) totalWidth += lblVs.Width;
            if (lblScoreDisplay.Visible) totalWidth += lblScoreDisplay.Width;
            if (txtHomeScore.Visible) totalWidth += txtHomeScore.Width + lblColon.Width + txtAwayScore.Width;

            int startX = (pnlTeams.Width - totalWidth) / 2;
            if (startX < 0) startX = 0;
            int centerY = pnlTeams.Height / 2;

            lblHomeRank.Location = new Point(startX, centerY - lblHomeRank.Height / 2 + 3);
            startX += lblHomeRank.Width;
            lblHomeTeam.Location = new Point(startX, centerY - lblHomeTeam.Height / 2 + 3);
            startX += lblHomeTeam.Width;

            if (lblVs.Visible)
            {
                lblVs.Location = new Point(startX, centerY - lblVs.Height / 2 + 3);
                startX += lblVs.Width;
            }
            if (lblScoreDisplay.Visible)
            {
                lblScoreDisplay.Location = new Point(startX, centerY - lblScoreDisplay.Height / 2 + 3);
                startX += lblScoreDisplay.Width;
            }
            if (txtHomeScore.Visible)
            {
                txtHomeScore.Location = new Point(startX, centerY - txtHomeScore.Height / 2);
                startX += txtHomeScore.Width;
                lblColon.Location = new Point(startX, centerY - lblColon.Height / 2 + 3);
                startX += lblColon.Width;
                txtAwayScore.Location = new Point(startX, centerY - txtAwayScore.Height / 2);
                startX += txtAwayScore.Width;
            }

            lblAwayTeam.Location = new Point(startX, centerY - lblAwayTeam.Height / 2 + 3);
            startX += lblAwayTeam.Width;
            lblAwayRank.Location = new Point(startX, centerY - lblAwayRank.Height / 2 + 3);
        }

        private void BindData()
        {
            this.Controls.Find("lblMatchNum", true)[0].Text = MatchData.MatchNum;
            this.Controls.Find("lblLeague", true)[0].Text = MatchData.LeagueAbbName;

            var timeStr = MatchData.MatchTime;
            if (DateTime.TryParse(timeStr, out var time)) timeStr = time.ToString("HH:mm");
            else
            {
                var parts = timeStr?.Split(':');
                if (parts != null && parts.Length >= 2) timeStr = $"{parts[0]}:{parts[1]}";
            }
            this.Controls.Find("lblTime", true)[0].Text = timeStr;

            var pnlTeams = (Panel)this.Controls.Find("pnlTeams", true)[0];
            ((Label)pnlTeams.Controls["lblHomeRank"]).Text = MatchData.HomeRank;
            ((Label)pnlTeams.Controls["lblHomeTeam"]).Text = MatchData.HomeTeamAbbName;
            ((Label)pnlTeams.Controls["lblAwayTeam"]).Text = MatchData.AwayTeamAbbName;
            ((Label)pnlTeams.Controls["lblAwayRank"]).Text = MatchData.AwayRank;

            _isUpdatingUI = true;
            if (MatchData.HomeScore != null) pnlTeams.Controls["txtHomeScore"].Text = MatchData.HomeScore.ToString();
            if (MatchData.AwayScore != null) pnlTeams.Controls["txtAwayScore"].Text = MatchData.AwayScore.ToString();
            _isUpdatingUI = false;

            ArrangeTeams(pnlTeams);

            var lblLeague = (Label)this.Controls.Find("lblLeague", true)[0];
            lblLeague.BackColor = ColorTranslator.FromHtml("#" + MatchData.BackColor);

            BindOptionData("lblHadWin", "h", false, MatchData.HadWin);
            BindOptionData("lblHadDraw", "d", false, MatchData.HadDraw);
            BindOptionData("lblHadLose", "a", false, MatchData.HadLose);

            BindOptionData("lblHhadWin", "h", true, MatchData.HhadWin);
            BindOptionData("lblHhadDraw", "d", true, MatchData.HhadDraw);
            BindOptionData("lblHhadLose", "a", true, MatchData.HhadLose);

            UpdateOddsGreyedOutState();
        }

        private void BindOptionData(string lblName, string optionCode, bool isHhad, string oddsValue)
        {
            var lblOdds = (Label)this.Controls.Find(lblName, true)[0];
            lblOdds.Text = string.IsNullOrEmpty(oddsValue) ? "-" : oddsValue;
            var pnl = (Panel)lblOdds.Parent.Parent;
            SetPanelColor(pnl, optionCode, isHhad);
        }
    }

    public class RoundedButton : Button
    {
        public int CornerRadius = 6;

        public RoundedButton()
        {
            this.FlatStyle = FlatStyle.Flat;
            this.FlatAppearance.BorderColor = Color.FromArgb(220, 220, 220);
            this.FlatAppearance.BorderSize = 1;
            this.BackColor = Color.White;
            this.ForeColor = Color.Black;
            this.Cursor = Cursors.Hand;
            this.Font = new Font("微软雅黑", 9F);

            this.SizeChanged += (s, e) => UpdateRegion();
        }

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