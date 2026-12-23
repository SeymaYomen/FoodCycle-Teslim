using DevExpress.XtraEditors;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Security;
using FoodCycle.Business.UserManagement;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// DD-49 / FR-04: yöneticinin yeni hesap oluşturması. Kurum bilgisi (ad, adres, X/Y konum) yalnızca bağışçı ve alıcı kurum için girilir. Bütün
/// kurallar (yetki, e-posta benzersizliği, parola kuralı, kurum alanları) <see cref="UserManagementService.CreateUser"/> tarafından denetlenir;
/// pencere yalnızca iki parola alanının aynı olduğunu kontrol eder. Parola kaydedildikten sonra alanlardan silinir.
/// </summary>
internal sealed class NewUserForm : FoodCycleForm
{
    private readonly UiContext _context;

    public NewUserForm(UiContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Text = "Yeni kullanıcı";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(600, 720);
        MinimizeBox = false;
        MaximizeBox = false;

        RoleEdit = Editors.Choice<UserRole>(DisplayNames.Of);
        RoleEdit.SelectedIndexChanged += (_, _) => UpdateOrganizationFields();
        NameEdit = new TextEdit();
        EmailEdit = new TextEdit();
        EmailEdit.Properties.MaxLength = AuthenticationService.MaxEmailLength;
        PasswordEdit = PasswordBox();
        PasswordRepeatEdit = PasswordBox();
        OrganizationEdit = new TextEdit();
        AddressEdit = new MemoEdit { Height = 56 };
        LocationXEdit = Editors.Coordinate();
        LocationYEdit = Editors.Coordinate();
        SaveButton = Ui.Button("Hesabı oluştur", icon: Icons.Check);
        SaveButton.Click += async (_, _) => await SaveAsync();
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;
        ErrorLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical };
        ErrorLabel.Appearance.ForeColor = Ui.ErrorColor;
        ErrorLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var layout = new FormLayout();
        layout.Full(Ui.Note(
            "Hesaplar yalnızca yönetici tarafından oluşturulur; dışarıdan kayıt yoktur. Başlangıç parolasını kullanıcıya güvenli bir yoldan, "
            + "uygulama dışında iletin; parola değiştirme işlevi yoktur. Parola en az 15 karakter olmalıdır. Kurum bilgileri yalnızca bağışçı ve "
            + "alıcı kurum hesaplarında girilir; adres, yalnızca yöneticiye ve teslimatı üstlenen gönüllüye gösterilir."));
        layout.Required("Rol", RoleEdit);
        layout.Required("Ad soyad", NameEdit);
        layout.Required("E-posta", EmailEdit);
        var password = layout.Required("Başlangıç parolası", PasswordEdit);
        layout.Required("Parola (tekrar)", PasswordRepeatEdit).Move(password, DevExpress.XtraLayout.Utils.InsertType.Right);
        layout.Field("Kurum adı", OrganizationEdit);
        layout.Field("Kurum adresi", AddressEdit);
        var x = layout.Field("Konum X", LocationXEdit);
        layout.Field("Konum Y", LocationYEdit).Move(x, DevExpress.XtraLayout.Utils.InsertType.Right);
        layout.RequiredHint();
        layout.Full(ErrorLabel);
        layout.Space();
        layout.Buttons(SaveButton, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner("Yeni kullanıcı", "Bağışçı, alıcı kurum, gönüllü veya yönetici hesabı"));
        AcceptButton = SaveButton;
        CancelButton = cancel;
        UpdateOrganizationFields();
    }

    internal ComboBoxEdit RoleEdit { get; }

    internal TextEdit NameEdit { get; }

    internal TextEdit EmailEdit { get; }

    internal TextEdit PasswordEdit { get; }

    internal TextEdit PasswordRepeatEdit { get; }

    internal TextEdit OrganizationEdit { get; }

    internal MemoEdit AddressEdit { get; }

    internal SpinEdit LocationXEdit { get; }

    internal SpinEdit LocationYEdit { get; }

    internal SimpleButton SaveButton { get; }

    internal LabelControl ErrorLabel { get; }

    internal int? CreatedUserId { get; private set; }

    private bool IsOrganization => Editors.Selected<UserRole>(RoleEdit) is UserRole.Donor or UserRole.Recipient;

    internal async Task SaveAsync()
    {
        ErrorLabel.Text = string.Empty;
        if (!string.Equals(PasswordEdit.Text, PasswordRepeatEdit.Text, StringComparison.Ordinal))
        {
            Ui.ShowError(ErrorLabel, "Parolalar eşleşmiyor.");
            PasswordRepeatEdit.Text = string.Empty;
            return;
        }

        // Seçilmemiş rol Business'ta "rol seçilmelidir" hatası verir; tanımsız değer bunun için gönderilir.
        var role = Editors.Selected<UserRole>(RoleEdit) ?? (UserRole)(-1);
        var input = IsOrganization
            ? new NewUserInput(role, NameEdit.Text, EmailEdit.Text, PasswordEdit.Text, OrganizationEdit.Text, AddressEdit.Text,
                (double)LocationXEdit.Value, (double)LocationYEdit.Value)
            : new NewUserInput(role, NameEdit.Text, EmailEdit.Text, PasswordEdit.Text);

        var result = await UiOperation.RunAsync(this, () => _context.Services.Users.CreateUser(_context.ActorId, input));
        if (result.IsSuccess)
        {
            CreatedUserId = result.Value;
            PasswordEdit.Text = string.Empty;
            PasswordRepeatEdit.Text = string.Empty;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        Ui.ShowError(ErrorLabel, ErrorTexts.Message(result.Error!));
    }

    private static TextEdit PasswordBox()
    {
        var edit = new TextEdit();
        edit.Properties.UseSystemPasswordChar = true;
        edit.Properties.MaxLength = PasswordPolicy.MaxUtf16Length;
        return edit;
    }

    private void UpdateOrganizationFields()
    {
        var enabled = IsOrganization;
        foreach (var edit in new BaseEdit[] { OrganizationEdit, AddressEdit, LocationXEdit, LocationYEdit })
        {
            edit.Enabled = enabled;
        }
    }
}
