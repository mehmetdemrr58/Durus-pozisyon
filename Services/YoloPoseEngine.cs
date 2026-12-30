using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using Point = OpenCvSharp.Point;

namespace AkilliDurusAnalizi.Services;

public readonly record struct KeypointNorm(float X, float Y, float Conf);

public readonly record struct PersonCandidate(int AnchorIndex, float Cx, float Cy, float W, float H, float Conf);

public sealed class PostureMetrics
{
    public bool Detected { get; init; }
    public int OverallScore { get; init; }
    public string StatusLabel { get; init; } = "Kişi Bekleniyor";
    public string StatusLevel { get; init; } = "neutral";

    public double NeckAngle { get; init; }
    public double ShoulderAngle { get; init; }
    public double SpineAngle { get; init; }

    public int NeckScore { get; init; }
    public string NeckText { get; init; } = "Belirsiz";

    public int ShoulderScore { get; init; }
    public string ShoulderText { get; init; } = "Belirsiz";

    public int PostureScore { get; init; }
    public string PostureText { get; init; } = "Belirsiz";

    public int HandScore { get; init; }
    public string HandText { get; init; } = "Belirsiz";

    public bool Calibrated { get; init; }
    public KeypointNorm[] KeypointsNorm { get; init; } = [];
}

public sealed class YoloPoseEngine : IDisposable
{

    public const int Nose = 0;
    public const int LeftEye = 1;
    public const int RightEye = 2;
    public const int LeftEar = 3;
    public const int RightEar = 4;
    public const int LeftShoulder = 5;
    public const int RightShoulder = 6;
    public const int LeftElbow = 7;
    public const int RightElbow = 8;
    public const int LeftWrist = 9;
    public const int RightWrist = 10;
    public const int LeftHip = 11;
    public const int RightHip = 12;
    public const float ConfThreshold = 0.30f;

    public static readonly (int A, int B)[] SkeletonConnections =
    [
        (Nose, LeftEye), (Nose, RightEye),
        (LeftEye, LeftEar), (RightEye, RightEar),
        (LeftShoulder, RightShoulder),
        (LeftShoulder, LeftElbow), (LeftElbow, LeftWrist),
        (RightShoulder, RightElbow), (RightElbow, RightWrist),
        (LeftShoulder, LeftHip), (RightShoulder, RightHip),
        (LeftHip, RightHip),
        (LeftHip, 13), (13, 15),
        (RightHip, 14), (14, 16)
    ];

    private const int InputSize = 640;
    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly float _emaAlpha;

    private double? _emaNeck;
    private double? _emaShoulder;
    private double? _emaSpine;
    private double? _emaVerticalRatio;
    private double? _emaHeadRoll;
    private (float X, float Y, float Conf)[]? _emaKpts;
    private Point2f? _lockedCenter;
    private float _lockedWidth;
    private int _missedLockFrames;

    private readonly List<(double Neck, double Shoulder, double Spine, double VerticalRatio, double HeadRoll)> _calibSamples = [];
    private const int CalibrationTargetFrames = 12;

    public bool IsCalibrated { get; private set; }
    public bool IsCalibrating => _calibSamples.Count > 0 && _calibSamples.Count < CalibrationTargetFrames;
    private double _baseNeck;
    private double _baseShoulder;
    private double _baseSpine;
    private double _baseVerticalRatio;
    private double _baseHeadRoll;

