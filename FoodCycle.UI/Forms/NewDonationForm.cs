using System.ComponentModel;
using DevExpress.XtraEditors;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Entities.Food;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// UC-03 / FR-05, FR-06: bir bağış ve bir veya daha çok kalemi. Kalem bilgisi bu pencerede yalnızca toplanır; kategori–saklama uyumu, miktar,
/// tarih ve diğer bütün kurallar kayıt sırasında Business ve Entities tarafından denetlenir (DonationService.CreateDonation). Hata olursa girilen
/// kalemler korunur ve düzeltilebilir.
/// </summary>
internal sealed class NewDonationForm : FoodCycleForm
{
    private readonly UiContext _context;
    private readonly BindingList<ItemRow> _items = [];
    private readonly DevExpress.XtraGrid.Views.Grid.GridView _itemsView;

    public NewDonationForm(UiContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Text = "Yeni bağış";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(980, 720);
        MinimizeBox = false;

        CategoryEdit = Editors.Choice<FoodCategory>(DisplayNames.Of);
        ProductEdit = new TextEdit();
        QuantityEdit = Editors.Quantity();
        UnitEdit = Editors.Choice<Unit>(DisplayNames.Of);
        ExpiryEdit = Editors.DateTimeEdit();
        DeadlineEdit = Editors.DateTimeEdit();
        StorageEdit = Editors.Choice<StorageCondition>(DisplayNames.Of);
        ShelfStableEdit = new CheckEdit { Text = "Raf ömürlü / kapalı ambalaj — bağışçı beyanı" };
        PackagingEdit = new TextEdit();
        AddItemButton = Ui.Button("Kalemi listeye ekle", icon: Icons.Plus);
        AddItemButton.Click += (_, _) => AddItem();
        RemoveItemButton = Ui.Button("Seçili kalemi çıkar", icon: Icons.Close);
        RemoveItemButton.Click += (_, _) => RemoveSelectedItem();
        SaveButton = Ui.Button("Bağışı kaydet", icon: Icons.Check);
        SaveButton.Click += async (_, _) => await ConfirmAndSaveAsync();
        var cancel = Ui.Button("Vazgeç");
        cancel.DialogResult = DialogResult.Cancel;
        ErrorLabel = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical };
        ErrorLabel.Appearance.ForeColor = Ui.ErrorColor;
        ErrorLabel.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var (grid, view) = Ui.ReadOnlyGrid("Henüz kalem eklenmedi. Alanları doldurup \"Kalemi listeye ekle\" düğmesine basın.");
        _itemsView = view;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsFind.AlwaysVisible = false;
        view.OptionsView.ColumnAutoWidth = true;
        grid.DataSource = _items;
        Ui.FormatColumns(view);

        var note = Ui.Note(
            "Kalemleri tek tek listeye ekleyin, sonra bağışı kaydedin. En az bir son tarih (son kullanma veya teslim son tarihi) girilmelidir. "
            + "Saklama koşulu ve raf ömrü bilgisi sizin beyanınızdır; yazılım doğrulamaz. Sıcak muhafaza gerektiren hazır yemekler bu sürümde "
            + "desteklenmez. Kaydedilen bağış daha sonra düzenlenemez veya silinemez.");

