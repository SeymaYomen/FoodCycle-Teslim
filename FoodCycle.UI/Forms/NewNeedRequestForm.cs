using DevExpress.XtraEditors;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// UC-05 / FR-09: alıcı kurumun ihtiyaç talebi. Kurallar (pozitif miktar, gelecekteki son tarih, kategori–saklama uyumu) kayıt sırasında
/// Business ve Entities tarafından denetlenir (NeedRequestService.CreateNeedRequest).
/// </summary>
internal sealed class NewNeedRequestForm : FoodCycleForm
{
    private readonly UiContext _context;

    public NewNeedRequestForm(UiContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Text = "Yeni ihtiyaç talebi";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(600, 600);
        MinimizeBox = false;
        MaximizeBox = false;

        CategoryEdit = Editors.Choice<FoodCategory>(DisplayNames.Of);
        ProductEdit = new TextEdit();
        QuantityEdit = Editors.Quantity();
        UnitEdit = Editors.Choice<Unit>(DisplayNames.Of);
        PriorityEdit = Editors.Choice<Priority>(DisplayNames.Of);
        RequiredByEdit = Editors.DateTimeEdit();
        StorageEdit = Editors.Choice<StorageCondition>(DisplayNames.Of);
        SaveButton = Ui.Button("Talebi kaydet", icon: Icons.Check);
        SaveButton.Click += async (_, _) => await SaveAsync();
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;
        ErrorLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical };
        ErrorLabel.Appearance.ForeColor = Ui.ErrorColor;
        ErrorLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var layout = new FormLayout();
        layout.Full(Ui.Note(
            "Talep, onaylı teslimler istenen miktara ulaşınca kendiliğinden kapanır; elle kapatma yoktur. Gerekli tarih geçmiş veya şu an olamaz. "
            + "Kabul edilen saklama koşulu, kurumunuzun uygun biçimde saklayabileceği koşuldur."));
        var category = layout.Required("Kategori", CategoryEdit);
        layout.Required("Ürün adı", ProductEdit).Move(category, DevExpress.XtraLayout.Utils.InsertType.Right);
        var quantity = layout.Required("Miktar", QuantityEdit);
        layout.Required("Birim", UnitEdit).Move(quantity, DevExpress.XtraLayout.Utils.InsertType.Right);
        var priority = layout.Required("Öncelik", PriorityEdit);
        layout.Required("Gerekli tarih", RequiredByEdit).Move(priority, DevExpress.XtraLayout.Utils.InsertType.Right);
        layout.Required("Kabul edilen saklama koşulu", StorageEdit);
        layout.RequiredHint();
        layout.Full(ErrorLabel);
        layout.Space();
        layout.Buttons(SaveButton, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner("Yeni ihtiyaç talebi", "Kurumunuzun ihtiyacını bildirin"));
        AcceptButton = SaveButton;
        CancelButton = cancel;
    }

    internal ComboBoxEdit CategoryEdit { get; }

    internal TextEdit ProductEdit { get; }

    internal SpinEdit QuantityEdit { get; }

    internal ComboBoxEdit UnitEdit { get; }

    internal ComboBoxEdit PriorityEdit { get; }

    internal DateEdit RequiredByEdit { get; }

    internal ComboBoxEdit StorageEdit { get; }

    internal SimpleButton SaveButton { get; }

    internal LabelControl ErrorLabel { get; }

    internal NeedRequestView? CreatedNeed { get; private set; }

    internal async Task SaveAsync()
    {
        ErrorLabel.Text = string.Empty;
        var input = new NeedRequestInput(
            Editors.Selected<FoodCategory>(CategoryEdit),
            ProductEdit.Text,
            QuantityEdit.Value,
            Editors.Selected<Unit>(UnitEdit),
            Editors.Selected<Priority>(PriorityEdit),
            Editors.Value(RequiredByEdit),
            Editors.Selected<StorageCondition>(StorageEdit));
        var result = await UiOperation.RunAsync(this, () => _context.Services.NeedRequests.CreateNeedRequest(_context.ActorId, input));
        if (result.IsSuccess)
        {
            CreatedNeed = result.Value;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        Ui.ShowError(ErrorLabel, ErrorTexts.Message(result.Error!));
    }
}
