using DevExpress.XtraEditors;
using DevExpress.XtraLayout;
using DevExpress.XtraLayout.Utils;
using FoodCycle.UI.Common;
using Padding = System.Windows.Forms.Padding;

namespace FoodCycle.UI.Forms;

/// <summary>Giriş pencerelerinde LayoutControl ile tutarlı form yerleşimi kurar.</summary>
internal sealed class FormLayout
{
    public FormLayout()
    {
        Control = new LayoutControl { Dock = DockStyle.Fill, AllowCustomization = false };
        Control.Root.GroupBordersVisible = false;
        Control.Root.Padding = new DevExpress.XtraLayout.Utils.Padding(20, 20, 16, 14);
    }

    public LayoutControl Control { get; }

    public LayoutControlItem Field(string caption, Control editor)
    {
        var item = Control.Root.AddItem(caption, editor);
        item.TextLocation = DevExpress.Utils.Locations.Top;
        item.Padding = new DevExpress.XtraLayout.Utils.Padding(2, 2, 2, 6);
        return item;
    }

    /// <summary>Zorunlu alan: başlığın sonunda kırmızı yıldız gösterilir. Zorunluluğun denetimi Business'tadır; işaret yalnızca yol gösterir.</summary>
    public LayoutControlItem Required(string caption, Control editor)
    {
        var item = Field(caption, editor);
        item.AllowHtmlStringInCaption = true;
        item.Text = $"{caption} <color={ColorTranslator.ToHtml(Theme.Danger)}>*</color>";
        return item;
    }

    /// <summary>Formun altındaki "* zorunlu alan" açıklaması.</summary>
    public const string RequiredNote = "* ile işaretli alanların doldurulması zorunludur.";

    /// <summary>Zorunlu alan açıklamasını küçük, soluk yazıyla ekler.</summary>
    public LayoutControlItem RequiredHint()
    {
        var label = new DevExpress.XtraEditors.LabelControl { Text = RequiredNote, AutoSizeMode = DevExpress.XtraEditors.LabelAutoSizeMode.Vertical };
        label.Appearance.ForeColor = Theme.TextMuted;
        label.Appearance.Font = Theme.Regular(8.5f);
        return Full(label);
    }

    public LayoutControlItem Full(Control control)
    {
        var item = Control.Root.AddItem(string.Empty, control);
        item.TextVisible = false;
        item.Padding = new DevExpress.XtraLayout.Utils.Padding(2, 2, 2, 6);
        if (control is Callout callout)
        {
            // Açıklama kutusunun satır yüksekliği, metnin yerleşimdeki gerçek genişlikte kapladığı yüksekliği izler; kutu alttaki alanları örtmez.
            item.SizeConstraintsType = SizeConstraintsType.Custom;
            void Fit()
            {
                var height = callout.NeededHeight + item.Padding.Height;
                if (callout.NeededHeight > 0 && item.MaxSize.Height != height)
                {
                    item.MinSize = new Size(10, height);
                    item.MaxSize = new Size(0, height);
                }
            }

            callout.NeededHeightChanged += (_, _) => Fit();
            Fit();
        }

        return item;
    }

    public LayoutControlItem Fixed(Control control, int height)
    {
        var item = Full(control);
        item.SizeConstraintsType = SizeConstraintsType.Custom;
        item.MinSize = new Size(10, height);
        item.MaxSize = new Size(0, height);
        return item;
    }

    public void Space() => Control.Root.AddItem(new EmptySpaceItem());

    /// <summary>Sağa yaslı düğme satırı; ilk düğme birincil işlemdir (marka yeşili).</summary>
    public void Buttons(params SimpleButton[] buttons)
    {
        if (buttons.Length > 0)
        {
            Theme.Primary(buttons[0]);
            Ui.RecolorIcon(buttons[0], Color.White);
        }

        var panel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Height = 40,
            WrapContents = false,
            BackColor = Color.Transparent
        };
        foreach (var button in buttons.Reverse())
        {
            button.Margin = new Padding(6, 0, 0, 0);
            button.MinimumSize = new Size(120, 34);
            button.AutoSize = true;
            button.Padding = new Padding(10, 0, 10, 0);
            panel.Controls.Add(button);
        }

        Fixed(panel, 44);
    }
}