        var layout = new FormLayout();
        layout.Full(note);
        var row1 = layout.Required("Kategori", CategoryEdit);
        var product = layout.Required("Ürün adı", ProductEdit);
        product.Move(row1, DevExpress.XtraLayout.Utils.InsertType.Right);
        var quantity = layout.Required("Miktar", QuantityEdit);
        var unit = layout.Required("Birim", UnitEdit);
        unit.Move(quantity, DevExpress.XtraLayout.Utils.InsertType.Right);
        var storage = layout.Required("Saklama koşulu (beyan)", StorageEdit);
        storage.Move(unit, DevExpress.XtraLayout.Utils.InsertType.Right);
        var expiry = layout.Field("Son kullanma tarihi", ExpiryEdit);
        var deadline = layout.Field("Teslim son tarihi", DeadlineEdit);
        deadline.Move(expiry, DevExpress.XtraLayout.Utils.InsertType.Right);
        var packaging = layout.Field("Ambalaj bilgisi (isteğe bağlı)", PackagingEdit);
        packaging.Move(deadline, DevExpress.XtraLayout.Utils.InsertType.Right);
        layout.Full(ShelfStableEdit);
        var itemButtons = new FlowLayoutPanel { Height = 40, WrapContents = false, BackColor = Color.Transparent };
        itemButtons.Controls.Add(AddItemButton);
        itemButtons.Controls.Add(RemoveItemButton);
        layout.Fixed(itemButtons, 42);
        layout.Full(grid);
        layout.RequiredHint();
        layout.Full(ErrorLabel);
        layout.Buttons(SaveButton, cancel);
        Controls.Add(layout.Control);
        Controls.Add(new BrandBanner("Yeni bağış", "Ürünleri kalem kalem ekleyin, ardından bağışı kaydedin"));
        CancelButton = cancel;
    }

    internal ComboBoxEdit CategoryEdit { get; }

    internal TextEdit ProductEdit { get; }

    internal SpinEdit QuantityEdit { get; }

    internal ComboBoxEdit UnitEdit { get; }

    internal DateEdit ExpiryEdit { get; }

    internal DateEdit DeadlineEdit { get; }

    internal ComboBoxEdit StorageEdit { get; }

    internal CheckEdit ShelfStableEdit { get; }

    internal TextEdit PackagingEdit { get; }

    internal SimpleButton AddItemButton { get; }

    internal SimpleButton RemoveItemButton { get; }

    internal SimpleButton SaveButton { get; }

    internal LabelControl ErrorLabel { get; }

    internal IReadOnlyList<ItemRow> Items => _items;

    internal DevExpress.XtraGrid.Views.Grid.GridView ItemsView => _itemsView;

    internal DonationView? CreatedDonation { get; private set; }

    /// <summary>Girilen kalemi listeye ekler ve alanları bir sonraki kalem için temizler (denetim kayıt sırasında yapılır).</summary>
    internal void AddItem()
    {
        var input = new DonationItemInput(
            Editors.Selected<FoodCategory>(CategoryEdit),
            ProductEdit.Text,
            QuantityEdit.Value,
            Editors.Selected<Unit>(UnitEdit),
            Editors.Value(ExpiryEdit),
            Editors.Value(DeadlineEdit),
            Editors.Selected<StorageCondition>(StorageEdit),
            ShelfStableEdit.Checked,
            string.IsNullOrWhiteSpace(PackagingEdit.Text) ? null : PackagingEdit.Text);
        _items.Add(ItemRow.From(_items.Count + 1, input));
        ProductEdit.Text = string.Empty;
        QuantityEdit.Value = 0;
        PackagingEdit.Text = string.Empty;
        ErrorLabel.Text = string.Empty;
        ProductEdit.Focus();
    }

    internal void RemoveSelectedItem()
    {
        if (_itemsView.GetFocusedRow() is ItemRow row)
        {
            _items.Remove(row);
            for (var index = 0; index < _items.Count; index++)
            {
                _items[index] = _items[index] with { Index = index + 1 };
            }
        }
    }

    /// <summary>Kayıttan önce kalemlerin kısa özeti gösterilir; kullanıcı onaylarsa bağış kaydedilir.</summary>
    internal async Task ConfirmAndSaveAsync()
    {
        if (_items.Count > 0 && !_context.Dialogs.Confirm(this, "Bağışı kaydet", SaveSummary(_items)))
        {
            return;
        }

        await SaveAsync();
    }

    /// <summary>Onay iletisi: kalem sayısı, her kalemin ürün, miktar ve birimi ile en erken son tarihi.</summary>
    internal static string SaveSummary(IReadOnlyList<ItemRow> items)
    {
        var lines = items.Select(item =>
        {
            var deadline = new[] { item.ExpiryAt, item.DeliveryDeadline }.Where(value => value is not null).Min();
            var suffix = deadline is { } value ? $" · son tarih {value.ToString(TimeDisplay.DateTimeFormat)}" : "";
            return $"• {item.ProductName} ({item.Category}): {item.Quantity:#,##0.###} {item.Unit}{suffix}";
        });
        return $"{items.Count} kalemli bağış kaydedilecek:{Environment.NewLine}{string.Join(Environment.NewLine, lines)}{Environment.NewLine}{Environment.NewLine}"
            + "Kaydedilen bağış daha sonra düzenlenemez veya silinemez. Kaydedilsin mi?";
    }

    internal async Task SaveAsync()
    {
        ErrorLabel.Text = string.Empty;
        if (_items.Count == 0 && !string.IsNullOrWhiteSpace(ProductEdit.Text))
        {
            // Kullanıcı tek kalemi doldurup doğrudan kaydettiyse o kalem listeye alınır.
            AddItem();
        }

        var inputs = _items.Select(item => item.Input).ToList();
        var result = await UiOperation.RunAsync(this, () => _context.Services.Donations.CreateDonation(_context.ActorId, inputs));
        if (result.IsSuccess)
        {
            CreatedDonation = result.Value;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        Ui.ShowError(ErrorLabel, ErrorTexts.Message(result.Error!));
    }

    internal sealed record ItemRow
    {
        [DisplayName("Sıra")] public int Index { get; init; }
        [DisplayName("Kategori")] public string Category { get; init; } = "";
        [DisplayName("Ürün")] public string? ProductName { get; init; }
        [DisplayName("Miktar")] public decimal Quantity { get; init; }
        [DisplayName("Birim")] public string Unit { get; init; } = "";
        [DisplayName("Son kullanma")] public DateTime? ExpiryAt { get; init; }
        [DisplayName("Teslim son tarihi")] public DateTime? DeliveryDeadline { get; init; }
        [DisplayName("Saklama")] public string Storage { get; init; } = "";
        [DisplayName("Raf ömürlü (beyan)")] public bool IsShelfStable { get; init; }
        [Browsable(false)] public DonationItemInput Input { get; init; } = null!;

        public static ItemRow From(int index, DonationItemInput input) => new()
        {
            Index = index,
            Category = input.Category is { } category ? DisplayNames.Of(category) : "—",
            ProductName = input.ProductName,
            Quantity = input.TotalQuantity,
            Unit = input.Unit is { } unit ? DisplayNames.Of(unit) : "—",
            ExpiryAt = TimeDisplay.ToLocal(input.ExpiryAt),
            DeliveryDeadline = TimeDisplay.ToLocal(input.DeliveryDeadline),
            Storage = input.StorageCondition is { } storage ? DisplayNames.Of(storage) : "—",
            IsShelfStable = input.IsShelfStable,
            Input = input
        };
    }
}
