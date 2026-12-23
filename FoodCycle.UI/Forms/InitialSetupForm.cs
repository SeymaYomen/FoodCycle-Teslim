using DevExpress.XtraEditors;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Security;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// DD-47: üretim veri tabanında hiç kullanıcı yokken ilk yönetici hesabının oluşturulması (InitialSetupService). Kurallar Business'tadır
/// (yalnızca boş veri tabanı, tek transaction, eş zamanlı ikinci kurulum reddedilir). Bu pencere yalnızca iki parola alanının aynı olduğunu
/// denetler; asgari parola kuralı tanımlı değildir. Parola diske ve günlüğe yazılmaz.
/// </summary>
internal sealed class InitialSetupForm : FoodCycleForm
{
    /// <summary>Business üst sınırı (128 UTF-16 kod birimi, DD-43); daha uzun parola Business'ta da reddedilir.</summary>
    private const int MaxPasswordLength = PasswordPolicy.MaxUtf16Length;

    private readonly AppServices _services;

    public InitialSetupForm(AppServices services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Text = "FoodCycle — İlk kurulum";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 640);

        NameEdit = new TextEdit();
        EmailEdit = new TextEdit();
        EmailEdit.Properties.MaxLength = AuthenticationService.MaxEmailLength;
        PasswordEdit = new TextEdit();
        PasswordEdit.Properties.UseSystemPasswordChar = true;
        PasswordEdit.Properties.MaxLength = MaxPasswordLength;
        PasswordRepeatEdit = new TextEdit();
        PasswordRepeatEdit.Properties.UseSystemPasswordChar = true;
        PasswordRepeatEdit.Properties.MaxLength = MaxPasswordLength;
        CreateButton = Ui.Button("Yönetici hesabını oluştur", icon: Icons.Check);
        CreateButton.Click += async (_, _) => await SubmitAsync();
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;
        ErrorLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical };
        ErrorLabel.Appearance.ForeColor = Ui.ErrorColor;
        ErrorLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var info = Ui.Note(
            "Bu veri tabanında henüz kullanıcı yok. Bu ekran yalnızca ilk kurulumda açılır; hesap oluşturulduktan sonra diğer kullanıcılar ve "
            + "kurumlar yönetici tarafından oluşturulur. Parola en az 15 karakter olmalıdır; karmaşıklık kuralı yoktur, uzun bir cümle "
            + "kullanabilirsiniz. Parolanızı güvenli bir yerde saklayın: parola sıfırlama işlevi yoktur.");

        var layout = new FormLayout();
        layout.Full(info);
        layout.Field("Ad soyad", NameEdit);
        layout.Field("E-posta", EmailEdit);
        layout.Field("Parola", PasswordEdit);
        layout.Field("Parola (tekrar)", PasswordRepeatEdit);
        layout.Full(ErrorLabel);
        layout.Space();
        layout.Buttons(CreateButton, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner("İlk yönetici hesabı", "FoodCycle kurulumu · yalnızca bir kez yapılır"));
        AcceptButton = CreateButton;
        CancelButton = cancel;
    }

    internal TextEdit NameEdit { get; }

    internal TextEdit EmailEdit { get; }

    internal TextEdit PasswordEdit { get; }

    internal TextEdit PasswordRepeatEdit { get; }

    internal SimpleButton CreateButton { get; }

    internal LabelControl ErrorLabel { get; }

    internal async Task SubmitAsync()
    {
        ErrorLabel.Text = string.Empty;
        if (!string.Equals(PasswordEdit.Text, PasswordRepeatEdit.Text, StringComparison.Ordinal))
        {
            Ui.ShowError(ErrorLabel, "Parolalar eşleşmiyor.");
            PasswordRepeatEdit.Text = string.Empty;
            return;
        }

        var name = NameEdit.Text;
        var email = EmailEdit.Text;
        var password = PasswordEdit.Text;
        var result = await UiOperation.RunAsync(this, () => _services.InitialSetup.CreateInitialAdmin(name, email, password));
        if (result.IsSuccess)
        {
            PasswordEdit.Text = string.Empty;
            PasswordRepeatEdit.Text = string.Empty;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        Ui.ShowError(ErrorLabel, ErrorTexts.Message(result.Error!));
    }
}
