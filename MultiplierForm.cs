namespace SporteryForFun
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    public class MultiplierForm : Form
    {
        public int SelectedMultiplier { get; private set; } = 1;

        public MultiplierForm(int currentMultiplier)
        {
            this.Text = "倍数选择";
            // 【修改点 1】稍微加宽窗体，确保按钮有足够空间
            this.Size = new Size(460, 450);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;

            // 【修改点 2】顶部快速选择按钮改用 TableLayoutPanel，自动等分宽度
            TableLayoutPanel topPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 70,
                Padding = new Padding(10),
                ColumnCount = 5,
                RowCount = 1
            };

            // 设置5列，每列宽度占 20%
            for (int i = 0; i < 5; i++)
            {
                topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            }

            foreach (var m in new[] { 10, 20, 50, 100, 500 })
            {
                Button btn = new Button
                {
                    Text = m + "倍",
                    Dock = DockStyle.Fill, // 填满单元格
                    Margin = new Padding(3),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Font = new Font("微软雅黑", 11F)
                };
                btn.Click += (s, e) => { SelectedMultiplier = m; this.DialogResult = DialogResult.OK; this.Close(); };
                topPanel.Controls.Add(btn);
            }

            // 数字键盘
            TableLayoutPanel numPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4, Padding = new Padding(10) };
            numPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            numPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            numPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            numPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));

            TextBox txtInput = new TextBox { Dock = DockStyle.Fill, Text = currentMultiplier.ToString(), TextAlign = HorizontalAlignment.Center, Font = new Font("微软雅黑", 16F), ReadOnly = true };
            numPanel.Controls.Add(txtInput, 0, 0);
            numPanel.SetColumnSpan(txtInput, 3);

            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "删除", "0", "确定" };
            for (int i = 0; i < keys.Length; i++)
            {
                Button btn = CreateButton(keys[i], 0);
                btn.Dock = DockStyle.Fill;
                btn.Margin = new Padding(5);
                string key = keys[i];
                btn.Click += (s, e) =>
                {
                    if (key == "删除") { if (txtInput.Text.Length > 0) txtInput.Text = txtInput.Text.Substring(0, txtInput.Text.Length - 1); }
                    else if (key == "确定")
                    {
                        if (int.TryParse(txtInput.Text, out int val) && val > 0) { SelectedMultiplier = val; this.DialogResult = DialogResult.OK; this.Close(); }
                        else MessageBox.Show("请输入有效倍数");
                    }
                    else { txtInput.Text = txtInput.Text == "1" ? key : txtInput.Text + key; }
                };
                numPanel.Controls.Add(btn, i % 3, (i / 3) + 1);
            }

            this.Controls.Add(numPanel);
            this.Controls.Add(topPanel);
        }

        private Button CreateButton(string text, int width)
        {
            return new Button { Text = text, Width = width == 0 ? 80 : width, Height = 40, FlatStyle = FlatStyle.Flat, BackColor = Color.White, Font = new Font("微软雅黑", 12F) };
        }
    }
}