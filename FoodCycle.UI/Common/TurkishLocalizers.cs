using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Localization;

namespace FoodCycle.UI.Common;

/// <summary>DevExpress tablo menülerinde ve arama panelinde görünen İngilizce metinlerin Türkçe karşılıkları (yalnızca kullanılanlar).</summary>
internal sealed class TurkishGridLocalizer : GridLocalizer
{
    public override string GetLocalizedString(GridStringId id) => id switch
    {
        GridStringId.FindControlFindButton => "Bul",
        GridStringId.FindControlClearButton => "Temizle",
        GridStringId.FindNullPrompt => "Aramak için yazın...",
        GridStringId.GridGroupPanelText => "Gruplamak için bir sütun başlığını buraya sürükleyin",
        GridStringId.MenuColumnSortAscending => "Artan sırala",
        GridStringId.MenuColumnSortDescending => "Azalan sırala",
        GridStringId.MenuColumnClearSorting => "Sıralamayı kaldır",
        GridStringId.MenuColumnGroup => "Bu sütuna göre grupla",
        GridStringId.MenuColumnUnGroup => "Gruplamayı kaldır",
        GridStringId.MenuColumnRemoveColumn => "Sütunu gizle",
        GridStringId.MenuColumnColumnCustomization => "Sütun seçici",
        GridStringId.MenuColumnBestFit => "En uygun genişlik",
        GridStringId.MenuColumnBestFitAllColumns => "Tüm sütunlar için en uygun genişlik",
        GridStringId.MenuColumnFilterEditor => "Filtre düzenleyici",
        GridStringId.MenuGroupPanelFullExpand => "Tümünü genişlet",
        GridStringId.MenuGroupPanelFullCollapse => "Tümünü daralt",
        GridStringId.MenuGroupPanelClearGrouping => "Gruplamayı temizle",
        GridStringId.GridNewRowText => "Yeni satır",
        _ => base.GetLocalizedString(id)
    };
}

/// <summary>Mesaj kutusu düğmeleri ve tarih seçici metinlerinin Türkçe karşılıkları.</summary>
internal sealed class TurkishEditorsLocalizer : Localizer
{
    public override string GetLocalizedString(StringId id) => id switch
    {
        StringId.XtraMessageBoxOkButtonText => "Tamam",
        StringId.XtraMessageBoxCancelButtonText => "Vazgeç",
        StringId.XtraMessageBoxYesButtonText => "Evet",
        StringId.XtraMessageBoxNoButtonText => "Hayır",
        StringId.XtraMessageBoxAbortButtonText => "Durdur",
        StringId.XtraMessageBoxRetryButtonText => "Yeniden dene",
        StringId.XtraMessageBoxIgnoreButtonText => "Yoksay",
        StringId.DateEditToday => "Bugün",
        StringId.DateEditClear => "Temizle",
        StringId.OK => "Tamam",
        StringId.Cancel => "Vazgeç",
        _ => base.GetLocalizedString(id)
    };
}
