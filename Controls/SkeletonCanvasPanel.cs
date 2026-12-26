using System.Drawing.Drawing2D;
using AkilliDurusAnalizi.Services;

namespace AkilliDurusAnalizi.Controls;

public sealed class SkeletonCanvasPanel : Panel
{
    private KeypointNorm[] _keypoints = [];

    public SkeletonCanvasPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(10, 22, 40);
    }

    public void UpdatePose(KeypointNorm[] keypoints)
    {
        _keypoints = keypoints;
        Invalidate();
    }

    public void ClearPose()
    {
        _keypoints = [];
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int w = Width;
        int h = Height;

        using (var borderPen = new Pen(Color.FromArgb(30, 41, 59), 1f))
            g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);

        using (var gridPen = new Pen(Color.FromArgb(80, 30, 58, 95), 1f))
        {
            const int step = 24;
            for (int x = step; x < w; x += step)
                g.DrawLine(gridPen, x, 6, x, h - 6);
            for (int y = step; y < h; y += step)
                g.DrawLine(gridPen, 6, y, w - 6, y);
        }

        float cx = w / 2f;
        float cy = h / 2f;
        using (var crossPen = new Pen(Color.FromArgb(90, 56, 189, 248), 1f) { DashStyle = DashStyle.Dash })
        {
            g.DrawLine(crossPen, cx - 18, cy, cx + 18, cy);
            g.DrawLine(crossPen, cx, cy - 18, cx, cy + 18);
        }

        if (_keypoints.Length < 17)
        {
            using var font = new Font("Segoe UI", 9.5f);
            using var brush = new SolidBrush(Color.FromArgb(100, 116, 139));
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("İskelet Verisi Bekleniyor", font, brush, ClientRectangle, sf);
            return;
        }

        var visible = _keypoints.Where(k => k.Conf >= YoloPoseEngine.ConfThreshold).ToArray();
        if (visible.Length < 2) return;

        float minX = visible.Min(k => k.X);
        float maxX = visible.Max(k => k.X);
        float minY = visible.Min(k => k.Y);
        float maxY = visible.Max(k => k.Y);
        float spanX = Math.Max(maxX - minX, 0.12f);
        float spanY = Math.Max(maxY - minY, 0.15f);

        const float pad = 32f;
        float availW = Math.Max(w - 2 * pad, 40f);
        float availH = Math.Max(h - 2 * pad, 40f);
        float scale = Math.Min(availW / spanX, availH / spanY) * 0.85f;
        float midX = (minX + maxX) / 2f;
        float midY = (minY + maxY) / 2f;

        PointF ToCanvas(float nx, float ny) => new(cx + (nx - midX) * scale, cy + (ny - midY) * scale);

        using var armPen = new Pen(Color.FromArgb(16, 185, 129), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var bodyPen = new Pen(Color.FromArgb(56, 189, 248), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        foreach (var (a, b) in YoloPoseEngine.SkeletonConnections)
        {
            if (_keypoints[a].Conf >= YoloPoseEngine.ConfThreshold && _keypoints[b].Conf >= YoloPoseEngine.ConfThreshold)
            {
                bool isArm = a is YoloPoseEngine.LeftElbow or YoloPoseEngine.RightElbow or YoloPoseEngine.LeftWrist or YoloPoseEngine.RightWrist ||
                             b is YoloPoseEngine.LeftElbow or YoloPoseEngine.RightElbow or YoloPoseEngine.LeftWrist or YoloPoseEngine.RightWrist;
                g.DrawLine(isArm ? armPen : bodyPen,
                    ToCanvas(_keypoints[a].X, _keypoints[a].Y),
                    ToCanvas(_keypoints[b].X, _keypoints[b].Y));
            }
        }

        var ls = _keypoints[YoloPoseEngine.LeftShoulder];
        var rs = _keypoints[YoloPoseEngine.RightShoulder];
        if (ls.Conf >= YoloPoseEngine.ConfThreshold && rs.Conf >= YoloPoseEngine.ConfThreshold)
        {
            var sm = ToCanvas((ls.X + rs.X) / 2f, (ls.Y + rs.Y) / 2f);
            PointF? head = null;
            if (_keypoints[YoloPoseEngine.LeftEar].Conf >= YoloPoseEngine.ConfThreshold &&
                _keypoints[YoloPoseEngine.RightEar].Conf >= YoloPoseEngine.ConfThreshold)
            {
                head = ToCanvas(
                    (_keypoints[YoloPoseEngine.LeftEar].X + _keypoints[YoloPoseEngine.RightEar].X) / 2f,
                    (_keypoints[YoloPoseEngine.LeftEar].Y + _keypoints[YoloPoseEngine.RightEar].Y) / 2f);
            }
            else if (_keypoints[YoloPoseEngine.Nose].Conf >= YoloPoseEngine.ConfThreshold)
            {
                head = ToCanvas(_keypoints[YoloPoseEngine.Nose].X, _keypoints[YoloPoseEngine.Nose].Y);
            }

            if (head is not null)
                g.DrawLine(bodyPen, sm, head.Value);

            using var smBrush = new SolidBrush(Color.FromArgb(251, 191, 36));
            g.FillEllipse(smBrush, sm.X - 5, sm.Y - 5, 10, 10);
        }

        using var jointBrush = new SolidBrush(Color.FromArgb(56, 189, 248));
        using var noseBrush = new SolidBrush(Color.FromArgb(245, 158, 11));
        using var ringPen = new Pen(Color.FromArgb(10, 22, 40), 1.5f);
        for (int i = 0; i < 17; i++)
        {
            if (_keypoints[i].Conf >= YoloPoseEngine.ConfThreshold)
            {
                var pt = ToCanvas(_keypoints[i].X, _keypoints[i].Y);
                g.FillEllipse(i == YoloPoseEngine.Nose ? noseBrush : jointBrush, pt.X - 4, pt.Y - 4, 8, 8);
                g.DrawEllipse(ringPen, pt.X - 4, pt.Y - 4, 8, 8);
            }
        }
    }
}
