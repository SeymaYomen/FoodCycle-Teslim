using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>Giriş pencerelerinde kullanılan DevExpress düzenleyicilerinin ortak ayarları.</summary>
internal static class Editors
{
    /// <summary>Türkçe adlı değerlerden seçim (boş başlar; seçim yapılmazsa Business "zorunlu" hatası verir).</summary>
    public static ComboBoxEdit Choice<T>(Func<T, string> name)
        where T : struct, Enum
    {
        var edit = new ComboBoxEdit();
        edit.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        edit.Properties.NullValuePrompt = "Seçiniz";
        foreach (var choice in DisplayNames.Choices(name))
        {
            edit.Properties.Items.Add(choice);
        }

        return edit;
    }

    public static T? Selected<T>(ComboBoxEdit edit)
        where T : struct, Enum =>
        edit.SelectedItem is Choice<T> choice ? choice.Value : null;

    public static void Select<T>(ComboBoxEdit edit, T value)
        where T : struct, Enum =>
        edit.SelectedItem = edit.Properties.Items.Cast<object>().OfType<Choice<T>>().First(choice => choice.Value.Equals(value));

    public static SpinEdit Quantity()
    {
        var edit = new SpinEdit();
        edit.Properties.IsFloatValue = true;
        edit.Properties.Increment = 1;
        edit.Properties.MinValue = 0;
        edit.Properties.MaxValue = 1_000_000_000;
        edit.Properties.EditMask = "#,##0.###";
        edit.Properties.DisplayFormat.FormatString = Ui.DecimalFormat;
        edit.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        edit.Value = 0;
        return edit;
    }

    /// <summary>Kurumun X/Y konumu (birimsiz düzlem, DD-06); negatif değer olabilir. Ek sınır Business'ta tanımlı değildir.</summary>
    public static SpinEdit Coordinate()
    {
        var edit = new SpinEdit();
        edit.Properties.IsFloatValue = true;
        edit.Properties.Increment = 1;
        edit.Properties.MinValue = -1_000_000;
        edit.Properties.MaxValue = 1_000_000;
        edit.Properties.EditMask = "#,##0.###;-#,##0.###";
        edit.Value = 0;
        return edit;
    }

    /// <summary>Yerel tarih ve saat seçimi (UTC'ye <see cref="TimeDisplay.ToUtc(DateTime?)"/> ile çevrilir).</summary>
    public static DateEdit DateTimeEdit()
    {
        var edit = new DateEdit();
        edit.Properties.CalendarTimeEditing = DevExpress.Utils.DefaultBoolean.True;
        edit.Properties.EditMask = TimeDisplay.DateTimeFormat;
        edit.Properties.Mask.UseMaskAsDisplayFormat = true;
        edit.Properties.NullValuePrompt = "gg.aa.yyyy ss:dd";
        edit.Properties.CalendarTimeProperties.EditMask = "HH:mm";
        edit.EditValue = null;
        return edit;
    }

    public static System.DateTime? Value(DateEdit edit) =>
        edit.EditValue is System.DateTime value ? TimeDisplay.ToUtc(value) : null;

    public static RepositoryItemTextEdit TextRepository() => new();
}
