using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Win32;

namespace JoystickTeclado;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--background", StringComparer.OrdinalIgnoreCase)));
    }
}

internal sealed class MainForm : Form
{
    private readonly Label status = new();
    private readonly Label selected = new();
    private readonly Label instruction = new();
    private readonly FlowLayoutPanel keyboard = new();
    private readonly ListBox mappingsList = new();
    private readonly Button learnButton = new();
    private readonly Button saveButton = new();
    private readonly Button removeButton = new();
    private readonly ComboBox pressMode = new();
    private readonly CheckBox startWithWindows = new();
    private readonly NotifyIcon trayIcon = new();
    private bool exitRequested;
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "JoystickATeclado";
    private readonly System.Windows.Forms.Timer pollTimer = new();
    private readonly Dictionary<string, string> mappings = new();
    private readonly Dictionary<string, bool> previous = new();
    private readonly HashSet<string> heldKeys = new();
    private readonly Dictionary<string, DateTime> pendingKeyUps = new();
    private readonly string configPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "JoystickTeclado", "config.json");
    private string selectedKey = "SPACE";
    private bool quickPressMode;
    private string ModePath => configPath + ".mode";
    private bool learning;
    private bool waitingForNeutral;
    private readonly bool startHidden;

    private static readonly (string Name, ushort Vk, int Width)[] Keys =
    {
        ("F1",0x70,42),("F2",0x71,42),("F3",0x72,42),("F4",0x73,42),
        ("F5",0x74,42),("F6",0x75,42),("F7",0x76,42),("F8",0x77,42),
        ("F9",0x78,42),("F10",0x79,42),("F11",0x7A,42),("F12",0x7B,42),
        ("ESC", 0x1B, 58), ("1",0x31,42),("2",0x32,42),("3",0x33,42),("4",0x34,42),("5",0x35,42),("6",0x36,42),("7",0x37,42),("8",0x38,42),("9",0x39,42),("0",0x30,42),("BACK",0x08,82),
        ("TAB",0x09,58),("Q",0x51,42),("W",0x57,42),("E",0x45,42),("R",0x52,42),("T",0x54,42),("Y",0x59,42),("U",0x55,42),("I",0x49,42),("O",0x4F,42),("P",0x50,42),("ENTER",0x0D,82),
        ("CAPS",0x14,72),("A",0x41,42),("S",0x53,42),("D",0x44,42),("F",0x46,42),("G",0x47,42),("H",0x48,42),("J",0x4A,42),("K",0x4B,42),("L",0x4C,42),
        ("SHIFT",0x10,92),("Z",0x5A,42),("X",0x58,42),("C",0x43,42),("V",0x56,42),("B",0x42,42),("N",0x4E,42),("M",0x4D,42),("←",0x25,48),("↑",0x26,48),("↓",0x28,48),("→",0x27,48),
        ("CTRL",0x11,65),("ALT",0x12,65),("SPACE",0x20,290)
    };

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        Text = "Joystick a Teclado";
        MinimumSize = new Size(790, 540);
        Size = new Size(920, 650);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(20, 27, 39);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18), BackColor = BackColor };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        Controls.Add(root);

        var heading = new Label { Text = "JOYSTICK  ➜  TECLADO", Dock = DockStyle.Fill, Font = new Font("Segoe UI", 21, FontStyle.Bold), ForeColor = Color.FromArgb(92, 190, 255), TextAlign = ContentAlignment.MiddleLeft };
        root.Controls.Add(heading, 0, 0);

        status.Text = "● Buscando controles...";
        status.Dock = DockStyle.Fill;
        status.ForeColor = Color.Gold;
        status.TextAlign = ContentAlignment.MiddleLeft;
        root.Controls.Add(status, 0, 1);

        keyboard.Dock = DockStyle.Fill;
        keyboard.WrapContents = true;
        keyboard.AutoScroll = true;
        keyboard.Padding = new Padding(4);
        keyboard.BackColor = Color.FromArgb(29, 39, 55);
        root.Controls.Add(keyboard, 0, 2);
        foreach (var key in Keys)
        {
            var b = new Button { Text = key.Name, Tag = key.Name, Width = key.Width, Height = 42, Margin = new Padding(3), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(52, 66, 87), ForeColor = Color.White, Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(83, 105, 132);
            b.Click += (_, _) => SelectKey((string)b.Tag);
            keyboard.Controls.Add(b);
        }

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 10, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        root.Controls.Add(bottom, 0, 3);

        var left = new Panel { Dock = DockStyle.Fill };
        selected.Text = "Tecla seleccionada: ESPACIO";
        selected.Dock = DockStyle.Top;
        selected.Height = 34;
        selected.ForeColor = Color.FromArgb(140, 215, 255);
        left.Controls.Add(selected);
        instruction.Text = "1. Selecciona una tecla arriba.\r\n2. Pulsa «Asignar botón» y presiona el botón del joystick.";
        instruction.Dock = DockStyle.Top;
        instruction.Height = 58;
        instruction.ForeColor = Color.Gainsboro;
        left.Controls.Add(instruction);
        learnButton.Text = "ASIGNAR BOTÓN DEL JOYSTICK";
        learnButton.Dock = DockStyle.Top;
        learnButton.Height = 44;
        learnButton.BackColor = Color.FromArgb(0, 135, 190);
        learnButton.ForeColor = Color.White;
        learnButton.FlatStyle = FlatStyle.Flat;
        learnButton.Click += (_, _) => StartLearning();
        left.Controls.Add(learnButton);
        var modeLabel = new Label { Text = "MODO DE TECLA:", Dock = DockStyle.Top, Height = 28, ForeColor = Color.FromArgb(140, 215, 255), Padding = new Padding(0, 8, 0, 0) };
        left.Controls.Add(modeLabel);
        pressMode.Dock = DockStyle.Top;
        pressMode.DropDownStyle = ComboBoxStyle.DropDownList;
        pressMode.Items.Add("Mantener presionada");
        pressMode.Items.Add("Pulsación rápida");
        pressMode.SelectedIndexChanged += (_, _) =>
        {
            bool nextQuickMode = pressMode.SelectedIndex == 1;
            if (nextQuickMode == quickPressMode) return;
            ReleaseAllHeldKeys();
            quickPressMode = nextQuickMode;
        };
        left.Controls.Add(pressMode);
        startWithWindows.Text = "Iniciar con Windows (segundo plano)";
        startWithWindows.Dock = DockStyle.Top;
        startWithWindows.Height = 32;
        startWithWindows.ForeColor = Color.Gainsboro;
        startWithWindows.Checked = IsStartupEnabled();
        startWithWindows.CheckedChanged += (_, _) => SetStartup(startWithWindows.Checked);
        left.Controls.Add(startWithWindows);
        bottom.Controls.Add(left, 0, 0);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 0, 0), ColumnCount = 1, RowCount = 3 };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var listTitle = new Label { Text = "ASIGNACIONES GUARDADAS", Dock = DockStyle.Fill, ForeColor = Color.FromArgb(140, 215, 255), TextAlign = ContentAlignment.MiddleLeft };
        right.Controls.Add(listTitle, 0, 0);

        mappingsList.Dock = DockStyle.Fill;
        mappingsList.BackColor = Color.FromArgb(29, 39, 55);
        mappingsList.ForeColor = Color.White;
        right.Controls.Add(mappingsList, 0, 1);

        var removePanel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 8, 0, 0) };
        removeButton.Text = "Quitar asignación";
        removeButton.Dock = DockStyle.Left;
        removeButton.Width = 145;
        removeButton.Click += (_, _) => RemoveSelected();
        saveButton.Text = "GUARDAR";
        saveButton.Dock = DockStyle.Right;
        saveButton.Width = 115;
        saveButton.BackColor = Color.FromArgb(28, 155, 94);
        saveButton.ForeColor = Color.White;
        saveButton.FlatStyle = FlatStyle.Flat;
        saveButton.Click += (_, _) => SaveMappings();
        removePanel.Controls.Add(removeButton);
        removePanel.Controls.Add(saveButton);
        right.Controls.Add(removePanel, 0, 2);
        bottom.Controls.Add(right, 1, 0);

        var footer = new Label { Text = "Selecciona una tecla, asigna un botón y guarda. ¡Listo!", Dock = DockStyle.Fill, ForeColor = Color.Silver, TextAlign = ContentAlignment.MiddleLeft };
        root.Controls.Add(footer, 0, 4);

        LoadMappings();
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Abrir configuración", null, (_, _) => ShowWindow());
        trayMenu.Items.Add("Salir", null, (_, _) => { exitRequested = true; trayIcon.Visible = false; Close(); });
        trayIcon.Text = "Joystick a Teclado";
        trayIcon.Icon = SystemIcons.Application;
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.DoubleClick += (_, _) => ShowWindow();
        trayIcon.Visible = true;
        Shown += (_, _) => { if (this.startHidden) Hide(); };
        FormClosing += (_, e) =>
        {
            if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                trayIcon.ShowBalloonTip(1800, "Joystick a Teclado", "Sigue funcionando en segundo plano. Usa el icono junto al reloj para abrirlo o salir.", ToolTipIcon.Info);
            }
        };
        pressMode.SelectedIndex = quickPressMode ? 1 : 0;
        RefreshMappings();
        pollTimer.Interval = 25;
        pollTimer.Tick += (_, _) => PollControllers();
        pollTimer.Start();
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private static bool IsStartupEnabled()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false); return key?.GetValue(RunValueName) is string; }
        catch { return false; }
    }

    private void SetStartup(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true) ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enabled) key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --background");
            else key.DeleteValue(RunValueName, false);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo cambiar el inicio automático: " + ex.Message, "Joystick a Teclado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SelectKey(string key)
    {
        selectedKey = key;
        selected.Text = "Tecla seleccionada: " + key;
        foreach (Control c in keyboard.Controls)
            if (c is Button b) b.BackColor = (string)b.Tag == key ? Color.FromArgb(0, 135, 190) : Color.FromArgb(52, 66, 87);
    }

    private void StartLearning()
    {
        learning = true;
        waitingForNeutral = true;
        learnButton.Text = "SUELTA LOS BOTONES...";
        learnButton.BackColor = Color.FromArgb(190, 105, 20);
        instruction.Text = "Suelta todos los botones del joystick. Después presiona solamente el que quieres asignar.";
    }

    private void PollControllers()
    {
        var current = ReadControllerInputs();
        bool connected = current.Any(x => x.EndsWith(":__CONNECTED"));
        status.Text = connected ? "● Joystick conectado — " + current.Where(x => x.EndsWith(":__CONNECTED")).Select(x => x.Split(':')[0]).Distinct().Count() + " dispositivo(s)" : "● Conecta tu joystick USB";
        status.ForeColor = connected ? Color.LightGreen : Color.Gold;

        if (learning)
        {
            var activeInputs = current.Where(x => !x.EndsWith(":__CONNECTED")).ToList();

            // No iniciar el aprendizaje con un botón que ya estaba presionado.
            // Primero se exige que el mando esté en reposo y después se detecta
            // únicamente el flanco de una pulsación nueva.
            if (waitingForNeutral)
            {
                if (activeInputs.Count == 0)
                {
                    waitingForNeutral = false;
                    instruction.Text = "Listo. Ahora presiona solamente el botón que quieres asignar.";
                    learnButton.Text = "PRESIONA UN BOTÓN...";
                }
            }
            else
            {
                var newlyPressed = activeInputs
                    .Where(x => !previous.GetValueOrDefault(x))
                    .ToList();

                if (newlyPressed.Count > 1)
                {
                    instruction.Text = "Detecté varios controles a la vez. Suéltalos y presiona solamente uno.";
                    waitingForNeutral = true;
                    learnButton.Text = "SUELTA LOS BOTONES...";
                }
                else if (newlyPressed.Count == 1)
                {
                    string pressed = newlyPressed[0];

                    // Un mismo botón físico no debe controlar dos teclas distintas.
                    var alreadyUsedBy = mappings.FirstOrDefault(x =>
                        x.Key != selectedKey &&
                        string.Equals(x.Value, pressed, StringComparison.OrdinalIgnoreCase));

                    learning = false;
                    waitingForNeutral = false;
                    learnButton.Text = "ASIGNAR BOTÓN DEL JOYSTICK";
                    learnButton.BackColor = Color.FromArgb(0, 135, 190);

                    if (!string.IsNullOrEmpty(alreadyUsedBy.Key))
                    {
                        instruction.Text = $"Ese control ya está asignado a {alreadyUsedBy.Key}. Usa otro botón físico.";
                        System.Media.SystemSounds.Exclamation.Play();
                    }
                    else
                    {
                        mappings[selectedKey] = pressed;
                        instruction.Text = $"Asignado correctamente: {pressed}. Puedes configurar otra tecla.";
                        RefreshMappings();
                    }
                }
            }
        }

        // Reunir todos los cambios del ciclo y enviarlos juntos. Así Windows
        // recibe las dos (o más) teclas en el mismo lote cuando se pulsan botones a la vez.
        var keyEvents = new List<INPUT>();

        foreach (var item in pendingKeyUps.Where(x => DateTime.UtcNow >= x.Value).ToList())
        {
            keyEvents.Add(CreateKeyInput(KeyCode(item.Key), true));
            pendingKeyUps.Remove(item.Key);
        }

        foreach (var pair in mappings)
        {
            bool isDown = current.Contains(pair.Value);
            bool wasDown = previous.GetValueOrDefault(pair.Value);
            ushort vk = KeyCode(pair.Key);
            if (vk == 0) continue;

            if (quickPressMode)
            {
                if (isDown && !wasDown && !pendingKeyUps.ContainsKey(pair.Key))
                {
                    keyEvents.Add(CreateKeyInput(vk, false));
                    pendingKeyUps[pair.Key] = DateTime.UtcNow.AddMilliseconds(65);
                }
            }
            else
            {
                bool wasHeld = heldKeys.Contains(pair.Key);
                if (isDown && !wasHeld) keyEvents.Add(CreateKeyInput(vk, false));
                if (!isDown && wasHeld) keyEvents.Add(CreateKeyInput(vk, true));
                if (isDown) heldKeys.Add(pair.Key); else heldKeys.Remove(pair.Key);
            }
        }

        if (keyEvents.Count > 0)
            SendInput((uint)keyEvents.Count, keyEvents.ToArray(), Marshal.SizeOf<INPUT>());

        previous.Clear();
        foreach (var input in current) previous[input] = true;
    }

    private static HashSet<string> ReadControllerInputs()
    {
        var found = new HashSet<string>();
        for (uint i = 0; i < 4; i++)
        {
            try
            {
                if (XInputGetState(i, out var state) == 0)
                {
                    found.Add($"Xbox {i + 1}:__CONNECTED");
                    ushort buttons = state.Gamepad.Buttons;
                    for (int bit = 0; bit < 16; bit++)
                        if ((buttons & (1 << bit)) != 0) found.Add($"Xbox {i + 1}:Botón {bit + 1}");
                    if (state.Gamepad.LeftTrigger > 30) found.Add($"Xbox {i + 1}:Gatillo izquierdo");
                    if (state.Gamepad.RightTrigger > 30) found.Add($"Xbox {i + 1}:Gatillo derecho");
                    if (state.Gamepad.ThumbLX < -12000) found.Add($"Xbox {i + 1}:Palanca izquierda ←");
                    if (state.Gamepad.ThumbLX > 12000) found.Add($"Xbox {i + 1}:Palanca izquierda →");
                    if (state.Gamepad.ThumbLY < -12000) found.Add($"Xbox {i + 1}:Palanca izquierda ↓");
                    if (state.Gamepad.ThumbLY > 12000) found.Add($"Xbox {i + 1}:Palanca izquierda ↑");
                    if (state.Gamepad.ThumbRX < -12000) found.Add($"Xbox {i + 1}:Palanca derecha ←");
                    if (state.Gamepad.ThumbRX > 12000) found.Add($"Xbox {i + 1}:Palanca derecha →");
                    if (state.Gamepad.ThumbRY < -12000) found.Add($"Xbox {i + 1}:Palanca derecha ↓");
                    if (state.Gamepad.ThumbRY > 12000) found.Add($"Xbox {i + 1}:Palanca derecha ↑");
                }
            }
            catch { }
        }

        uint count = Math.Min(joyGetNumDevs(), 16);
        for (uint i = 0; i < count; i++)
        {
            var info = new JOYINFOEX { dwSize = (uint)Marshal.SizeOf<JOYINFOEX>(), dwFlags = 0xFF };
            if (joyGetPosEx(i, ref info) != 0) continue;
            found.Add($"Joystick {i + 1}:__CONNECTED");
            if (info.dwXpos < 16000) found.Add($"Joystick {i + 1}:Eje X ←");
            if (info.dwXpos > 49000) found.Add($"Joystick {i + 1}:Eje X →");
            if (info.dwYpos < 16000) found.Add($"Joystick {i + 1}:Eje Y ↑");
            if (info.dwYpos > 49000) found.Add($"Joystick {i + 1}:Eje Y ↓");
            for (int bit = 0; bit < 32; bit++)
                if ((info.dwButtons & (1u << bit)) != 0) found.Add($"Joystick {i + 1}:Botón {bit + 1}");
            if (info.dwPOV != 0xFFFF)
            {
                int angle = (int)info.dwPOV;
                if (angle >= 31500 || angle < 4500) found.Add($"Joystick {i + 1}:Cruceta ↑");
                if (angle >= 4500 && angle < 13500) found.Add($"Joystick {i + 1}:Cruceta →");
                if (angle >= 13500 && angle < 22500) found.Add($"Joystick {i + 1}:Cruceta ↓");
                if (angle >= 22500 && angle < 31500) found.Add($"Joystick {i + 1}:Cruceta ←");
            }
        }
        return found;
    }

    private void RefreshMappings()
    {
        mappingsList.Items.Clear();
        foreach (var item in mappings.OrderBy(x => x.Key))
            mappingsList.Items.Add($"{item.Key}   ←   {item.Value}");
    }

    private void RemoveSelected()
    {
        if (mappingsList.SelectedItem is not string line) return;
        string key = line.Split("   ←   ")[0];
        mappings.Remove(key);
        heldKeys.Remove(key);
        RefreshMappings();
    }

    private void SaveMappings()
    {
        var duplicateInput = mappings
            .GroupBy(x => x.Value, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1);
        if (duplicateInput != null)
        {
            MessageBox.Show(
                $"El control «{duplicateInput.Key}» está asignado a varias teclas: {string.Join(", ", duplicateInput.Select(x => x.Key))}. Asigna un botón físico diferente a cada tecla.",
                "Asignación duplicada",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
            File.WriteAllText(configPath, JsonSerializer.Serialize(mappings, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(ModePath, quickPressMode ? "quick" : "hold");
            MessageBox.Show("Configuración guardada. ¡Ya puedes usar tu joystick!", "Listo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show("No se pudo guardar: " + ex.Message); }
    }

    private void LoadMappings()
    {
        try
        {
            if (File.Exists(configPath))
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(configPath));
                if (loaded != null) foreach (var item in loaded) mappings[item.Key] = item.Value;
            }
        }
        catch { }
        try { quickPressMode = File.Exists(ModePath) && File.ReadAllText(ModePath).Trim().Equals("quick", StringComparison.OrdinalIgnoreCase); }
        catch { quickPressMode = false; }
    }

    private void ReleaseAllHeldKeys()
    {
        foreach (var key in heldKeys) SendKey(KeyCode(key), true);
        heldKeys.Clear();
        foreach (var key in pendingKeyUps.Keys.ToList()) SendKey(KeyCode(key), true);
        pendingKeyUps.Clear();
    }

    private static ushort KeyCode(string name) => Keys.FirstOrDefault(k => k.Name == name).Vk;

    private static INPUT CreateKeyInput(ushort vk, bool up)
    {
        return new INPUT { type = 1, U = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 0x0002u : 0u } } };
    }

    private static void SendKey(ushort vk, bool up)
    {
        if (vk == 0) return;
        SendInput(1, new[] { CreateKeyInput(vk, up) }, Marshal.SizeOf<INPUT>());
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (exitRequested || e.CloseReason != CloseReason.UserClosing)
        {
            ReleaseAllHeldKeys();
            trayIcon.Visible = false;
            trayIcon.Dispose();
        }
        base.OnFormClosing(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOYINFOEX
    {
        public uint dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort Buttons; public byte LeftTrigger, RightTrigger; public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE { public uint PacketNumber; public XINPUT_GAMEPAD Gamepad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState", SetLastError = true)]
    private static extern uint XInputGetState(uint index, out XINPUT_STATE state);
    [DllImport("winmm.dll")] private static extern uint joyGetNumDevs();
    [DllImport("winmm.dll")] private static extern uint joyGetPosEx(uint id, ref JOYINFOEX info);
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION U; }
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
