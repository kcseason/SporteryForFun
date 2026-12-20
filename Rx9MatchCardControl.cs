using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace SporteryForFun
{
    // 任选9场单场卡片：左侧“第N场”，中间 [主] 主队 VS 客队，下方 胜(3)/平(1)/负(0) 三个按钮。
    // 选号模式可点击多选（复式）；只读模式用于选号记录明细，并可在“修改”时录入比分、按赛果置灰。
    /// <summary>
    /// 任选9场比赛卡片控件：选号 + 只读明细 + 比分录入三种用途合一。
    /// </summary>
    public class Rx9MatchCardControl : UserControl
    {
        // 本卡片对应的比赛数据。
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Rx9MatchModel MatchData { get; private set; }
        // 是否只读（记录明细）。
        public bool IsReadOnly { get; private set; }

        // 选择结果变化时触发，供选号面板刷新底部统计。
        public event EventHandler<Rx9MatchModel> SelectionChanged;
        // 比分录入变化时触发，供明细界面实时刷新中奖汇总。
        public event EventHandler<Rx9MatchModel> ScoreChanged;

        // 选中色与官方截图一致（深红/砖红）。
        private static readonly Color SelectedColor = ColorTranslator.FromHtml("#DC143C");
        private static readonly Color WrongGreyColor = Color.FromArgb(200, 200, 200);

        private Label _lblIndex;          // 第N场
        private Label _lblTeams;          // [主] 主队 VS 客队
        private Label _lblLeagueDate;     // 联赛 / 日期（小字）
        private Label _lblResult;         // 赛果角标（只读且已出结果时）
        private Label _lblMatchTime;      // “第N场”正下方的开球时刻（如 22:00）
        private readonly Dictionary<string, Panel> _optionPanels = new Dictionary<string, Panel>();

        // 明细“修改”模式下的比分录入框。
        private TextBox _txtHomeScore, _txtAwayScore;
        private Button _btnApplyScore;
        private bool _isScoreEditable;

        public Rx9MatchCardControl(Rx9MatchModel match, bool readOnly = false)
        {
            MatchData = match ?? throw new ArgumentNullException(nameof(match));
            IsReadOnly = readOnly;
            BuildUi();
            RefreshView();
        }

        // 构建界面。
        private void BuildUi()
        {
            this.Width = 680;
            this.Height = 110;
            this.BackColor = ColorTranslator.FromHtml("#D1D1D1"); ;
            this.Margin = new Padding(2, 0, 2, 4);

            EnableDoubleBuffer();

            // 第N场（左侧竖排区域）
            _lblIndex = new Label
            {
                Text = $"第{MatchData.MatchNum}场",
                Location = new Point(10, 30),
                Size = new Size(70, 30),
                Font = UiFonts.Get("微软雅黑", 13F, FontStyle.Bold),
                ForeColor = Color.FromArgb(90, 90, 90),
                TextAlign = ContentAlignment.MiddleCenter
            };
            this.Controls.Add(_lblIndex);

            // “第N场”正下方的开球时刻（时:分，如 22:00）；与上方“第N场”合为一组，整体在左侧竖排区域内居中。
            // 接口未取到时刻时该标签自动隐藏，不占视觉位置。
            _lblMatchTime = new Label
            {
                Location = new Point(10, 61),
                Size = new Size(70, 20),
                Font = UiFonts.Get("微软雅黑", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(90, 90, 90),
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = false
            };
            this.Controls.Add(_lblMatchTime);

            // 主队 VS 客队
            _lblTeams = new Label
            {
                Location = new Point(90, 2),
                Size = new Size(480, 30),
                Font = UiFonts.Get("微软雅黑", 12F, FontStyle.Bold),
                ForeColor = Color.Black,
                TextAlign = ContentAlignment.MiddleCenter
            };
            this.Controls.Add(_lblTeams);

            // 联赛 / 比赛日期
            _lblLeagueDate = new Label
            {
                Location = new Point(90, 30),
                Size = new Size(480, 20),
                Font = UiFonts.Get("微软雅黑", 9F),
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleCenter
            };
            this.Controls.Add(_lblLeagueDate);

            // 赛果角标（右上）
            _lblResult = new Label
            {
                Location = new Point(580, 8),
                Size = new Size(96, 24),
                Font = UiFonts.Get("微软雅黑", 10F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = false
            };
            this.Controls.Add(_lblResult);

            // 胜 / 平 / 负 三个大按钮
            int btnW = 140, btnH = 50, gap = 10, startX = 100, y = 56;
            CreateOption("h", "胜", "3", startX, y, btnW, btnH);
            CreateOption("d", "平", "1", startX + (btnW + gap), y, btnW, btnH);
            CreateOption("a", "负", "0", startX + (btnW + gap) * 2, y, btnW, btnH);

            // 明细修改模式下的比分录入行（默认隐藏）
            int sy = 130;
            var lblScoreTip = new Label
            {
                Text = "录入比分",
                Location = new Point(100, sy + 4),
                Size = new Size(70, 22),
                Font = UiFonts.Get("微软雅黑", 9F),
                ForeColor = Color.DimGray,
                TextAlign = ContentAlignment.MiddleLeft,
                Visible = false,
                Name = "lblScoreTip"
            };
            _txtHomeScore = new TextBox
            {
                Location = new Point(176, sy),
                Size = new Size(46, 26),
                Font = UiFonts.Get("微软雅黑", 11F),
                TextAlign = HorizontalAlignment.Center,
                Visible = false
            };
            var lblColon = new Label
            {
                Text = ":",
                Location = new Point(226, sy + 3),
                Size = new Size(12, 22),
                Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
                Visible = false,
                Name = "lblColon"
            };
            _txtAwayScore = new TextBox
            {
                Location = new Point(240, sy),
                Size = new Size(46, 26),
                Font = UiFonts.Get("微软雅黑", 11F),
                TextAlign = HorizontalAlignment.Center,
                Visible = false
            };
            _btnApplyScore = new Button
            {
                Text = "确定赛果",
                Location = new Point(296, sy - 2),
                Size = new Size(86, 28),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("微软雅黑", 9F),
                Visible = false
            };
            _btnApplyScore.FlatAppearance.BorderColor = Color.LightGray;
            _btnApplyScore.Click += BtnApplyScore_Click;

            this.Controls.Add(lblScoreTip);
            this.Controls.Add(_txtHomeScore);
            this.Controls.Add(lblColon);
            this.Controls.Add(_txtAwayScore);
            this.Controls.Add(_btnApplyScore);
        }

        // 创建一个胜/平/负选项面板：上标题（胜平负）、下数字（3/1/0）。
        private void CreateOption(string code, string title, string digit, int x, int y, int w, int h)
        {
            var panel = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = Color.White,
                Cursor = IsReadOnly ? Cursors.Default : Cursors.Hand,
                Tag = code
            };
            var path = new GraphicsPath();
            int r = 8;
            path.AddArc(0, 0, r, r, 180, 90);
            path.AddArc(w - r, 0, r, r, 270, 90);
            path.AddArc(w - r, h - r, r, r, 0, 90);
            path.AddArc(0, h - r, r, r, 90, 90);
            path.CloseFigure();
            panel.Region = new Region(path);
            panel.Paint += (s, e) =>
            {
                var p = (Panel)s;
                using var border = new Pen(Color.FromArgb(225, 225, 225), 1);
                var rect = new Rectangle(0, 0, p.Width - 1, p.Height - 1);
                e.Graphics.DrawRoundedRectangle(border, rect, 8);
                string title2 = title;
                // 【重要】UiFonts.Get 返回的是全局共享缓存字体：同一组合（字体名+字号+字形）
                // 始终是同一个 Font 实例，由 UiFonts 统一持有到进程结束。
                // 这里只能“借用”，绝对不能用 using/Dispose 释放它，否则本次绘制结束后，
                // 后续任何一次重绘（点击 Invalidate、刷新）再把已释放的字体交给 DrawString，
                // GDI+ 就会抛出 ArgumentException：“Parameter is not valid.”。
                Font fTitle = UiFonts.Get("微软雅黑", 13F, FontStyle.Bold);
                Font fDigit = UiFonts.Get("微软雅黑", 17F, FontStyle.Bold);
                // StringFormat 是每次绘制自建的独立对象，用 using 正常释放，避免 GDI 句柄泄漏。
                Color digitColor = panel.BackColor == SelectedColor ? Color.White : Color.FromArgb(70, 70, 70);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using var bTitle = new SolidBrush(digitColor);
                e.Graphics.DrawString(title2, fTitle, bTitle, new RectangleF(0, 2, p.Width, 22), sf);
                using var bDigit = new SolidBrush(digitColor);
                e.Graphics.DrawString(digit, fDigit, bDigit, new RectangleF(0, 22, p.Width, 30), sf);
            };
            if (!IsReadOnly)
            {
                panel.Click += (s, e) => ToggleSelection(code);
            }
            _optionPanels[code] = panel;
            this.Controls.Add(panel);
        }

        // 切换某个结果的选中状态（同一卡片内可多选=复式）。
        private void ToggleSelection(string code)
        {
            if (IsReadOnly) return;
            var sel = MatchData.SelectedHad ??= new List<string>();
            if (sel.Contains(code)) sel.Remove(code);
            else sel.Add(code);
            // 手动选择后以用户选择为准，清掉接口预置赛果字段不影响选号（赛果仅在明细使用）。
            RefreshView();
            SelectionChanged?.Invoke(this, MatchData);
        }

        // 开启双缓冲，减少批量刷新闪烁。
        private void EnableDoubleBuffer()
        {
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(this, true, null);
        }

        // 明细“修改”时调用：显示比分录入框。
        public void SetScoreEditable(bool editable)
        {
            _isScoreEditable = editable;
            foreach (Control c in this.Controls)
            {
                if (c.Name == "lblScoreTip" || c.Name == "lblColon") c.Visible = editable;
            }
            _txtHomeScore.Visible = editable;
            _txtAwayScore.Visible = editable;
            _btnApplyScore.Visible = editable;
            if (editable)
            {
                this.Height = 168;
                _txtHomeScore.Text = MatchData.HomeScore?.ToString() ?? "";
                _txtAwayScore.Text = MatchData.AwayScore?.ToString() ?? "";
            }
            else
            {
                this.Height = 150;
            }
        }

        // 应用录入的比分，并据此设置赛果。
        private void BtnApplyScore_Click(object sender, EventArgs e)
        {
            if (!int.TryParse(_txtHomeScore.Text.Trim(), out int hs) ||
                !int.TryParse(_txtAwayScore.Text.Trim(), out int aw))
            {
                MessageBox.Show("请输入正确的比分（非负整数）", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (hs < 0 || aw < 0)
            {
                MessageBox.Show("比分不能为负数", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MatchData.HomeScore = hs;
            MatchData.AwayScore = aw;
            // 手动录入比分后，以比分赛果为准。
            MatchData.ActualResult = MatchData.ResultFromScore();
            RefreshView();
            ScoreChanged?.Invoke(this, MatchData);
        }

        // 按当前数据重绘：队名、选中高亮、错误置灰、赛果角标。
        public void RefreshView()
        {
            string home = string.IsNullOrEmpty(MatchData.HomeTeamName) ? MatchData.HomeTeamAbbName : MatchData.HomeTeamName;
            string away = string.IsNullOrEmpty(MatchData.AwayTeamName) ? MatchData.AwayTeamAbbName : MatchData.AwayTeamName;
            _lblTeams.Text = $"[主] {home}  VS  {away} [客]";

            // 开球时刻（如 22:00）：优先用数据服务按比赛 Id 补齐的 MatchTime，
            // 其次尝试从日期串里取时分（仅当原始串确实带时刻时才显示），取不到则隐藏。
            string matchTime = string.IsNullOrEmpty(MatchData.MatchTime)
                ? ExtractClock(MatchData.MatchDate)
                : MatchData.MatchTime;
            _lblMatchTime.Text = matchTime;
            _lblMatchTime.Visible = !string.IsNullOrEmpty(matchTime);

            string date = MatchData.MatchDate ?? "";
            _lblLeagueDate.Text = string.IsNullOrEmpty(date) ? MatchData.LeagueAbbName : $"{MatchData.LeagueAbbName}　{date}";

            string result = !string.IsNullOrEmpty(MatchData.ActualResult)
                ? MatchData.ActualResult
                : MatchData.ResultFromScore();

            foreach (var kv in _optionPanels)
            {
                string code = kv.Key;
                var panel = kv.Value;
                bool selected = MatchData.SelectedHad != null && MatchData.SelectedHad.Contains(code);
                bool wrong = IsReadOnly && result != null && selected && code != result;

                if (wrong)
                {
                    panel.BackColor = WrongGreyColor;
                }
                else if (selected)
                {
                    panel.BackColor = SelectedColor;
                }
                else
                {
                    panel.BackColor = Color.White;
                }
                panel.Invalidate();
            }

            // 赛果角标
            if (IsReadOnly && result != null)
            {
                _lblResult.Visible = true;
                _lblResult.Text = result switch { "h" => "主胜", "d" => "平", "a" => "主负", _ => "" };
                bool hit = MatchData.IsHit();
                _lblResult.BackColor = hit ? Color.FromArgb(255, 240, 206) : Color.FromArgb(235, 235, 235);
                _lblResult.ForeColor = hit ? Color.FromArgb(180, 95, 6) : Color.Gray;
            }
            else
            {
                _lblResult.Visible = false;
            }
        }

        // 从时间串里取“时:分”；只有日期（无冒号、无 T）时返回空串，避免被解析成 00:00 而误显示。
        private static string ExtractClock(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            if (raw.IndexOf(':') < 0 && raw.IndexOf('T') < 0) return "";
            return DateTime.TryParse(raw, out var dt) ? dt.ToString("HH:mm") : "";
        }
    }

    // 圆角矩形扩展（.NET Framework 自带 Graphics 没有 DrawRoundedRectangle，这里补一个）。
    internal static class GraphicsRoundedRectExtensions
    {
        public static void DrawRoundedRectangle(this Graphics g, Pen pen, Rectangle bounds, int radius)
        {
            using var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }
    }
}
