using System.Runtime.InteropServices;

namespace PlankAutoClicker;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private const int StartHotkeyId = 1;
    private const int StopHotkeyId = 2;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    private const uint LeftDown = 0x0002, LeftUp = 0x0004;
    private const uint RightDown = 0x0008, RightUp = 0x0010;
    private const uint MiddleDown = 0x0020, MiddleUp = 0x0040;

    private readonly System.Windows.Forms.Timer clickTimer = new() { Interval = 100 };
    private readonly Label statusLabel = new() { AutoSize = true, Text = "Остановлен", ForeColor = Color.Firebrick };
    private readonly Label countLabel = new() { AutoSize = true, Text = "Кликов: 0" };
    private readonly NumericUpDown intervalBox = new() { Minimum = 1, Maximum = 60000, Value = 100, Width = 110 };
    private readonly NumericUpDown amountBox = new() { Minimum = 0, Maximum = 10000000, Value = 0, Width = 110 };
    private readonly ComboBox buttonBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox positionBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly NumericUpDown xBox = new() { Minimum = -10000, Maximum = 10000, Value = 500, Width = 85 };
    private readonly NumericUpDown yBox = new() { Minimum = -10000, Maximum = 10000, Value = 500, Width = 85 };
    private readonly TextBox startHotkeyBox = new() { ReadOnly = true, Width = 155, Text = "Не назначена" };
    private readonly TextBox stopHotkeyBox = new() { ReadOnly = true, Width = 155, Text = "Не назначена" };
    private readonly Button startButton = new() { Text = "ЗАПУСТИТЬ", Width = 145, Height = 42 };
    private readonly Button stopButton = new() { Text = "ОСТАНОВИТЬ", Width = 145, Height = 42, Enabled = false };

    private Keys startKey, stopKey;
    private uint startModifiers, stopModifiers;
    private bool capturingStart, capturingStop, running;
    private long clickCount;

    public MainForm()
    {
        Text = "PLANK Auto Clicker";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(470, 570);
        MinimumSize = new Size(486, 610);
        BackColor = Color.FromArgb(24, 27, 34);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        KeyPreview = true;

        buttonBox.Items.AddRange(new object[] { "Левая кнопка", "Правая кнопка", "Средняя кнопка" });
        buttonBox.SelectedIndex = 0;
        positionBox.Items.AddRange(new object[] { "Текущая позиция мыши", "Фиксированные координаты" });
        positionBox.SelectedIndex = 0;

        BuildInterface();
        clickTimer.Tick += (_, _) => DoClick();
        startButton.Click += (_, _) => StartClicking();
        stopButton.Click += (_, _) => StopClicking();
        positionBox.SelectedIndexChanged += (_, _) => UpdateCoordinateState();
        startHotkeyBox.Enter += (_, _) => BeginCapture(true);
        stopHotkeyBox.Enter += (_, _) => BeginCapture(false);
        startHotkeyBox.Click += (_, _) => BeginCapture(true);
        stopHotkeyBox.Click += (_, _) => BeginCapture(false);
        KeyDown += CaptureHotkey;
        FormClosing += (_, _) => UnregisterAll();
    }

    private void BuildInterface()
    {
        var title = new Label { Text = "PLANK Auto Clicker", Font = new Font("Segoe UI", 21, FontStyle.Bold), AutoSize = true, ForeColor = Color.White, Location = new Point(24, 20) };
        var subtitle = new Label { Text = "Простой автоматический кликер для Windows", AutoSize = true, ForeColor = Color.Silver, Location = new Point(27, 62) };
        Controls.Add(title);
        Controls.Add(subtitle);

        var settings = new GroupBox { Text = "Настройки кликов", ForeColor = Color.White, Location = new Point(22, 105), Size = new Size(426, 205) };
        AddRow(settings, "Интервал (мс):", intervalBox, 28);
        AddRow(settings, "Кнопка мыши:", buttonBox, 70);
        AddRow(settings, "Позиция клика:", positionBox, 112);
        var coords = new FlowLayoutPanel { Location = new Point(180, 151), Size = new Size(225, 30), BackColor = Color.Transparent, WrapContents = false };
        coords.Controls.Add(new Label { Text = "X", AutoSize = true, ForeColor = Color.White, Padding = new Padding(0, 5, 0, 0) });
        coords.Controls.Add(xBox);
        coords.Controls.Add(new Label { Text = "Y", AutoSize = true, ForeColor = Color.White, Padding = new Padding(0, 5, 0, 0) });
        coords.Controls.Add(yBox);
        settings.Controls.Add(coords);
        Controls.Add(settings);

        var hotkeys = new GroupBox { Text = "Горячие клавиши", ForeColor = Color.White, Location = new Point(22, 322), Size = new Size(426, 112) };
        AddRow(hotkeys, "Запуск:", startHotkeyBox, 25);
        AddRow(hotkeys, "Остановка:", stopHotkeyBox, 65);
        hotkeys.Controls.Add(new Label { Text = "Нажми на поле и введи комбинацию клавиш", AutoSize = true, ForeColor = Color.Silver, Font = new Font("Segoe UI", 8), Location = new Point(180, 88) });
        Controls.Add(hotkeys);

        startButton.Location = new Point(72, 450);
        stopButton.Location = new Point(250, 450);
        Controls.Add(startButton);
        Controls.Add(stopButton);
        statusLabel.Location = new Point(28, 515);
        countLabel.Location = new Point(335, 515);
        Controls.Add(statusLabel);
        Controls.Add(countLabel);

        var footer = new Label { Text = "Aliyar team  •  v1.0.0", AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8), Location = new Point(180, 545) };
        Controls.Add(footer);
        UpdateCoordinateState();
    }

    private static void AddRow(Control parent, string caption, Control control, int top)
    {
        parent.Controls.Add(new Label { Text = caption, AutoSize = true, ForeColor = Color.White, Location = new Point(18, top + 5) });
        control.Location = new Point(180, top);
        parent.Controls.Add(control);
    }

    private void UpdateCoordinateState()
    {
        bool enabled = positionBox.SelectedIndex == 1;
        xBox.Enabled = yBox.Enabled = enabled;
    }

    private void BeginCapture(bool isStart)
    {
        capturingStart = isStart;
        capturingStop = !isStart;
        (isStart ? startHotkeyBox : stopHotkeyBox).Text = "Нажми комбинацию...";
        Focus();
    }

    private void CaptureHotkey(object? sender, KeyEventArgs e)
    {
        if (!capturingStart && !capturingStop) return;
        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
        e.SuppressKeyPress = true;
        uint mods = 0;
        if (e.Control) mods |= ModControl;
        if (e.Shift) mods |= ModShift;
        if (e.Alt) mods |= ModAlt;
        Keys key = e.KeyCode;

        if (capturingStart)
        {
            UnregisterHotKey(Handle, StartHotkeyId);
            startKey = key; startModifiers = mods;
            if (RegisterHotKey(Handle, StartHotkeyId, mods, (uint)key))
                startHotkeyBox.Text = FormatHotkey(mods, key);
            else
                startHotkeyBox.Text = "Не удалось назначить";
        }
        else
        {
            UnregisterHotKey(Handle, StopHotkeyId);
            stopKey = key; stopModifiers = mods;
            if (RegisterHotKey(Handle, StopHotkeyId, mods, (uint)key))
                stopHotkeyBox.Text = FormatHotkey(mods, key);
            else
                stopHotkeyBox.Text = "Не удалось назначить";
        }
        capturingStart = capturingStop = false;
    }

    private static string FormatHotkey(uint mods, Keys key)
    {
        var parts = new List<string>();
        if ((mods & ModControl) != 0) parts.Add("Ctrl");
        if ((mods & ModAlt) != 0) parts.Add("Alt");
        if ((mods & ModShift) != 0) parts.Add("Shift");
        if ((mods & ModWin) != 0) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            int id = m.WParam.ToInt32();
            if (id == StartHotkeyId) StartClicking();
            if (id == StopHotkeyId) StopClicking();
        }
        base.WndProc(ref m);
    }

    private void StartClicking()
    {
        if (running) return;
        running = true;
        clickCount = 0;
        countLabel.Text = "Кликов: 0";
        clickTimer.Interval = (int)intervalBox.Value;
        clickTimer.Start();
        statusLabel.Text = "Работает";
        statusLabel.ForeColor = Color.LightGreen;
        startButton.Enabled = false;
        stopButton.Enabled = true;
    }

    private void StopClicking()
    {
        if (!running) return;
        running = false;
        clickTimer.Stop();
        statusLabel.Text = "Остановлен";
        statusLabel.ForeColor = Color.Salmon;
        startButton.Enabled = true;
        stopButton.Enabled = false;
    }

    private void DoClick()
    {
        if (!running) return;
        if (positionBox.SelectedIndex == 1)
            SetCursorPos((int)xBox.Value, (int)yBox.Value);

        uint down, up;
        switch (buttonBox.SelectedIndex)
        {
            case 1: down = RightDown; up = RightUp; break;
            case 2: down = MiddleDown; up = MiddleUp; break;
            default: down = LeftDown; up = LeftUp; break;
        }
        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
        clickCount++;
        countLabel.Text = $"Кликов: {clickCount:N0}";

        if (amountBox.Value > 0 && clickCount >= amountBox.Value)
            StopClicking();
    }

    private void UnregisterAll()
    {
        UnregisterHotKey(Handle, StartHotkeyId);
        UnregisterHotKey(Handle, StopHotkeyId);
    }
}
