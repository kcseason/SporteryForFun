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

        public event EventHandler<MatchModel> OnMatchClicked;
        public event EventHandler<MatchModel> OnSelectionChanged;
        public event EventHandler<MatchModel> OnInfoClicked; // 【新增】

        public MatchCardControl(MatchModel match)
        {
            this.MatchData = match;
            InitializeUI();
            BindData();
        }

        private void InitializeUI()
        {
            // 保持卡片总宽度 680 不变
            this.Size = new Size(680, 120);
            this.BackColor = ColorTranslator.FromHtml("#EDEDED");
            this.BorderStyle = BorderStyle.None;
            this.Margin = new Padding(0, 0, 0, 10);
            this.Cursor = Cursors.Hand;

            // ================= 1. 左侧区域 =================
            Panel leftPanel = new Panel { Dock = DockStyle.Left, Width = 80 };
            Label lblMatchNum = new Label { Name = "lblMatchNum", Font = new Font("微软雅黑", 12F, FontStyle.Bold), Location = new Point(10, 20), AutoSize = true };
            Label lblLeague = new Label { Name = "lblLeague", BackColor = Color.Maroon, ForeColor = Color.White, Font = new Font("微软雅黑", 9F), Location = new Point(10, 45), AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
            Label lblTime = new Label { Name = "lblTime", Font = new Font("微软雅黑", 10F), Location = new Point(10, 70), AutoSize = true };
            leftPanel.Controls.AddRange(new Control[] { lblMatchNum, lblLeague, lblTime });

            // ================= 2. 主区域容器 =================
            Panel centerPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(5, 0, 0, 0) };

            // 2.1 底部主体（包含表格和按钮，Dock=Fill 先加）
            Panel bodyPanel = new Panel { Dock = DockStyle.Fill };

            // 2.1.1 右侧按钮 (Dock=Left 先加)
            Panel rightPanel = new Panel { Dock = DockStyle.Left, Width = 60, BackColor = Color.Transparent, Padding = new Padding(2, 0, 0, 0) };
            TableLayoutPanel rightBtnLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            rightBtnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            RoundedButton btnInfo = new RoundedButton
            {
                Text = "资讯   ",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Font = new Font("微软雅黑", 9F),
                Cursor = Cursors.Hand
            };
            // 【修改】不再弹窗，而是触发 OnInfoClicked 事件
            btnInfo.Click += (s, e) => OnInfoClicked?.Invoke(this, this.MatchData);

            RoundedButton btnAnalysis = new RoundedButton
            {
                Text = "分析   ",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
                Font = new Font("微软雅黑", 9F),
                Cursor = Cursors.Hand
            };
            btnAnalysis.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);

            rightBtnLayout.Controls.Add(btnInfo, 0, 0);
            rightBtnLayout.Controls.Add(btnAnalysis, 0, 1);
            rightPanel.Controls.Add(rightBtnLayout);

            // 2.1.2 左侧赔率表格 (Dock=Left 后加，会占据最左侧)
            Panel tableContainer = new Panel { Dock = DockStyle.Left, Width = 520, BackColor = Color.Transparent };
            TableLayoutPanel oddsTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
                Margin = new Padding(0),
                BackColor = ColorTranslator.FromHtml("#EDEDED")
            };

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

                    if (rowHeights.Length > 1)
                    {
                        e.Graphics.DrawLine(bgPen, 0, rowHeights[0], colWidth, rowHeights[0]);
                    }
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

            // --- 第一行: 胜平负 ---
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

            Panel pHadWin = CreateOptionPanel("胜", "lblHadWin", "h", false, textFont, oddsFont);
            pHadWin.Name = "pnlHadWin"; oddsTable.Controls.Add(pHadWin, 1, 0);
            Panel pHadDraw = CreateOptionPanel("平", "lblHadDraw", "d", false, textFont, oddsFont);
            pHadDraw.Name = "pnlHadDraw"; oddsTable.Controls.Add(pHadDraw, 2, 0);
            Panel pHadLose = CreateOptionPanel("负", "lblHadLose", "a", false, textFont, oddsFont);
            pHadLose.Name = "pnlHadLose"; oddsTable.Controls.Add(pHadLose, 3, 0);

            // --- 第二行: 让球胜平负 ---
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

            Panel pHhadWin = CreateOptionPanel("胜", "lblHhadWin", "h", true, textFont, oddsFont);
            pHhadWin.Name = "pnlHhadWin"; oddsTable.Controls.Add(pHhadWin, 1, 1);
            Panel pHhadDraw = CreateOptionPanel("平", "lblHhadDraw", "d", true, textFont, oddsFont);
            pHhadDraw.Name = "pnlHhadDraw"; oddsTable.Controls.Add(pHhadDraw, 2, 1);
            Panel pHhadLose = CreateOptionPanel("负", "lblHhadLose", "a", true, textFont, oddsFont);
            pHhadLose.Name = "pnlHhadLose"; oddsTable.Controls.Add(pHhadLose, 3, 1);

            // 绘制红框和“单”字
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
            addBorderAndTagPaint(pHadWin, () => MatchData.HadIsSingle, true);
            addBorderAndTagPaint(pHadDraw, () => MatchData.HadIsSingle, false);
            addBorderAndTagPaint(pHadLose, () => MatchData.HadIsSingle, false);

            addBorderAndTagPaint(pnlGoalContainer, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(pHhadWin, () => MatchData.HhadIsSingle, true);
            addBorderAndTagPaint(pHhadDraw, () => MatchData.HhadIsSingle, false);
            addBorderAndTagPaint(pHhadLose, () => MatchData.HhadIsSingle, false);

            tableContainer.Controls.Add(oddsTable);

            // 组装底部主体
            bodyPanel.Controls.Add(rightPanel);     // 先加，会在右侧
            bodyPanel.Controls.Add(tableContainer); // 后加，霸占左侧

            // 2.2 顶部球队信息 (Dock=Top 后加)
            Panel pnlTeams = new Panel { Name = "pnlTeams", Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };
            Label lblHomeRank = new Label { Name = "lblHomeRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };
            Label lblHomeTeam = new Label { Name = "lblHomeTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            Label lblVs = new Label { Name = "lblVs", AutoSize = true, Text = " VS ", Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            Label lblAwayTeam = new Label { Name = "lblAwayTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            Label lblAwayRank = new Label { Name = "lblAwayRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };

            pnlTeams.Controls.AddRange(new Control[] { lblHomeRank, lblHomeTeam, lblVs, lblAwayTeam, lblAwayRank });
            pnlTeams.Resize += (s, e) => ArrangeTeams(pnlTeams);

            // 组装中间主容器
            centerPanel.Controls.Add(bodyPanel);  // 先加 Fill
            centerPanel.Controls.Add(pnlTeams);   // 后加 Top

            // ================= 3. 组装整个卡片 =================
            this.Controls.Add(centerPanel); // 先加 Fill
            this.Controls.Add(leftPanel);   // 后加 Left

            // 点击事件绑定
            EventHandler cardClick = (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);
        }

        private Panel CreateOptionPanel(string title, string labelName, string optionCode, bool isHhad, Font textFont, Font oddsFont)
        {
            Panel pnl = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Cursor = Cursors.Hand,
                Margin = new Padding(0)
            };

            // 彻底解决数字偏上的问题，使用 TableLayoutPanel 强制两端对齐
            TableLayoutPanel innerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = Color.Transparent
            };
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            innerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60F)); // 数字固定占 60 宽度

            Label lblTitle = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = textFont,
                ForeColor = Color.Black,
                BackColor = Color.Transparent,
                Padding = new Padding(15, 0, 0, 0),
                AutoSize = false,
                Margin = new Padding(0)
            };

            Label lblOdds = new Label
            {
                Name = labelName,
                Text = "-",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Font = oddsFont,
                ForeColor = Color.Black,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 0, 10, 0),
                AutoSize = false,
                Margin = new Padding(0)
            };

            innerLayout.Controls.Add(lblTitle, 0, 0);
            innerLayout.Controls.Add(lblOdds, 1, 0);
            pnl.Controls.Add(innerLayout);

            EventHandler cellClick = (s, e) =>
            {
                if (lblOdds.Text == "-" || string.IsNullOrEmpty(lblOdds.Text)) return;

                List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
                bool isSelected = selectedList.Contains(optionCode);

                if (isSelected)
                {
                    selectedList.Remove(optionCode);
                    pnl.BackColor = Color.White;
                    lblTitle.ForeColor = Color.Black;
                    lblOdds.ForeColor = Color.Black;

                    lblTitle.Font = new Font(lblTitle.Font, FontStyle.Regular);
                    lblOdds.Font = new Font(lblOdds.Font, FontStyle.Regular);
                }
                else
                {
                    selectedList.Add(optionCode);
                    pnl.BackColor = ColorTranslator.FromHtml("#DC143C");
                    lblTitle.ForeColor = Color.White;
                    lblOdds.ForeColor = Color.White;

                    lblTitle.Font = new Font(lblTitle.Font, FontStyle.Bold);
                    lblOdds.Font = new Font(lblOdds.Font, FontStyle.Bold);
                }

                OnSelectionChanged?.Invoke(this, this.MatchData);
            };

            pnl.Click += cellClick;
            innerLayout.Click += cellClick;
            lblTitle.Click += cellClick;
            lblOdds.Click += cellClick;

            return pnl;
        }

        private void ArrangeTeams(Panel pnlTeams)
        {
            if (pnlTeams.Controls.Count < 5) return;
            Label lblHomeRank = (Label)pnlTeams.Controls["lblHomeRank"];
            Label lblHomeTeam = (Label)pnlTeams.Controls["lblHomeTeam"];
            Label lblVs = (Label)pnlTeams.Controls["lblVs"];
            Label lblAwayTeam = (Label)pnlTeams.Controls["lblAwayTeam"];
            Label lblAwayRank = (Label)pnlTeams.Controls["lblAwayRank"];

            int totalWidth = lblHomeRank.Width + lblHomeTeam.Width + lblVs.Width + lblAwayTeam.Width + lblAwayRank.Width;
            int startX = (pnlTeams.Width - totalWidth) / 2;
            if (startX < 0) startX = 0;
            int centerY = pnlTeams.Height / 2;

            lblHomeRank.Location = new Point(startX, centerY - lblHomeRank.Height / 2 + 3);
            startX += lblHomeRank.Width;
            lblHomeTeam.Location = new Point(startX, centerY - lblHomeTeam.Height / 2 + 3);
            startX += lblHomeTeam.Width;
            lblVs.Location = new Point(startX, centerY - lblVs.Height / 2 + 3);
            startX += lblVs.Width;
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
            ArrangeTeams(pnlTeams);

            var lblLeague = (Label)this.Controls.Find("lblLeague", true)[0];
            lblLeague.BackColor = ColorTranslator.FromHtml("#" + MatchData.BackColor);

            BindOptionData("lblHadWin", "h", false, MatchData.HadWin);
            BindOptionData("lblHadDraw", "d", false, MatchData.HadDraw);
            BindOptionData("lblHadLose", "a", false, MatchData.HadLose);

            BindOptionData("lblHhadWin", "h", true, MatchData.HhadWin);
            BindOptionData("lblHhadDraw", "d", true, MatchData.HhadDraw);
            BindOptionData("lblHhadLose", "a", true, MatchData.HhadLose);

            this.Controls.Find("pnlZero", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHadWin", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHadDraw", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHadLose", true).FirstOrDefault()?.Invalidate();

            this.Controls.Find("pnlGoalContainer", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHhadWin", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHhadDraw", true).FirstOrDefault()?.Invalidate();
            this.Controls.Find("pnlHhadLose", true).FirstOrDefault()?.Invalidate();
        }

        private void BindOptionData(string lblName, string optionCode, bool isHhad, string oddsValue)
        {
            var lblOdds = (Label)this.Controls.Find(lblName, true)[0];
            lblOdds.Text = string.IsNullOrEmpty(oddsValue) ? "-" : oddsValue;

            var pnl = (Panel)lblOdds.Parent.Parent;
            var lblTitle = (Label)pnl.Controls[0].Controls[0];

            List<string> selectedList = isHhad ? MatchData.SelectedHhad : MatchData.SelectedHad;
            if (selectedList.Contains(optionCode))
            {
                pnl.BackColor = ColorTranslator.FromHtml("#DC143C");
                lblTitle.ForeColor = Color.White;
                lblOdds.ForeColor = Color.White;

                lblTitle.Font = new Font(lblTitle.Font, FontStyle.Bold);
                lblOdds.Font = new Font(lblOdds.Font, FontStyle.Bold);
            }
            else
            {
                pnl.BackColor = Color.White;
                lblTitle.ForeColor = Color.Black;
                lblOdds.ForeColor = Color.Black;

                lblTitle.Font = new Font(lblTitle.Font, FontStyle.Regular);
                lblOdds.Font = new Font(lblOdds.Font, FontStyle.Regular);
            }
        }
    }

    // 原生圆角按钮
    public class RoundedButton : Button
    {
        public int CornerRadius { get; set; } = 6;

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