// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace HiveQueen;

/// <summary>
/// Living Cyber-Hive ambient vector cartoon bee:
/// Runs non-repetitive, occasional gentle flights every 20–40 seconds (plus one soft greeting glide after load),
/// picking randomly from 4 distinct behaviors (never repeating the same behavior twice in a row).
/// Zero emojis — 100% pure WPF vector animation.
/// </summary>
public partial class MainWindow
{
    private readonly Random _beeRng = new();
    private DispatcherTimer? _beeScheduler;
    private Storyboard? _beeActiveStoryboard;
    private int _beeLastBehavior = -1;
    private bool _beeFirstFlightDone;

    private void InitLivingBee()
    {
        if (LivingBee == null || _beeScheduler != null) return;

        // First gentle appearance ~2.5s after launch, then every 22–38s randomly.
        _beeScheduler = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _beeScheduler.Tick += (_, _) =>
        {
            _beeScheduler.Stop();
            if (IsLoaded && WindowState != WindowState.Minimized)
                TriggerNextBeeBehavior();

            var nextSec = _beeRng.Next(22, 39);
            _beeScheduler.Interval = TimeSpan.FromSeconds(nextSec);
            _beeScheduler.Start();
        };
        _beeScheduler.Start();
        Closed += (_, _) =>
        {
            _beeScheduler?.Stop();
            _beeActiveStoryboard?.Stop();
        };
    }

    private void TriggerNextBeeBehavior()
    {
        if (LivingBeeCanvas == null || LivingBee == null) return;
        var w = Math.Max(900, LivingBeeCanvas.ActualWidth);
        var h = Math.Max(560, LivingBeeCanvas.ActualHeight);

        int pick;
        if (!_beeFirstFlightDone)
        {
            _beeFirstFlightDone = true;
            pick = 0; // First flight: inspect the sidebar crown emblem gently
        }
        else
        {
            do { pick = _beeRng.Next(0, 4); }
            while (pick == _beeLastBehavior);
        }
        _beeLastBehavior = pick;

        _beeActiveStoryboard?.Stop();
        var sb = new Storyboard();

        // Continuous delicate wing flutter during the flight
        var wingFront = new DoubleAnimation(12, 42, TimeSpan.FromMilliseconds(95))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(wingFront, BeeWingFrontAngle);
        Storyboard.SetTargetProperty(wingFront, new PropertyPath(RotateTransform.AngleProperty));
        sb.Children.Add(wingFront);

        var wingBack = new DoubleAnimation(-14, -44, TimeSpan.FromMilliseconds(90))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(wingBack, BeeWingBackAngle);
        Storyboard.SetTargetProperty(wingBack, new PropertyPath(RotateTransform.AngleProperty));
        sb.Children.Add(wingBack);

        switch (pick)
        {
            case 0:
                // Behavior 0: Curved glide to inspect the sidebar Cyber-Hive crown emblem, tiny hover, then drift up and fade
                BuildBeeFlight(sb,
                    facingLeft: true,
                    durationSec: 6.4,
                    xKeys: [(0.0, 380), (1.8, 220), (3.1, 128), (4.6, 134), (6.4, 72)],
                    yKeys: [(0.0, 125), (1.8, 72), (3.1, 38), (4.6, 44), (6.4, 14)],
                    tiltKeys: [(0.0, -8), (2.2, 4), (4.2, -3), (6.4, -10)]);
                SpawnDustTrail(sb, 185, 64, 1.4);
                break;

            case 1:
                // Behavior 1: Hover near top-right honeycomb accent with gentle bobbing & golden dust shimmer
                BuildBeeFlight(sb,
                    facingLeft: false,
                    durationSec: 6.8,
                    xKeys: [(0.0, w - 340), (1.9, w - 190), (3.5, w - 165), (5.0, w - 180), (6.8, w - 70)],
                    yKeys: [(0.0, 140), (1.9, 96), (3.5, 114), (5.0, 92), (6.8, 60)],
                    tiltKeys: [(0.0, -6), (2.0, 5), (4.0, -4), (6.8, 6)]);
                SpawnDustTrail(sb, w - 185, 108, 1.8);
                break;

            case 2:
                // Behavior 2: Smooth arc across the top banner, fading softly at the right edge
                BuildBeeFlight(sb,
                    facingLeft: false,
                    durationSec: 7.2,
                    xKeys: [(0.0, 290), (2.4, w * 0.48), (5.0, w * 0.74), (7.2, w - 60)],
                    yKeys: [(0.0, 56), (2.4, 24), (5.0, 48), (7.2, 22)],
                    tiltKeys: [(0.0, -5), (2.4, 4), (5.0, -3), (7.2, -6)]);
                SpawnDustTrail(sb, w * 0.52, 34, 2.2);
                break;

            default:
                // Behavior 3: Diagonal drift from lower-right honeycomb toward upper-center, brief pause, fade out
                BuildBeeFlight(sb,
                    facingLeft: true,
                    durationSec: 6.6,
                    xKeys: [(0.0, w - 120), (2.2, w * 0.68), (4.0, w * 0.56), (6.6, w * 0.44)],
                    yKeys: [(0.0, h - 130), (2.2, h * 0.52), (4.0, h * 0.46), (6.6, h * 0.30)],
                    tiltKeys: [(0.0, -10), (2.5, 3), (4.2, -2), (6.6, -8)]);
                SpawnDustTrail(sb, w * 0.64, h * 0.50, 2.0);
                break;
        }

        _beeActiveStoryboard = sb;
        sb.Begin(this, isControllable: true);
    }

