// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Input;
using HiveQueen.Services;

namespace HiveQueen;

/// <summary>
/// Bilingual Cyber-Hive Shortcuts &amp; Keybinds window covering:
/// 1) Launcher shortcuts (Ctrl+1..6, F5, Ctrl+F, F1)
/// 2) In-Game HiveQueen-Larp / CNF hotkeys (F9, F10, Alt+Enter)
/// 3) In-Game Darner &amp; Controls (F1/F2/F3, WASD, Mouse, Gamepad, FPS Overlay)
/// </summary>
public partial class KeybindsWindow : Window
{
    public sealed record KeybindRow(string Action, string[] Keys);

    public KeybindsWindow() : this("")
    {
    }

    public KeybindsWindow(string settingsFolder)
    {
        InitializeComponent();
        Loaded += (_, _) => Localizer.Apply(this);

        LauncherRows.ItemsSource = new KeybindRow[]
        {
            new(Localizer.T("Switch to Hive (Home)"), ["Ctrl + 1"]),
            new(Localizer.T("Switch to Community & Presets"), ["Ctrl + 2"]),
            new(Localizer.T("Switch to HiveQueen-Larp"), ["Ctrl + 3"]),
            new(Localizer.T("Switch to Shared Save Vault"), ["Ctrl + 4"]),
            new(Localizer.T("Switch to Mods & DLL Scanner"), ["Ctrl + 5"]),
            new(Localizer.T("Switch to Security Inspector"), ["Ctrl + 6"]),
            new(Localizer.T("Sync Community & PortWatch (Manual)"), ["F5"]),
            new(Localizer.T("Search Community Presets"), ["Ctrl + F"]),
            new(Localizer.T("Open Shortcuts & Keybinds"), ["F1"])
        };

        LarpRows.ItemsSource = new KeybindRow[]
        {
            new(Localizer.T("Toggle FPS & VRAM Performance Panel"), ["F9"]),
            new(Localizer.T("Open In-Game Graphics Menu (DLSS / FSR / Frame Gen / Reflex)"), ["F10"]),
            new(Localizer.T("Toggle Borderless / Fullscreen"), ["Alt + Enter"])
        };

        DarnerRows.ItemsSource = new KeybindRow[]
        {
            new(Localizer.T("Open Darner In-Game Settings & Key Bindings"), ["F1"]),
            new(Localizer.T("Toggle FPS Advisor (What Limits FPS)"), ["F2"]),
            new(Localizer.T("Toggle Darner Stats Panel"), ["F3"]),
            new(Localizer.T("Sensitivity"), ["0.135"]),
            new(Localizer.T("Move (Up / Down / Left / Right)"), ["W", "S", "A", "D"]),
            new(Localizer.T("Right Trigger (RT) / Left Trigger (LT)"), ["Mouse1", "Mouse2"]),
            new(Localizer.T("Gamepad A"), ["Shift", "Enter"]),
            new(Localizer.T("Gamepad B"), ["R", "Backspace"]),
            new(Localizer.T("Gamepad X"), ["Space"]),
            new(Localizer.T("Gamepad Y"), ["F"]),
            new(Localizer.T("Left Bumper (LB) / Right Bumper (RB)"), ["Tab", "Q"]),
            new(Localizer.T("Left Stick (LS) / Right Stick (RS)"), ["Ctrl", "Mouse3"]),
            new(Localizer.T("Menu / View"), ["Esc", "V"]),
            new(Localizer.T("D-pad (Up / Down / Left / Right)"), ["Up", "Down", "Left", "Right"])
        };

        NoteText.Text = string.IsNullOrWhiteSpace(settingsFolder)
            ? Localizer.T("In-game: HiveQueen-Larp uses F9 (FPS/VRAM) and F10 (Graphics Menu -> settings.ini). Darner uses F1 (Menu & Key Bindings -> bindings.ini), F2 (FPS Advisor) and F3 (Stats Panel).")
            : string.Format(
                Localizer.T("In-game: HiveQueen-Larp uses F9 (FPS/VRAM) and F10 (Graphics Menu -> settings.ini). Darner saves key bindings in bindings.ini in {0}."),
                settingsFolder);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Title_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape || e.Key == Key.F1) Close();
    }
}
