// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HiveQueen;

/// <summary>
/// Living Cyber-Hive ambient Cyber-Queen overlay lifecycle and smooth GPU view transitions.
/// </summary>
public partial class MainWindow
{
    private static readonly IEasingFunction ViewTransitionEase = CreateViewTransitionEase();
    private bool _livingBeeHooksAttached;

    private static IEasingFunction CreateViewTransitionEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }

    private void InitLivingBee()
    {
        if (CyberBeeControl == null)
            return;

        CyberBeeControl.SetEnabled(!_config.ReduceAnimations);
        CyberBeeControl.NotifyMinimized(WindowState == WindowState.Minimized);

        if (_livingBeeHooksAttached)
            return;

        _livingBeeHooksAttached = true;
        StateChanged += OnLivingBeeWindowStateChanged;
        Closed += OnLivingBeeWindowClosed;
    }

    private void OnLivingBeeWindowStateChanged(object? sender, EventArgs e)
    {
        CyberBeeControl?.NotifyMinimized(WindowState == WindowState.Minimized);
    }

    private void OnLivingBeeWindowClosed(object? sender, EventArgs e)
    {
        CyberBeeControl?.SetEnabled(false);
    }

    private void SetLivingBeeEnabled(bool enabled)
    {
        CyberBeeControl?.SetEnabled(enabled);
    }

    private void AnimateViewTransition(UIElement? targetView)
    {
        if (targetView == null)
            return;

        var translate = EnsureMutableTranslateTransform(targetView);

        if (_config.ReduceAnimations)
        {
            targetView.BeginAnimation(OpacityProperty, null);
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            targetView.Opacity = 1.0;
            translate.Y = 0.0;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(180);

        var opacityAnim = new DoubleAnimation(0.25, 1.0, duration)
        {
            EasingFunction = ViewTransitionEase
        };

        var translateAnim = new DoubleAnimation(8.0, 0.0, duration)
        {
            EasingFunction = ViewTransitionEase
        };

        targetView.BeginAnimation(OpacityProperty, opacityAnim);
        translate.BeginAnimation(TranslateTransform.YProperty, translateAnim);
    }

    private static TranslateTransform EnsureMutableTranslateTransform(UIElement targetView)
    {
        if (targetView.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
            return existing;

        if (targetView.RenderTransform is TransformGroup group && !group.IsFrozen)
        {
            foreach (var child in group.Children)
            {
                if (child is TranslateTransform childTranslate && !childTranslate.IsFrozen)
                    return childTranslate;
            }

            var added = new TranslateTransform();
            group.Children.Add(added);
            return added;
        }

        var translate = new TranslateTransform();
        var current = targetView.RenderTransform;
        if (current != null && !ReferenceEquals(current, Transform.Identity) && current is not TranslateTransform)
        {
            var wrapper = new TransformGroup();
            wrapper.Children.Add(current);
            wrapper.Children.Add(translate);
            targetView.RenderTransform = wrapper;
        }
        else
        {
            targetView.RenderTransform = translate;
        }

        return translate;
    }
}