    private void BuildBeeFlight(
        Storyboard sb,
        bool facingLeft,
        double durationSec,
        (double T, double Val)[] xKeys,
        (double T, double Val)[] yKeys,
        (double T, double Val)[] tiltKeys)
    {
        BeeScale.ScaleX = facingLeft ? -0.92 : 0.92;
        BeeScale.ScaleY = 0.92;

        var animX = new DoubleAnimationUsingKeyFrames();
        foreach (var (t, val) in xKeys)
            animX.KeyFrames.Add(new SplineDoubleKeyFrame(val, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), new KeySpline(0.35, 0.0, 0.65, 1.0)));
        Storyboard.SetTarget(animX, BeeMove);
        Storyboard.SetTargetProperty(animX, new PropertyPath(TranslateTransform.XProperty));
        sb.Children.Add(animX);

        var animY = new DoubleAnimationUsingKeyFrames();
        foreach (var (t, val) in yKeys)
            animY.KeyFrames.Add(new SplineDoubleKeyFrame(val, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), new KeySpline(0.35, 0.0, 0.65, 1.0)));
        Storyboard.SetTarget(animY, BeeMove);
        Storyboard.SetTargetProperty(animY, new PropertyPath(TranslateTransform.YProperty));
        sb.Children.Add(animY);

        var animRot = new DoubleAnimationUsingKeyFrames();
        foreach (var (t, val) in tiltKeys)
            animRot.KeyFrames.Add(new LinearDoubleKeyFrame(val, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
        Storyboard.SetTarget(animRot, BeeRotate);
        Storyboard.SetTargetProperty(animRot, new PropertyPath(RotateTransform.AngleProperty));
        sb.Children.Add(animRot);

        var opacity = new DoubleAnimationUsingKeyFrames();
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.65))));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(durationSec - 0.95))));
        opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(durationSec))));
        Storyboard.SetTarget(opacity, LivingBee);
        Storyboard.SetTargetProperty(opacity, new PropertyPath(OpacityProperty));
        sb.Children.Add(opacity);
    }

    private void SpawnDustTrail(Storyboard sb, double baseX, double baseY, double startSec)
    {
        var dusts = new[] { (BeeDust1, 0.0, 0.0, 0.0), (BeeDust2, 12.0, 8.0, 0.3), (BeeDust3, -10.0, 12.0, 0.6) };
        foreach (var (dot, dx, dy, delay) in dusts)
        {
            Canvas.SetLeft(dot, baseX + dx);
            Canvas.SetTop(dot, baseY + dy);

            var op = new DoubleAnimationUsingKeyFrames();
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(startSec + delay))));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.75, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(startSec + delay + 0.35))));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(startSec + delay + 1.5))));
            Storyboard.SetTarget(op, dot);
            Storyboard.SetTargetProperty(op, new PropertyPath(OpacityProperty));
            sb.Children.Add(op);
        }
    }
}
