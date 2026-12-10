// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace HiveQueen.Services;

/// <summary>
/// Strict EN + PT-BR launcher localizer. The interface text is written in English in XAML and in code;
/// <see cref="T"/> translates one string, and <see cref="ApplyAll"/> walks every open window and translates
/// visible text (remembering the English original so switching back restores it cleanly).
/// </summary>
public static partial class Localizer
{
    public const string English = "en";
    public const string Portuguese = "pt";

    public static readonly IReadOnlyList<(string Code, string DisplayName)> SupportedLanguages =
    [
        (English, "English"),
        (Portuguese, "Português (BR)")
    ];

    /// <summary>Normalizes any stored language code strictly to "en" or "pt".</summary>
    public static string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return English;
        var norm = language.Trim().ToLowerInvariant();
        return norm is "pt" or "pt-br" or "pt_br" or "portuguese" ? Portuguese : English;
    }

    /// <summary>True while Portuguese (BR) translation is active.</summary>
    public static bool Translating => Language != English;

    /// <summary>Always false (only LTR languages EN and PT-BR are supported).</summary>
    public static bool RightToLeft => false;

    public static string Language { get; private set; } = English;

    // ---------------------------------------------------------------- translation

    private static readonly Dictionary<string, string> Exact = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(Regex Pattern, string Target, int Specificity)> Patterns = new();
    private static readonly ConcurrentDictionary<string, string> Cache = new();
    private static readonly Regex Placeholder = new(@"\{(n?)(\d)\}", RegexOptions.CultureInvariant);
    private static string _loadedFor = "";

    private static void Load()
    {
        if (_loadedFor == Language) return;
        _loadedFor = Language;
        Exact.Clear();
        Patterns.Clear();
        Cache.Clear();
        var data = Language == Portuguese ? PtData : "";
        foreach (var raw in data.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var at = line.IndexOf(" ||| ", StringComparison.Ordinal);
            if (at < 0) continue;
            Add(line[..at], line[(at + 5)..]);
        }
        // Longer/more specific patterns always match before shorter generic ones.
        Patterns.Sort((left, right) => right.Specificity.CompareTo(left.Specificity));
    }

    private static void Add(string english, string translation)
    {
        if (!Placeholder.IsMatch(english))
        {
            Exact[english] = translation;
            return;
        }
        var sb = new StringBuilder("^");
        var pos = 0;
        foreach (Match m in Placeholder.Matches(english))
        {
            sb.Append(Regex.Escape(english[pos..m.Index]));
            sb.Append(m.Groups[1].Length > 0 ? $"(?<g{m.Groups[2].Value}>\\d+)" : $"(?<g{m.Groups[2].Value}>.+?)");
            pos = m.Index + m.Length;
        }
        sb.Append(Regex.Escape(english[pos..])).Append('$');
        Patterns.Add((new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant), translation,
            Placeholder.Replace(english, "").Length));
    }

    /// <summary>The text in the current language (the text itself when it has no translation or the language is English).</summary>
    public static string T(string text)
    {
        if (!Translating || string.IsNullOrEmpty(text)) return text;
        Load();
        if (Cache.Count > 4000) Cache.Clear();
        return Cache.GetOrAdd(text, Translate);
    }

    private static string Translate(string s)
    {
        if (Exact.TryGetValue(s, out var exact)) return MatchCase(s, exact);

        var trimmed = s.Trim();
        if (trimmed.Length > 0 && trimmed.Length != s.Length)
        {
            var inner = Translate(trimmed);
            if (inner != trimmed)
            {
                var start = s.Length - s.TrimStart().Length;
                return s[..start] + inner + s[(start + trimmed.Length)..];
            }
        }

        foreach (var (pattern, target, _) in Patterns)
        {
            var m = pattern.Match(s);
            if (!m.Success) continue;
            return Placeholder.Replace(target, p =>
            {
                var g = m.Groups["g" + p.Groups[2].Value];
                if (!g.Success) return p.Value;
                return Translate(g.Value);
            });
        }

        if (s.Contains('\n'))
        {
            var lines = s.Split('\n');
            var changed = false;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var cr = line.EndsWith('\r');
                var core = cr ? line[..^1] : line;
                if (core.Length == 0) continue;
                var t = Translate(core);
                if (t == core) continue;
                lines[i] = cr ? t + "\r" : t;
                changed = true;
            }
            if (changed) return string.Join("\n", lines);
        }
        return s;
    }

    private static string MatchCase(string source, string translation)
    {
        var hasLetter = false;
        foreach (var c in source)
        {
            if (char.IsLower(c)) return translation;
            if (char.IsUpper(c)) hasLetter = true;
        }
        return hasLetter ? translation.ToUpperInvariant() : translation;
    }

    // ---------------------------------------------------------------- the screen

    private sealed class Slot { public string? Original; public string? Shown; }
    private sealed class Entry { public readonly Slot[] Slots = { new(), new(), new(), new(), new() }; }

    private static readonly ConditionalWeakTable<object, Entry> Entries = new();
    private static DispatcherTimer? _timer;

    /// <summary>Sets the language ("en" or "pt") and updates every open window.</summary>
    public static void SetLanguage(string language)
    {
        Language = NormalizeLanguage(language);
        Cache.Clear();
        ApplyAll();
        if (Translating)
        {
            _timer ??= new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher) { Interval = TimeSpan.FromMilliseconds(300) };
            _timer.Tick -= OnTick;
            _timer.Tick += OnTick;
            _timer.Start();
        }
        else
        {
            _timer?.Stop();
        }
    }

    private static void OnTick(object? sender, EventArgs e) => ApplyAll();

    public static void ApplyAll()
    {
        if (Application.Current == null) return;
        foreach (Window window in Application.Current.Windows)
            Apply(window);
    }

    /// <summary>Translates (or, in English, restores) the text under <paramref name="root"/>.</summary>
    public static void Apply(DependencyObject root)
    {
        if (root is Window window)
        {
            if (window.FlowDirection != FlowDirection.LeftToRight)
                window.SetCurrentValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight);
        }
        try { Walk(root, new HashSet<DependencyObject>()); }
        catch { /* the interface must never break over a translation */ }
    }

    private static void Walk(DependencyObject d, HashSet<DependencyObject> seen)
    {
        if (!seen.Add(d)) return;
        if (d is HiveQueen.Controls.AnsiLogBox || d is FrameworkElement { Name: "ReleaseNotesPanel" }) return;
        try { Handle(d); }
        catch { /* the interface must never break over a translation */ }
        foreach (var child in LogicalTreeHelper.GetChildren(d).Cast<object>().ToArray())
            if (child is DependencyObject c) Walk(c, seen);
        if (d is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var n = VisualTreeHelper.GetChildrenCount(d);
            for (var i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), seen);
        }
    }

    private static void Handle(DependencyObject d)
    {
        if (d is TextBlock tb && tb.ReadLocalValue(TextBlock.TextProperty) != DependencyProperty.UnsetValue)
        {
            var t = Next(tb, 0, tb.Text);
            if (t != null) tb.SetCurrentValue(TextBlock.TextProperty, t);
        }
        else if (d is Run run)
        {
            var t = Next(run, 0, run.Text);
            if (t != null) run.SetCurrentValue(Run.TextProperty, t);
        }

        if (d is ComboBox combo)
        {
            var changed = false;
            foreach (var item in combo.Items)
            {
                if (item is not ComboBoxItem ci || ci.Content is not string itemText) continue;
                var itemTranslation = Next(ci, 1, itemText);
                if (itemTranslation == null) continue;
                ci.SetCurrentValue(ContentControl.ContentProperty, itemTranslation);
                changed = true;
            }
            if (changed) RefreshSelectionBox(combo);
        }
        else if (d is ContentControl cc && cc.Content is string content)
        {
            var t = Next(cc, 1, content);
            if (t != null) cc.SetCurrentValue(ContentControl.ContentProperty, t);
        }
        if (d is HeaderedContentControl hc && hc.Header is string header)
        {
            var t = Next(hc, 3, header);
            if (t != null) hc.SetCurrentValue(HeaderedContentControl.HeaderProperty, t);
        }
        if (d is Window w && !string.IsNullOrEmpty(w.Title))
        {
            var t = Next(w, 4, w.Title);
            if (t != null) w.SetCurrentValue(Window.TitleProperty, t);
        }
        if (d is FrameworkElement fe && fe.ToolTip is string tip)
        {
            var t = Next(fe, 2, tip);
            if (t != null) fe.SetCurrentValue(FrameworkElement.ToolTipProperty, t);
        }
    }

    private static readonly MethodInfo? UpdateSelectionBoxItem =
        typeof(ComboBox).GetMethod("UpdateSelectionBoxItem", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void RefreshSelectionBox(ComboBox combo)
    {
        try
        {
            if (UpdateSelectionBoxItem != null) UpdateSelectionBoxItem.Invoke(combo, null);
            else combo.Items.Refresh();
        }
        catch { /* the interface must never break over a translation */ }
    }

    private static Dictionary<string, string>? _toEnglish;

    private static string ToEnglish(string text)
    {
        if (_toEnglish == null)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in PtData.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var at = line.IndexOf(" ||| ", StringComparison.Ordinal);
                if (at < 0) continue;
                var english = line[..at].Trim();
                var translated = line[(at + 5)..].Trim();
                if (english.Length == 0 || translated.Length == 0 || Placeholder.IsMatch(english)) continue;
                map.TryAdd(translated, english);
            }
            _toEnglish = map;
        }
        var core = text.Trim();
        if (core.Length == 0 || !_toEnglish.TryGetValue(core, out var original)) return text;
        var lead = text.Length - text.TrimStart().Length;
        var trail = text.Length - text.TrimEnd().Length;
        return text[..lead] + original + text[(text.Length - trail)..];
    }

    private static string? Next(object owner, int slot, string? current)
    {
        if (string.IsNullOrEmpty(current)) return null;
        if (!Translating)
        {
            if (Entries.TryGetValue(owner, out var back) && back.Slots[slot].Original is { } original)
                return original == current ? null : original;
            var english = ToEnglish(current);
            return english == current ? null : english;
        }
        if (!Entries.TryGetValue(owner, out var entry))
        {
            if (T(current) == current) return null;
            entry = Entries.GetOrCreateValue(owner);
        }
        var s = entry.Slots[slot];
        if (s.Shown == null || current != s.Shown) s.Original = current;
        var target = T(s.Original!);
        s.Shown = target;
        return target == current ? null : target;
    }
}

/// <summary>MessageBox with the text and title in the launcher language.</summary>
public static class LocBox
{
    public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon) =>
        MessageBox.Show(Localizer.T(text), Localizer.T(caption), button, icon);

    public static MessageBoxResult Show(Window owner, string text, string caption, MessageBoxButton button, MessageBoxImage icon) =>
        MessageBox.Show(owner, Localizer.T(text), Localizer.T(caption), button, icon);
}
