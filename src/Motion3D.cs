using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NS2Pro;

sealed class Motion3D : FrameworkElement
{
    readonly record struct Face(int[] Idx, int Kind); // 0=body, 1=grip, 2=trigger, 3=topFace, 4=accent
    static readonly Vector3[] Verts;
    static readonly Face[] Faces;

    // Static controller 3D mesh (centered at origin; +X=right, +Y=up, +Z=front/USB-C)
    static Motion3D()
    {
        var v = new List<Vector3>();
        var f = new List<Face>();

        void AddPrism(Vector2[] poly, float yTop, float yBot, int topKind, int sideKind, int botKind)
        {
            int b = v.Count, n = poly.Length;
            foreach (var p in poly) v.Add(new(p.X, yTop, p.Y));
            foreach (var p in poly) v.Add(new(p.X, yBot, p.Y));
            // Top face (normal +Y; with -Z forward, reverse winding so cross(p1-p0,p2-p0) points +Y)
            var top = new int[n];
            for (int i = 0; i < n; i++) top[i] = b + (n - 1 - i);
            f.Add(new(top, topKind));
            // Bottom face (normal -Y)
            var bot = new int[n];
            for (int i = 0; i < n; i++) bot[i] = b + n + i;
            f.Add(new(bot, botKind));
            // Side quads (outward normal)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                f.Add(new([b + i, b + j, b + n + j, b + n + i], sideKind));
            }
        }

        // Main central chassis (player POV: +X=right, +Y=up, -Z=forward/USB-C, +Z=grips towards player)
        Vector2[] body = [
            new(-0.92f, -0.54f),
            new( 0.92f, -0.54f),
            new( 1.08f, -0.22f),
            new( 1.00f,  0.34f),
            new( 0.62f,  0.46f),
            new(-0.62f,  0.46f),
            new(-1.00f,  0.34f),
            new(-1.08f, -0.22f),
        ];
        AddPrism(body, 0.17f, -0.17f, 3, 0, 0);

        // Left ergonomic grip (pointing towards player +Z and outward -X)
        Vector2[] gripL = [
            new(-1.04f, -0.14f),
            new(-0.62f,  0.36f),
            new(-0.84f,  1.04f),
            new(-1.14f,  1.08f),
            new(-1.32f,  0.78f),
            new(-1.24f,  0.10f),
        ];
        AddPrism(gripL, 0.12f, -0.22f, 1, 1, 1);

        // Right ergonomic grip (mirrored X)
        Vector2[] gripR = [
            new( 0.62f,  0.36f),
            new( 1.04f, -0.14f),
            new( 1.24f,  0.10f),
            new( 1.32f,  0.78f),
            new( 1.14f,  1.08f),
            new( 0.84f,  1.04f),
        ];
        AddPrism(gripR, 0.12f, -0.22f, 1, 1, 1);

        // Left & Right shoulder/trigger blocks (ZL / ZR on far front edge -Z)
        Vector2[] trigL = [
            new(-0.90f, -0.68f),
            new(-0.34f, -0.68f),
            new(-0.30f, -0.50f),
            new(-0.94f, -0.50f),
        ];
        AddPrism(trigL, 0.11f, -0.10f, 2, 2, 2);

        Vector2[] trigR = [
            new( 0.34f, -0.68f),
            new( 0.90f, -0.68f),
            new( 0.94f, -0.50f),
            new( 0.30f, -0.50f),
        ];
        AddPrism(trigR, 0.11f, -0.10f, 2, 2, 2);

