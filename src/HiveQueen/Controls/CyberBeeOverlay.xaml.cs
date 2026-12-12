// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HiveQueen.Controls;

public partial class CyberBeeOverlay : UserControl
{
    private enum BeeState
    {
        Resting,
        CruisingEntry,
        HoverInspecting,
        CruisingExit,
        SettlingMotes
    }

    private struct MoteState
    {
        public Ellipse Visual;
        public TranslateTransform Translate;
        public ScaleTransform Scale;
        public bool Active;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Age;
        public double Lifetime;
        public double HalfSize;
    }

    private const int MotePoolSize = 14;
    private const double MoteLifetimeSec = 0.95;
    private const double EmitIntervalSec = 0.085;
    private const double ForewingFreqRad = 46.0;
    private const double HindwingPhaseOffset = -0.85;
    private const double BaseScale = 0.92;
    private const double RigCenterX = 32.0;
    private const double RigCenterY = 26.0;
    private const double StingerLocalX = 3.5;
    private const double StingerLocalY = 30.2;

    private static readonly Brush GoldMoteBrush = CreateFrozenBrush(0xFD, 0xE0, 0x47); // #FDE047
    private static readonly Brush CyanMoteBrush = CreateFrozenBrush(0x38, 0xBD, 0xF8); // #38BDF8

    private readonly Random _rng = new();
    private readonly DispatcherTimer _wakeTimer;
    private readonly MoteState[] _motes = new MoteState[MotePoolSize];
    private readonly Point[] _entryWaypoints = new Point[6];
    private readonly Point[] _exitWaypoints = new Point[6];

    private BeeState _state = BeeState.Resting;
    private bool _enabled = true;
    private bool _isMinimized;
    private bool _isLoaded;
    private bool _isRenderingSubscribed;
    private bool _firstFlightDone;
    private int _lastCircuit = -1;

    private int _entryCount;
    private int _exitCount;
    private Point _hoverAnchor;
    private double _hoverDefaultFacing = 1.0;

    private double _stateElapsed;
    private double _stateDuration;
    private double _totalAnimTime;
    private double _emitAccumulator;
    private int _nextMoteIndex;
    private int _activeMoteCount;

    private double _posX;
    private double _posY;
    private double _prevPosX;
    private double _prevPosY;
    private double _smoothVx;
    private double _smoothVy;
    private double _targetFacing = 1.0;
    private double _currentScaleX = BaseScale;
    private double _currentPitch;
    private double _currentOpacity;

    private long _lastTimestamp;
    private static readonly double InvTimestampFreq = 1.0 / Stopwatch.Frequency;

    public CyberBeeOverlay()
    {
        InitializeComponent();
        InitializeMotePool();

        _wakeTimer = new DispatcherTimer(DispatcherPriority.Background);
        _wakeTimer.Tick += OnWakeTimerTick;

        Loaded += OnOverlayLoaded;
        Unloaded += OnOverlayUnloaded;
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private void InitializeMotePool()
    {
        for (int i = 0; i < MotePoolSize; i++)
        {
            double size = 2.5 + (i % 4) * 0.75; // 2.5px .. 4.75px
            var translate = new TranslateTransform(0, 0);
            var scale = new ScaleTransform(1, 1, size * 0.5, size * 0.5);
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(translate);

            var ellipse = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = (i & 1) == 0 ? GoldMoteBrush : CyanMoteBrush,
                Opacity = 0.0,
                IsHitTestVisible = false,
                RenderTransform = group
            };

            // Insert before BeeRig so pollen/spark wake trails behind the cyber-bee.
            RootCanvas.Children.Insert(0, ellipse);

            _motes[i] = new MoteState
            {
                Visual = ellipse,
                Translate = translate,
                Scale = scale,
                Active = false,
                HalfSize = size * 0.5
            };
        }
    }

