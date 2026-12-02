namespace SporteryForFun
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    public class MatchCardControl : UserControl
    {
        public MatchModel MatchData { get; private set; }
        public event EventHandler<MatchModel> OnMatchClicked;

        public MatchCardControl(MatchModel match)
        {
            this.MatchData = match;
            InitializeUI();
            BindData();
        }

        private void InitializeUI()
        {
            this.Size = new Size(680, 100);
            this.BackColor = ColorTranslator.FromHtml("#EDEDED");
            this.BorderStyle = BorderStyle.None;
            this.Margin = new Padding(0, 0, 0, 10); // 卡片之间的间距
            this.Cursor = Cursors.Hand;

            // --- 左侧区域 (场次/联赛/时间) ---
            Panel leftPanel = new Panel { Dock = DockStyle.Left, Width = 100 };
            Label lblMatchNum = new Label { Name = "lblMatchNum", Font = new Font("微软雅黑", 12F, FontStyle.Bold), Location = new Point(10, 20), AutoSize = true };
            Label lblLeague = new Label { Name = "lblLeague", BackColor = Color.Maroon, ForeColor = Color.White, Font = new Font("微软雅黑", 9F), Location = new Point(15, 45), AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
            Label lblTime = new Label { Name = "lblTime", Font = new Font("微软雅黑", 10F), Location = new Point(10, 70), AutoSize = true };
            leftPanel.Controls.AddRange(new Control[] { lblMatchNum, lblLeague, lblTime });

            // --- 【修改部分】中间区域 (球队名称与排名混排) ---
            Panel pnlTeams = new Panel { Name = "pnlTeams", Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };

            // 1. 主队排名 (小号灰字)
            Label lblHomeRank = new Label { Name = "lblHomeRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };
            // 2. 主队名称 (大号黑体)
            Label lblHomeTeam = new Label { Name = "lblHomeTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            // 3. VS (大号黑体)
            Label lblVs = new Label { Name = "lblVs", AutoSize = true, Text = " VS ", Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            // 4. 客队名称 (大号黑体)
            Label lblAwayTeam = new Label { Name = "lblAwayTeam", AutoSize = true, Font = new Font("微软雅黑", 12F, FontStyle.Bold), ForeColor = Color.Black, BackColor = Color.Transparent };
            // 5. 客队排名 (小号灰字)
            Label lblAwayRank = new Label { Name = "lblAwayRank", AutoSize = true, Font = new Font("微软雅黑", 9F), ForeColor = Color.Gray, BackColor = Color.Transparent };

            pnlTeams.Controls.AddRange(new Control[] { lblHomeRank, lblHomeTeam, lblVs, lblAwayTeam, lblAwayRank });

            // 绑定 Resize 事件，实时动态居中
            pnlTeams.Resize += (s, e) => ArrangeTeams(pnlTeams);

            // --- 中间区域 (赔率表格) ---
            TableLayoutPanel oddsTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 7,
                RowCount = 2,
                CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
                Margin = new Padding(0)
            };

            // 核心修复1：强制两行高度各占 50%
            oddsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            oddsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            // 列宽设置：第1列固定，后6列均分
            oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30F));
            for (int i = 1; i < 7; i++) oddsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.66F));

            // 辅助方法：创建统一风格的单元格 Label（统一 Margin = 0）
            Label CreateCellLabel(string name, string text, Font font, Color foreColor, Color backColor)
            {
                return new Label
                {
                    Name = name,
                    Text = text,
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = font,
                    ForeColor = foreColor,
                    BackColor = backColor,
                    Margin = new Padding(0) // 消除边距导致的高度错位
                };
            }

            Font textFont = new Font("微软雅黑", 10F);
            Font oddsFont = new Font("微软雅黑", 11F);

            // 第一行: 0 (胜平负)
            oddsTable.Controls.Add(CreateCellLabel("", "0", textFont, Color.Gray, Color.FromArgb(240, 240, 240)), 0, 0);
            oddsTable.Controls.Add(CreateCellLabel("", "胜", textFont, Color.Black, Color.White), 1, 0);
            oddsTable.Controls.Add(CreateCellLabel("lblHadWin", "", oddsFont, Color.Black, Color.White), 2, 0);
            oddsTable.Controls.Add(CreateCellLabel("", "平", textFont, Color.Black, Color.White), 3, 0);
            oddsTable.Controls.Add(CreateCellLabel("lblHadDraw", "", oddsFont, Color.Black, Color.White), 4, 0);
            oddsTable.Controls.Add(CreateCellLabel("", "负", textFont, Color.Black, Color.White), 5, 0);
            oddsTable.Controls.Add(CreateCellLabel("lblHadLose", "", oddsFont, Color.Black, Color.White), 6, 0);

            // 第二行: 让球 (让球胜平负)
            oddsTable.Controls.Add(CreateCellLabel("lblGoalLine", "", textFont, Color.White, Color.HotPink), 0, 1);
            oddsTable.Controls.Add(CreateCellLabel("", "胜", textFont, Color.Black, Color.White), 1, 1);
            oddsTable.Controls.Add(CreateCellLabel("lblHhadWin", "", oddsFont, Color.Black, Color.White), 2, 1);
            oddsTable.Controls.Add(CreateCellLabel("", "平", textFont, Color.Black, Color.White), 3, 1);
            oddsTable.Controls.Add(CreateCellLabel("lblHhadDraw", "", oddsFont, Color.Black, Color.White), 4, 1);
            oddsTable.Controls.Add(CreateCellLabel("", "负", textFont, Color.Black, Color.White), 5, 1);
            oddsTable.Controls.Add(CreateCellLabel("lblHhadLose", "", oddsFont, Color.Black, Color.White), 6, 1);

            Panel centerPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(5) };
            centerPanel.Controls.Add(oddsTable);
            centerPanel.Controls.Add(pnlTeams); // 替换为混排 Panel

            // --- 右侧区域 (更多玩法) ---
            Panel rightPanel = new Panel { Dock = DockStyle.Right, Width = 60 };
            Button btnMore = new Button { Text = "更多\n玩法", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Font = new Font("微软雅黑", 10F) };
            btnMore.FlatAppearance.BorderSize = 0;
            rightPanel.Controls.Add(btnMore);

            this.Controls.Add(centerPanel);
            this.Controls.Add(leftPanel);
            this.Controls.Add(rightPanel);

            // 点击事件绑定
            this.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);
            foreach (Control c in this.Controls) { c.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData); }
            centerPanel.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);

            // 为新的 Panel 及其子控件绑定点击事件
            pnlTeams.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);
            foreach (Control c in pnlTeams.Controls)
            {
                c.Click += (s, e) => OnMatchClicked?.Invoke(this, this.MatchData);
            }
        }

        // --- 【新增】动态排列球队名称与排名的居中算法 ---
        private void ArrangeTeams(Panel pnlTeams)
        {
            if (pnlTeams.Controls.Count < 5) return;

            Label lblHomeRank = (Label)pnlTeams.Controls["lblHomeRank"];
            Label lblHomeTeam = (Label)pnlTeams.Controls["lblHomeTeam"];
            Label lblVs = (Label)pnlTeams.Controls["lblVs"];
            Label lblAwayTeam = (Label)pnlTeams.Controls["lblAwayTeam"];
            Label lblAwayRank = (Label)pnlTeams.Controls["lblAwayRank"];

            // 计算所有文字加起来的总宽度
            int totalWidth = lblHomeRank.Width + lblHomeTeam.Width + lblVs.Width + lblAwayTeam.Width + lblAwayRank.Width;

            // 计算起始 X 坐标（使整体居中）
            int startX = (pnlTeams.Width - totalWidth) / 2;
            if (startX < 0) startX = 0;

            // 计算垂直居中的基准线
            int centerY = pnlTeams.Height / 2;

            // 依次定位每个 Label
            lblHomeRank.Location = new Point(startX, centerY - lblHomeRank.Height / 2 + 3); // 小字微调垂直位置
            startX += lblHomeRank.Width;

            lblHomeTeam.Location = new Point(startX, centerY - lblHomeTeam.Height / 2 + 3);
            startX += lblHomeTeam.Width;

            lblVs.Location = new Point(startX, centerY - lblVs.Height / 2 + 3);
            startX += lblVs.Width;

            lblAwayTeam.Location = new Point(startX, centerY - lblAwayTeam.Height / 2 + 3);
            startX += lblAwayTeam.Width;

            lblAwayRank.Location = new Point(startX, centerY - lblAwayRank.Height / 2 + 3); // 小字微调垂直位置
        }

        private void BindData()
        {
            this.Controls.Find("lblMatchNum", true)[0].Text = MatchData.MatchNum;
            this.Controls.Find("lblLeague", true)[0].Text = MatchData.LeagueAbbName;

            var timeStr = MatchData.MatchTime;
            if (DateTime.TryParse(timeStr, out var time))
            {
                timeStr = time.ToString("HH:mm");
            }
            else
            {
                var parts = timeStr?.Split(':');
                if (parts != null && parts.Length >= 2) timeStr = $"{parts[0]}:{parts[1]}";
            }
            this.Controls.Find("lblTime", true)[0].Text = timeStr;

            // --- 【修改部分】分别给 Panel 中的 5 个 Label 赋值 ---
            var pnlTeams = (Panel)this.Controls.Find("pnlTeams", true)[0];

            // 假设 MatchData 中的 Rank 字段自带中括号（如 [4]），如果没有，可以在这里手动拼接："[" + MatchData.HomeRank + "]"
            ((Label)pnlTeams.Controls["lblHomeRank"]).Text = MatchData.HomeRank;
            ((Label)pnlTeams.Controls["lblHomeTeam"]).Text = MatchData.HomeTeam;
            ((Label)pnlTeams.Controls["lblAwayTeam"]).Text = MatchData.AwayTeam;
            ((Label)pnlTeams.Controls["lblAwayRank"]).Text = MatchData.AwayRank;

            // 赋值完毕后触发一次重排，保证初始显示位置正确
            ArrangeTeams(pnlTeams);

            this.Controls.Find("lblHadWin", true)[0].Text = MatchData.HadWin;
            this.Controls.Find("lblHadDraw", true)[0].Text = MatchData.HadDraw;
            this.Controls.Find("lblHadLose", true)[0].Text = MatchData.HadLose;

            var lblLeague = (Label)this.Controls.Find("lblLeague", true)[0];
            lblLeague.BackColor = ColorTranslator.FromHtml("#" + MatchData.BackColor);

            var lblGoal = (Label)this.Controls.Find("lblGoalLine", true)[0];
            var lblHW = (Label)this.Controls.Find("lblHhadWin", true)[0];
            var lblHD = (Label)this.Controls.Find("lblHhadDraw", true)[0];
            var lblHL = (Label)this.Controls.Find("lblHhadLose", true)[0];

            if (string.IsNullOrEmpty(MatchData.GoalLine) || MatchData.GoalLine == "0")
            {
                lblGoal.Text = "-";
                lblGoal.BackColor = Color.Transparent;
                lblGoal.ForeColor = Color.Gray; // 无让球时字体变灰
                lblHW.Text = "-"; lblHD.Text = "-"; lblHL.Text = "-";
            }
            else
            {
                lblGoal.Text = MatchData.GoalLine;

                // 【新增】根据让球数的正负，动态修改颜色
                if (MatchData.GoalLine.StartsWith("+"))
                    lblGoal.BackColor = ColorTranslator.FromHtml("#7CCD7C");

                lblHW.Text = MatchData.HhadWin;
                lblHD.Text = MatchData.HhadDraw;
                lblHL.Text = MatchData.HhadLose;
            }
        }
    }
}