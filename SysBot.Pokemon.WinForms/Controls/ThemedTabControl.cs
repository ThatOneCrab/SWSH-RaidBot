using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace SysBot.Pokemon.WinForms
{
    /// <summary>
    /// A normal TabControl that repaints its tab strip and frame with dark colors while <see cref="DarkMode"/> is on.
    /// The system draws the tab control first and the dark colors are painted over it, so it looks like a normal TabControl otherwise.
    /// </summary>
    internal sealed class ThemedTabControl : TabControl
    {
        private const int WM_PAINT = 0x000F;
        private bool _darkMode;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool DarkMode
        {
            get => _darkMode;
            set
            {
                if (_darkMode == value)
                    return;
                _darkMode = value;
                Invalidate();
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != WM_PAINT || !_darkMode)
                return;

            using var g = CreateGraphics();
            PaintDark(g);
        }

        private void PaintDark(Graphics g)
        {
            var client = ClientRectangle;
            var page = DisplayRectangle;

            // Cover the tab strip and the frame around the pages. The pages are child windows and paint themselves.
            using (var back = new SolidBrush(ThemeManager.DarkSurface))
            {
                g.FillRectangle(back, 0, 0, client.Width, page.Top);
                g.FillRectangle(back, 0, page.Top, page.Left, client.Height - page.Top);
                g.FillRectangle(back, page.Right, page.Top, client.Width - page.Right, client.Height - page.Top);
                g.FillRectangle(back, page.Left, page.Bottom, page.Width, client.Height - page.Bottom);
            }

            using var border = new Pen(ThemeManager.DarkBorder);
            for (var i = 0; i < TabCount; i++)
            {
                var rect = GetTabRect(i);
                var selected = i == SelectedIndex;

                using (var fill = new SolidBrush(selected ? ThemeManager.DarkSurface : ThemeManager.DarkTabInactive))
                    g.FillRectangle(fill, rect);

                g.DrawRectangle(border, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                TextRenderer.DrawText(g, TabPages[i].Text, Font, rect, ThemeManager.DarkText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }
}
