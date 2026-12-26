using AkilliDurusAnalizi.Services;

namespace AkilliDurusAnalizi.Forms;

public sealed class LoginForm : Form
{
    private readonly DatabaseService _db;
    private readonly TextBox _txtName;
    private readonly TextBox _txtEmail;
    private readonly TextBox _txtPassword;
    private readonly Label _lblFeedback;

    public UserAccount? AuthenticatedUser { get; private set; }

    public LoginForm(DatabaseService db)
    {
        _db = db;
        Text = "Akıllı Duruş Analizi — Giriş";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1020, 620);
        MinimumSize = new Size(760, 520);
        BackColor = Color.FromArgb(7, 13, 25);
        ForeColor = Color.FromArgb(226, 232, 240);
        Font = new Font("Segoe UI", 9.5f);

        var card = new Panel
        {
            Size = new Size(430, 440),
            BackColor = Color.FromArgb(15, 23, 42)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(30, 41, 59), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        void CenterCard()
        {
            card.Location = new Point(
                Math.Max(16, (ClientSize.Width - card.Width) / 2),
                Math.Max(16, (ClientSize.Height - card.Height) / 2));
        }
        Resize += (_, _) => CenterCard();
        Load += (_, _) => CenterCard();

        var lblTitle = new Label
        {
            Text = "AKILLI DURUŞ ANALİZİ",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            ForeColor = Color.FromArgb(56, 189, 248),
            Location = new Point(28, 24),
            AutoSize = true
        };

        var lblSub = new Label
        {
            Text = "Devam etmek için giriş yapın veya yeni hesap oluşturun",
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(28, 56),
            AutoSize = true
        };

        var lblName = MakeFieldLabel("Ad Soyad", 92);
        _txtName = MakeTextBox(115, "Kayıt için ad soyad (girişte isteğe bağlı)");

        var lblEmail = MakeFieldLabel("E-Posta (@ zorunlu) veya Kullanıcı Adı", 158);
        _txtEmail = MakeTextBox(181, "ornek@mail.com veya Admin");

        var lblPass = MakeFieldLabel("Şifre", 224);
        _txtPassword = MakeTextBox(247, "••••••••");
        _txtPassword.UseSystemPasswordChar = true;
        _txtPassword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                HandleLogin();
            }
        };

        var lblNote = new Label
        {
            Text = "Giriş yapmadan sistem kullanılamaz. (Varsayılan Admin: Admin@gmail.com / Admin)",
            ForeColor = Color.FromArgb(100, 116, 139),
            Font = new Font("Segoe UI", 8.2f, FontStyle.Italic),
            Location = new Point(28, 288),
            Size = new Size(374, 30)
        };

        _lblFeedback = new Label
        {
            Location = new Point(28, 322),
            Size = new Size(374, 24),
            ForeColor = Color.FromArgb(248, 113, 113),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Visible = false
        };

        var btnLogin = new Button
        {
            Text = "Giriş Yap",
            Location = new Point(28, 362),
            Size = new Size(180, 42),
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnLogin.FlatAppearance.BorderSize = 0;
        btnLogin.Click += (_, _) => HandleLogin();

        var btnRegister = new Button
        {
            Text = "Kayıt Ol",
            Location = new Point(222, 362),
            Size = new Size(180, 42),
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = Color.FromArgb(226, 232, 240),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnRegister.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
        btnRegister.Click += (_, _) => HandleRegister();

        card.Controls.AddRange([
            lblTitle, lblSub,
            lblName, _txtName,
            lblEmail, _txtEmail,
            lblPass, _txtPassword,
            lblNote, _lblFeedback,
            btnLogin, btnRegister
        ]);

        Controls.Add(card);
    }

    private static Label MakeFieldLabel(string text, int top) => new()
    {
        Text = text,
        Location = new Point(28, top),
        AutoSize = true,
        ForeColor = Color.FromArgb(203, 213, 225),
        Font = new Font("Segoe UI", 9f, FontStyle.Bold)
    };

    private static TextBox MakeTextBox(int top, string placeholder) => new()
    {
        Location = new Point(28, top),
        Size = new Size(374, 30),
        BackColor = Color.FromArgb(11, 19, 36),
        ForeColor = Color.FromArgb(241, 245, 249),
        BorderStyle = BorderStyle.FixedSingle,
        PlaceholderText = placeholder,
        Font = new Font("Segoe UI", 10f)
    };

    private void HandleLogin()
    {
        var identifier = string.IsNullOrWhiteSpace(_txtEmail.Text) ? _txtName.Text : _txtEmail.Text;
        var (ok, msg, user) = _db.Authenticate(identifier, _txtPassword.Text);
        if (!ok || user is null)
        {
            _lblFeedback.ForeColor = Color.FromArgb(248, 113, 113);
            _lblFeedback.Text = msg;
            _lblFeedback.Visible = true;
            return;
        }
        AuthenticatedUser = user;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void HandleRegister()
    {
        var (ok, msg, user) = _db.RegisterUser(_txtName.Text, _txtEmail.Text, _txtPassword.Text);
        if (!ok || user is null)
        {
            _lblFeedback.ForeColor = Color.FromArgb(248, 113, 113);
            _lblFeedback.Text = msg;
            _lblFeedback.Visible = true;
            return;
        }

        _lblFeedback.ForeColor = Color.FromArgb(52, 211, 153);
        _lblFeedback.Text = "Kayıt başarılı! Şimdi 'Giriş Yap' butonuna basarak giriş yapabilirsiniz.";
        _lblFeedback.Visible = true;
    }
}
