namespace SporteryForFun
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    /// <summary>
    /// 过关方式选择窗体。
    /// 根据用户选择的比赛场次和是否支持单关，动态生成可选的过关类型（如：单关、2串1、3串1等）。
    /// </summary>
    public class PassTypeForm : Form
    {
        /// <summary>
        /// 最终用户确认选中的过关方式。
        /// </summary>
        public string SelectedPassType { get; private set; }

        public PassTypeForm(int matchCount, bool hasSingle, string currentPassType)
        {
            this.Text = "过关方式选择";
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.SelectedPassType = currentPassType;

            // 计算需要的总行数，动态调整窗口高度（解决场次过多时高度固定显示不全的问题）
            // 假设每行最多排 4 个按钮（宽度约 120*4 = 480）
            int actualOptionCount = matchCount + (hasSingle ? 0 : -1); // 如果不支持单关，选项数量减 1
            if (actualOptionCount <= 0) actualOptionCount = 1;

            int rowCount = (int)Math.Ceiling((double)actualOptionCount / 4.0);
            // 基础高度 80，每增加一行增加 85 像素
            int dynamicHeight = Math.Min(600, 80 + rowCount * 85);

            this.Size = new Size(400, Math.Max(200, dynamicHeight)); // 最小高度 200

            // 使用流式布局自动排列按钮
            FlowLayoutPanel panel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(15),
                AutoScroll = true,
                BackColor = Color.White
            };

            // 基础串关生成逻辑 (单关, 2串1, 3串1 ... N串1)
            for (int i = 1; i <= matchCount; i++)
            {
                // 如果当前只选了 1 场，且不支持单关，则跳过生成“单关”选项
                if (i == 1 && !hasSingle) continue;

                string passName = i == 1 ? "单关" : $"{i}串1";
                Button btn = CreatePassButton(passName, passName == currentPassType);

                // 点击按钮则记录选择结果并关闭窗体
                btn.Click += (s, e) =>
                {
                    SelectedPassType = passName;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                };

                panel.Controls.Add(btn);
            }

            this.Controls.Add(panel);

            // 增加键盘 Esc 键快捷关闭功能
            this.KeyPreview = true;
            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    this.DialogResult = DialogResult.Cancel;
                    this.Close();
                }
            };
        }

        /// <summary>
        /// 创建一个过关选项按钮，并处理选中状态和鼠标悬停效果。
        /// </summary>
        private Button CreatePassButton(string text, bool isSelected)
        {
            Button btn = new Button
            {
                Text = text,
                Width = 100,
                Height = 45,
                Margin = new Padding(8),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("微软雅黑", 11F),
                Cursor = Cursors.Hand
            };

            // 初始化边框样式
            btn.FlatAppearance.BorderColor = Color.LightGray;
            btn.FlatAppearance.BorderSize = 1;

            if (isSelected)
            {
                // 当前已选中的状态：深红底色，白字，深红边框
                btn.BackColor = Color.Firebrick;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = Color.Firebrick;
            }
            else
            {
                // 未选中状态：白底，黑字
                btn.BackColor = Color.White;
                btn.ForeColor = Color.Black;

                // 增加鼠标悬停和移出的视觉反馈
                btn.MouseEnter += (s, e) =>
                {
                    btn.BackColor = Color.FromArgb(245, 245, 245); // 浅灰蓝底色
                    btn.FlatAppearance.BorderColor = Color.Firebrick; // 悬停时边框变红暗示可点击
                };
                btn.MouseLeave += (s, e) =>
                {
                    btn.BackColor = Color.White;
                    btn.FlatAppearance.BorderColor = Color.LightGray;
                };
            }

            return btn;
        }
    }
}