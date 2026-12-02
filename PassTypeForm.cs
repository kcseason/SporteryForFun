namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    public class PassTypeForm : Form
    {
        public string SelectedPassType { get; private set; }

        public PassTypeForm(int matchCount, bool hasSingle, string currentPassType)
        {
            this.Text = "过关方式";
            this.Size = new Size(500, 350);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.SelectedPassType = currentPassType;

            FlowLayoutPanel panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), AutoScroll = true };

            // 基础串关 (单关, 2串1, 3串1 ... N串1)
            for (int i = 1; i <= matchCount; i++)
            {
                if (i == 1 && !hasSingle) continue; // 如果全部不支持单关，则没有单关选项
                string passName = i == 1 ? "单关" : $"{i}串1";
                Button btn = CreatePassButton(passName);
                if (passName == currentPassType) { btn.BackColor = Color.Firebrick; btn.ForeColor = Color.White; }
                btn.Click += (s, e) => { SelectedPassType = passName; this.DialogResult = DialogResult.OK; this.Close(); };
                panel.Controls.Add(btn);
            }

            this.Controls.Add(panel);
        }

        private Button CreatePassButton(string text)
        {
            return new Button
            {
                Text = text,
                Width = 100,
                Height = 45,
                Margin = new Padding(10),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.Black,
                Font = new Font("微软雅黑", 11F)
            };
        }
    }
}
