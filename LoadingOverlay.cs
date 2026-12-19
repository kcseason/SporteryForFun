using System.Drawing.Drawing2D;
using WinFormsTimer = System.Windows.Forms.Timer;   // 显式别名：WinForms 工程的隐式 using 会同时引入 System.Threading 与 System.Windows.Forms，两者都含 Timer，裸用类型名会报“Timer 是不明确的引用”

namespace SporteryForFun
{
    // 全局“数据载入中……”等待层：铺满整个客户区，覆盖工具栏与左右分栏，
    // 在数据取回、界面渲染完成之前挡住用户操作并给出明确的等待反馈。
    // 实现要点：整层“全部自绘”，不放置任何子控件，因此不存在布局、层级与句柄问题；
    // 中部指示条由内部定时器驱动循环滚动，呈现“不确定进度”的等待效果。
    /// <summary>
    /// “数据载入中……”缓冲等待界面。
    /// 用法：由主窗体铺满客户区并置顶显示；耗时操作开始前 Visible = true 并立即刷新一次，
    /// 数据与界面全部生成完毕后再 Visible = false。
    /// </summary>
    public class LoadingOverlay : UserControl
    {
        // 默认提示文案（可通过 SetText 替换）。
        /// <summary>默认提示文案。</summary>
        public const string DefaultText = "数据载入中......";

        // 卡片尺寸与圆角半径（自绘坐标，以客户区中心为基准）。
        /// <summary>等待卡片宽度（像素）。</summary>
        private const int CardWidth = 340;
        /// <summary>等待卡片高度（像素）。</summary>
        private const int CardHeight = 148;
        /// <summary>等待卡片圆角半径（像素）。</summary>
        private const int CardRadius = 10;

        // 指示条尺寸。
        /// <summary>指示条轨道宽度（像素）。</summary>
        private const int BarWidth = 260;
        /// <summary>指示条高度（像素）。</summary>
        private const int BarHeight = 8;
        /// <summary>滚动块宽度（像素）。</summary>
        private const int BarBlockWidth = 70;

        // 指示条滚动参数。
        /// <summary>指示条每帧滚动的像素步长，值越大滚动越快。</summary>
        private const int MarqueeStep = 10;
        /// <summary>指示条动画的刷新间隔（毫秒）。</summary>
        private const int MarqueeIntervalMs = 30;

        // 当前提示文案。
        /// <summary>当前显示的提示文案。</summary>
        private string _text = DefaultText;

        // 指示条滚动相位：滚动块左缘相对轨道左缘的偏移量，循环回起点实现无缝滚动。
        /// <summary>指示条滚动相位（可为负值，表示滚动块尚在轨道左侧之外）。</summary>
        private int _phase;

        // 驱动指示条滚动的定时器。
        /// <summary>驱动指示条滚动动画的定时器。</summary>
        private readonly WinFormsTimer _animTimer;

        /// <summary>
        /// 构造等待层：启用双缓冲与自绘，初始化动画定时器，初始为隐藏状态。
        /// </summary>
        public LoadingOverlay()
        {
            // 自绘 + 双缓冲：避免滚动指示条重绘时闪烁
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Color.FromArgb(240, 243, 247);   // 浅灰蓝底色，遮住下层界面
            Cursor = Cursors.WaitCursor;                  // 等待光标，强化“正在加载”的提示
            Visible = false;
            TabStop = false;

            _animTimer = new WinFormsTimer { Interval = MarqueeIntervalMs };
            _animTimer.Tick += (s, e) =>
            {
                _phase += MarqueeStep;
                // 滚动块完全移出轨道右侧后回到轨道左侧之外，形成循环滚动
                if (_phase > BarWidth + BarBlockWidth) _phase = -BarBlockWidth;
                Invalidate();
            };
        }

        /// <summary>
        /// 设置提示文案；传入空值时回落到默认文案。
        /// </summary>
        /// <param name="text">要显示的提示文案。</param>
        public void SetText(string text)
        {
            _text = string.IsNullOrEmpty(text) ? DefaultText : text;
            Invalidate();
        }

        /// <summary>
        /// 显示/隐藏切换时自动启停指示条动画，避免隐藏后定时器仍在空跑。
        /// </summary>
        /// <param name="e">事件参数。</param>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_animTimer == null) return;

            if (Visible)
            {
                _phase = -BarBlockWidth;   // 每次显示都从轨道左侧之外开始滚动
                _animTimer.Start();
            }
            else
            {
                _animTimer.Stop();
            }
        }

        /// <summary>
        /// 全部绘制集中在此：铺底色 → 居中白色圆角卡片 → 提示文字 → 循环滚动指示条。
        /// </summary>
        /// <param name="e">绘制参数。</param>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 1) 铺底色：覆盖全部客户区，遮住下层界面
            using (var bgBrush = new SolidBrush(BackColor))
                g.FillRectangle(bgBrush, ClientRectangle);

            // 2) 居中绘制白色圆角卡片
            Rectangle card = new Rectangle(
                (ClientSize.Width - CardWidth) / 2,
                (ClientSize.Height - CardHeight) / 2,
                CardWidth, CardHeight);
            using (var cardPath = CreateRoundedPath(card, CardRadius))
            {
                using (var cardBrush = new SolidBrush(Color.White))
                    g.FillPath(cardBrush, cardPath);
                using (var borderPen = new Pen(Color.FromArgb(214, 219, 225), 1))
                    g.DrawPath(borderPen, cardPath);
            }

            // 3) 提示文字：居中显示在卡片上半部
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var textBrush = new SolidBrush(Color.FromArgb(48, 48, 48)))
            {
                // 【重要】UiFonts.Get 返回全局共享缓存字体，只能借用、不能 Dispose
                Font textFont = UiFonts.Get("微软雅黑", 14F, FontStyle.Bold);
                g.DrawString(_text, textFont, textBrush, new RectangleF(card.X, card.Y + 26, card.Width, 34), sf);
            }

            // 4) 不确定进度指示条：浅灰轨道 + 循环滚动的蓝色块
            Rectangle track = new Rectangle(card.X + (CardWidth - BarWidth) / 2, card.Y + 94, BarWidth, BarHeight);
            using (var trackBrush = new SolidBrush(Color.FromArgb(228, 232, 238)))
                g.FillRectangle(trackBrush, track);

            // 滚动块超出轨道两端时按轨道边界裁剪，保证只绘制轨道内的部分
            int blockLeft = track.X + _phase;
            int visibleLeft = Math.Max(track.X, blockLeft);
            int visibleRight = Math.Min(track.Right, blockLeft + BarBlockWidth);
            if (visibleRight > visibleLeft)
            {
                using (var blockBrush = new SolidBrush(Color.FromArgb(0, 120, 215)))
                    g.FillRectangle(blockBrush, new Rectangle(visibleLeft, track.Y, visibleRight - visibleLeft, track.Height));
            }
        }

        /// <summary>
        /// 生成圆角矩形路径（用于卡片填充与边框）。
        /// </summary>
        /// <param name="r">矩形区域。</param>
        /// <param name="radius">圆角半径。</param>
        /// <returns>圆角矩形路径，调用方负责释放。</returns>
        private static GraphicsPath CreateRoundedPath(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);                              // 左上角
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);                      // 右上角
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);               // 右下角
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);                      // 左下角
            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// 释放动画定时器等资源。
        /// </summary>
        /// <param name="disposing">是否由显式 Dispose 调用。</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null) _animTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