    public YoloPoseEngine(string? modelPath = null, float emaAlpha = 0.35f)
    {
        _emaAlpha = emaAlpha;
        modelPath ??= Path.Combine(AppContext.BaseDirectory, "Models", "yolo11n-pose.onnx");
        if (!File.Exists(modelPath))
        {
            var fallback = @"C:\Users\Mehmet\.gemini\antigravity\scratch\AkilliDurusAnalizi\Models\yolo11n-pose.onnx";
            if (File.Exists(fallback))
                modelPath = fallback;
        }
        if (!File.Exists(modelPath))
            throw new FileNotFoundException($"YOLO ONNX modeli bulunamadı: {modelPath}", modelPath);

        var opts = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };
        _session = new InferenceSession(modelPath, opts);
        _inputName = _session.InputMetadata.Keys.First();
    }

    public void StartCalibration()
    {
        _calibSamples.Clear();
        _calibSamples.Add((-1, -1, -1, -1, -1));
    }

    public void ResetCalibration()
    {
        IsCalibrated = false;
        _calibSamples.Clear();
        _lockedCenter = null;
        _lockedWidth = 0f;
        _missedLockFrames = 0;
    }

    public (Mat Annotated, PostureMetrics Metrics) AnalyzeFrame(Mat frameBgr)
    {
        var annotated = frameBgr.Clone();
        int w = frameBgr.Width;
        int h = frameBgr.Height;

        var rawKpts = RunYoloPose(frameBgr);
        if (rawKpts is null)
        {
            _emaKpts = null;
            DrawHudBrackets(annotated, new Scalar(71, 85, 105));
            return (annotated, new PostureMetrics { Calibrated = IsCalibrated });
        }

        var kpts = new (float X, float Y, float Conf)[17];
        for (int i = 0; i < 17; i++)
        {
            if (_emaKpts is not null && rawKpts[i].Conf >= ConfThreshold && _emaKpts[i].Conf >= ConfThreshold)
            {
                kpts[i] = (
                    _emaAlpha * rawKpts[i].X + (1f - _emaAlpha) * _emaKpts[i].X,
                    _emaAlpha * rawKpts[i].Y + (1f - _emaAlpha) * _emaKpts[i].Y,
                    rawKpts[i].Conf
                );
            }
            else
            {
                kpts[i] = rawKpts[i];
            }
        }
        _emaKpts = kpts;

        if (kpts[LeftShoulder].Conf < ConfThreshold || kpts[RightShoulder].Conf < ConfThreshold)
        {
            DrawSkeleton(annotated, kpts);
            DrawHudBrackets(annotated, new Scalar(11, 158, 245));
            return (annotated, new PostureMetrics
            {
                Detected = false,
                StatusLabel = "Omuzlar Görünmüyor",
                StatusLevel = "warning",
                Calibrated = IsCalibrated
            });
        }

        var ls = new Point2d(kpts[LeftShoulder].X, kpts[LeftShoulder].Y);
        var rs = new Point2d(kpts[RightShoulder].X, kpts[RightShoulder].Y);
        var shoulderMid = new Point2d((ls.X + rs.X) / 2.0, (ls.Y + rs.Y) / 2.0);
        double shoulderWidth = Math.Max(Math.Sqrt(Math.Pow(ls.X - rs.X, 2) + Math.Pow(ls.Y - rs.Y, 2)), 20.0);

        var headPt = GetHeadAnchor(kpts) ?? new Point2d(shoulderMid.X, shoulderMid.Y - shoulderWidth * 0.7);
        var facePt = GetFaceAnchor(kpts) ?? headPt;

        double rawHeadRoll = 0.0;
        if (kpts[LeftEye].Conf >= ConfThreshold && kpts[RightEye].Conf >= ConfThreshold)
            rawHeadRoll = Math.Max(rawHeadRoll, HorizontalTilt(new Point2d(kpts[LeftEye].X, kpts[LeftEye].Y), new Point2d(kpts[RightEye].X, kpts[RightEye].Y)));
        if (kpts[LeftEar].Conf >= ConfThreshold && kpts[RightEar].Conf >= ConfThreshold)
            rawHeadRoll = Math.Max(rawHeadRoll, HorizontalTilt(new Point2d(kpts[LeftEar].X, kpts[LeftEar].Y), new Point2d(kpts[RightEar].X, kpts[RightEar].Y)));

        double rawLateralNeck = Math.Max(AngleFromVertical(shoulderMid, headPt), rawHeadRoll * 1.15);
        double rawVerticalRatio = (shoulderMid.Y - facePt.Y) / shoulderWidth;
        double rawForwardDrop = Math.Max(0.0, (0.54 - rawVerticalRatio) * 145.0);

        if (kpts[LeftEar].Conf >= ConfThreshold && kpts[RightEar].Conf >= ConfThreshold && kpts[Nose].Conf >= ConfThreshold)
        {
            double earMidY = (kpts[LeftEar].Y + kpts[RightEar].Y) / 2.0;
            double earPitchRatio = (kpts[Nose].Y - earMidY) / shoulderWidth;
            if (earPitchRatio > 0.08)
                rawForwardDrop = Math.Max(rawForwardDrop, (earPitchRatio - 0.08) * 145.0);
        }

        double rawShoulder = HorizontalTilt(ls, rs);

        double rawSpine;
        if (kpts[LeftHip].Conf >= ConfThreshold && kpts[RightHip].Conf >= ConfThreshold)
        {
            var hipMid = new Point2d(
                (kpts[LeftHip].X + kpts[RightHip].X) / 2.0,
                (kpts[LeftHip].Y + kpts[RightHip].Y) / 2.0);
            rawSpine = Math.Max(AngleFromVertical(hipMid, shoulderMid), rawForwardDrop * 0.65);
        }
        else
        {
            double dxRatio = Math.Abs(headPt.X - shoulderMid.X) / shoulderWidth;
            rawSpine = Math.Max(Math.Atan(dxRatio) * (180.0 / Math.PI) * 0.9, rawForwardDrop * 0.75);
        }

        _emaNeck = Smooth(_emaNeck, rawLateralNeck);
        _emaVerticalRatio = Smooth(_emaVerticalRatio, rawVerticalRatio);
        _emaHeadRoll = Smooth(_emaHeadRoll, rawHeadRoll);
        _emaShoulder = Smooth(_emaShoulder, rawShoulder);
        _emaSpine = Smooth(_emaSpine, rawSpine);

        double lateralNeck = _emaNeck.Value;
        double verticalRatio = _emaVerticalRatio.Value;
        double headRoll = _emaHeadRoll.Value;
        double shoulderAngle = _emaShoulder.Value;
        double spineAngle = _emaSpine.Value;

        if (_calibSamples.Count > 0)
        {
            if (_calibSamples[0].Neck < 0)
                _calibSamples.Clear();

            _calibSamples.Add((lateralNeck, shoulderAngle, spineAngle, verticalRatio, headRoll));
            if (_calibSamples.Count >= CalibrationTargetFrames)
            {
                _baseNeck = _calibSamples.Average(s => s.Neck);
                _baseShoulder = _calibSamples.Average(s => s.Shoulder);
                _baseSpine = _calibSamples.Average(s => s.Spine);
                _baseVerticalRatio = _calibSamples.Average(s => s.VerticalRatio);
                _baseHeadRoll = _calibSamples.Average(s => s.HeadRoll);
                IsCalibrated = true;
                _calibSamples.Clear();
            }
        }

        double earPitchDrop = 0.0;
        if (kpts[LeftEar].Conf >= ConfThreshold && kpts[RightEar].Conf >= ConfThreshold && kpts[Nose].Conf >= ConfThreshold)
        {
            double earMidY = (kpts[LeftEar].Y + kpts[RightEar].Y) / 2.0;
            double earPitchRatio = (kpts[Nose].Y - earMidY) / shoulderWidth;
            if (earPitchRatio > 0.08)
                earPitchDrop = (earPitchRatio - 0.08) * 145.0;
        }

        double uncalFwd = Math.Max(Math.Max(0.0, (0.54 - verticalRatio) * 145.0), earPitchDrop);
        double calFwd = Math.Max(Math.Max(0.0, (_baseVerticalRatio - verticalRatio) * 180.0), earPitchDrop);

        double effLatNeck = IsCalibrated ? Math.Max(Math.Abs(lateralNeck - _baseNeck), Math.Abs(headRoll - _baseHeadRoll) * 1.15) : lateralNeck;
        double effFwdDrop = IsCalibrated ? calFwd : uncalFwd;
        double neckAngle = Math.Sqrt(lateralNeck * lateralNeck + uncalFwd * uncalFwd);
        double effNeck = Math.Sqrt(effLatNeck * effLatNeck + effFwdDrop * effFwdDrop);
        double effShoulder = IsCalibrated ? Math.Abs(shoulderAngle - _baseShoulder) : shoulderAngle;
        double effSpine = IsCalibrated ? Math.Max(Math.Abs(spineAngle - _baseSpine), effFwdDrop * 0.70) : spineAngle;

        int neckScore = ClampScore(100.0 - Math.Max(0.0, effNeck - 3.5) * 5.2);
        string neckText = neckScore >= 80 ? "Normal" : neckScore >= 55 ? "Hafif Eğik" : "İleri / Eğik";

        int shoulderScore = ClampScore(100.0 - Math.Max(0.0, effShoulder - 2.0) * 7.5);
        string shoulderText = shoulderScore >= 80 ? "Dengeli" : shoulderScore >= 55 ? "Hafif Asimetrik" : "Dengesiz";

        int postureScore = ClampScore(100.0 - Math.Max(0.0, effSpine - 3.0) * 5.8);
        string postureText = postureScore >= 80 ? "Dik / Dengeli" : postureScore >= 55 ? "Hafif Kambur" : "Eğik / Kambur";

        var (handScore, handText) = EvaluateHands(kpts, ls, rs, shoulderWidth);

        double weighted =
            neckScore * 0.40 +
            shoulderScore * 0.25 +
            postureScore * 0.25 +
            handScore * 0.10;
        int worstCore = Math.Min(neckScore, Math.Min(shoulderScore, postureScore));
        int overall = ClampScore(Math.Min(weighted, worstCore + 15.0));

        string statusLabel, statusLevel;
        Scalar hudColor;
        if (overall >= 80)
        {
            statusLabel = "İYİ, DİK DURUŞ";
            statusLevel = "good";
            hudColor = new Scalar(129, 185, 16);
        }
        else if (overall >= 55)
        {
            statusLabel = "DİKKAT EDİLMELİ";
            statusLevel = "warning";
            hudColor = new Scalar(11, 158, 245);
        }
        else
        {
            statusLabel = "KÖTÜ DURUŞ";
            statusLevel = "bad";
            hudColor = new Scalar(68, 68, 239);
        }

        DrawSkeleton(annotated, kpts);
        DrawAnglePills(annotated, headPt, shoulderMid, neckAngle, shoulderAngle);
        DrawHudBrackets(annotated, hudColor);

        var norm = new KeypointNorm[17];
        for (int i = 0; i < 17; i++)
            norm[i] = new KeypointNorm(kpts[i].X / Math.Max(w, 1), kpts[i].Y / Math.Max(h, 1), kpts[i].Conf);

        var metrics = new PostureMetrics
        {
            Detected = true,
            OverallScore = overall,
            StatusLabel = statusLabel,
            StatusLevel = statusLevel,
            NeckAngle = Math.Round(neckAngle, 1),
            ShoulderAngle = Math.Round(shoulderAngle, 1),
            SpineAngle = Math.Round(spineAngle, 1),
            NeckScore = neckScore,
            NeckText = neckText,
            ShoulderScore = shoulderScore,
            ShoulderText = shoulderText,
            PostureScore = postureScore,
            PostureText = postureText,
            HandScore = handScore,
            HandText = handText,
            Calibrated = IsCalibrated,
            KeypointsNorm = norm
        };

        return (annotated, metrics);
    }

    private (float X, float Y, float Conf)[]? RunYoloPose(Mat frameBgr)
    {
        int origW = frameBgr.Width;
        int origH = frameBgr.Height;
        float scale = Math.Min((float)InputSize / origW, (float)InputSize / origH);
        int newW = (int)Math.Round(origW * scale);
        int newH = (int)Math.Round(origH * scale);
        int padX = (InputSize - newW) / 2;
        int padY = (InputSize - newH) / 2;

        using var resized = new Mat();
        Cv2.Resize(frameBgr, resized, new OpenCvSharp.Size(newW, newH));

        using var canvas = new Mat(InputSize, InputSize, MatType.CV_8UC3, new Scalar(114, 114, 114));
        resized.CopyTo(new Mat(canvas, new Rect(padX, padY, newW, newH)));

        using var rgb = new Mat();
        Cv2.CvtColor(canvas, rgb, ColorConversionCodes.BGR2RGB);

        var tensor = new DenseTensor<float>([1, 3, InputSize, InputSize]);
        unsafe
        {
            byte* ptr = (byte*)rgb.DataPointer;
            int stride = (int)rgb.Step();
            for (int y = 0; y < InputSize; y++)
            {
                byte* row = ptr + y * stride;
                for (int x = 0; x < InputSize; x++)
                {
                    int idx = x * 3;
                    tensor[0, 0, y, x] = row[idx] / 255f;
                    tensor[0, 1, y, x] = row[idx + 1] / 255f;
                    tensor[0, 2, y, x] = row[idx + 2] / 255f;
                }
            }
        }

        using var results = _session.Run([NamedOnnxValue.CreateFromTensor(_inputName, tensor)]);
        var output = results.First().AsTensor<float>();
        int numAnchors = output.Dimensions[2];

        var candidates = new List<PersonCandidate>();
        for (int a = 0; a < numAnchors; a++)
        {
            float conf = output[0, 4, a];
            if (conf < 0.40f) continue;

            float cx = (output[0, 0, a] - padX) / scale;
            float cy = (output[0, 1, a] - padY) / scale;
            float bw = output[0, 2, a] / scale;
            float bh = output[0, 3, a] / scale;
            candidates.Add(new PersonCandidate(a, cx, cy, bw, bh, conf));
        }

        int bestIdx = SelectPrimaryCandidate(candidates, origW, origH, _lockedCenter, _lockedWidth);
        if (bestIdx < 0)
        {
            _missedLockFrames++;
            if (_missedLockFrames >= 15)
            {
                _lockedCenter = null;
                _lockedWidth = 0f;
            }
            return null;
        }

        var chosen = candidates.First(c => c.AnchorIndex == bestIdx);
        _missedLockFrames = 0;
        if (_lockedCenter is null)
        {
            _lockedCenter = new Point2f(chosen.Cx, chosen.Cy);
            _lockedWidth = chosen.W;
        }
        else
        {
            const float lockAlpha = 0.30f;
            _lockedCenter = new Point2f(
                lockAlpha * chosen.Cx + (1f - lockAlpha) * _lockedCenter.Value.X,
                lockAlpha * chosen.Cy + (1f - lockAlpha) * _lockedCenter.Value.Y);
            _lockedWidth = lockAlpha * chosen.W + (1f - lockAlpha) * _lockedWidth;
        }

        var kpts = new (float X, float Y, float Conf)[17];
        for (int k = 0; k < 17; k++)
        {
            float kx = (output[0, 5 + k * 3, bestIdx] - padX) / scale;
            float ky = (output[0, 5 + k * 3 + 1, bestIdx] - padY) / scale;
            float kc = output[0, 5 + k * 3 + 2, bestIdx];
            kpts[k] = (
                Math.Clamp(kx, 0f, origW - 1f),
                Math.Clamp(ky, 0f, origH - 1f),
                kc);
        }
        return kpts;
    }

    public static int SelectPrimaryCandidate(
        IReadOnlyList<PersonCandidate> candidates,
        int frameW,
        int frameH,
        Point2f? lockedCenter,
        float lockedWidth)
    {
        if (candidates.Count == 0 || frameW <= 0 || frameH <= 0)
            return -1;

        var filtered = new List<PersonCandidate>();
        foreach (var c in candidates)
        {
            if (c.W / frameW >= 0.18f && c.H / frameH >= 0.22f)
                filtered.Add(c);
        }
        if (filtered.Count == 0)
            return -1;

        filtered.Sort((a, b) => b.Conf.CompareTo(a.Conf));
        var nms = new List<PersonCandidate>();
        foreach (var cand in filtered)
        {
            bool suppressed = false;
            foreach (var kept in nms)
            {
                if (ComputeIoU(cand, kept) > 0.45f)
                {
                    suppressed = true;
                    break;
                }
            }
            if (!suppressed)
                nms.Add(cand);
        }

        float frameArea = frameW * frameH;
        float halfW = frameW * 0.5f;
        int bestAnchor = -1;
        float bestScore = float.NegativeInfinity;

        foreach (var c in nms)
        {
            float areaNorm = (c.W * c.H) / frameArea;
            float centerScore = 1f - Math.Clamp(Math.Abs(c.Cx - halfW) / halfW, 0f, 1f);
            float score = areaNorm * 1.8f + centerScore * 0.45f + c.Conf * 0.25f;

            if (lockedCenter is not null && lockedWidth > 1f)
            {
                float dx = Math.Abs(c.Cx - lockedCenter.Value.X) / frameW;
                float dw = Math.Abs(c.W - lockedWidth) / Math.Max(lockedWidth, 1f);
                if (dx < 0.25f && dw < 0.45f)
                    score += 0.65f * (1f - dx / 0.25f);
                else if (dx > 0.35f)
                    score -= 0.30f;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestAnchor = c.AnchorIndex;
            }
        }

        return bestAnchor;
    }

    private static float ComputeIoU(PersonCandidate a, PersonCandidate b)
    {
        float ax1 = a.Cx - a.W * 0.5f, ay1 = a.Cy - a.H * 0.5f;
        float ax2 = a.Cx + a.W * 0.5f, ay2 = a.Cy + a.H * 0.5f;
        float bx1 = b.Cx - b.W * 0.5f, by1 = b.Cy - b.H * 0.5f;
        float bx2 = b.Cx + b.W * 0.5f, by2 = b.Cy + b.H * 0.5f;

        float ix1 = Math.Max(ax1, bx1);
        float iy1 = Math.Max(ay1, by1);
        float ix2 = Math.Min(ax2, bx2);
        float iy2 = Math.Min(ay2, by2);

        float iw = Math.Max(0f, ix2 - ix1);
        float ih = Math.Max(0f, iy2 - iy1);
        float inter = iw * ih;
        float union = a.W * a.H + b.W * b.H - inter;
        return union > 1e-5f ? inter / union : 0f;
    }

    private double Smooth(double? prev, double val) =>
        prev is null ? val : _emaAlpha * val + (1.0 - _emaAlpha) * prev.Value;

    public static double AngleFromVertical(Point2d p1, Point2d p2)
    {
        double dx = p2.X - p1.X;
        double dy = p2.Y - p1.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-5) return 0.0;
        double cosTheta = Math.Clamp(-dy / len, -1.0, 1.0);
        return Math.Acos(cosTheta) * (180.0 / Math.PI);
    }

    public static double HorizontalTilt(Point2d pLeft, Point2d pRight)
    {
        double dx = Math.Abs(pRight.X - pLeft.X);
        double dy = Math.Abs(pRight.Y - pLeft.Y);
        if (dx < 1e-5 && dy < 1e-5) return 0.0;
        return Math.Atan2(dy, Math.Max(dx, 1e-5)) * (180.0 / Math.PI);
    }

    private static int ClampScore(double val) => (int)Math.Clamp(Math.Round(val), 0, 100);

    private static Point2d? GetFaceAnchor((float X, float Y, float Conf)[] kpts)
    {
        if (kpts[Nose].Conf >= ConfThreshold)
            return new Point2d(kpts[Nose].X, kpts[Nose].Y);
        if (kpts[LeftEye].Conf >= ConfThreshold && kpts[RightEye].Conf >= ConfThreshold)
            return new Point2d((kpts[LeftEye].X + kpts[RightEye].X) / 2.0, (kpts[LeftEye].Y + kpts[RightEye].Y) / 2.0);
        return null;
    }

    private static Point2d? GetHeadAnchor((float X, float Y, float Conf)[] kpts)
    {
        if (kpts[LeftEar].Conf >= ConfThreshold && kpts[RightEar].Conf >= ConfThreshold)
            return new Point2d((kpts[LeftEar].X + kpts[RightEar].X) / 2.0, (kpts[LeftEar].Y + kpts[RightEar].Y) / 2.0);
        if (kpts[LeftEye].Conf >= ConfThreshold && kpts[RightEye].Conf >= ConfThreshold)
            return new Point2d((kpts[LeftEye].X + kpts[RightEye].X) / 2.0, (kpts[LeftEye].Y + kpts[RightEye].Y) / 2.0);
        if (kpts[Nose].Conf >= ConfThreshold)
            return new Point2d(kpts[Nose].X, kpts[Nose].Y);
        return null;
    }

    private static (int Score, string Text) EvaluateHands(
        (float X, float Y, float Conf)[] kpts, Point2d ls, Point2d rs, double shoulderWidth)
    {
        double shoulderY = (ls.Y + rs.Y) / 2.0;
        var wrists = new List<Point2d>();
        if (kpts[LeftWrist].Conf >= ConfThreshold) wrists.Add(new Point2d(kpts[LeftWrist].X, kpts[LeftWrist].Y));
        if (kpts[RightWrist].Conf >= ConfThreshold) wrists.Add(new Point2d(kpts[RightWrist].X, kpts[RightWrist].Y));

        if (wrists.Count == 0)
            return (100, "Normal / Rahat");

        int raised = wrists.Count(w => w.Y < shoulderY + shoulderWidth * 0.25);
        return (double)raised / wrists.Count >= 0.5
            ? (25, "Yüksek / Sapmalı")
            : (95, "Normal / Dengeli");
    }

    private static void DrawSkeleton(Mat img, (float X, float Y, float Conf)[] kpts)
    {
        foreach (var (a, b) in SkeletonConnections)
        {
            if (kpts[a].Conf >= ConfThreshold && kpts[b].Conf >= ConfThreshold)
            {
                bool isArm = a is LeftElbow or RightElbow or LeftWrist or RightWrist ||
                             b is LeftElbow or RightElbow or LeftWrist or RightWrist;
                var color = isArm ? new Scalar(129, 185, 16) : new Scalar(248, 189, 56);
                Cv2.Line(img, new Point((int)kpts[a].X, (int)kpts[a].Y), new Point((int)kpts[b].X, (int)kpts[b].Y), color, 2, LineTypes.AntiAlias);
            }
        }

        if (kpts[LeftShoulder].Conf >= ConfThreshold && kpts[RightShoulder].Conf >= ConfThreshold)
        {
            var sm = new Point(
                (int)((kpts[LeftShoulder].X + kpts[RightShoulder].X) / 2f),
                (int)((kpts[LeftShoulder].Y + kpts[RightShoulder].Y) / 2f));
            var head = GetHeadAnchor(kpts);
            if (head is not null)
                Cv2.Line(img, sm, new Point((int)head.Value.X, (int)head.Value.Y), new Scalar(248, 189, 56), 2, LineTypes.AntiAlias);
            Cv2.Circle(img, sm, 5, new Scalar(0, 215, 255), -1, LineTypes.AntiAlias);
        }

        for (int i = 0; i < 17; i++)
        {
            if (kpts[i].Conf >= ConfThreshold)
            {
                var pt = new Point((int)kpts[i].X, (int)kpts[i].Y);
                Cv2.Circle(img, pt, 4, new Scalar(255, 200, 60), -1, LineTypes.AntiAlias);
                Cv2.Circle(img, pt, 5, new Scalar(15, 23, 42), 1, LineTypes.AntiAlias);
            }
        }
    }

    private static void DrawAnglePills(Mat img, Point2d head, Point2d shoulderMid, double neckAngle, double shoulderAngle)
    {
        int w = img.Width;
        int h = img.Height;
        var pills = new (Point Pos, string Text)[]
        {
            (new Point(Math.Clamp((int)head.X + 18, 10, w - 120), Math.Clamp((int)head.Y + 15, 25, h - 30)),
                $"Boyun: {Math.Round(neckAngle)} deg"),
            (new Point(Math.Clamp((int)shoulderMid.X + 18, 10, w - 120), Math.Clamp((int)shoulderMid.Y + 5, 55, h - 30)),
                $"Omuz: {Math.Round(shoulderAngle)} deg")
        };

        foreach (var (pos, text) in pills)
        {
            var size = Cv2.GetTextSize(text, HersheyFonts.HersheySimplex, 0.45, 1, out _);
            Cv2.Rectangle(img, new Point(pos.X - 6, pos.Y - size.Height - 6), new Point(pos.X + size.Width + 8, pos.Y + 6), new Scalar(15, 23, 42), -1);
            Cv2.Rectangle(img, new Point(pos.X - 6, pos.Y - size.Height - 6), new Point(pos.X + size.Width + 8, pos.Y + 6), new Scalar(71, 85, 105), 1);
            Cv2.PutText(img, text, pos, HersheyFonts.HersheySimplex, 0.45, new Scalar(226, 232, 240), 1, LineTypes.AntiAlias);
        }
    }

    private static void DrawHudBrackets(Mat img, Scalar color)
    {
        int w = img.Width;
        int h = img.Height;
        const int m = 12;
        const int len = 22;
        Cv2.Line(img, new Point(m, m), new Point(m + len, m), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(m, m), new Point(m, m + len), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(w - m, m), new Point(w - m - len, m), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(w - m, m), new Point(w - m, m + len), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(m, h - m), new Point(m + len, h - m), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(m, h - m), new Point(m, h - m - len), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(w - m, h - m), new Point(w - m - len, h - m), color, 2, LineTypes.AntiAlias);
        Cv2.Line(img, new Point(w - m, h - m), new Point(w - m, h - m - len), color, 2, LineTypes.AntiAlias);
    }

    public void Dispose()
    {
        _session.Dispose();
    }
}
