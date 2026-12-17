namespace SporteryForFun
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    /// <summary>
    /// 标准计算器窗体。功能对齐 Windows 系统自带的“标准”计算器：
    /// 四则运算、百分号、平方根/平方/倒数、正负号、小数、退格、CE/C，
    /// 以及内存操作 MC/MR/M+/M-/MS，并支持物理键盘直接输入。
    /// 采用 decimal 参与运算，避免二进制浮点带来的 0.1+0.2 误差。
    /// </summary>
    public class CalculatorForm : Form
    {
        // ===== 运算核心状态 =====

        // 显示屏控件（右上角对齐、大字号）。
        private TextBox _display;
        // 当前正在输入或已显示的操作数。
        private decimal _currentValue = 0m;
        // 上一次按下二元运算符时暂存的左操作数。
        private decimal _storedValue = 0m;
        // 当前待执行的二元运算符：+ − × ÷；null 表示尚无待执行运算。判定一律走 HasPendingOperator，
        // 避免 null 与空串两种“无运算”哨兵混用，导致按下 = 之后的连锁计算取错左操作数。
        private string _pendingOperator;
        // 是否处于“等待输入新数字”状态：按下运算符或等号后为 true，下一次输入数字会清空当前显示重新开始。
        private bool _isNewEntry = true;
        // 当前显示屏上的文本是否为运算结果（用于决定按运算符时是否直接连锁计算）。
        private bool _isResultDisplayed = false;
        // 是否出现错误（除零、负数开方、0 取倒数等），错误态下除 C/CE 外按键不响应。
        private bool _hasError = false;

        /// <summary>
        /// 是否存在待执行的二元运算（空串与 null 均视为“无”）。
        /// 统一由本属性判定，避免各处写法不一致导致连锁计算出错。
        /// </summary>
        private bool HasPendingOperator
        {
            get { return !string.IsNullOrEmpty(_pendingOperator); }
        }

        // ===== 内存功能状态 =====

        // 内存存储值，null 表示内存为空（此时 MC/MR 不可用）。
        private decimal? _memory = null;
        // 五个内存按钮的引用，便于根据内存是否有值切换可用状态。
        private Button _btnMc, _btnMr, _btnMplus, _btnMminus, _btnMs;
        // 显示屏左上角的“M”内存指示标签。
        private Label _memoryIndicator;

        // 构造：构建窗口、显示屏、内存键与数字/运算符键盘。
        public CalculatorForm()
        {
            this.Text = "计算器";
            this.Size = new Size(340, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = UiFonts.Get("微软雅黑", 11F);
            this.KeyPreview = true;

            // 先构建 Fill 的键盘区、后构建 Top 的显示区：后加入的显示区 z-order 更靠前，
            // WinForms 停靠时 Fill 控件会为 Top 控件让出顶部空间，避免键盘区盖住显示屏。
            BuildKeypad();
            BuildDisplay();

            // 物理键盘支持：数字、运算符、回车(=)、Esc(C)、Delete(CE)、Back(退格)等。
            this.KeyDown += CalculatorForm_KeyDown;
            this.KeyPress += CalculatorForm_KeyPress;

            UpdateDisplay();
            UpdateMemoryButtons();
        }

        // ================= 界面构建 =================

        // 构建顶部显示区：内存指示“M”与右侧对齐的显示文本框。
        private void BuildDisplay()
        {
            Panel displayPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 95,
                BackColor = Color.White,
                Padding = new Padding(10, 8, 10, 4)
            };

            _memoryIndicator = new Label
            {
                Text = "M",
                AutoSize = true,
                Font = UiFonts.Get("微软雅黑", 11F, FontStyle.Bold),
                ForeColor = Color.FromArgb(60, 60, 60),
                Location = new Point(12, 10),
                Visible = false
            };
            displayPanel.Controls.Add(_memoryIndicator);

            _display = new TextBox
            {
                Text = "0",
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                TextAlign = HorizontalAlignment.Right,
                Font = UiFonts.Get("Segoe UI", 26F, FontStyle.Bold),
                Location = new Point(10, 38),
                Width = 298,
                Height = 48
            };
            displayPanel.Controls.Add(_display);

            this.Controls.Add(displayPanel);
        }

        // 构建按键区：第一行 5 个等宽内存键，下方为 6 行 × 4 列的标准功能/数字键。
        private void BuildKeypad()
        {
            // 外层容器整体填充；第 0 行放内存键（独立 5 列），第 1—6 行放 4 列主键盘。
            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 7,
                Padding = new Padding(8, 0, 8, 8)
            };
            for (int c = 0; c < 4; c++)
                root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            // 内存键行固定较矮，其余 6 行等高。
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            for (int r = 0; r < 6; r++)
                root.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));

            // ----- 内存键行：独立的 5 列面板，跨满主网格 4 列 -----
            _btnMc = CreateMemoryButton("MC", (s, e) => MemoryClear());
            _btnMr = CreateMemoryButton("MR", (s, e) => MemoryRecall());
            _btnMplus = CreateMemoryButton("M+", (s, e) => MemoryAdd());
            _btnMminus = CreateMemoryButton("M-", (s, e) => MemorySubtract());
            _btnMs = CreateMemoryButton("MS", (s, e) => MemoryStore());

            TableLayoutPanel memoryRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0)
            };
            for (int c = 0; c < 5; c++)
                memoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            memoryRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            memoryRow.Controls.Add(_btnMc, 0, 0);
            memoryRow.Controls.Add(_btnMr, 1, 0);
            memoryRow.Controls.Add(_btnMplus, 2, 0);
            memoryRow.Controls.Add(_btnMminus, 3, 0);
            memoryRow.Controls.Add(_btnMs, 4, 0);
            root.Controls.Add(memoryRow, 0, 0);
            root.SetColumnSpan(memoryRow, 4);

            // ----- 标准功能键（6 行 × 4 列），从第 1 行开始 -----
            // 每行定义：左 → 右 的按钮文本；空串表示占位（本布局未使用）。
            string[][] layout = new string[][]
            {
                new string[] { "%", "CE", "C", "←" },
                new string[] { "1/x", "x²", "√x", "÷" },
                new string[] { "7", "8", "9", "×" },
                new string[] { "4", "5", "6", "−" },
                new string[] { "1", "2", "3", "+" },
                new string[] { "±", "0", ".", "=" }
            };

            for (int row = 0; row < layout.Length; row++)
            {
                for (int col = 0; col < layout[row].Length; col++)
                {
                    string text = layout[row][col];
                    Button btn = CreateCalcButton(text);
                    root.Controls.Add(btn, col, row + 1);
                }
            }

            this.Controls.Add(root);
        }

        // 创建内存键（浅灰底、小号字，默认可能禁用）。
        private Button CreateMemoryButton(string text, EventHandler onClick)
        {
            Button btn = new Button
            {
                Text = text,
                Dock = DockStyle.Fill,
                Margin = new Padding(2),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(245, 245, 245),
                ForeColor = Color.FromArgb(40, 40, 40),
                Font = UiFonts.Get("微软雅黑", 9F),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(230, 230, 230);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 232, 232);
            btn.Click += onClick;
            return btn;
        }

        // 根据按钮类型创建数字键 / 运算符键 / 等号键，配色对齐系统计算器。
        private Button CreateCalcButton(string text)
        {
            // 运算符与等号使用主题色（与系统红色主题呼应），数字键白底，函数键浅灰。
            bool isOperator = (text == "÷" || text == "×" || text == "−" || text == "+");
            bool isEquals = (text == "=");
            bool isFunction = (text == "%" || text == "CE" || text == "C" || text == "←"
                               || text == "1/x" || text == "x²" || text == "√x" || text == "±");

            Button btn = new Button
            {
                Text = text,
                Dock = DockStyle.Fill,
                Margin = new Padding(2),
                FlatStyle = FlatStyle.Flat,
                Font = UiFonts.Get("Segoe UI", 13F),
                Cursor = Cursors.Hand
            };

            if (isEquals)
            {
                btn.BackColor = Color.FromArgb(196, 30, 40);
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = Color.FromArgb(196, 30, 40);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(170, 24, 34);
            }
            else if (isOperator)
            {
                btn.BackColor = Color.FromArgb(248, 232, 233);
                btn.ForeColor = Color.FromArgb(196, 30, 40);
                btn.FlatAppearance.BorderColor = Color.FromArgb(240, 210, 212);
                btn.Font = UiFonts.Get("Segoe UI", 15F);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(242, 215, 217);
            }
            else if (isFunction)
            {
                btn.BackColor = Color.FromArgb(245, 245, 245);
                btn.ForeColor = Color.FromArgb(40, 40, 40);
                btn.FlatAppearance.BorderColor = Color.FromArgb(230, 230, 230);
                btn.Font = UiFonts.Get("Segoe UI", 11F);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 232, 232);
            }
            else
            {
                btn.BackColor = Color.White;
                btn.ForeColor = Color.FromArgb(30, 30, 30);
                btn.FlatAppearance.BorderColor = Color.FromArgb(225, 225, 225);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(240, 240, 240);
            }

            btn.Click += (s, e) => HandleButton(text);
            return btn;
        }

        // ================= 按键分发 =================

        // 按按钮文本分发到对应的数字/运算/功能处理（屏幕点击与物理键盘最终都汇聚到这里）。
        private void HandleButton(string text)
        {
            if (_hasError && text != "C" && text != "CE")
                return;

            switch (text)
            {
                case "C": ClearAll(); break;
                case "CE": ClearEntry(); break;
                case "←": Backspace(); break;
                case "%": ApplyPercent(); break;
                case "1/x": ApplyReciprocal(); break;
                case "x²": ApplySquare(); break;
                case "√x": ApplySquareRoot(); break;
                case "±": ApplyNegate(); break;
                case ".": InputDecimalPoint(); break;
                case "+":
                case "−":
                case "×":
                case "÷":
                    ApplyOperator(text); break;
                case "=": ApplyEquals(); break;
                default:
                    if (text.Length == 1 && char.IsDigit(text[0]))
                        InputDigit(text[0]);
                    break;
            }
        }

        // ================= 数字与小数点输入 =================

        // 输入一个数字字符；若处于新输入态则用该数字替换当前显示。
        private void InputDigit(char digit)
        {
            // 一旦开始输入新数字，“连续按 = 重复”即失效。
            _canRepeatEquals = false;
            if (_isNewEntry)
            {
                _display.Text = digit.ToString();
                _isNewEntry = false;
                _isResultDisplayed = false;
            }
            else
            {
                // 限制最大长度，避免溢出 decimal；去掉小数点与负号后计数字位数。
                string digitsOnly = _display.Text.Replace(".", "").Replace("-", "").Replace(",", "");
                if (digitsOnly.Length >= 16)
                    return;
                _display.Text = (_display.Text == "0" || _display.Text == "-0")
                    ? (_display.Text.StartsWith("-") ? "-" + digit : digit.ToString())
                    : _display.Text + digit;
            }
            ParseDisplayToCurrent();
        }

        // 输入小数点：新输入态从“0.”开始；已有小数点则忽略。
        private void InputDecimalPoint()
        {
            if (_isNewEntry)
            {
                _display.Text = "0.";
                _isNewEntry = false;
                _isResultDisplayed = false;
                _currentValue = 0m;
                return;
            }
            if (!_display.Text.Contains("."))
                _display.Text += ".";
        }

        // 退格：删除当前输入的末位；结果态或新输入态下退格等价于清零当前项。
        private void Backspace()
        {
            if (_isNewEntry || _isResultDisplayed)
            {
                _display.Text = "0";
                _currentValue = 0m;
                _isNewEntry = false;
                UpdateDisplay();
                return;
            }
            if (_display.Text.Length <= 1 || (_display.Text.Length == 2 && _display.Text.StartsWith("-")))
            {
                _display.Text = "0";
            }
            else
            {
                _display.Text = _display.Text.Substring(0, _display.Text.Length - 1);
            }
            ParseDisplayToCurrent();
        }

        // ================= 清除 =================

        // C：清空当前输入与全部待执行运算，回到初始状态（内存保留）。
        private void ClearAll()
        {
            _currentValue = 0m;
            _storedValue = 0m;
            _pendingOperator = null;
            _isNewEntry = true;
            _isResultDisplayed = false;
            _hasError = false;
            _display.Text = "0";
            UpdateDisplay();
        }

        // CE：只清空当前输入项，保留暂存值与待执行运算符。
        private void ClearEntry()
        {
            _currentValue = 0m;
            _isNewEntry = true;
            _hasError = false;
            _display.Text = "0";
            UpdateDisplay();
        }

        // ================= 二元运算与等号 =================

        // 按下 + − × ÷：若已有待执行运算且用户又输入了新数，则先连锁计算，再登记新运算符。
        private void ApplyOperator(string op)
        {
            if (_hasError) return;
            _canRepeatEquals = false;

            // 连续按运算符（未输入新数）时，仅替换运算符，不重复计算。
            if (_isNewEntry && HasPendingOperator)
            {
                _pendingOperator = op;
                return;
            }

            if (HasPendingOperator)
            {
                decimal result = ComputeBinary(_storedValue, _currentValue, _pendingOperator);
                if (_hasError) return;
                _storedValue = result;
                _currentValue = result;
                ShowValue(result);
            }
            else
            {
                _storedValue = _currentValue;
            }

            _pendingOperator = op;
            _isNewEntry = true;
            _isResultDisplayed = false;
        }

        // 按下等号：执行待执行运算并显示结果；之后连续按“=”会用上一次的右操作数重复运算。
        private void ApplyEquals()
        {
            if (_hasError) return;

            if (_canRepeatEquals && !HasPendingOperator)
            {
                // 重复按等号：对当前结果再执行一次上一次运算。
                decimal repeatResult = ComputeBinary(_currentValue, _lastRepeatOperand, _lastRepeatOp);
                if (_hasError) return;
                _currentValue = repeatResult;
                // 结果同时作为下一次运算的左操作数，保证连按 = 与随后按运算符都从结果继续。
                _storedValue = repeatResult;
                ShowValue(repeatResult);
                _isNewEntry = true;
                _isResultDisplayed = true;
                return;
            }

            if (!HasPendingOperator)
            {
                // 没有待执行运算：等号仅确认当前值。
                _isResultDisplayed = true;
                _isNewEntry = true;
                _canRepeatEquals = false;
                return;
            }

            // 记录用于“连续按 = 重复”的运算符与右操作数。
            string op = _pendingOperator;
            decimal right = _currentValue;
            decimal result = ComputeBinary(_storedValue, right, op);
            if (_hasError) return;

            _currentValue = result;
            // 关键修复：把结果写回左操作数，否则按下 = 之后再按运算符会沿用旧的左操作数。
            _storedValue = result;
            ShowValue(result);
            _pendingOperator = null;
            _isNewEntry = true;
            _isResultDisplayed = true;

            _lastRepeatOp = op;
            _lastRepeatOperand = right;
            _canRepeatEquals = true;
        }

        // 连续按等号时使用的上一次运算符与右操作数。
        private string _lastRepeatOp = string.Empty;
        private decimal _lastRepeatOperand = 0m;
        private bool _canRepeatEquals = false;

        // 执行一次二元运算；除零等错误进入错误态。
        private decimal ComputeBinary(decimal left, decimal right, string op)
        {
            switch (op)
            {
                case "+": return left + right;
                case "−": return left - right;
                case "×": return left * right;
                case "÷":
                    if (right == 0m)
                    {
                        ShowError("不能除以零");
                        return 0m;
                    }
                    return left / right;
                default: return right;
            }
        }

        // ================= 一元运算 =================

        // 百分号：对齐标准计算器语义——加减场景按“左操作数的百分比”解释（如 200+10%=220）；
        // 乘除场景或无待执行运算时，直接取当前值的百分之一（如 50 % = 0.5）。
        private void ApplyPercent()
        {
            if (_hasError) return;
            decimal value;
            if (HasPendingOperator && (_pendingOperator == "+" || _pendingOperator == "−"))
            {
                // 加减场景：百分比按“左操作数的百分比”解释（200 + 10% = 220）。
                value = _storedValue * _currentValue / 100m;
            }
            else
            {
                // 乘除场景或无待执行运算：取当前值的百分之一（50 % = 0.5），与系统计算器一致。
                value = _currentValue / 100m;
            }
            _currentValue = value;
            ShowValue(value);
            _isNewEntry = true;
        }

        // 倒数 1/x：当前值为 0 时报错。
        private void ApplyReciprocal()
        {
            if (_hasError) return;
            if (_currentValue == 0m)
            {
                ShowError("不能除以零");
                return;
            }
            decimal result = 1m / _currentValue;
            _currentValue = result;
            ShowValue(result);
            _isNewEntry = true;
        }

        // 平方 x²。
        private void ApplySquare()
        {
            if (_hasError) return;
            decimal result = _currentValue * _currentValue;
            _currentValue = result;
            ShowValue(result);
            _isNewEntry = true;
        }

        // 平方根 √x：负数报错。
        private void ApplySquareRoot()
        {
            if (_hasError) return;
            if (_currentValue < 0m)
            {
                ShowError("无效输入");
                return;
            }
            // decimal 没有内置开方，用 double 转换后再转回（显示精度足够标准计算器使用）。
            double root = Math.Sqrt((double)_currentValue);
            decimal result = (decimal)root;
            _currentValue = result;
            ShowValue(result);
            _isNewEntry = true;
        }

        // 正负号切换。
        private void ApplyNegate()
        {
            if (_hasError) return;
            if (_isNewEntry && !_isResultDisplayed)
            {
                _display.Text = "0";
                ParseDisplayToCurrent();
            }
            _currentValue = -_currentValue;
            // 避免出现 -0。
            if (_currentValue == 0m)
            {
                _display.Text = "0";
            }
            else
            {
                ShowValue(_currentValue);
            }
        }

        // ================= 内存功能 =================

        // MC：清空内存。
        private void MemoryClear()
        {
            _memory = null;
            UpdateMemoryButtons();
        }

        // MR：调出内存值到显示屏。
        private void MemoryRecall()
        {
            if (_memory == null) return;
            _currentValue = _memory.Value;
            ShowValue(_currentValue);
            _isNewEntry = true;
            _hasError = false;
        }

        // MS：把当前值存入内存。
        private void MemoryStore()
        {
            if (_hasError) return;
            _memory = _currentValue;
            UpdateMemoryButtons();
        }

        // M+：当前值加到内存（内存为空时按 0 起算）。
        private void MemoryAdd()
        {
            if (_hasError) return;
            _memory = (_memory ?? 0m) + _currentValue;
            UpdateMemoryButtons();
        }

        // M-：从内存中减去当前值。
        private void MemorySubtract()
        {
            if (_hasError) return;
            _memory = (_memory ?? 0m) - _currentValue;
            UpdateMemoryButtons();
        }

        // 根据内存是否有值切换 MC/MR 可用状态与“M”指示。
        private void UpdateMemoryButtons()
        {
            bool hasMemory = _memory != null;
            _btnMc.Enabled = hasMemory;
            _btnMr.Enabled = hasMemory;
            _memoryIndicator.Visible = hasMemory;
            foreach (Button b in new[] { _btnMc, _btnMr })
            {
                b.ForeColor = hasMemory ? Color.FromArgb(40, 40, 40) : Color.FromArgb(180, 180, 180);
            }
        }

        // ================= 显示与解析 =================

        // 把当前显示屏文本解析回 _currentValue（容错：非法文本按 0）。
        private void ParseDisplayToCurrent()
        {
            string text = _display.Text;
            // 去除千分位逗号后解析；使用固定文化保证小数点为“.”。
            text = text.Replace(",", "");
            if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal v))
                _currentValue = v;
            else
                _currentValue = 0m;
        }

        // 把一个数值格式化后显示（去掉尾随多余的 0，超大/超小用指数）。
        private void ShowValue(decimal value)
        {
            string text;
            // 普通范围：最多保留 12 位小数并去掉尾随 0；超出范围退化为科学计数法。
            if (Math.Abs(value) < 10000000000000000m && Math.Abs(value) >= 0.0000000000001m || value == 0m)
            {
                text = value.ToString("0.###########", CultureInfo.InvariantCulture);
            }
            else
            {
                text = ((double)value).ToString("G8", CultureInfo.InvariantCulture);
            }
            _display.Text = text;
        }

        // 常规刷新：进入初始或清除后显示 0。
        private void UpdateDisplay()
        {
            if (!_hasError)
                ShowValue(_currentValue);
        }

        // 进入错误态：显示错误信息并锁定运算按键。
        private void ShowError(string message)
        {
            _hasError = true;
            _display.Text = message;
        }

        // ================= 物理键盘支持 =================

        // 处理“无对应可打印字符”的控制键：回车、Esc、Delete(CE)、Backspace(退格)。
        // 运算符、数字、小数点都带可打印字符，统一交给 KeyPress，避免两个事件各触发一次造成连算。
        private void CalculatorForm_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Enter:
                    HandleButton("=");
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Escape:
                    HandleButton("C");
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Delete:
                    HandleButton("CE");
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Back:
                    HandleButton("←");
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    break;
            }
        }

        // 处理可打印字符：数字、小数点以及键盘上的运算符，集中在此触发一次，避免与 KeyDown 重复。
        private void CalculatorForm_KeyPress(object sender, KeyPressEventArgs e)
        {
            char ch = e.KeyChar;
            if (char.IsDigit(ch))
            {
                HandleButton(ch.ToString());
                e.Handled = true;
                return;
            }
            switch (ch)
            {
                case '.': HandleButton("."); e.Handled = true; break;
                case '+': HandleButton("+"); e.Handled = true; break;
                case '-': HandleButton("−"); e.Handled = true; break;
                case '*': HandleButton("×"); e.Handled = true; break;
                case '/': HandleButton("÷"); e.Handled = true; break;
                case '%': HandleButton("%"); e.Handled = true; break;
                case '=':
                case '\r': HandleButton("="); e.Handled = true; break;
            }
        }
    }
}
