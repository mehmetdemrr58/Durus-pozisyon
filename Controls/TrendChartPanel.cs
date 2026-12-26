using System.Drawing.Drawing2D;
using AkilliDurusAnalizi.Services;

namespace AkilliDurusAnalizi.Controls;

public sealed class TrendChartPanel : Panel
{
    private List<TestRecord> _records = [];

    public TrendChartPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(11, 19, 36);
    }

    public void SetRecords(IEnumerable<TestRecord> records)
    {
        _records = records.Take(15).Reverse().ToList();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int w = Width;
        int h = Height;

        using (var borderPen = new Pen(Color.FromArgb(30, 41, 59), 1))
            g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);

        using var titleFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        using var axisFont = new Font("Segoe UI", 8f);
        using var titleBrush = new SolidBrush(Color.White);
        using var mutedBrush = new SolidBrush(Color.FromArgb(148, 163, 184));

        g.DrawString("Gelişim & Trend Grafiği (Son Testler)", titleFont, titleBrush, 14, 10);

        (string Name, Color Color, Func<TestRecord, int> Selector)[] series =
        [
            ("Genel", Color.FromArgb(56, 189, 248), r => r.OverallScore),
            ("Boyun", Color.FromArgb(16, 185, 129), r => r.NeckScore),
            ("Omuz", Color.FromArgb(251, 191, 36), r => r.ShoulderScore),
            ("Gövde", Color.FromArgb(168, 85, 247), r => r.PostureScore)
        ];

        int lx = w - 280;
        foreach (var s in series)
        {
            using var b = new SolidBrush(s.Color);
            g.FillEllipse(b, lx, 14, 8, 8);
            g.DrawString(s.Name, axisFont, mutedBrush, lx + 11, 10);
            lx += 66;
        }

        const int padLeft = 42;
        const int padRight = 20;
        const int padTop = 38;
        const int padBottom = 28;

        int plotW = Math.Max(w - padLeft - padRight, 40);
        int plotH = Math.Max(h - padTop - padBottom, 40);

        using (var gridPen = new Pen(Color.FromArgb(30, 41, 59), 1) { DashStyle = DashStyle.Dot })
        {
            for (int v = 0; v <= 100; v += 25)
            {
                float y = padTop + plotH - (v / 100f) * plotH;
                g.DrawLine(gridPen, padLeft, y, padLeft + plotW, y);
                g.DrawString(v.ToString(), axisFont, mutedBrush, 8, y - 7);
            }
        }

        if (_records.Count == 0)
        {
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Grafik için en az 1 test kaydı gerekli", axisFont, mutedBrush, new RectangleF(padLeft, padTop, plotW, plotH), sf);
            return;
        }

        int n = _records.Count;
        float stepX = n > 1 ? (float)plotW / (n - 1) : 0;

        for (int i = 0; i < n; i++)
        {
            float x = n > 1 ? padLeft + i * stepX : padLeft + plotW / 2f;
            string lbl = $"#{_records[i].Id}";
            g.DrawString(lbl, axisFont, mutedBrush, x - 10, padTop + plotH + 6);
        }

        foreach (var s in series)
        {
            var pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = n > 1 ? padLeft + i * stepX : padLeft + plotW / 2f;
                float y = padTop + plotH - (Math.Clamp(s.Selector(_records[i]), 0, 100) / 100f) * plotH;
                pts[i] = new PointF(x, y);
            }

            if (n > 1)
            {
                using var pen = new Pen(s.Color, 2.2f);
                g.DrawLines(pen, pts);
            }

            using var dotBrush = new SolidBrush(s.Color);
            foreach (var pt in pts)
                g.FillEllipse(dotBrush, pt.X - 3.5f, pt.Y - 3.5f, 7, 7);
        }
    }
}
