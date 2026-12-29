using System.Diagnostics;
using System.Media;
using AkilliDurusAnalizi.Controls;
using AkilliDurusAnalizi.Services;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
using Timer = System.Windows.Forms.Timer;

namespace AkilliDurusAnalizi.Forms;

public sealed class MainForm : Form
{
    private readonly DatabaseService _db;
    private readonly UserAccount _user;
    private bool IsAdmin => string.Equals(_user.Role, "Admin", StringComparison.OrdinalIgnoreCase);
    private TestRecord? _selectedRecord;

    private readonly List<Button> _navButtons = [];
    private readonly Panel[] _pages = new Panel[5];

    private readonly Label _lblFps;
    private readonly Button _btnCoach;
    private readonly Label _lblStatusPill;
    private readonly Label _lblTimer;

    private readonly NotifyIcon _trayIcon;
    private bool _coachEnabled;
    private DateTime? _badPostureSince;
    private DateTime _lastCoachAlert = DateTime.MinValue;

    private Label _lblStatTotal = null!;
    private Label _lblStatAvg = null!;
    private Label _lblStatBest = null!;

    private readonly PictureBox _picCamera;
    private readonly Label _lblCalibBadge;
    private readonly Button _btnCalibrate;
    private readonly Button _btnStartTest;
    private readonly SkeletonCanvasPanel _skeletonCanvas;
    private readonly Label _lblOverallScore;
    private readonly Label _lblPostureBadge;
    private readonly MetricProgressRow _metricHand;
    private readonly MetricProgressRow _metricPosture;
    private readonly MetricProgressRow _metricShoulder;
    private readonly MetricProgressRow _metricNeck;
    private readonly DataGridView _miniGrid;

    private readonly DataGridView _fullGrid;
    private readonly TrendChartPanel _trendChart;
    private readonly Label _lblDetailHeader;
    private readonly Dictionary<string, Label> _detailCards = new();
    private readonly Label _lblDetailNotes;
    private readonly PictureBox _picSnapshot;
    private readonly DataGridView _usersGrid;

    private Bitmap? _worstTestBitmap;
    private int _worstTestScore = 101;

    private YoloPoseEngine? _poseEngine;
    private CancellationTokenSource? _camCts;
    private Task? _camTask;
    private const int CameraIndex = 0;

    private bool _testActive;
    private int _testDuration = 20;
    private int _remainingSec = 20;
    private readonly List<PostureMetrics> _testSamples = [];
    private readonly Timer _countdownTimer;

    public event EventHandler? LogoutRequested;

    public MainForm(DatabaseService db, UserAccount user)
    {
        _db = db;
        _user = user;

        Text = $"Akıllı Duruş Analizi — {user.FullName} [{user.Role}]";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1360, 820);
        MinimumSize = new Size(1160, 700);
        BackColor = Color.FromArgb(7, 13, 25);
        ForeColor = Color.FromArgb(226, 232, 240);
        Font = new Font("Segoe UI", 9.5f);

