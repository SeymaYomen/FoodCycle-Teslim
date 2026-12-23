using DevExpress.XtraEditors;
using FoodCycle.Business.Authentication;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// UC-01 / FR-01: e-posta ve parola ile giriş (AuthenticationService). Parola alanı her denemeden sonra temizlenir; parola kaydedilmez,
/// günlüğe yazılmaz. Hatalı bilgi, bilinmeyen e-posta ve pasif hesap Business'ın verdiği mesajla gösterilir. "Parolayı göster" seçeneği
/// yazım hatalarını görmeyi sağlar ve her açılışta kapalı başlar.
/// </summary>
internal sealed class LoginForm : FoodCycleForm
{
    private readonly AppServices _services;

    public LoginForm(AppServices services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Text = "FoodCycle — Giriş";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(840, 480);

        EmailEdit = new TextEdit();
        EmailEdit.Properties.MaxLength = AuthenticationService.MaxEmailLength;
        EmailEdit.Properties.NullValuePrompt = "ornek@kurum.org";
        PasswordEdit = new TextEdit();
        PasswordEdit.Properties.UseSystemPasswordChar = true;
        PasswordEdit.Properties.NullValuePrompt = "Parolanız";
        ShowPasswordCheck = new CheckEdit { Text = "Parolayı göster" };
        ShowPasswordCheck.Properties.AutoWidth = true;
        ShowPasswordCheck.CheckedChanged += (_, _) => PasswordEdit.Properties.UseSystemPasswordChar = !ShowPasswordCheck.Checked;
        LoginButton = Ui.Button("Giriş yap", icon: Icons.Check, primary: true);
        LoginButton.Appearance.Font = Theme.Semibold(10.5f);
        LoginButton.Click += async (_, _) => await SubmitAsync();
        ErrorLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical };
        ErrorLabel.Appearance.ForeColor = Ui.ErrorColor;
        ErrorLabel.Appearance.Font = Theme.Semibold(9.5f);
        ErrorLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var title = new LabelControl { Text = "Oturum açın", AutoSizeMode = LabelAutoSizeMode.Vertical };
        title.Appearance.Font = Theme.Semibold(18f);
        title.Appearance.ForeColor = Theme.Text;
        var subtitle = new LabelControl
        {
            Text = "FoodCycle hesabınızın e-posta adresi ve parolasıyla giriş yapın. Yeni hesapları yönetici oluşturur.",
            AutoSizeMode = LabelAutoSizeMode.Vertical
        };
        IntroLabel = subtitle;
        subtitle.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        subtitle.Appearance.ForeColor = Theme.TextMuted;
        var database = new LabelControl
        {
            Text = (services.IsDemoDatabase ? "Veri tabanı: demo (sunum ve deneme için)" : "Veri tabanı: üretim")
                + (string.IsNullOrEmpty(services.DatabaseFile) ? string.Empty : "\nDosya: " + services.DatabaseFile),
            AutoSizeMode = LabelAutoSizeMode.Vertical
        };
        database.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        DatabaseLabel = database;
        database.Appearance.ForeColor = Theme.TextMuted;
        database.Appearance.Font = Theme.Regular(8.5f);

        var layout = new FormLayout();
        layout.Control.Root.Padding = new DevExpress.XtraLayout.Utils.Padding(44, 24, 44, 20);

        // Form alanları dikeyde ortalanır; kalan boşluk üstte ve altta eşit paylaşılır, veri tabanı bilgisi altta kalır.
        layout.Space();
        layout.Full(title);
        layout.Full(subtitle);
        layout.Field("E-posta", EmailEdit);
        layout.Field("Parola", PasswordEdit);
        layout.Fixed(ShowPasswordCheck, 30);
        layout.Fixed(LoginButton, 42);
        layout.Full(ErrorLabel);
        layout.Space();
        layout.Full(database);
        Controls.Add(layout.Control);
        Controls.Add(new BrandPanel { Dock = DockStyle.Left, Width = 360 });
        AcceptButton = LoginButton;
    }

    internal TextEdit EmailEdit { get; }

    internal TextEdit PasswordEdit { get; }

    /// <summary>İşaretliyken parola alanındaki metin görünür; yalnızca ekrandaki gösterimi değiştirir, parola hiçbir yere yazılmaz.</summary>
    internal CheckEdit ShowPasswordCheck { get; }

    internal SimpleButton LoginButton { get; }

    internal LabelControl ErrorLabel { get; }

    internal LabelControl IntroLabel { get; }

    /// <summary>Veri tabanı türü ve dosya yolu (salt okunur bilgi).</summary>
    internal LabelControl DatabaseLabel { get; }

    /// <summary>Başarılı girişin sonucu; pencere kapandıktan sonra ana pencereye verilir.</summary>
    internal AuthenticatedUser? AuthenticatedUser { get; private set; }

    internal async Task SubmitAsync()
    {
        var email = EmailEdit.Text;
        var password = PasswordEdit.Text;
        PasswordEdit.Text = string.Empty;
        ErrorLabel.Text = string.Empty;
        var result = await UiOperation.RunAsync(this, () => _services.Authentication.Login(email, password));
        if (result.IsSuccess)
        {
            AuthenticatedUser = result.Value;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        Ui.ShowError(ErrorLabel, ErrorTexts.Message(result.Error!));
        PasswordEdit.Focus();
    }

    /// <summary>Giriş penceresinin solundaki tanıtım bölmesi (yalnızca görünüm).</summary>
    private sealed class BrandPanel : Panel
    {
        private static readonly string[] Points =
        [
            "Bağışları ve ihtiyaçları kural tabanlı eşleştirir",
            "Gönüllü teslimatını adım adım izler",
            "Rol bazlı yetki ve değiştirilemez işlem geçmişi"
        ];

        public BrandPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var scale = DeviceDpi / 96f;
            using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                       ClientRectangle, Theme.Brand, Theme.BrandDark, System.Drawing.Drawing2D.LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(brush, ClientRectangle);
            }

            var left = (int)(36 * scale);
            Theme.DrawLogo(g, new RectangleF(left, 44 * scale, 64 * scale, 64 * scale), Color.White, Theme.Brand);
            TextRenderer.DrawText(g, "FoodCycle", Theme.Semibold(24f), new Point(left - 3, (int)(122 * scale)), Color.White, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Gıda Köprüsü", Theme.Regular(12f), new Point(left, (int)(166 * scale)), Theme.OnBrandMuted, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(
                g,
                "İhtiyaç fazlası gıdanın bağışçılardan yardım kuruluşlarına ulaştırılması",
                Theme.Regular(9.5f),
                new Rectangle(left, (int)(204 * scale), Width - 2 * left, (int)(44 * scale)),
                Color.White,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            var y = (int)(270 * scale);
            foreach (var point in Points)
            {
                using (var dot = new SolidBrush(Theme.OnBrandMuted))
                {
                    g.FillEllipse(dot, left, y + 6 * scale, 7 * scale, 7 * scale);
                }

                TextRenderer.DrawText(
                    g, point, Theme.Regular(9.5f), new Rectangle(left + (int)(18 * scale), y, Width - 2 * left - (int)(18 * scale), (int)(40 * scale)),
                    Color.White, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                y += (int)(42 * scale);
            }

            TextRenderer.DrawText(
                g, "Nesne Tabanlı Programlama dersi projesi", Theme.Regular(8.5f), new Point(left, Height - (int)(36 * scale)), Theme.OnBrandMuted,
                TextFormatFlags.NoPrefix);
        }
    }
}
