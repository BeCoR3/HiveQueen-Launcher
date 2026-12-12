// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace HiveQueen.Services;

/// <summary>
/// Strict bidirectional EN &lt;-&gt; PT-BR launcher localizer.
/// Supports both EN-authored and PT-BR-authored strings in XAML and C#, exact + regex placeholder
/// matching in both directions, and exhaustive tree traversal (including collapsed views, expanders,
/// ComboBoxItems, TextBlock inlines, ItemsControls, and Popups).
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

    // ---------------------------------------------------------------- translation tables

    private static readonly object LoadLock = new();
    private static bool _loaded;

    private static readonly Dictionary<string, string> _enToPtOrdinal = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _enToPtIgnoreCase = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> _ptToEnOrdinal = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _ptToEnIgnoreCase = new(StringComparer.OrdinalIgnoreCase);

    private static readonly List<(Regex Pattern, string Target, int Specificity, int Priority)> _enToPtPatterns = new();
    private static readonly List<(Regex Pattern, string Target, int Specificity, int Priority)> _ptToEnPatterns = new();

    private static readonly ConcurrentDictionary<string, string> _ptCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> _enCache = new(StringComparer.Ordinal);
    private static readonly Regex Placeholder = new(@"\{(n?)(\d)\}", RegexOptions.CultureInvariant);

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        lock (LoadLock)
        {
            if (_loaded) return;
            // Load HiveQueen-specific pairs first (higher priority), then base PtData pairs.
            ParseTable(HiveQueenPtData, priority: 2);
            ParseTable(PtData, priority: 1);

            // Longer/more specific patterns always match before shorter generic ones; tie-break by priority.
            static int ComparePatterns(
                (Regex Pattern, string Target, int Specificity, int Priority) left,
                (Regex Pattern, string Target, int Specificity, int Priority) right)
            {
                var cmp = right.Specificity.CompareTo(left.Specificity);
                return cmp != 0 ? cmp : right.Priority.CompareTo(left.Priority);
            }

            _enToPtPatterns.Sort(ComparePatterns);
            _ptToEnPatterns.Sort(ComparePatterns);
            _loaded = true;
        }
    }

    private static void ParseTable(string data, int priority)
    {
        if (string.IsNullOrEmpty(data)) return;
        foreach (var raw in data.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var at = line.IndexOf(" ||| ", StringComparison.Ordinal);
            if (at < 0) continue;

            var en = line[..at];
            var pt = line[(at + 5)..];
            if (string.IsNullOrWhiteSpace(en) || string.IsNullOrWhiteSpace(pt)) continue;

            var hasEnPlaceholder = Placeholder.IsMatch(en);
            var hasPtPlaceholder = Placeholder.IsMatch(pt);

            if (!hasEnPlaceholder && !hasPtPlaceholder)
            {
                _enToPtOrdinal.TryAdd(en, pt);
                _enToPtIgnoreCase.TryAdd(en, pt);
                _ptToEnOrdinal.TryAdd(pt, en);
                _ptToEnIgnoreCase.TryAdd(pt, en);

                var enTrim = en.Trim();
                var ptTrim = pt.Trim();
                if (enTrim.Length > 0 && ptTrim.Length > 0)
                {
                    _enToPtOrdinal.TryAdd(enTrim, ptTrim);
                    _enToPtIgnoreCase.TryAdd(enTrim, ptTrim);
                    _ptToEnOrdinal.TryAdd(ptTrim, enTrim);
                    _ptToEnIgnoreCase.TryAdd(ptTrim, enTrim);
                }
            }
            else
            {
                if (hasEnPlaceholder)
                    AddPattern(_enToPtPatterns, en, pt, priority);
                else
                {
                    _enToPtOrdinal.TryAdd(en, pt);
                    _enToPtIgnoreCase.TryAdd(en, pt);
                }

                if (hasPtPlaceholder)
                    AddPattern(_ptToEnPatterns, pt, en, priority);
                else
                {
                    _ptToEnOrdinal.TryAdd(pt, en);
                    _ptToEnIgnoreCase.TryAdd(pt, en);
                }
            }
        }
    }

    private static void AddPattern(
        List<(Regex Pattern, string Target, int Specificity, int Priority)> list,
        string source,
        string target,
        int priority)
    {
        var strippedLen = Placeholder.Replace(source, "").Trim().Length;
        if (strippedLen == 0) return;

        var sb = new StringBuilder("^");
        var pos = 0;
        foreach (Match m in Placeholder.Matches(source))
        {
            sb.Append(Regex.Escape(source[pos..m.Index]));
            sb.Append(m.Groups[1].Length > 0 ? $"(?<g{m.Groups[2].Value}>\\d+)" : $"(?<g{m.Groups[2].Value}>.+?)");
            pos = m.Index + m.Length;
        }
        sb.Append(Regex.Escape(source[pos..])).Append('$');

        list.Add((
            new Regex(sb.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
            target,
            strippedLen,
            priority));
    }

    /// <summary>
    /// Translates <paramref name="text"/> into the active language (<see cref="Language"/>):
    /// EN -> PT-BR when Portuguese is active, PT-BR -> EN when English is active.
    /// </summary>
    public static string T(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        EnsureLoaded();

        var toPt = Language == Portuguese;
        var cache = toPt ? _ptCache : _enCache;
        if (cache.Count > 6000) cache.Clear();
        return cache.GetOrAdd(text, s => TranslateCore(s, toPt, depth: 0));
    }

    private static string TranslateCore(string s, bool toPt, int depth)
    {
        if (string.IsNullOrEmpty(s) || depth > 4) return s;

        var exactOrd = toPt ? _enToPtOrdinal : _ptToEnOrdinal;
        if (exactOrd.TryGetValue(s, out var exact)) return exact;

        var exactIc = toPt ? _enToPtIgnoreCase : _ptToEnIgnoreCase;
        if (exactIc.TryGetValue(s, out var exactCase)) return MatchCase(s, exactCase);

        var trimmed = s.Trim();
        if (trimmed.Length > 0 && trimmed.Length != s.Length)
        {
            var inner = TranslateCore(trimmed, toPt, depth + 1);
            if (inner != trimmed)
            {
                var start = s.Length - s.TrimStart().Length;
                return s[..start] + inner + s[(start + trimmed.Length)..];
            }
        }

        var patterns = toPt ? _enToPtPatterns : _ptToEnPatterns;
        foreach (var (pattern, target, _, _) in patterns)
        {
            var m = pattern.Match(s);
            if (!m.Success) continue;
            return Placeholder.Replace(target, p =>
            {
                var g = m.Groups["g" + p.Groups[2].Value];
                if (!g.Success) return p.Value;
                return TranslateCore(g.Value, toPt, depth + 1);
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
                var t = TranslateCore(core, toPt, depth + 1);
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

    // ---------------------------------------------------------------- UI tree application

    private sealed class Slot { public string? Original; public string? Shown; }
    private sealed class Entry { public readonly Slot[] Slots = { new(), new(), new(), new(), new() }; }

    private static readonly ConditionalWeakTable<object, Entry> Entries = new();
    private static DispatcherTimer? _timer;

    /// <summary>Sets the language ("en" or "pt") and updates every open window.</summary>
    public static void SetLanguage(string language)
    {
        Language = NormalizeLanguage(language);
        _ptCache.Clear();
        _enCache.Clear();
        ApplyAll();

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null)
        {
            _timer ??= new DispatcherTimer(DispatcherPriority.Background, dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _timer.Tick -= OnTick;
            _timer.Tick += OnTick;
            _timer.Start();
        }
    }

    private static void OnTick(object? sender, EventArgs e) => ApplyAll();

    public static void ApplyAll()
    {
        if (Application.Current == null) return;
        foreach (Window window in Application.Current.Windows)
            Apply(window);
    }

    /// <summary>Translates all text under <paramref name="root"/> (including collapsed views, expanders, and popups).</summary>
    public static void Apply(DependencyObject root)
    {
        if (root == null) return;
        if (root is Window window && window.FlowDirection != FlowDirection.LeftToRight)
            window.SetCurrentValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight);

        try { Walk(root, new HashSet<DependencyObject>()); }
        catch { /* the interface must never break over a translation */ }
    }

    private static void Walk(DependencyObject d, HashSet<DependencyObject> seen)
    {
        if (!seen.Add(d)) return;
        if (d is HiveQueen.Controls.AnsiLogBox ||
            d is FrameworkElement { Name: "ReleaseNotesPanel" or "LanguageBox" })
            return;

        try { Handle(d); }
        catch { /* the interface must never break over a translation */ }

        if (d is TextBlock tb)
        {
            foreach (var inline in tb.Inlines.ToArray())
                Walk(inline, seen);
        }
        else if (d is Span span)
        {
            foreach (var inline in span.Inlines.ToArray())
                Walk(inline, seen);
        }

        if (d is Popup popup && popup.Child is DependencyObject popChild)
            Walk(popChild, seen);

        if (d is Decorator decorator && decorator.Child is DependencyObject decChild)
            Walk(decChild, seen);

        if (d is Panel panel)
        {
            foreach (UIElement child in panel.Children)
                if (child != null) Walk(child, seen);
        }

        if (d is ContentControl cc && cc.Content is DependencyObject contentDep)
            Walk(contentDep, seen);

        if (d is HeaderedContentControl hc && hc.Header is DependencyObject headerDep)
            Walk(headerDep, seen);

        if (d is ItemsControl ic)
        {
            foreach (var item in ic.Items)
                if (item is DependencyObject itemDep) Walk(itemDep, seen);
        }

        if (d is FrameworkElement fe && fe.ToolTip is DependencyObject tipDep)
            Walk(tipDep, seen);

        foreach (var child in LogicalTreeHelper.GetChildren(d).Cast<object>().ToArray())
            if (child is DependencyObject c) Walk(c, seen);

        if (d is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            var n = VisualTreeHelper.GetChildrenCount(d);
            for (var i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), seen);
        }
    }

    private static bool IsTwoWayBound(DependencyObject d, DependencyProperty dp)
    {
        var binding = BindingOperations.GetBinding(d, dp);
        return binding != null && binding.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource;
    }

    private static void Handle(DependencyObject d)
    {
        if (d is TextBlock tb &&
            tb.ReadLocalValue(TextBlock.TextProperty) != DependencyProperty.UnsetValue &&
            !IsTwoWayBound(tb, TextBlock.TextProperty))
        {
            var t = Next(tb, 0, tb.Text);
            if (t != null) tb.SetCurrentValue(TextBlock.TextProperty, t);
        }
        else if (d is Run run && !IsTwoWayBound(run, Run.TextProperty))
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
        else if (d is ContentControl cc &&
                 cc.Content is string content &&
                 !IsTwoWayBound(cc, ContentControl.ContentProperty))
        {
            var t = Next(cc, 1, content);
            if (t != null) cc.SetCurrentValue(ContentControl.ContentProperty, t);
        }

        if (d is HeaderedContentControl hc &&
            hc.Header is string header &&
            !IsTwoWayBound(hc, HeaderedContentControl.HeaderProperty))
        {
            var t = Next(hc, 3, header);
            if (t != null) hc.SetCurrentValue(HeaderedContentControl.HeaderProperty, t);
        }

        if (d is Window w &&
            !string.IsNullOrEmpty(w.Title) &&
            !IsTwoWayBound(w, Window.TitleProperty))
        {
            var t = Next(w, 4, w.Title);
            if (t != null) w.SetCurrentValue(Window.TitleProperty, t);
        }

        if (d is FrameworkElement fe &&
            fe.ToolTip is string tip &&
            !IsTwoWayBound(fe, FrameworkElement.ToolTipProperty))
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

    private static string? Next(object owner, int slot, string? current)
    {
        if (string.IsNullOrEmpty(current)) return null;
        var entry = Entries.GetOrCreateValue(owner);
        var s = entry.Slots[slot];
        if (s.Original == null || (s.Shown != null && current != s.Shown))
            s.Original = current;
        var target = T(s.Original);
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