        _countdownTimer = new Timer { Interval = 1000 };
        _countdownTimer.Tick += OnCountdownTick;

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Information,
            Text = "Akıllı Duruş Analizi",
            Visible = true
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.FromArgb(7, 13, 25)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 255));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var sidebar = BuildSidebar();
        root.Controls.Add(sidebar, 0, 0);

        var rightCol = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.FromArgb(7, 13, 25)
        };
        rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(rightCol, 1, 0);

        (_lblFps, _btnCoach, _lblStatusPill, _lblTimer, var topBar) = BuildTopBar();
        rightCol.Controls.Add(topBar, 0, 0);

        var contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(7, 13, 25) };
        rightCol.Controls.Add(contentHost, 0, 1);

        (_picCamera, _lblCalibBadge, _btnCalibrate, _btnStartTest, _skeletonCanvas,
            _lblOverallScore, _lblPostureBadge, _metricHand, _metricPosture,
            _metricShoulder, _metricNeck, _miniGrid, _pages[0]) = BuildLivePage();

        (_fullGrid, _trendChart, _pages[1]) = BuildHistoryPage();
        (_lblDetailHeader, _lblDetailNotes, _picSnapshot, _pages[2]) = BuildDetailPage();
        _pages[3] = BuildExportPage();
        (_usersGrid, _pages[4]) = BuildUsersPage();

        foreach (var page in _pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            contentHost.Controls.Add(page);
        }

        SwitchPage(0);
        RefreshRecordsUi();

        Shown += (_, _) => StartCameraPipeline();
        FormClosing += (_, _) => StopCameraPipeline();
    }

    private Panel BuildSidebar()
    {
        var sidebar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(11, 19, 36),
            Padding = new Padding(14, 18, 14, 14)
        };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var lblBrand = new Label
        {
            Text = "AKILLI DURUŞ",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.FromArgb(248, 250, 252),
            Location = new Point(16, 18),
            AutoSize = true
        };
        var lblSub = new Label
        {
            Text = "Yapay Zeka Analiz Sistemi",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(16, 44),
            AutoSize = true
        };
        sidebar.Controls.Add(lblBrand);
        sidebar.Controls.Add(lblSub);

        string[] navTitles = ["Canlı Analiz", "Geçmiş Kayıtlar", "Sonuç Detayı", "Kayıtları Temizle / Dışa Aktar", "Kullanıcı Yönetimi"];
        int navY = 86;
        for (int i = 0; i < navTitles.Length; i++)
        {
            int idx = i;
            bool allowed = IsAdmin || idx is 0 or 2;
            var btn = new Button
            {
                Text = navTitles[i],
                Location = new Point(14, navY),
                Size = new Size(226, 42),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 6, 0),
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Visible = allowed
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.Click += (_, _) => SwitchPage(idx);
            sidebar.Controls.Add(btn);
            _navButtons.Add(btn);
            if (allowed) navY += 52;
        }

        var userCard = new Panel
        {
            Size = new Size(226, 98),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
            Location = new Point(14, sidebar.ClientSize.Height - 114),
            BackColor = Color.FromArgb(15, 23, 42)
        };
        userCard.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, userCard.Width - 1, userCard.Height - 1);
        };

        var lblActive = new Label
        {
            Text = $"Aktif: {_user.FullName}",
            ForeColor = Color.FromArgb(251, 191, 36),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Location = new Point(10, 10),
            Size = new Size(206, 20)
        };
        var lblRole = new Label
        {
            Text = $"Rol: {_user.Role}",
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 8.5f),
            Location = new Point(10, 32),
            Size = new Size(206, 18)
        };
        var btnLogout = new Button
        {
            Text = "Çıkış Yap",
            Location = new Point(10, 58),
            Size = new Size(206, 30),
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(226, 232, 240),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnLogout.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
        btnLogout.Click += (_, _) =>
        {
            StopCameraPipeline();
            LogoutRequested?.Invoke(this, EventArgs.Empty);
            Close();
        };

        userCard.Controls.AddRange([lblActive, lblRole, btnLogout]);
        sidebar.Controls.Add(userCard);

        return sidebar;
    }

    private (Label fps, Button coachBtn, Label statusPill, Label timer, Panel bar) BuildTopBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(11, 19, 36),
            Padding = new Padding(16, 10, 18, 10)
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        var lblFps = new Label
        {
            Text = "FPS: --",
            Location = new Point(16, 14),
            Size = new Size(84, 28),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(19, 30, 51),
            ForeColor = Color.FromArgb(56, 189, 248),
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
        };

        var btnCoach = new Button
        {
            Text = "Duruş Koçu: Kapalı",
            Location = new Point(110, 13),
            Size = new Size(155, 30),
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(203, 213, 225),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnCoach.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
        btnCoach.Click += (_, _) =>
        {
            _coachEnabled = !_coachEnabled;
            _badPostureSince = null;
            btnCoach.Text = _coachEnabled ? "Duruş Koçu: Açık" : "Duruş Koçu: Kapalı";
            btnCoach.BackColor = _coachEnabled ? Color.FromArgb(5, 150, 105) : Color.FromArgb(30, 41, 59);
            btnCoach.ForeColor = _coachEnabled ? Color.White : Color.FromArgb(203, 213, 225);
            if (!_coachEnabled && !_testActive && _lblStatusPill.BackColor == Color.FromArgb(185, 28, 28))
            {
                _lblStatusPill.Text = "DURUM: Hazır";
                _lblStatusPill.BackColor = Color.FromArgb(19, 30, 51);
                _lblStatusPill.ForeColor = Color.FromArgb(226, 232, 240);
            }
        };

        var lblTimer = new Label
        {
            Text = "Kalan Süre: 20 sn",
            Size = new Size(145, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(bar.Width - 160, 14),
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Color.FromArgb(248, 250, 252),
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold)
        };

        var lblStatus = new Label
        {
            Text = "DURUM: Başlatılıyor...",
            Size = new Size(290, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(bar.Width - 460, 13),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(19, 30, 51),
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };

        bar.Controls.AddRange([lblFps, btnCoach, lblStatus, lblTimer]);
        return (lblFps, btnCoach, lblStatus, lblTimer, bar);
    }

    private (PictureBox pic, Label calib, Button btnCal, Button btnStart, SkeletonCanvasPanel skel,
        Label overall, Label badge, MetricProgressRow hand, MetricProgressRow posture,
        MetricProgressRow shoulder, MetricProgressRow neck, DataGridView miniGrid, Panel page) BuildLivePage()
    {
        var page = new Panel { Padding = new Padding(14), BackColor = Color.FromArgb(7, 13, 25) };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.FromArgb(7, 13, 25)
        };
        if (IsAdmin)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        }
        else
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
        }
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(grid);

        var camCard = MakeCard();
        camCard.Margin = new Padding(0, 0, 10, 0);
        var camLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        camLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        camLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        camLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        camLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        camCard.Controls.Add(camLayout);

        var camHdr = new Panel { Dock = DockStyle.Fill };
        var lblCamTitle = new Label
        {
            Text = "Canlı Kamera Akışı",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Location = new Point(0, 4),
            AutoSize = true
        };
        var lblCalib = new Label
        {
            Text = "Kalibrasyon: Yok",
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(135, 24),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(camHdr.Width - 135, 4)
        };
        camHdr.Controls.AddRange([lblCamTitle, lblCalib]);
        camLayout.Controls.Add(camHdr, 0, 0);

        var picCam = new PictureBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(5, 10, 20),
            SizeMode = PictureBoxSizeMode.Zoom
        };
        camLayout.Controls.Add(picCam, 0, 1);

        var camBtns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 8, 0, 0) };
        camBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        camBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        camBtns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var btnCal = MakeActionButton("Kalibrasyon Yap", Color.FromArgb(30, 41, 59));
        btnCal.Margin = new Padding(0, 0, 6, 0);
        btnCal.Click += (_, _) =>
        {
            _poseEngine?.StartCalibration();
            _lblStatusPill.Text = "DURUM: Kalibrasyon Alınıyor...";
        };

        var btnStart = MakeActionButton("Testi Başlat", Color.FromArgb(37, 99, 235));
        btnStart.Margin = new Padding(6, 0, 0, 0);
        btnStart.Click += (_, _) => ToggleTest();

        camBtns.Controls.Add(btnCal, 0, 0);
        camBtns.Controls.Add(btnStart, 1, 0);
        camLayout.Controls.Add(camBtns, 0, 2);

        var midCard = MakeCard();
        midCard.Margin = new Padding(0, 0, 10, 0);
        var midLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 7, ColumnCount = 1 };
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        midLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        midLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        midCard.Controls.Add(midLayout);

        var lblMidTitle = new Label
        {
            Text = "İskelet & Duruş Analizi",
            UseMnemonic = false,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Dock = DockStyle.Fill
        };
        midLayout.Controls.Add(lblMidTitle, 0, 0);

        var skel = new SkeletonCanvasPanel { Dock = DockStyle.Fill };
        midLayout.Controls.Add(skel, 0, 1);

        var scoreHdr = new Panel { Dock = DockStyle.Fill };
        var lblDd = new Label { Text = "Duruş Durumu", ForeColor = Color.FromArgb(148, 163, 184), Font = new Font("Segoe UI", 9f, FontStyle.Bold), Location = new Point(0, 4), AutoSize = true };
        var lblScore = new Label
        {
            Text = "Puan: --",
            ForeColor = Color.FromArgb(56, 189, 248),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(90, 20),
            Location = new Point(scoreHdr.Width - 90, 3)
        };
        scoreHdr.Controls.AddRange([lblDd, lblScore]);
        midLayout.Controls.Add(scoreHdr, 0, 2);

        var lblBadge = new Label
        {
            Text = "Kişi Bekleniyor",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 6)
        };
        midLayout.Controls.Add(lblBadge, 0, 3);

        var mHand = new MetricProgressRow("El Seviyesi") { Dock = DockStyle.Fill };
        var mPosture = new MetricProgressRow("Duruş Seviyesi") { Dock = DockStyle.Fill };
        var mShoulder = new MetricProgressRow("Omuz Seviyesi") { Dock = DockStyle.Fill };
        var mNeck = new MetricProgressRow("Boyun Eğimi") { Dock = DockStyle.Fill };

        midLayout.Controls.Add(mHand, 0, 4);
        midLayout.Controls.Add(mPosture, 0, 5);

        var bottomMetrics = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        bottomMetrics.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        bottomMetrics.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        bottomMetrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottomMetrics.Controls.Add(mShoulder, 0, 0);
        bottomMetrics.Controls.Add(mNeck, 0, 1);
        midLayout.Controls.Add(bottomMetrics, 0, 6);

        var recCard = MakeCard();
        var recLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        recLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        recLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        recLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recCard.Controls.Add(recLayout);

        var lblRecTitle = new Label
        {
            Text = "Geçmiş Test Kayıtları",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Dock = DockStyle.Fill
        };
        recLayout.Controls.Add(lblRecTitle, 0, 0);

        var miniGrid = CreateStyledGrid(["Ad Soyad", "Tarih / Saat", "Puan", "Durum"]);
        miniGrid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && miniGrid.Rows[e.RowIndex].Tag is TestRecord rec)
                _selectedRecord = rec;
        };
        recLayout.Controls.Add(miniGrid, 0, 1);

        recCard.Visible = IsAdmin;
        grid.Controls.Add(camCard, 0, 0);
        grid.Controls.Add(midCard, 1, 0);
        grid.Controls.Add(recCard, 2, 0);

        return (picCam, lblCalib, btnCal, btnStart, skel, lblScore, lblBadge,
            mHand, mPosture, mShoulder, mNeck, miniGrid, page);
    }

    private (DataGridView fullGrid, TrendChartPanel chart, Panel page) BuildHistoryPage()
    {
        var page = new Panel { Padding = new Padding(20), BackColor = Color.FromArgb(7, 13, 25) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 210));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.Controls.Add(layout);

        var hdr = new Panel { Dock = DockStyle.Fill };
        var title = new Label
        {
            Text = "Tüm Geçmiş Test Kayıtları",
            Font = new Font("Segoe UI", 14f, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(0, 6),
            AutoSize = true
        };
        var btnDel = MakeActionButton("Seçili Kaydı Sil", Color.FromArgb(153, 27, 27));
        btnDel.Size = new Size(145, 36);
        btnDel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnDel.Location = new Point(hdr.Width - 145, 4);
        btnDel.Click += (_, _) => DeleteSelectedRecord();

        var btnDet = MakeActionButton("Detayı Gör", Color.FromArgb(37, 99, 235));
        btnDet.Size = new Size(125, 36);
        btnDet.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnDet.Location = new Point(hdr.Width - 280, 4);
        btnDet.Click += (_, _) => OpenSelectedDetail();

        hdr.Controls.AddRange([title, btnDet, btnDel]);
        layout.Controls.Add(hdr, 0, 0);

        var chart = new TrendChartPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        layout.Controls.Add(chart, 0, 1);

        var fullGrid = CreateStyledGrid(["ID", "Ad Soyad", "Tarih / Saat", "Süre", "Puan", "Durum", "Boyun°", "Omuz°"]);
        fullGrid.CellDoubleClick += (_, _) => OpenSelectedDetail();
        layout.Controls.Add(fullGrid, 0, 2);

        return (fullGrid, chart, page);
    }

    private (Label header, Label notes, PictureBox snapshot, Panel page) BuildDetailPage()
    {
        var page = new Panel { Padding = new Padding(20), BackColor = Color.FromArgb(7, 13, 25) };
        var title = new Label
        {
            Text = "Sonuç Detayı ve Ergonomik Değerlendirme",
            Font = new Font("Segoe UI", 14f, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(20, 16),
            AutoSize = true
        };
        page.Controls.Add(title);

        var card = MakeCard();
        card.Dock = DockStyle.None;
        card.Location = new Point(20, 60);
        card.Size = new Size(1040, 500);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Padding = new Padding(20);
        page.Controls.Add(card);

        var lblHeader = new Label
        {
            Text = "Henüz seçili bir test kaydı yok.",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.FromArgb(56, 189, 248),
            Location = new Point(20, 18),
            Size = new Size(980, 28)
        };
        card.Controls.Add(lblHeader);

        (string Key, string Label)[] fields =
        [
            ("overall", "Genel Puan"),
            ("status", "Duruş Durumu"),
            ("neck", "Boyun Puanı / Açısı"),
            ("shoulder", "Omuz Puanı / Açısı"),
            ("posture", "Gövde Puanı / Açısı"),
            ("hand", "El Seviyesi Puanı")
        ];

        for (int i = 0; i < fields.Length; i++)
        {
            int col = i % 2;
            int row = i / 2;
            var box = new Panel
            {
                Location = new Point(20 + col * 290, 62 + row * 88),
                Size = new Size(276, 76),
                BackColor = Color.FromArgb(11, 19, 36)
            };
            box.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
                e.Graphics.DrawRectangle(pen, 0, 0, box.Width - 1, box.Height - 1);
            };
            var k = new Label { Text = fields[i].Label, ForeColor = Color.FromArgb(148, 163, 184), Location = new Point(12, 10), AutoSize = true };
            var v = new Label { Text = "--", ForeColor = Color.White, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Location = new Point(12, 36), Size = new Size(250, 28) };
            box.Controls.AddRange([k, v]);
            _detailCards[fields[i].Key] = v;
            card.Controls.Add(box);
        }

        var lblRec = new Label
        {
            Text = "Öneriler ve Notlar",
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(203, 213, 225),
            Location = new Point(20, 336),
            AutoSize = true
        };
        var lblNotes = new Label
        {
            Text = "Bir test tamamlandığında veya Geçmiş Kayıtlar sekmesinden bir kayıt seçildiğinde detaylı ergonomik öneriler burada görüntülenir.",
            Location = new Point(20, 364),
            Size = new Size(566, 112),
            BackColor = Color.FromArgb(11, 19, 36),
            ForeColor = Color.FromArgb(203, 213, 225),
            Padding = new Padding(14)
        };

        var lblSnapTitle = new Label
        {
            Text = "Test Anı İskelet Kanıtı (En Düşük Duruş Anı)",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            ForeColor = Color.FromArgb(203, 213, 225),
            Location = new Point(610, 62),
            AutoSize = true
        };
        var picSnap = new PictureBox
        {
            Location = new Point(610, 90),
            Size = new Size(406, 386),
            BackColor = Color.FromArgb(5, 10, 20),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle
        };

        card.Controls.AddRange([lblRec, lblNotes, lblSnapTitle, picSnap]);

        return (lblHeader, lblNotes, picSnap, page);
    }

    private (DataGridView usersGrid, Panel page) BuildUsersPage()
    {
        var page = new Panel { Padding = new Padding(20), BackColor = Color.FromArgb(7, 13, 25) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.Controls.Add(layout);

        var hdr = new Panel { Dock = DockStyle.Fill };
        var title = new Label
        {
            Text = "Kullanıcı Yönetimi (Admin)",
            Font = new Font("Segoe UI", 14f, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(0, 6),
            AutoSize = true
        };

        var btnDelUser = MakeActionButton("Kullanıcıyı Sil", Color.FromArgb(153, 27, 27));
        btnDelUser.Size = new Size(135, 36);
        btnDelUser.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnDelUser.Location = new Point(hdr.Width - 135, 4);
        btnDelUser.Click += (_, _) => DeleteSelectedUser();

        var btnResetPw = MakeActionButton("Şifre Sıfırla", Color.FromArgb(180, 83, 9));
        btnResetPw.Size = new Size(125, 36);
        btnResetPw.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnResetPw.Location = new Point(hdr.Width - 270, 4);
        btnResetPw.Click += (_, _) => ResetSelectedUserPassword();

        var btnToggleRole = MakeActionButton("Rol Değiştir", Color.FromArgb(37, 99, 235));
        btnToggleRole.Size = new Size(125, 36);
        btnToggleRole.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnToggleRole.Location = new Point(hdr.Width - 405, 4);
        btnToggleRole.Click += (_, _) => ToggleSelectedUserRole();

        hdr.Controls.AddRange([title, btnToggleRole, btnResetPw, btnDelUser]);
        layout.Controls.Add(hdr, 0, 0);

        var usersGrid = CreateStyledGrid(["ID", "Ad Soyad", "E-Posta", "Rol", "Kayıt Tarihi"]);
        layout.Controls.Add(usersGrid, 0, 1);

        return (usersGrid, page);
    }

    private Panel BuildExportPage()
    {
        var page = new Panel { Padding = new Padding(24), BackColor = Color.FromArgb(7, 13, 25) };
        var title = new Label
        {
            Text = "Raporlama, Dışa Aktarma ve Kayıt Yönetimi",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(24, 18),
            AutoSize = true
        };
        page.Controls.Add(title);

        (string Title, Action<Label> Assign)[] statDefs =
        [
            ("Toplam Test Kaydı", lbl => _lblStatTotal = lbl),
            ("Ortalama Puan", lbl => _lblStatAvg = lbl),
            ("En Yüksek Puan", lbl => _lblStatBest = lbl)
        ];
        for (int i = 0; i < statDefs.Length; i++)
        {
            var statBox = new Panel
            {
                Location = new Point(24 + i * 244, 62),
                Size = new Size(228, 86),
                BackColor = Color.FromArgb(15, 23, 42)
            };
            statBox.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
                e.Graphics.DrawRectangle(pen, 0, 0, statBox.Width - 1, statBox.Height - 1);
            };
            var k = new Label
            {
                Text = statDefs[i].Title,
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 9f),
                Location = new Point(16, 14),
                AutoSize = true
            };
            var v = new Label
            {
                Text = "0",
                ForeColor = Color.FromArgb(56, 189, 248),
                Font = new Font("Segoe UI", 18f, FontStyle.Bold),
                Location = new Point(14, 40),
                Size = new Size(200, 34)
            };
            statDefs[i].Assign(v);
            statBox.Controls.AddRange([k, v]);
            page.Controls.Add(statBox);
        }

        var exportCard = MakeCard();
        exportCard.Dock = DockStyle.None;
        exportCard.Location = new Point(24, 168);
        exportCard.Size = new Size(716, 244);
        exportCard.Padding = new Padding(22);

        var lblExpTitle = new Label
        {
            Text = "Dışa Aktarma Seçenekleri",
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(22, 18),
            AutoSize = true
        };
        var lblExpDesc = new Label
        {
            Text = "Test geçmişinizi Excel uyumlu CSV, yapılandırılmış JSON veya tarayıcıda PDF olarak yazdırılabilir HTML raporu biçiminde dışa aktarın.",
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(22, 46),
            Size = new Size(670, 36)
        };

        var btnCsv = MakeActionButton("CSV Olarak İndir (Excel)", Color.FromArgb(5, 150, 105));
        btnCsv.Dock = DockStyle.None;
        btnCsv.Location = new Point(22, 98);
        btnCsv.Size = new Size(212, 46);
        btnCsv.Click += (_, _) => ExportCsv();

        var btnJson = MakeActionButton("JSON Raporu İndir", Color.FromArgb(37, 99, 235));
        btnJson.Dock = DockStyle.None;
        btnJson.Location = new Point(252, 98);
        btnJson.Size = new Size(212, 46);
        btnJson.Click += (_, _) => ExportJson();

        var btnHtml = MakeActionButton("HTML / PDF Raporu", Color.FromArgb(14, 116, 144));
        btnHtml.Dock = DockStyle.None;
        btnHtml.Location = new Point(482, 98);
        btnHtml.Size = new Size(212, 46);
        btnHtml.Click += (_, _) => ExportHtml();

        var btnClear = MakeActionButton("Tüm Test Kayıtlarını ve Kanıt Fotoğraflarını Temizle", Color.FromArgb(153, 27, 27));
        btnClear.Dock = DockStyle.None;
        btnClear.Location = new Point(22, 168);
        btnClear.Size = new Size(672, 46);
        btnClear.Click += (_, _) => ClearAllRecords();

        exportCard.Controls.AddRange([lblExpTitle, lblExpDesc, btnCsv, btnJson, btnHtml, btnClear]);
        page.Controls.Add(exportCard);
        return page;
    }

    private static Panel MakeCard()
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(15, 23, 42),
            Padding = new Padding(14)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }

    private static Button MakeActionButton(string text, Color bg)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = bg,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private static DataGridView CreateStyledGrid(string[] columns)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            BackgroundColor = Color.FromArgb(11, 19, 36),
            BorderStyle = BorderStyle.None,
            GridColor = Color.FromArgb(30, 41, 59),
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EnableHeadersVisualStyles = false
        };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(19, 30, 51);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(148, 163, 184);
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        grid.ColumnHeadersHeight = 34;

        grid.DefaultCellStyle.BackColor = Color.FromArgb(11, 19, 36);
        grid.DefaultCellStyle.ForeColor = Color.FromArgb(226, 232, 240);
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(30, 58, 138);
        grid.DefaultCellStyle.SelectionForeColor = Color.White;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
        grid.RowTemplate.Height = 32;

        foreach (var col in columns)
            grid.Columns.Add(col, col);

        return grid;
    }

    private void SwitchPage(int index)
    {
        if (!IsAdmin && index is 1 or 3 or 4)
            index = 0;

        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].Visible = i == index;
            bool active = i == index;
            _navButtons[i].BackColor = active ? Color.FromArgb(29, 78, 216) : Color.FromArgb(19, 30, 51);
            _navButtons[i].ForeColor = active ? Color.White : Color.FromArgb(203, 213, 225);
            _navButtons[i].FlatAppearance.BorderColor = active ? Color.FromArgb(59, 130, 246) : Color.FromArgb(30, 41, 59);
        }
        if (index == 2)
            RenderDetailPage();
        else if (index == 4)
            RefreshUsersUi();
    }

    private void StartCameraPipeline()
    {
        _camCts = new CancellationTokenSource();
        var token = _camCts.Token;
        int camIdx = CameraIndex;

        _camTask = Task.Run(() =>
        {
            try
            {
                SafeUi(() => _lblStatusPill.Text = "DURUM: YOLO Yükleniyor...");
                _poseEngine ??= new YoloPoseEngine();

                SafeUi(() => _lblStatusPill.Text = "DURUM: Kamera Başlatılıyor...");
                using var cap = new VideoCapture(camIdx, VideoCaptureAPIs.DSHOW);
                if (!cap.IsOpened())
                    cap.Open(camIdx);

                if (!cap.IsOpened())
                {
                    SafeUi(() => _lblStatusPill.Text = "DURUM: Kamera Bulunamadı");
                    return;
                }

                cap.Set(VideoCaptureProperties.FrameWidth, 640);
                cap.Set(VideoCaptureProperties.FrameHeight, 480);
                SafeUi(() => _lblStatusPill.Text = "DURUM: Hazır");

                using var frame = new Mat();
                int count = 0;
                var sw = Stopwatch.StartNew();

                while (!token.IsCancellationRequested)
                {
                    if (!cap.Read(frame) || frame.Empty())
                    {
                        Thread.Sleep(25);
                        continue;
                    }

                    Cv2.Flip(frame, frame, FlipMode.Y);
                    var (annotated, metrics) = _poseEngine.AnalyzeFrame(frame);
                    var bmp = BitmapConverter.ToBitmap(annotated);
                    annotated.Dispose();

                    SafeUi(() => ApplyFrame(bmp, metrics));

                    count++;
                    if (sw.ElapsedMilliseconds >= 1000)
                    {
                        double fps = count * 1000.0 / sw.ElapsedMilliseconds;
                        SafeUi(() => _lblFps.Text = $"FPS: {fps:0.0}");
                        count = 0;
                        sw.Restart();
                    }
                }
            }
            catch (Exception ex)
            {
                SafeUi(() => _lblStatusPill.Text = $"DURUM: Hata ({ex.Message})");
            }
        }, token);
    }

    private void StopCameraPipeline()
    {
        try
        {
            _camCts?.Cancel();
            _camTask?.Wait(1500);
        }
        catch {  }
        finally
        {
            _camCts?.Dispose();
            _camCts = null;
            _camTask = null;
        }
    }

    private void SafeUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(action); } catch {  }
    }

    private void ApplyFrame(Bitmap bmp, PostureMetrics metrics)
    {
        var old = _picCamera.Image;
        _picCamera.Image = bmp;
        old?.Dispose();

        if (_poseEngine is { IsCalibrating: true })
        {
            _lblCalibBadge.Text = "Kalibre Ediliyor...";
            _lblCalibBadge.BackColor = Color.FromArgb(30, 58, 138);
            _lblCalibBadge.ForeColor = Color.FromArgb(147, 197, 253);
        }
        else if (metrics.Calibrated)
        {
            _lblCalibBadge.Text = "Kalibre Edildi ✓";
            _lblCalibBadge.BackColor = Color.FromArgb(6, 78, 59);
            _lblCalibBadge.ForeColor = Color.FromArgb(52, 211, 153);
        }

        if (metrics.Detected)
        {
            _skeletonCanvas.UpdatePose(metrics.KeypointsNorm);
            _lblOverallScore.Text = $"Puan: {metrics.OverallScore}";

            var (bg, fg, prefix) = metrics.StatusLevel switch
            {
                "good" => (Color.FromArgb(5, 150, 105), Color.White, "✓ "),
                "warning" => (Color.FromArgb(180, 83, 9), Color.FromArgb(254, 243, 199), "⚠ "),
                _ => (Color.FromArgb(185, 28, 28), Color.FromArgb(254, 226, 226), "✕ ")
            };
            _lblPostureBadge.Text = prefix + metrics.StatusLabel;
            _lblPostureBadge.BackColor = bg;
            _lblPostureBadge.ForeColor = fg;

            _metricHand.UpdateMetric(metrics.HandText, metrics.HandScore);
            _metricPosture.UpdateMetric(metrics.PostureText, metrics.PostureScore);
            _metricShoulder.UpdateMetric(metrics.ShoulderText, metrics.ShoulderScore);
            _metricNeck.UpdateMetric(metrics.NeckText, metrics.NeckScore);

            if (_testActive)
            {
                _testSamples.Add(metrics);
                if (metrics.OverallScore < _worstTestScore)
                {
                    _worstTestScore = metrics.OverallScore;
                    _worstTestBitmap?.Dispose();
                    _worstTestBitmap = (Bitmap)bmp.Clone();
                }
            }

            if (_coachEnabled)
            {
                if (metrics.OverallScore < 70)
                {
                    _badPostureSince ??= DateTime.Now;
                    if ((DateTime.Now - _badPostureSince.Value).TotalSeconds >= 3 &&
                        (DateTime.Now - _lastCoachAlert).TotalSeconds >= 10)
                    {
                        _lastCoachAlert = DateTime.Now;
                        SystemSounds.Exclamation.Play();
                        Task.Run(() =>
                        {
                            try
                            {
                                Console.Beep(880, 150);
                                Console.Beep(1100, 220);
                            }
                            catch { }
                        });
                        _lblStatusPill.Text = "⚠ DURUŞ KOÇU: Sırtınızı dikleştirin!";
                        _lblStatusPill.BackColor = Color.FromArgb(185, 28, 28);
                        _lblStatusPill.ForeColor = Color.White;
                        _trayIcon.ShowBalloonTip(4000, "Akıllı Duruş Koçu",
                            "Duruşunuz bozuldu! Lütfen sırtınızı dikleştirip ekranı göz hizasına alın.",
                            ToolTipIcon.Warning);
                    }
                }
                else
                {
                    _badPostureSince = null;
                    if (!_testActive && _lblStatusPill.BackColor == Color.FromArgb(185, 28, 28))
                    {
                        _lblStatusPill.Text = "DURUM: Hazır";
                        _lblStatusPill.BackColor = Color.FromArgb(19, 30, 51);
                        _lblStatusPill.ForeColor = Color.FromArgb(226, 232, 240);
                    }
                }
            }
        }
        else
        {
            _badPostureSince = null;
            if (!_testActive && _lblStatusPill.BackColor == Color.FromArgb(185, 28, 28))
            {
                _lblStatusPill.Text = "DURUM: Hazır";
                _lblStatusPill.BackColor = Color.FromArgb(19, 30, 51);
                _lblStatusPill.ForeColor = Color.FromArgb(226, 232, 240);
            }
            _skeletonCanvas.ClearPose();
            _lblOverallScore.Text = "Puan: --";
            _lblPostureBadge.Text = metrics.StatusLabel;
            _lblPostureBadge.BackColor = Color.FromArgb(30, 41, 59);
            _lblPostureBadge.ForeColor = Color.FromArgb(148, 163, 184);
        }
    }

    private void ToggleTest()
    {
        if (_testActive)
        {
            StopTest(save: false);
            return;
        }

        _testSamples.Clear();
        _worstTestBitmap?.Dispose();
        _worstTestBitmap = null;
        _worstTestScore = 101;
        _remainingSec = _testDuration;
        _testActive = true;
        _btnStartTest.Text = "Testi Durdur";
        _btnStartTest.BackColor = Color.FromArgb(185, 28, 28);
        _lblStatusPill.Text = "DURUM: Test Sürüyor";
        _lblTimer.Text = $"Kalan Süre: {_remainingSec} sn";
        _countdownTimer.Start();
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        _remainingSec--;
        _lblTimer.Text = $"Kalan Süre: {Math.Max(0, _remainingSec)} sn";
        if (_remainingSec <= 0)
            StopTest(save: true);
    }

    private void StopTest(bool save)
    {
        _countdownTimer.Stop();
        _testActive = false;
        _btnStartTest.Text = "Testi Başlat";
        _btnStartTest.BackColor = Color.FromArgb(37, 99, 235);
        _lblStatusPill.Text = "DURUM: Hazır";
        _lblTimer.Text = $"Kalan Süre: {_testDuration} sn";

        if (!save) return;
        if (_testSamples.Count == 0)
        {
            MessageBox.Show("Test süresince geçerli bir duruş algılanamadı. Lütfen kameranın karşısına geçin.",
                "Veri Yetersiz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int overall = (int)Math.Round(_testSamples.Average(s => s.OverallScore));
        int neckS = (int)Math.Round(_testSamples.Average(s => s.NeckScore));
        int shoulderS = (int)Math.Round(_testSamples.Average(s => s.ShoulderScore));
        int postureS = (int)Math.Round(_testSamples.Average(s => s.PostureScore));
        int handS = (int)Math.Round(_testSamples.Average(s => s.HandScore));
        double avgNeck = _testSamples.Average(s => s.NeckAngle);
        double avgShoulder = _testSamples.Average(s => s.ShoulderAngle);
        double avgSpine = _testSamples.Average(s => s.SpineAngle);
        bool cal = _testSamples.Any(s => s.Calibrated);

        string status = overall >= 80 ? "İyi, Dik Duruş" : overall >= 55 ? "Dikkat Edilmeli" : "Kötü Duruş";
        string notes = GenerateNotes(neckS, shoulderS, postureS, handS);

        string snapshotPath = "";
        if (_worstTestBitmap is not null)
        {
            var snapDir = Path.Combine(AppContext.BaseDirectory, "Data", "Snapshots");
            Directory.CreateDirectory(snapDir);
            snapshotPath = Path.Combine(snapDir, $"test_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");
            _worstTestBitmap.Save(snapshotPath, System.Drawing.Imaging.ImageFormat.Jpeg);
            _worstTestBitmap.Dispose();
            _worstTestBitmap = null;
        }

        _selectedRecord = _db.SaveRecord(_user, _testDuration, overall, status,
            neckS, shoulderS, postureS, handS, avgNeck, avgShoulder, avgSpine, cal, notes, snapshotPath);
        RefreshRecordsUi();

        MessageBox.Show($"Test kaydedildi!\n\nGenel Puan: {overall} / 100\nDurum: {status}",
            "Test Tamamlandı", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string GenerateNotes(int neckS, int shoulderS, int postureS, int handS)
    {
        var tips = new List<string>();
        if (neckS < 80) tips.Add("• Boyun eğimi yüksek: Ekranınızı göz hizasına yükseltin.");
        if (shoulderS < 80) tips.Add("• Omuz dengesizliği tespit edildi: Omuzlarınızı eşit ve gevşek tutun.");
        if (postureS < 80) tips.Add("• Gövde duruşu eğik: Bel desteği ile sırtınızı dik konumda tutun.");
        if (handS < 70) tips.Add("• El/kol seviyesi yüksek: Klavye ve farenizi dirsekleriniz 90° olacak şekilde konumlandırın.");
        if (tips.Count == 0) tips.Add("• Harika! Tüm ergonomik açılar ideal aralıkta.");
        return string.Join(Environment.NewLine, tips);
    }

    private void RefreshRecordsUi()
    {
        if (!IsAdmin)
        {
            _miniGrid.Rows.Clear();
            _fullGrid.Rows.Clear();
            _trendChart.SetRecords([]);
            _lblStatTotal.Text = "0";
            _lblStatAvg.Text = "--";
            _lblStatBest.Text = "--";
            return;
        }

        var records = _db.GetRecords(_user);
        _selectedRecord ??= records.FirstOrDefault();
        _trendChart.SetRecords(records);

        _miniGrid.Rows.Clear();
        foreach (var rec in records.Take(15))
        {
            int idx = _miniGrid.Rows.Add(rec.FullName, rec.CreatedAt, rec.OverallScore, rec.StatusLabel);
            _miniGrid.Rows[idx].Tag = rec;
            Color c = ScoreColor(rec.OverallScore);
            _miniGrid.Rows[idx].Cells[2].Style.ForeColor = c;
            _miniGrid.Rows[idx].Cells[3].Style.ForeColor = c;
        }

        _fullGrid.Rows.Clear();
        foreach (var rec in records)
        {
            int idx = _fullGrid.Rows.Add(rec.Id, rec.FullName, rec.CreatedAt, $"{rec.DurationSec} sn",
                rec.OverallScore, rec.StatusLabel, $"{rec.AvgNeckAngle:0.0}°", $"{rec.AvgShoulderAngle:0.0}°");
            _fullGrid.Rows[idx].Tag = rec;
            Color c = ScoreColor(rec.OverallScore);
            _fullGrid.Rows[idx].Cells[4].Style.ForeColor = c;
            _fullGrid.Rows[idx].Cells[5].Style.ForeColor = c;
        }

        _lblStatTotal.Text = records.Count.ToString();
        _lblStatAvg.Text = records.Count > 0 ? $"{records.Average(r => r.OverallScore):0.0}" : "--";
        _lblStatBest.Text = records.Count > 0 ? $"{records.Max(r => r.OverallScore)}" : "--";
    }

    private static Color ScoreColor(int score) =>
        score >= 80 ? Color.FromArgb(52, 211, 153) :
        score >= 55 ? Color.FromArgb(251, 191, 36) :
        Color.FromArgb(248, 113, 113);

    private void OpenSelectedDetail()
    {
        if (_fullGrid.CurrentRow?.Tag is TestRecord rec)
            _selectedRecord = rec;
        SwitchPage(2);
    }

    private void RenderDetailPage()
    {
        if (_selectedRecord is null)
        {
            _lblDetailHeader.Text = "Henüz seçili bir test kaydı yok.";
            return;
        }
        var r = _selectedRecord;
        _lblDetailHeader.Text = $"Kayıt #{r.Id} — {r.FullName}  |  {r.CreatedAt}  |  Süre: {r.DurationSec} sn";
        _detailCards["overall"].Text = $"{r.OverallScore} / 100";
        _detailCards["status"].Text = r.StatusLabel;
        _detailCards["neck"].Text = $"{r.NeckScore} ({r.AvgNeckAngle:0.0}°)";
        _detailCards["shoulder"].Text = $"{r.ShoulderScore} ({r.AvgShoulderAngle:0.0}°)";
        _detailCards["posture"].Text = $"{r.PostureScore} ({r.AvgSpineAngle:0.0}°)";
        _detailCards["hand"].Text = $"{r.HandScore} / 100";
        _lblDetailNotes.Text = string.IsNullOrWhiteSpace(r.Notes) ? "Not bulunmuyor." : r.Notes;

        var oldSnap = _picSnapshot.Image;
        if (!string.IsNullOrWhiteSpace(r.SnapshotPath) && File.Exists(r.SnapshotPath))
        {
            using var fs = new FileStream(r.SnapshotPath, FileMode.Open, FileAccess.Read);
            _picSnapshot.Image = Image.FromStream(fs);
        }
        else
        {
            _picSnapshot.Image = null;
        }
        oldSnap?.Dispose();
    }

    private void RefreshUsersUi()
    {
        if (!IsAdmin) return;
        _usersGrid.Rows.Clear();
        foreach (var u in _db.GetAllUsers())
        {
            int idx = _usersGrid.Rows.Add(u.Id, u.FullName, u.Email, u.Role, u.CreatedAt);
            _usersGrid.Rows[idx].Tag = u;
            _usersGrid.Rows[idx].Cells[3].Style.ForeColor =
                string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase)
                    ? Color.FromArgb(56, 189, 248)
                    : Color.FromArgb(203, 213, 225);
        }
    }

    private void ToggleSelectedUserRole()
    {
        if (!IsAdmin || _usersGrid.CurrentRow?.Tag is not UserAccount target) return;
        if (target.Id == _user.Id)
        {
            MessageBox.Show("Kendi aktif Admin rolünüzü değiştiremezsiniz.", "Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string nextRole = string.Equals(target.Role, "Admin", StringComparison.OrdinalIgnoreCase) ? "Kullanıcı" : "Admin";
        _db.UpdateUserRole(target.Id, nextRole);
        RefreshUsersUi();
    }

    private void ResetSelectedUserPassword()
    {
        if (!IsAdmin || _usersGrid.CurrentRow?.Tag is not UserAccount target) return;
        using var dlg = new Form
        {
            Text = $"Şifre Sıfırla — {target.FullName}",
            Size = new Size(360, 170),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Color.FromArgb(15, 23, 42),
            ForeColor = Color.White,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var txt = new TextBox
        {
            Location = new Point(20, 24),
            Size = new Size(300, 28),
            BackColor = Color.FromArgb(11, 19, 36),
            ForeColor = Color.White,
            PlaceholderText = "Yeni şifre (en az 4 karakter)",
            UseSystemPasswordChar = true
        };
        var btnOk = MakeActionButton("Kaydet", Color.FromArgb(37, 99, 235));
        btnOk.Dock = DockStyle.None;
        btnOk.Location = new Point(20, 72);
        btnOk.Size = new Size(300, 36);
        btnOk.Click += (_, _) =>
        {
            if (txt.Text.Length < 4)
            {
                MessageBox.Show("Şifre en az 4 karakter olmalıdır.", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _db.ResetUserPassword(target.Id, txt.Text);
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        dlg.Controls.AddRange([txt, btnOk]);
        if (dlg.ShowDialog(this) == DialogResult.OK)
            MessageBox.Show($"{target.FullName} kullanıcısının şifresi güncellendi.", "Başarılı", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void DeleteSelectedUser()
    {
        if (!IsAdmin || _usersGrid.CurrentRow?.Tag is not UserAccount target) return;
        if (target.Id == _user.Id)
        {
            MessageBox.Show("Aktif oturumdaki kendi hesabınızı silemezsiniz.", "Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show($"{target.FullName} ({target.Email}) kullanıcısını ve tüm test kayıtlarını silmek istediğinize emin misiniz?",
            "Kullanıcıyı Sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        {
            _db.DeleteUser(target.Id);
            RefreshUsersUi();
            RefreshRecordsUi();
        }
    }

    private void DeleteSelectedRecord()
    {
        if (!IsAdmin)
        {
            MessageBox.Show("Bu işlem için Admin yetkisi gereklidir.", "Yetki Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_fullGrid.CurrentRow?.Tag is not TestRecord rec)
        {
            MessageBox.Show("Lütfen silmek için tablodan bir kayıt seçin.", "Seçim Yok", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _db.DeleteRecord(rec.Id);
        if (_selectedRecord?.Id == rec.Id) _selectedRecord = null;
        RefreshRecordsUi();
    }

    private void ExportCsv()
    {
        if (!IsAdmin)
        {
            MessageBox.Show("Dosya indirme işlemi yalnızca Admin yetkisine açıktır.", "Yetki Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var sfd = new SaveFileDialog
        {
            Filter = "CSV Dosyaları (*.csv)|*.csv",
            FileName = "durus_kayitlari.csv"
        };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        int count = _db.ExportCsv(sfd.FileName, _user);
        MessageBox.Show($"{count} adet kayıt CSV olarak dışa aktarıldı:\n{sfd.FileName}", "Dışa Aktarma", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportJson()
    {
        if (!IsAdmin)
        {
            MessageBox.Show("Dosya indirme işlemi yalnızca Admin yetkisine açıktır.", "Yetki Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var sfd = new SaveFileDialog
        {
            Filter = "JSON Dosyaları (*.json)|*.json",
            FileName = "durus_raporu.json"
        };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        int count = _db.ExportJson(sfd.FileName, _user);
        MessageBox.Show($"{count} adet kayıt JSON olarak dışa aktarıldı:\n{sfd.FileName}", "Dışa Aktarma", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportHtml()
    {
        if (!IsAdmin)
        {
            MessageBox.Show("Dosya indirme işlemi yalnızca Admin yetkisine açıktır.", "Yetki Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var sfd = new SaveFileDialog
        {
            Filter = "HTML Raporu (*.html)|*.html",
            FileName = "durus_raporu.html"
        };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        int count = _db.ExportHtmlReport(sfd.FileName, _user);
        MessageBox.Show($"{count} adet kayıt HTML raporu olarak dışa aktarıldı:\n{sfd.FileName}\n\nTarayıcıda açıp Ctrl+P ile PDF olarak kaydedebilirsiniz.",
            "Rapor Hazır", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ClearAllRecords()
    {
        if (!IsAdmin)
        {
            MessageBox.Show("Bu işlem için Admin yetkisi gereklidir.", "Yetki Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show("Tüm test kayıtlarını ve kanıt fotoğraflarını kalıcı olarak silmek istediğinize emin misiniz?",
            "Kayıtları Temizle", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        {
            int deleted = _db.ClearRecords(_user);
            var snapDir = Path.Combine(AppContext.BaseDirectory, "Data", "Snapshots");
            if (Directory.Exists(snapDir))
            {
                foreach (var file in Directory.GetFiles(snapDir, "*.jpg"))
                {
                    try { File.Delete(file); } catch { }
                }
            }
            _selectedRecord = null;
            var oldSnap = _picSnapshot.Image;
            _picSnapshot.Image = null;
            oldSnap?.Dispose();
            RefreshRecordsUi();
            MessageBox.Show($"{deleted} adet kayıt ve kanıt fotoğrafları silindi.", "Temizlendi", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _countdownTimer.Dispose();
            _poseEngine?.Dispose();
            _worstTestBitmap?.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class MetricProgressRow : Panel
{
    private readonly Label _lblTitle;
    private readonly Label _lblValue;
    private readonly Panel _barTrack;
    private readonly Panel _barFill;
    private int _score;

    public MetricProgressRow(string title)
    {
        Height = 40;
        _lblTitle = new Label
        {
            Text = $"{title}:",
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Location = new Point(0, 2),
            AutoSize = true
        };
        _lblValue = new Label
        {
            Text = "Bekleniyor (0)",
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleRight,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Size = new Size(138, 18),
            Location = new Point(Width - 138, 2)
        };
        _barTrack = new Panel
        {
            Location = new Point(0, 24),
            Size = new Size(Width, 7),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Color.FromArgb(30, 41, 59)
        };
        _barFill = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(0, 7),
            BackColor = Color.FromArgb(16, 185, 129)
        };
        _barTrack.Controls.Add(_barFill);
        Controls.AddRange([_lblTitle, _lblValue, _barTrack]);
        Resize += (_, _) => _barFill.Width = (int)Math.Round(_barTrack.Width * Math.Clamp(_score, 0, 100) / 100.0);
    }

    public void UpdateMetric(string text, int score)
    {
        _score = score;
        _lblValue.Text = $"{text} ({score})";
        Color c = score >= 80 ? Color.FromArgb(16, 185, 129)
            : score >= 55 ? Color.FromArgb(245, 158, 11)
            : Color.FromArgb(239, 68, 68);
        _lblValue.ForeColor = c;
        _barFill.BackColor = c;
        _barFill.Width = (int)Math.Round(_barTrack.Width * Math.Clamp(score, 0, 100) / 100.0);
    }
}