        Verts = v.ToArray();
        Faces = f.ToArray();
    }

    Quaternion orientation = Quaternion.Identity;
    Vector3 angularRate;
    Vector3 smoothRate;
    float pitchDeg, rollDeg, yawDeg;
    bool live, calibrating, lightTheme, dragging;
    Point dragStart;
    float idleAngle = 0.35f;
    float calPulse;
    long lastTick;
    float stillSeconds;

    public float PitchDeg => pitchDeg;
    public float RollDeg => rollDeg;
    public float YawDeg => yawDeg;

    public Motion3D()
    {
        ClipToBounds = true;
        Cursor = Cursors.Hand;
        ToolTip = "实时 3D 六轴姿态 · 单击重置水平朝向（未连接时可拖拽旋转预览）";
    }

    public void SetTheme(bool light)
    {
        if (lightTheme == light) return;
        lightTheme = light;
        InvalidateVisual();
    }

    public void ResetOrientation()
    {
        orientation = Quaternion.Identity;
        stillSeconds = 0;
        UpdateEuler();
        InvalidateVisual();
    }

    public void SetPreviewPose(float pitchDegrees, float rollDegrees, float yawDegrees, Vector3 rate)
    {
        live = true;
        calibrating = false;
        orientation = Quaternion.CreateFromYawPitchRoll(
            yawDegrees * MathF.PI / 180f,
            pitchDegrees * MathF.PI / 180f,
            rollDegrees * MathF.PI / 180f);
        angularRate = smoothRate = rate;
        UpdateEuler();
        InvalidateVisual();
    }

    public void Step(Frame f, Options o, bool connected, bool isCalibrating)
    {
        long now = Stopwatch.GetTimestamp();
        float dt = lastTick == 0 ? 0.016f : (float)Stopwatch.GetElapsedTime(lastTick, now).TotalSeconds;
        lastTick = now;
        dt = Math.Clamp(dt, 0.001f, 0.06f);

        live = connected;
        calibrating = isCalibrating;

        if (isCalibrating)
        {
            calPulse += dt * 3.2f;
            orientation = Quaternion.Slerp(orientation, Quaternion.Identity, Math.Min(1f, dt * 8f));
            smoothRate = Vector3.Lerp(smoothRate, Vector3.Zero, Math.Min(1f, dt * 10f));
            UpdateEuler();
            InvalidateVisual();
            return;
        }

        if (!connected)
        {
            smoothRate = Vector3.Lerp(smoothRate, Vector3.Zero, Math.Min(1f, dt * 6f));
            if (!dragging)
            {
                idleAngle += dt * 0.42f;
                orientation = Quaternion.CreateFromYawPitchRoll(
                    MathF.Sin(idleAngle) * 0.36f,
                    0.22f + MathF.Cos(idleAngle * 0.7f) * 0.08f,
                    MathF.Sin(idleAngle * 0.5f) * 0.10f);
            }
            UpdateEuler();
            InvalidateVisual();
            return;
        }

        // Calibrated angular velocity (deg/s)
        var g = f.Rate - new Vector3(o.BiasX, o.BiasY, o.BiasZ);
        // Official Switch 2 Pro IMU mapping (matches SDL3 SDL_hidapi_switch2.c):
        // Model space: +X = right (Pitch), +Y = up (Yaw), +Z = towards player (Roll)
        // Raw sensor:  +X = right,         +Y = forward (-Z), +Z = up (+Y)
        var mappedRate = new Vector3(g.X, g.Z, -g.Y);
        angularRate = mappedRate;
        smoothRate = Vector3.Lerp(smoothRate, mappedRate, Math.Min(1f, dt * 18f));

        const float d2r = MathF.PI / 180f;
        float wx = mappedRate.X * d2r; // Pitch (+ = tilt nose up)
        float wy = mappedRate.Y * d2r; // Yaw   (+ = turn left / CCW from top)
        float wz = mappedRate.Z * d2r; // Roll  (+ = tilt left / right side up)

        float omegaMag = MathF.Sqrt(wx * wx + wy * wy + wz * wz);
        if (omegaMag > 1e-4f)
        {
            var dq = Quaternion.CreateFromAxisAngle(new Vector3(wx, wy, wz) / omegaMag, omegaMag * dt);
            orientation = Quaternion.Normalize(orientation * dq);
        }

        // Accelerometer gravity complementary fusion (prevents pitch/roll drift)
        float accLen = f.Accel.Length();
        if (accLen is > 0.65f and < 1.35f)
        {
            // Measured support/up vector in model space (+X right, +Y up, +Z towards player)
            var accLocal = Vector3.Normalize(new Vector3(f.Accel.X, f.Accel.Z, -f.Accel.Y));
            // Predicted up-vector in local frame from current orientation
            var predLocal = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(orientation));
            var axis = Vector3.Cross(accLocal, predLocal);
            float sinA = axis.Length();
            if (sinA > 1e-4f)
            {
                float angle = MathF.Asin(Math.Clamp(sinA, 0f, 1f));
                float alpha = Math.Min(0.14f, dt * 4.5f);
                var corr = Quaternion.CreateFromAxisAngle(axis / sinA, angle * alpha);
                orientation = Quaternion.Normalize(orientation * corr);
            }
        }

        // Gentle yaw self-centering only when controller rests nearly still
        if (mappedRate.Length() < 3.5f)
        {
            stillSeconds += dt;
            if (stillSeconds > 1.8f)
            {
                // Forward vector is -Z; positive yaw turns -Z toward -X
                var fwd = Vector3.Transform(-Vector3.UnitZ, orientation);
                float yaw = MathF.Atan2(-fwd.X, -fwd.Z);
                if (MathF.Abs(yaw) > 0.01f)
                {
                    var unYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw * Math.Min(0.08f, dt * 0.9f));
                    orientation = Quaternion.Normalize(unYaw * orientation);
                }
            }
        }
        else stillSeconds = 0;

        UpdateEuler();
        InvalidateVisual();
    }

    void UpdateEuler()
    {
        // Update Euler angles matching model (+X pitch up, +Y yaw left, +Z roll left)
        var q = orientation;
        var m = Matrix4x4.CreateFromQuaternion(q);
        // Forward (-Z) transformed is (-M31, -M32, -M33); Right (+X) is (M11, M12, M13); Up (+Y) is (M21, M22, M23)
        pitchDeg = MathF.Asin(Math.Clamp(-m.M32, -1f, 1f)) * (180f / MathF.PI);
        yawDeg = MathF.Atan2(m.M31, m.M33) * (180f / MathF.PI);
        rollDeg = MathF.Atan2(m.M12, m.M22) * (180f / MathF.PI);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (live)
        {
            ResetOrientation();
            return;
        }
        dragging = true;
        dragStart = e.GetPosition(this);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        var p = e.GetPosition(this);
        var dx = (float)(p.X - dragStart.X);
        var dy = (float)(p.Y - dragStart.Y);
        dragStart = p;
        var qY = Quaternion.CreateFromAxisAngle(Vector3.UnitY, dx * 0.015f);
        var qX = Quaternion.CreateFromAxisAngle(Vector3.UnitX, dy * 0.015f);
        orientation = Quaternion.Normalize(qY * qX * orientation);
        UpdateEuler();
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!dragging) return;
        dragging = false;
        ReleaseMouseCapture();
    }

    static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (byte)(a.A + (b.A - a.A) * t),
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;

        // Subtle glass stage backdrop
        var stageFill = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.48), RadiusX = 0.72, RadiusY = 0.72,
            GradientStops = lightTheme
                ? [new(Color.FromArgb(145, 255, 255, 255), 0), new(Color.FromArgb(120, 232, 236, 244), 1)]
                : [new(Color.FromArgb(110, 38, 40, 50), 0), new(Color.FromArgb(135, 13, 13, 17), 1)]
        };
        var stageBorder = new Pen(new SolidColorBrush(lightTheme ? Color.FromArgb(30, 24, 24, 27) : Color.FromArgb(26, 250, 250, 250)), 1);
        dc.DrawRoundedRectangle(stageFill, stageBorder, new Rect(0.5, 0.5, w - 1, h - 1), 10, 10);

        // Camera setup: natural elevated player POV looking slightly down at held controller
        var camTilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.62f); // ~35 deg downward view
        var camMat = Matrix4x4.CreateFromQuaternion(camTilt);
        var modelMat = Matrix4x4.CreateFromQuaternion(orientation);
        var mvp = modelMat * camMat;

        double cx = w * 0.50, cy = h * 0.54;
        double scale = Math.Min(w, h) * 0.295;
        const float camDist = 5.6f;

        Point Project(Vector3 pView)
        {
            float persp = camDist / Math.Max(1.2f, camDist - pView.Z);
            return new Point(cx + pView.X * scale * persp, cy - pView.Y * scale * persp);
        }

        // 1. Draw subtle 3D gyroscope reference rings (world space, tilted with camera)
        var ringBaseColor = lightTheme ? Color.FromArgb(36, 24, 24, 27) : Color.FromArgb(30, 250, 250, 250);
        var ringPen = new Pen(new SolidColorBrush(ringBaseColor), 1.0);
        var horizonPen = new Pen(new SolidColorBrush(lightTheme ? Color.FromArgb(52, 24, 24, 27) : Color.FromArgb(44, 250, 250, 250)), 1.05)
        { DashStyle = new DashStyle([3, 3], 0) };

        void DrawCircle(Func<float, Vector3> fn, Matrix4x4 xform, Pen pen, int segs = 40)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int i = 0; i <= segs; i++)
                {
                    float a = i * MathF.Tau / segs;
                    var pt = Project(Vector3.Transform(fn(a), xform));
                    if (i == 0) ctx.BeginFigure(pt, false, true);
                    else ctx.LineTo(pt, true, false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        // World equatorial reference ring
        DrawCircle(a => new(MathF.Cos(a) * 1.38f, -0.24f, MathF.Sin(a) * 1.38f), camMat, horizonPen, 48);
        // Subtle outer gimbal meridian ring rotating with yaw/pitch
        DrawCircle(a => new(MathF.Cos(a) * 1.30f, MathF.Sin(a) * 1.30f, 0), camMat, ringPen, 44);

        // Dynamic angular-velocity ring glow when moving fast
        float rateMag = smoothRate.Length();
        if (live && rateMag > 12f)
        {
            byte glowA = (byte)Math.Clamp((rateMag - 12f) * 1.2f, 20, 145);
            var activeRingColor = lightTheme ? Color.FromArgb(glowA, 2, 132, 199) : Color.FromArgb(glowA, 86, 216, 255);
            DrawCircle(a => new(MathF.Cos(a) * 1.30f, 0, MathF.Sin(a) * 1.30f), mvp, new Pen(new SolidColorBrush(activeRingColor), 1.35), 40);
        }

        // 2. Transform all controller vertices
        var tv = new Vector3[Verts.Length];
        var pv = new Point[Verts.Length];
        for (int i = 0; i < Verts.Length; i++)
        {
            tv[i] = Vector3.Transform(Verts[i], mvp);
            pv[i] = Project(tv[i]);
        }

        // Light directions in view space
        var light1 = Vector3.Normalize(new Vector3(-0.45f, 0.78f, 0.55f));
        var light2 = Vector3.Normalize(new Vector3(0.55f, -0.25f, 0.65f));

        // Base colors for dark/light themes
        Color cTop = lightTheme
            ? (live ? Color.FromRgb(56, 62, 74) : Color.FromRgb(126, 134, 148))
            : (live ? Color.FromRgb(78, 84, 98) : Color.FromRgb(58, 62, 74));
        Color cBody = lightTheme
            ? (live ? Color.FromRgb(38, 43, 52) : Color.FromRgb(106, 114, 128))
            : (live ? Color.FromRgb(48, 52, 62) : Color.FromRgb(40, 44, 54));
        Color cGrip = lightTheme
            ? (live ? Color.FromRgb(30, 34, 42) : Color.FromRgb(96, 104, 118))
            : (live ? Color.FromRgb(36, 40, 49) : Color.FromRgb(34, 38, 46));
        Color cTrig = lightTheme
            ? (live ? Color.FromRgb(78, 86, 100) : Color.FromRgb(142, 150, 164))
            : (live ? Color.FromRgb(96, 104, 118) : Color.FromRgb(70, 76, 88));
        Color edgeColor = lightTheme
            ? Color.FromArgb((byte)(live ? 165 : 110), 255, 255, 255)
            : Color.FromArgb((byte)(live ? 130 : 82), 210, 224, 244);

        // Build draw list (faces + 3D axes) sorted back-to-front by Z
        var drawList = new List<(float z, Action draw)>(Faces.Length + 12);

        // Helper for 3D coordinate axes
        var cX = lightTheme ? Color.FromRgb(2, 132, 199) : Color.FromRgb(86, 216, 255);
        var cY = lightTheme ? Color.FromRgb(22, 163, 74) : Color.FromRgb(52, 211, 153);
        var cZ = lightTheme ? Color.FromRgb(225, 29, 72) : Color.FromRgb(255, 114, 92);
        var originV = Vector3.Transform(Vector3.Zero, mvp);
        var originP = Project(originV);

        void QueueAxis(Vector3 dir, Color col, string label)
        {
            var tipV = Vector3.Transform(dir * 1.32f, mvp);
            var tipP = Project(tipV);
            var lblV = Vector3.Transform(dir * 1.50f, mvp);
            var lblP = Project(lblV);
            float midZ = (originV.Z + tipV.Z) * 0.5f;
            drawList.Add((midZ, () =>
            {
                var alpha = (byte)(live ? 225 : 120);
                var brush = new SolidColorBrush(Color.FromArgb(alpha, col.R, col.G, col.B));
                dc.DrawLine(new Pen(brush, 1.5), originP, tipP);
                dc.DrawEllipse(brush, null, tipP, 2.6, 2.6);
                var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    9.5, brush, 1.0);
                dc.DrawText(ft, new Point(lblP.X - ft.Width / 2, lblP.Y - ft.Height / 2));
            }));
        }

        QueueAxis(Vector3.UnitX, cX, "X");
        QueueAxis(Vector3.UnitY, cY, "Y");
        QueueAxis(-Vector3.UnitZ, cZ, "Z");

        foreach (var face in Faces)
        {
            var p0 = tv[face.Idx[0]];
            var p1 = tv[face.Idx[1]];
            var p2 = tv[face.Idx[2]];
            var n = Vector3.Cross(p1 - p0, p2 - p0);
            float nLen = n.Length();
            if (nLen < 1e-6f) continue;
            n /= nLen;

            // Backface culling (view direction towards camera is +Z)
            var center = Vector3.Zero;
            foreach (int id in face.Idx) center += tv[id];
            center /= face.Idx.Length;
            var toCam = Vector3.Normalize(new Vector3(0, 0, camDist) - center);
            if (Vector3.Dot(n, toCam) <= -0.02f) continue;

            float d1 = Math.Max(0f, Vector3.Dot(n, light1));
            float d2 = Math.Max(0f, Vector3.Dot(n, light2));
            float shade = Math.Clamp(0.42f + d1 * 0.62f + d2 * 0.22f, 0.28f, 1.18f);

            Color baseC = face.Kind switch { 3 => cTop, 1 => cGrip, 2 => cTrig, _ => cBody };
            Color lit = Color.FromArgb(
                (byte)(live ? 236 : 165),
                (byte)Math.Clamp(baseC.R * shade, 0, 255),
                (byte)Math.Clamp(baseC.G * shade, 0, 255),
                (byte)Math.Clamp(baseC.B * shade, 0, 255));

            var localFace = face;
            var localLit = lit;
            drawList.Add((center.Z, () =>
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(pv[localFace.Idx[0]], true, true);
                    for (int k = 1; k < localFace.Idx.Length; k++)
                        ctx.LineTo(pv[localFace.Idx[k]], true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(new SolidColorBrush(localLit), new Pen(new SolidColorBrush(edgeColor), 0.85), geo);
            }));
        }

        // Front-face surface landmarks (Left stick, Right stick, ABXY dots, Front LED strip) so orientation is unmistakable
        var topNormal = Vector3.TransformNormal(Vector3.UnitY, mvp);
        if (topNormal.Z > 0.05f)
        {
            var topCenter = Vector3.Transform(new Vector3(0, 0.19f, 0.06f), mvp);
            drawList.Add((topCenter.Z + 0.08f, () =>
            {
                void DrawDisc(Vector3 localPos, float r, Brush fill, Pen? stroke = null)
                {
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        const int seg = 16;
                        for (int i = 0; i <= seg; i++)
                        {
                            float a = i * MathF.Tau / seg;
                            var pt = Project(Vector3.Transform(localPos + new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r), mvp));
                            if (i == 0) ctx.BeginFigure(pt, true, true);
                            else ctx.LineTo(pt, true, false);
                        }
                    }
                    g.Freeze();
                    dc.DrawGeometry(fill, stroke, g);
                }

                var stickRim = new Pen(new SolidColorBrush(live ? cX : Color.FromArgb(120, 160, 175, 195)), 1.2);
                var stickFill = new SolidColorBrush(Color.FromArgb(220, 22, 26, 34));
                var rStickRim = new Pen(new SolidColorBrush(live ? cZ : Color.FromArgb(120, 160, 175, 195)), 1.2);

                // Left stick (upper-left -Z) & Right stick (lower-right +Z) — iconic Switch Pro layout
                DrawDisc(new(-0.56f, 0.195f, -0.18f), 0.18f, stickFill, stickRim);
                DrawDisc(new( 0.34f, 0.195f,  0.14f), 0.17f, stickFill, rStickRim);

                // D-pad cross (lower-left +Z)
                var dpBrush = new SolidColorBrush(Color.FromArgb(195, 210, 218, 232));
                var dpP1 = Project(Vector3.Transform(new Vector3(-0.46f, 0.195f, 0.14f), mvp));
                var dpP2 = Project(Vector3.Transform(new Vector3(-0.22f, 0.195f, 0.14f), mvp));
                var dpP3 = Project(Vector3.Transform(new Vector3(-0.34f, 0.195f, 0.02f), mvp));
                var dpP4 = Project(Vector3.Transform(new Vector3(-0.34f, 0.195f, 0.26f), mvp));
                var dpPen = new Pen(dpBrush, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(dpPen, dpP1, dpP2);
                dc.DrawLine(dpPen, dpP3, dpP4);

                // ABXY diamond (upper-right -Z)
                var btnBrush = new SolidColorBrush(Color.FromArgb(220, 226, 232, 240));
                Vector3[] abxy = [
                    new(0.62f, 0.195f, -0.29f),
                    new(0.75f, 0.195f, -0.17f),
                    new(0.62f, 0.195f, -0.05f),
                    new(0.49f, 0.195f, -0.17f),
                ];
                foreach (var bp in abxy)
                {
                    var pp = Project(Vector3.Transform(bp, mvp));
                    dc.DrawEllipse(btnBrush, null, pp, 2.1, 2.1);
                }

                // Player LED strip on front edge (-Z)
                var ledColor = live ? (lightTheme ? Color.FromRgb(22, 163, 74) : Color.FromRgb(52, 211, 153))
                                    : Color.FromArgb(120, 148, 163, 184);
                var ledL = Project(Vector3.Transform(new Vector3(-0.20f, 0.185f, -0.50f), mvp));
                var ledR = Project(Vector3.Transform(new Vector3( 0.20f, 0.185f, -0.50f), mvp));
                dc.DrawLine(new Pen(new SolidColorBrush(ledColor), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, ledL, ledR);
            }));
        }

        // Painter's algorithm sort (farthest Z first)
        drawList.Sort((a, b) => a.z.CompareTo(b.z));
        foreach (var item in drawList) item.draw();

        // 3. Top-left minimal 3D telemetry badge (Pitch / Roll / Yaw)
        var textColor = lightTheme ? Color.FromArgb(190, 24, 24, 27) : Color.FromArgb(185, 228, 228, 231);
        var dimColor = lightTheme ? Color.FromArgb(135, 63, 63, 70) : Color.FromArgb(135, 161, 161, 170);
        var hudText = live
            ? $"P {pitchDeg:F0}° · R {rollDeg:F0}° · Y {yawDeg:F0}°"
            : "3D 预览 · 拖拽旋转";
        var ftHud = new FormattedText(hudText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Consolas, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            10, new SolidColorBrush(live ? textColor : dimColor), 1.0);
        dc.DrawText(ftHud, new Point(9, 7));

        if (live && !calibrating)
        {
            var ftReset = new FormattedText("单击回正", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 9.5, new SolidColorBrush(dimColor), 1.0);
            dc.DrawText(ftReset, new Point(w - ftReset.Width - 9, h - ftReset.Height - 6));
        }

        // 4. Calibration overlay pill
        if (calibrating)
        {
            double r = 18 + Math.Sin(calPulse) * 4;
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(150, cX.R, cX.G, cX.B)), 1.6), new Point(cx, cy), r, r);
            var pillBg = new SolidColorBrush(lightTheme ? Color.FromArgb(228, 250, 250, 252) : Color.FromArgb(225, 18, 18, 22));
            var pillBd = new Pen(new SolidColorBrush(Color.FromArgb(140, cX.R, cX.G, cX.B)), 1);
            var ftCal = new FormattedText("请平放手柄保持静止…", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, new SolidColorBrush(cX), 1.0);
            var rect = new Rect((w - ftCal.Width - 20) / 2, (h - ftCal.Height - 10) / 2, ftCal.Width + 20, ftCal.Height + 10);
            dc.DrawRoundedRectangle(pillBg, pillBd, rect, 8, 8);
            dc.DrawText(ftCal, new Point(rect.X + 10, rect.Y + 5));
        }
    }
}
