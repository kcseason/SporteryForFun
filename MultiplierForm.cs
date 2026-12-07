namespace SporteryForFun
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // 倍数选择弹窗：上方快捷倍数、下方数字虚拟键盘，并支持物理键盘输入与回车确认。
    /// <summary>
    /// 倍数选择窗体。提供快捷倍数按钮和数字虚拟键盘，同时支持物理键盘直接输入。
    /// </summary>
    public class MultiplierForm : Form
    {
        // 用户最终选定的倍数（默认 1），点击确定或快捷项后才被赋值。
        public int SelectedMultiplier { get; private set; } = 1;
        // 首次输入标记：首次键入时覆盖输入框内容，避免与默认值拼接。
        private bool _isFirstInput = true;

        // 构造：按当前倍数初始化，构建快捷按钮区与数字键盘区。
        public MultiplierForm(int currentMultiplier)
        {
            this.Text = "倍数选择";
            this.Size = new Size(440, 460);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.KeyPreview = true;

            // 【核心修复】窗体四周留白，内部不再额外加 padding
            this.Padding = new Padding(10);

            // ================= 1. 顶部快捷按钮区 =================
            TableLayoutPanel topPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 55, // 高度精准控制
                Padding = new Padding(0), // 去除内部留白
                ColumnCount = 5,
                RowCount = 1
            };
            // 保证单元格填满
            topPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            for (int i = 0; i < 5; i++)
            {
                topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            }

            int[] quickMultipliers = { 10, 20, 50, 100, 500 };
            foreach (var m in quickMultipliers)
            {
                Button btn = new Button
                {
                    Text = m + "倍",
                    Dock = DockStyle.Fill,
                    Margin = new Padding(2), // 极小的外边距，让按钮靠紧
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    Font = UiFonts.Get("微软雅黑", 11F),
                    Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderColor = Color.LightGray;
                btn.Click += (s, e) => { SelectedMultiplier = m; this.DialogResult = DialogResult.OK; this.Close(); };
                topPanel.Controls.Add(btn);
            }

            // ================= 2. 数字输入与键盘区 =================
            TableLayoutPanel numPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 5,
                Padding = new Padding(0) // 【核心修复】去除留白，让它紧贴 topPanel
            };

            // 第一行（输入框区）固定 45 像素
            numPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
            for (int i = 0; i < 4; i++)
            {
                numPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            }

            // 输入框（恢复单行模式）
            TextBox txtInput = new TextBox
            {
                Text = currentMultiplier.ToString(),
                TextAlign = HorizontalAlignment.Center,
                Font = UiFonts.Get("微软雅黑", 16F),
                BorderStyle = BorderStyle.FixedSingle,
                // 【核心修复】不用 Fill，用 Anchor 居中，并限制边距，它会自动在行内居中，上下不留大片空白
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(5, 0, 5, 0)
            };

            // 限制输入数字
            txtInput.KeyPress += (s, e) =>
            {
                if (!char.IsDigit(e.KeyChar) && e.KeyChar != (char)Keys.Back)
                {
                    e.Handled = true;
                }
            };

            // 键盘事件处理（覆盖默认值、拦截回车确认）
            txtInput.KeyDown += (s, e) =>
            {
                if (_isFirstInput && char.IsDigit((char)e.KeyValue))
                {
                    txtInput.Text = "";
                    _isFirstInput = false;
                }
                if (e.KeyCode == Keys.Enter)
                {
                    ConfirmAndClose(txtInput);
                    e.SuppressKeyPress = true;
                }
            };

            txtInput.Click += (s, e) => { txtInput.SelectAll(); _isFirstInput = false; };

            numPanel.Controls.Add(txtInput, 0, 0);
            numPanel.SetColumnSpan(txtInput, 3);

            // ================= 3. 虚拟键盘 =================
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "退格", "0", "确定" };
            for (int i = 0; i < keys.Length; i++)
            {
                Button btn = CreateNumButton(keys[i]);
                string key = keys[i];

                btn.Click += (s, e) =>
                {
                    if (key == "退格")
                    {
                        if (txtInput.Text.Length > 0)
                            txtInput.Text = txtInput.Text.Substring(0, txtInput.Text.Length - 1);
                    }
                    else if (key == "确定")
                    {
                        ConfirmAndClose(txtInput);
                    }
                    else
                    {
                        if (_isFirstInput || txtInput.SelectedText == txtInput.Text)
                        {
                            txtInput.Text = key;
                            _isFirstInput = false;
                        }
                        else
                        {
                            txtInput.Text += key;
                        }
                    }
                };

                numPanel.Controls.Add(btn, i % 3, (i / 3) + 1);
            }

            this.Controls.Add(numPanel);
            this.Controls.Add(topPanel);

            this.Load += (s, e) =>
            {
                txtInput.Focus();
                txtInput.SelectAll();
            };
        }

        // 创建一个数字键盘按钮（统一外观与点击逻辑）。
        private Button CreateNumButton(string text)
        {
            Button btn = new Button
            {
                Text = text,
                Dock = DockStyle.Fill,
                Margin = new Padding(3), // 从 5 缩小到 3，让键盘更紧凑
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Font = UiFonts.Get("微软雅黑", 12F),
                Cursor = Cursors.Hand
            };

            if (text == "确定")
            {
                btn.BackColor = Color.Blue;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = Color.Blue;
            }
            else if (text == "退格")
            {
                btn.BackColor = Color.FromArgb(245, 245, 245);
                btn.FlatAppearance.BorderColor = Color.LightGray;
            }
            else
            {
                btn.FlatAppearance.BorderColor = Color.LightGray;
            }

            return btn;
        }

        // 校验输入为 1—9999 的整数，合法则写入 SelectedMultiplier 并以 OK 关闭，否则提示错误。
        private void ConfirmAndClose(TextBox txtInput)
        {
            string txt = txtInput.Text.Trim();
            if (int.TryParse(txt, out int val) && val > 0 && val <= 9999)
            {
                SelectedMultiplier = val;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            else
            {
                MessageBox.Show("请输入 1 到 9999 之间的有效倍数", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtInput.Focus();
                txtInput.SelectAll();
            }
        }
    }
}