    private void OnOverlayLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        if (_enabled && !_isMinimized && _state == BeeState.Resting)
        {
            ScheduleWake(initial: !_firstFlightDone);
        }
    }

    private void OnOverlayUnloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        PauseImmediately();
    }

    public void SetEnabled(bool enabled)
    {
        if (_enabled == enabled)
            return;

        _enabled = enabled;
        if (!_enabled)
        {
            PauseImmediately();
        }
        else if (_isLoaded && !_isMinimized && _state == BeeState.Resting)
        {
            ScheduleWake(initial: !_firstFlightDone);
        }
    }

    public void NotifyMinimized(bool isMinimized)
    {
        if (_isMinimized == isMinimized)
            return;

        _isMinimized = isMinimized;
        if (_isMinimized)
        {
            PauseImmediately();
        }
        else if (_enabled && _isLoaded && _state == BeeState.Resting)
        {
            ScheduleWake(initial: !_firstFlightDone);
        }
    }

    private void PauseImmediately()
    {
        _wakeTimer.Stop();
        UnsubscribeRendering();
        _state = BeeState.Resting;
        _currentOpacity = 0.0;
        BeeRig.Opacity = 0.0;
        ClearAllMotes();
    }

    private void ScheduleWake(bool initial)
    {
        if (!_enabled || _isMinimized || !_isLoaded)
            return;

        _wakeTimer.Stop();
        double seconds = initial ? 2.0 : (20.0 + _rng.NextDouble() * 14.0);
        _wakeTimer.Interval = TimeSpan.FromSeconds(seconds);
        _wakeTimer.Start();
    }

    private void OnWakeTimerTick(object? sender, EventArgs e)
    {
        _wakeTimer.Stop();
        if (!_enabled || _isMinimized || !_isLoaded || _state != BeeState.Resting)
            return;

        StartFlight();
    }

    private void StartFlight()
    {
        double w = RootCanvas.ActualWidth > 200 ? RootCanvas.ActualWidth : 1280.0;
        double h = RootCanvas.ActualHeight > 200 ? RootCanvas.ActualHeight : 760.0;

        int circuit;
        if (!_firstFlightDone)
        {
            _firstFlightDone = true;
            circuit = 0;
        }
        else
        {
            do
            {
                circuit = _rng.Next(0, 4);
            }
            while (circuit == _lastCircuit);
        }
        _lastCircuit = circuit;

        ConfigureCircuit(circuit, w, h);

        _state = BeeState.CruisingEntry;
        _stateElapsed = 0.0;
        _stateDuration = 3.2 + _rng.NextDouble() * 1.6; // 3.2 - 4.8s
        _emitAccumulator = 0.0;
        _totalAnimTime = 0.0;

        _posX = _entryWaypoints[0].X;
        _posY = _entryWaypoints[0].Y;
        _prevPosX = _posX;
        _prevPosY = _posY;

        double initialDx = _entryWaypoints[1].X - _entryWaypoints[0].X;
        _targetFacing = initialDx >= 0 ? 1.0 : -1.0;
        _currentScaleX = _targetFacing * BaseScale;
        _smoothVx = initialDx * 0.4;
        _smoothVy = (_entryWaypoints[1].Y - _entryWaypoints[0].Y) * 0.4;
        _currentPitch = 0.0;
        _currentOpacity = 0.0;

        ApplyRigTransforms();
        BeeRig.Opacity = 0.0;

        _lastTimestamp = Stopwatch.GetTimestamp();
        SubscribeRendering();
    }

    private void ConfigureCircuit(int circuit, double w, double h)
    {
        switch (circuit)
        {
            case 0:
                // Landmark: Sidebar Crown area (upper-left brand emblem)
                _hoverAnchor = new Point(170, 46);
                _hoverDefaultFacing = -1.0;
                _entryCount = 4;
                _entryWaypoints[0] = new Point(Math.Min(w - 140, 470), 22);
                _entryWaypoints[1] = new Point(360, 68);
                _entryWaypoints[2] = new Point(255, 38);
                _entryWaypoints[3] = _hoverAnchor;

                _exitCount = 4;
                _exitWaypoints[0] = _hoverAnchor;
                _exitWaypoints[1] = new Point(255, 24);
                _exitWaypoints[2] = new Point(395, 42);
                _exitWaypoints[3] = new Point(Math.Min(w - 120, 560), 16);
                break;

            case 1:
                // Landmark: Upper Featured Banner edge
                double bannerX = Math.Clamp(w * 0.38, 340, w - 340);
                _hoverAnchor = new Point(bannerX, 62);
                _hoverDefaultFacing = 1.0;
                _entryCount = 4;
                _entryWaypoints[0] = new Point(290, 26);
                _entryWaypoints[1] = new Point(335, 86);
                _entryWaypoints[2] = new Point(bannerX - 75, 44);
                _entryWaypoints[3] = _hoverAnchor;

                _exitCount = 4;
                _exitWaypoints[0] = _hoverAnchor;
                _exitWaypoints[1] = new Point(bannerX + 120, 32);
                _exitWaypoints[2] = new Point(w - 220, 66);
                _exitWaypoints[3] = new Point(w - 58, 26);
                break;

            case 2:
                // Landmark: Top-Right Status Corner
                _hoverAnchor = new Point(w - 140, 58);
                _hoverDefaultFacing = 1.0;
                _entryCount = 4;
                _entryWaypoints[0] = new Point(w * 0.45, 22);
                _entryWaypoints[1] = new Point(w * 0.64, 72);
                _entryWaypoints[2] = new Point(w - 245, 38);
                _entryWaypoints[3] = _hoverAnchor;

                _exitCount = 4;
                _exitWaypoints[0] = _hoverAnchor;
                _exitWaypoints[1] = new Point(w - 64, 98);
                _exitWaypoints[2] = new Point(w - 42, Math.Min(h * 0.34, 230));
                _exitWaypoints[3] = new Point(w - 26, 48);
                break;

            default:
                // Right-margin graceful sweep to Sidebar Crown / Upper Margin
                _hoverAnchor = new Point(Math.Clamp(w * 0.60, 420, w - 220), 54);
                _hoverDefaultFacing = -1.0;
                _entryCount = 4;
                _entryWaypoints[0] = new Point(w - 48, Math.Min(h * 0.30, 195));
                _entryWaypoints[1] = new Point(w - 125, 118);
                _entryWaypoints[2] = new Point(w - 260, 38);
                _entryWaypoints[3] = _hoverAnchor;

                _exitCount = 4;
                _exitWaypoints[0] = _hoverAnchor;
                _exitWaypoints[1] = new Point(w * 0.44, 30);
                _exitWaypoints[2] = new Point(345, 62);
                _exitWaypoints[3] = new Point(285, 20);
                break;
        }
    }

    private void SubscribeRendering()
    {
        if (_isRenderingSubscribed)
            return;

        CompositionTarget.Rendering += OnCompositionRendering;
        _isRenderingSubscribed = true;
    }

    private void UnsubscribeRendering()
    {
        if (!_isRenderingSubscribed)
            return;

        CompositionTarget.Rendering -= OnCompositionRendering;
        _isRenderingSubscribed = false;
    }

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        if (!_enabled || _isMinimized || _state == BeeState.Resting)
        {
            PauseImmediately();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastTimestamp) * InvTimestampFreq;
        _lastTimestamp = now;
        if (dt <= 0.0)
            return;
        if (dt > 0.05)
            dt = 0.05;

        _totalAnimTime += dt;
        _stateElapsed += dt;

        _prevPosX = _posX;
        _prevPosY = _posY;

        UpdateStateMachine(dt);

        if (_state != BeeState.SettlingMotes && _state != BeeState.Resting)
        {
            UpdateKinematics(dt);
            UpdateWingbeatAndBreathing();
            ApplyRigTransforms();
            BeeRig.Opacity = _currentOpacity;

            if (_currentOpacity > 0.22)
            {
                _emitAccumulator += dt;
                while (_emitAccumulator >= EmitIntervalSec)
                {
                    _emitAccumulator -= EmitIntervalSec;
                    EmitTailMote();
                }
            }
        }
        else
        {
            BeeRig.Opacity = 0.0;
        }

        UpdateMotes(dt);

        if (_state == BeeState.SettlingMotes && _activeMoteCount == 0)
        {
            _state = BeeState.Resting;
            UnsubscribeRendering();
            ScheduleWake(initial: false);
        }
    }

    private void UpdateStateMachine(double dt)
    {
        switch (_state)
        {
            case BeeState.CruisingEntry:
            {
                double u = Math.Clamp(_stateElapsed / _stateDuration, 0.0, 1.0);
                double easedU = SmoothStep(u);
                EvaluateCatmullRom(_entryWaypoints, _entryCount, easedU, out _posX, out _posY);

                double fadeIn = Math.Clamp(_stateElapsed / 0.55, 0.0, 1.0);
                _currentOpacity = 0.94 * fadeIn;

                if (u >= 1.0)
                {
                    _state = BeeState.HoverInspecting;
                    _stateElapsed = 0.0;
                    _stateDuration = 2.8 + _rng.NextDouble() * 1.4; // 2.8 - 4.2s
                }
                break;
            }

            case BeeState.HoverInspecting:
            {
                double t = _stateElapsed;
                double envelopeIn = SmoothStep(Math.Clamp(t / 0.45, 0.0, 1.0));
                double envelopeOut = SmoothStep(Math.Clamp((_stateDuration - t) / 0.45, 0.0, 1.0));
                double envelope = Math.Min(envelopeIn, envelopeOut);

                // Organic figure-8 Lissajous micro-bobbing
                double dx = 4.5 * Math.Sin(2.3 * t) + 1.5 * Math.Cos(4.1 * t);
                double dy = 3.2 * Math.Sin(3.7 * t);

                _posX = _hoverAnchor.X + dx * envelope;
                _posY = _hoverAnchor.Y + dy * envelope;
                _currentOpacity = 0.94;
                _targetFacing = _hoverDefaultFacing;

                if (t >= _stateDuration)
                {
                    _state = BeeState.CruisingExit;
                    _stateElapsed = 0.0;
                    _stateDuration = 3.2 + _rng.NextDouble() * 1.6; // 3.2 - 4.8s
                }
                break;
            }

            case BeeState.CruisingExit:
            {
                double u = Math.Clamp(_stateElapsed / _stateDuration, 0.0, 1.0);
                double easedU = SmoothStep(u);
                EvaluateCatmullRom(_exitWaypoints, _exitCount, easedU, out _posX, out _posY);

                double remaining = _stateDuration - _stateElapsed;
                double fadeOut = Math.Clamp(remaining / 0.85, 0.0, 1.0);
                _currentOpacity = 0.94 * fadeOut;

                if (u >= 1.0)
                {
                    _currentOpacity = 0.0;
                    _state = BeeState.SettlingMotes;
                }
                break;
            }
        }
    }

    private void UpdateKinematics(double dt)
    {
        double rawVx = (_posX - _prevPosX) / dt;
        double rawVy = (_posY - _prevPosY) / dt;

        double velLerp = 1.0 - Math.Exp(-11.0 * dt);
        _smoothVx += (rawVx - _smoothVx) * velLerp;
        _smoothVy += (rawVy - _smoothVy) * velLerp;

        if (_state != BeeState.HoverInspecting)
        {
            if (_smoothVx > 14.0)
                _targetFacing = 1.0;
            else if (_smoothVx < -14.0)
                _targetFacing = -1.0;
        }

        double desiredScaleX = _targetFacing * BaseScale;
        double flipLerp = 1.0 - Math.Exp(-10.0 * dt);
        _currentScaleX += (desiredScaleX - _currentScaleX) * flipLerp;

        double pitchMagnitude = Math.Clamp(_smoothVy * 0.12, -16.0, 16.0);
        double facingSign = _currentScaleX >= 0.0 ? 1.0 : -1.0;
        double targetPitch = pitchMagnitude * facingSign;
        double pitchLerp = 1.0 - Math.Exp(-10.0 * dt);
        _currentPitch += (targetPitch - _currentPitch) * pitchLerp;
    }

    private void UpdateWingbeatAndBreathing()
    {
        double t = _totalAnimTime;

        double forePhase = t * ForewingFreqRad;
        double hindPhase = forePhase + HindwingPhaseOffset;

        double foreSin = Math.Sin(forePhase);
        double foreCos = Math.Cos(forePhase);
        double hindSin = Math.Sin(hindPhase);
        double hindCos = Math.Cos(hindPhase);

        WingFrontForeRot.Angle = foreSin * 32.0 - 10.0;
        WingFrontForeScale.ScaleY = 0.78 + 0.22 * foreCos;

        WingFrontHindRot.Angle = hindSin * 26.0 - 8.0;
        WingFrontHindScale.ScaleY = 0.82 + 0.18 * hindCos;

        // Slight phase/angle separation for back pair depth
        double backForeSin = Math.Sin(forePhase + 0.16);
        double backHindSin = Math.Sin(hindPhase + 0.16);
        WingBackForeRot.Angle = backForeSin * 30.0 - 16.0;
        WingBackForeScale.ScaleY = 0.76 + 0.22 * Math.Cos(forePhase + 0.16);

        WingBackHindRot.Angle = backHindSin * 24.0 - 12.0;
        WingBackHindScale.ScaleY = 0.80 + 0.18 * Math.Cos(hindPhase + 0.16);

        // Subtle organic abdomen breathing pulse
        double breath = Math.Sin(t * 3.2);
        AbdomenPulse.ScaleX = 1.0 + 0.018 * breath;
        AbdomenPulse.ScaleY = 1.0 - 0.014 * breath;
    }

    private void ApplyRigTransforms()
    {
        BeeScale.ScaleX = _currentScaleX;
        BeeScale.ScaleY = BaseScale;
        BeeRotate.Angle = _currentPitch;
        BeeMove.X = _posX - RigCenterX;
        BeeMove.Y = _posY - RigCenterY;
    }

    private void ComputeStingerWorldPosition(out double worldX, out double worldY)
    {
        double dx = StingerLocalX - RigCenterX;
        double dy = StingerLocalY - RigCenterY;

        double sx = dx * _currentScaleX;
        double sy = dy * BaseScale;

        double rad = _currentPitch * (Math.PI / 180.0);
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);

        double rx = sx * cos - sy * sin;
        double ry = sx * sin + sy * cos;

        worldX = _posX + rx;
        worldY = _posY + ry;
    }

    private void EmitTailMote()
    {
        ComputeStingerWorldPosition(out double sx, out double sy);

        ref MoteState mote = ref _motes[_nextMoteIndex];
        _nextMoteIndex = (_nextMoteIndex + 1) % MotePoolSize;

        if (!mote.Active)
        {
            mote.Active = true;
            _activeMoteCount++;
        }

        mote.X = sx - mote.HalfSize;
        mote.Y = sy - mote.HalfSize;
        mote.Vx = -_smoothVx * 0.10 + (_rng.NextDouble() - 0.5) * 16.0;
        mote.Vy = -_smoothVy * 0.06 + 7.0 + _rng.NextDouble() * 9.0; // Gentle gravity + wake drift
        mote.Age = 0.0;
        mote.Lifetime = MoteLifetimeSec;

        mote.Translate.X = mote.X;
        mote.Translate.Y = mote.Y;
        mote.Scale.ScaleX = 1.0;
        mote.Scale.ScaleY = 1.0;
        mote.Visual.Opacity = 0.88;
    }

    private void UpdateMotes(double dt)
    {
        if (_activeMoteCount == 0)
            return;

        for (int i = 0; i < MotePoolSize; i++)
        {
            ref MoteState mote = ref _motes[i];
            if (!mote.Active)
                continue;

            mote.Age += dt;
            if (mote.Age >= mote.Lifetime)
            {
                mote.Active = false;
                mote.Visual.Opacity = 0.0;
                _activeMoteCount--;
                continue;
            }

            mote.X += mote.Vx * dt;
            mote.Y += mote.Vy * dt;
            mote.Vy += 10.0 * dt; // Subtle gravity acceleration
            mote.Vx *= 1.0 - Math.Min(0.8 * dt, 0.5); // Soft air drag

            double progress = mote.Age / mote.Lifetime;
            double inv = 1.0 - progress;
            double alpha = inv * inv * inv * 0.88; // Cubic alpha fade
            double scale = 0.35 + 0.65 * inv;

            mote.Translate.X = mote.X;
            mote.Translate.Y = mote.Y;
            mote.Scale.ScaleX = scale;
            mote.Scale.ScaleY = scale;
            mote.Visual.Opacity = alpha;
        }
    }

    private void ClearAllMotes()
    {
        for (int i = 0; i < MotePoolSize; i++)
        {
            ref MoteState mote = ref _motes[i];
            mote.Active = false;
            mote.Visual.Opacity = 0.0;
        }
        _activeMoteCount = 0;
    }

    private static double SmoothStep(double t)
    {
        return t * t * (3.0 - 2.0 * t);
    }

    private static void EvaluateCatmullRom(Point[] pts, int count, double u, out double x, out double y)
    {
        if (count < 2)
        {
            x = count == 1 ? pts[0].X : 0.0;
            y = count == 1 ? pts[0].Y : 0.0;
            return;
        }

        double scaled = Math.Clamp(u, 0.0, 1.0) * (count - 1);
        int seg = Math.Min((int)scaled, count - 2);
        double t = scaled - seg;

        Point p0 = pts[Math.Max(seg - 1, 0)];
        Point p1 = pts[seg];
        Point p2 = pts[seg + 1];
        Point p3 = pts[Math.Min(seg + 2, count - 1)];

        double t2 = t * t;
        double t3 = t2 * t;

        x = 0.5 * ((2.0 * p1.X)
                 + (-p0.X + p2.X) * t
                 + (2.0 * p0.X - 5.0 * p1.X + 4.0 * p2.X - p3.X) * t2
                 + (-p0.X + 3.0 * p1.X - 3.0 * p2.X + p3.X) * t3);

        y = 0.5 * ((2.0 * p1.Y)
                 + (-p0.Y + p2.Y) * t
                 + (2.0 * p0.Y - 5.0 * p1.Y + 4.0 * p2.Y - p3.Y) * t2
                 + (-p0.Y + 3.0 * p1.Y - 3.0 * p2.Y + p3.Y) * t3);
    }
}
