namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Linq;
    using System.Windows.Forms;

    // 球队名称匹配窗口：上半部为按钮面板，下半部为可编辑的数据列表。
    // 列表维护“联赛 / 足彩球队 / 第三方球队1 / 第三方球队2”的对应关系，
    // 并按 TeamMatchModel 结构写入数据库；提供新增、删除、保存、取消编辑等基本功能。
    /// <summary>
    /// 球队名称匹配窗口。
    /// 按钮面板：新增 / 删除 / 保存 / 取消 / 关闭；
    /// 数据面板：序号（只读）、联赛、足彩球队、第三方球队1、第三方球队2（均可编辑）。
    /// 编辑采用“整批提交”模式：删除只在表格内生效，点击“保存”才真正写入数据库，
    /// “取消”则放弃所有未保存的改动并重新从数据库载入。
    /// </summary>
    public class TeamMatchForm : Form
    {
        // 数据库文件路径（与主窗体、数据库辅助类的约定保持一致）。
        private const string DbPath = "sqliteDb.db";

        // 数据列表控件：承载全部球队匹配行，支持单元格就地编辑。
        private DataGridView _grid;

        // 待删除记录的 Id 集合：删除按钮只把行移出表格并登记在此，
        // 点击“保存”时才真正从数据库删除；点击“取消”会连同该登记一起丢弃。
        private readonly List<long> _deletedIds = new List<long>();

        // 各列的名称常量，避免魔法字符串散落在多处。
        private const string ColSeq = "seq";       // 自然序号列（只读，由行序实时生成）
        private const string ColLeague = "league"; // 联赛列
        private const string ColZucai = "zucai";   // 足彩球队列
        private const string ColThird1 = "third1"; // 第三方球队1 列
        private const string ColThird2 = "third2"; // 第三方球队2 列

        // 构造：搭建按钮面板与数据面板，并加载数据库中的现有匹配数据。
        public TeamMatchForm()
        {
            this.Text = "球队匹配";
            this.Size = new Size(780, 800);
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = UiFonts.Get("微软雅黑", 10F);

            // 先构建 Fill 的数据列表、后构建 Top 的按钮面板：
            // 后加入的按钮面板 z-order 更靠前，数据列表会为其让出顶部空间，避免被遮挡。
            BuildDataPanel();
            BuildButtonPanel();

            // 初始载入数据库数据。
            LoadFromDatabase();
        }

        // ================= 界面构建 =================

        // 构建底部数据面板：一个五列的 DataGridView。
        // 第 1 列“序号”只读；其余四列（联赛、足彩球队、第三方球队1、第三方球队2）均可就地编辑。
        private void BuildDataPanel()
        {
            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,    // 只允许通过“新增”按钮添加行，避免出现设计器默认的空行
                AllowUserToDeleteRows = false, // 删除统一走“删除”按钮，便于登记待删 Id
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,     // 首列已是序号，无需行头
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,            // 支持一次选中多行批量删除
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = UiFonts.Get("微软雅黑", 10F),
                // 表头高度：默认高度只有二十多像素，中文表头（“第三方球队1/2”等）
                // 在高分屏缩放时会被上下裁剪而显示不全，故在此显式加高并允许用户拖拽微调。
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing,
                ColumnHeadersHeight = 34,
                // 必须关闭系统视觉样式对表头的接管：该项为默认 true 时，Windows 主题会覆盖
                // 下面自定义的表头颜色，导致“置灰”不生效。
                EnableHeadersVisualStyles = false
            };

            // 表头背景置灰，与下方白色数据行区分开；同时把选中态颜色固定为同一灰度，
            // 避免点击列头（或整列选中）时表头背景被系统高亮色替换而闪烁变色。
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(230, 230, 230);
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(230, 230, 230);
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;

            // 表头禁止文字换行：列宽偏紧时表头文字默认会被拆成多行（如“序号”竖排成两行），
            // 在 34 px 表头高度下第二行会被裁掉而显示不全，这里统一强制单行显示。
            _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;

            // 数据行高：默认行高偏矮（约 22 px），10pt 中文字体下各行显得拥挤、文字上下易被裁剪；
            // 这里统一加高到 32 px，与上方 34 px 的表头保持协调。由于上面已设 AllowUserToResizeRows = false，
            // 用户无法拖拽改变行高，故此处设的 32 px 即为最终行高，需要更矮/更高时改这一个数字即可。
            _grid.RowTemplate.Height = 32;

            // 利用反射开启双缓冲，减少编辑/滚动时的闪烁（与本项目其它表格控件的处理一致）。
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(_grid, true, null);

            // 序号列改为固定宽度（64 px），不参与其余四列的 Fill 比例分配。
            // 原先五列都用 Fill 时，序号列权重最小（8%），窗体“最大化→还原”触发重新布局的过程中
            // 会被压到过窄，表头“序号”两个字被迫换行竖排、第二字又被 34 px 表头高度裁掉，出现显示不全。
            // 固定宽度后该列宽度在任何窗口尺寸下都恒定，问题从根上消除。
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = ColSeq, HeaderText = "序号", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 64, MinimumWidth = 64, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = ColLeague, HeaderText = "联赛", FillWeight = 18, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = ColZucai, HeaderText = "足彩球队", FillWeight = 25, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = ColThird1, HeaderText = "第三方球队1", FillWeight = 25, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = ColThird2, HeaderText = "第三方球队2", FillWeight = 25, SortMode = DataGridViewColumnSortMode.NotSortable });

            // 序号列居中对齐，文本列左对齐，便于阅读。
            _grid.Columns[ColSeq].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns[ColLeague].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            _grid.Columns[ColZucai].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            _grid.Columns[ColThird1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            _grid.Columns[ColThird2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

            this.Controls.Add(_grid);
        }

        // 构建顶部按钮面板：新增 / 删除 / 保存 / 取消 / 关闭。
        private void BuildButtonPanel()
        {
            Panel buttonPanel = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(245, 245, 245) };

            Button btnAdd = CreateButton("新增", 10, Color.White, Color.Black);
            Button btnDelete = CreateButton("删除", 92, Color.Firebrick, Color.White);
            Button btnSave = CreateButton("保存", 174, Color.RoyalBlue, Color.White);
            Button btnCancel = CreateButton("取消", 256, Color.White, Color.Black);
            Button btnClose = CreateButton("关闭", 338, Color.White, Color.Black);

            btnAdd.Click += (s, e) => AddNewRow();
            btnDelete.Click += (s, e) => DeleteSelectedRows();
            btnSave.Click += (s, e) => SaveAll();
            btnCancel.Click += (s, e) => CancelEdit();
            btnClose.Click += (s, e) => this.Close();

            buttonPanel.Controls.Add(btnAdd);
            buttonPanel.Controls.Add(btnDelete);
            buttonPanel.Controls.Add(btnSave);
            buttonPanel.Controls.Add(btnCancel);
            buttonPanel.Controls.Add(btnClose);

            this.Controls.Add(buttonPanel);
        }

        // 创建一个统一外观的按钮：扁平样式、固定尺寸、手型光标。
        private Button CreateButton(string text, int x, Color backColor, Color foreColor)
        {
            Button btn = new Button
            {
                Text = text,
                Location = new Point(x, 9),
                Size = new Size(76, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = foreColor,
                Font = UiFonts.Get("微软雅黑", 10F),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.LightGray;
            return btn;
        }

        // ================= 数据读写 =================

        // 从数据库重新载入全部匹配数据：清空表格与待删登记，再按 Id 升序逐行填充并重排序号。
        private void LoadFromDatabase()
        {
            // 提交/放弃当前编辑，避免载入时残留未提交的输入。
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();

            _grid.Rows.Clear();
            _deletedIds.Clear();

            List<TeamMatchModel> rows;
            try
            {
                using (var db = new DatabaseHelper<TeamMatchModel>(DbPath)) rows = db.GetAll();
            }
            catch (Exception ex)
            {
                MessageBox.Show("加载球队匹配数据失败: " + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            foreach (var r in rows.OrderBy(r => r.Id))
            {
                AddRow(r.Id, r.LeagueName, r.ZucaiTeamName, r.ThirdPartyTeamName1, r.ThirdPartyTeamName2);
            }
            RenumberRows();
        }

        // 在表格末尾追加一行并填充各列值；row.Tag 存放记录主键（0 表示尚未入库的新行）。
        private void AddRow(long id, string league, string zucai, string third1, string third2)
        {
            int idx = _grid.Rows.Add();
            DataGridViewRow row = _grid.Rows[idx];
            row.Cells[ColLeague].Value = league;
            row.Cells[ColZucai].Value = zucai;
            row.Cells[ColThird1].Value = third1;
            row.Cells[ColThird2].Value = third2;
            row.Tag = id;
        }

        // 按当前行顺序重写“序号”列（1、2、3…），保证新增/删除后序号连续。
        private void RenumberRows()
        {
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                DataGridViewRow row = _grid.Rows[i];
                if (row.IsNewRow) continue;
                row.Cells[ColSeq].Value = i + 1;
            }
        }

        // ================= 按钮功能 =================

        // 新增：追加一行空记录（Tag=0，尚未入库），并把焦点定位到“联赛”列进入编辑。
        private void AddNewRow()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();

            int idx = _grid.Rows.Add();
            DataGridViewRow row = _grid.Rows[idx];
            row.Tag = 0L; // 新行，点击“保存”时才入库
            RenumberRows();

            _grid.ClearSelection();
            row.Selected = true;
            _grid.CurrentCell = row.Cells[ColLeague];
            _grid.BeginEdit(true);
        }

        // 删除：把选中的行移出表格，并登记其数据库 Id（Id>0 才会在“保存”时真正删除）。
        private void DeleteSelectedRows()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();

            // 先收集目标行，避免边遍历 SelectedRows 边移除导致集合变化。
            List<DataGridViewRow> targets = new List<DataGridViewRow>();
            foreach (DataGridViewRow r in _grid.SelectedRows)
            {
                if (!r.IsNewRow) targets.Add(r);
            }

            if (targets.Count == 0)
            {
                MessageBox.Show("请先选中要删除的行。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (MessageBox.Show($"确定删除选中的 {targets.Count} 行吗？删除将在点击“保存”后生效。", "确认删除",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            {
                return;
            }

            foreach (DataGridViewRow r in targets)
            {
                long id = r.Tag is long v ? v : 0L;
                if (id > 0 && !_deletedIds.Contains(id)) _deletedIds.Add(id);
                _grid.Rows.Remove(r);
            }
            RenumberRows();
        }

        // 保存：把表格中的全部行写回数据库（Id>0 更新、否则新增），再执行已登记的删除；成功后重新载入。
        private void SaveAll()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.EndEdit();

            // 1) 收集待写入的行，并做基本校验（“足彩球队”必须非空）
            List<TeamMatchModel> pending = new List<TeamMatchModel>();
            List<long> pendingIds = new List<long>();
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                DataGridViewRow row = _grid.Rows[i];
                if (row.IsNewRow) continue;

                string league = GetCellText(row, ColLeague);
                string zucai = GetCellText(row, ColZucai);
                string third1 = GetCellText(row, ColThird1);
                string third2 = GetCellText(row, ColThird2);

                // 整行留空（新增后未填写）的行不入库，直接跳过。
                if (league.Length == 0 && zucai.Length == 0 && third1.Length == 0 && third2.Length == 0) continue;

                if (zucai.Length == 0)
                {
                    MessageBox.Show($"第 {i + 1} 行的“足彩球队”不能为空。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _grid.CurrentCell = row.Cells[ColZucai];
                    _grid.BeginEdit(true);
                    return;
                }

                pending.Add(new TeamMatchModel
                {
                    LeagueName = league,
                    ZucaiTeamName = zucai,
                    ThirdPartyTeamName1 = third1,
                    ThirdPartyTeamName2 = third2
                });
                pendingIds.Add(row.Tag is long v ? v : 0L);
            }

            // 2) 一个连接内完成全部写入与删除，减少连接开销并降低并发写冲突概率。
            try
            {
                using (var db = new DatabaseHelper<TeamMatchModel>(DbPath))
                {
                    for (int i = 0; i < pending.Count; i++)
                    {
                        if (pendingIds[i] > 0)
                        {
                            pending[i].Id = pendingIds[i];
                            db.Update(pending[i]);
                        }
                        else
                        {
                            db.Add(pending[i]);
                        }
                    }

                    foreach (long id in _deletedIds) db.Delete(id);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败: " + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 3) 保存成功后重新载入，刷新自增 Id 与序号，确保后续编辑基于最新数据。
            LoadFromDatabase();
            MessageBox.Show("已保存。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // 取消编辑：放弃当前单元格编辑，并从数据库重新载入，回到上次保存的状态。
        private void CancelEdit()
        {
            if (_grid.IsCurrentCellInEditMode) _grid.CancelEdit();
            LoadFromDatabase();
        }

        // 读取某行某列的文本值（去空白）；空值返回空串，避免 null 参与后续判断。
        private static string GetCellText(DataGridViewRow row, string columnName)
        {
            object val = row.Cells[columnName].Value;
            return (val == null ? string.Empty : val.ToString()).Trim();
        }
    }
}
