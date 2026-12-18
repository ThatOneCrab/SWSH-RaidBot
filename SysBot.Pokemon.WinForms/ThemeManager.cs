using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SysBot.Pokemon.WinForms
{
    /// <summary>
    /// Switches the whole window between the normal (system) colors and a dark palette.
    /// </summary>
    internal static class ThemeManager
    {
        public static bool IsDark { get; private set; }

        public static readonly Color DarkSurface = Color.FromArgb(45, 45, 48);
        public static readonly Color DarkWindow = Color.FromArgb(30, 30, 30);
        public static readonly Color DarkButton = Color.FromArgb(62, 62, 66);
        public static readonly Color DarkBorder = Color.FromArgb(85, 85, 85);
        public static readonly Color DarkText = Color.FromArgb(235, 235, 235);
        public static readonly Color DarkDisabledText = Color.FromArgb(140, 140, 140);
        public static readonly Color DarkTabInactive = Color.FromArgb(37, 37, 38);
        public static readonly Color DarkHover = Color.FromArgb(63, 63, 70);

        /// <summary>Background of a bot row while the mouse is over it.</summary>
        public static Color RowHover => IsDark ? DarkHover : Color.LightSkyBlue;

        public static void Apply(Form form, bool dark)
        {
            IsDark = dark;

            if (dark)
                ToolStripManager.Renderer = new DarkMenuRenderer();
            else
                ToolStripManager.RenderMode = ToolStripManagerRenderMode.Professional;

            form.SuspendLayout();
            Style(form, dark);
            form.ResumeLayout(true);

            SetTitleBar(form, dark);
            form.Invalidate(true);
        }

        /// <summary>Applies the current theme to a control that was added after the window was themed.</summary>
        public static void ApplyTo(Control control) => Style(control, IsDark);

        private static void Style(Control c, bool dark)
        {
            // The status lamp is colored by the bot state, never by the theme.
            if (c is PictureBox)
                return;

            var recurse = true;
            switch (c)
            {
                case ThemedTabControl tabs:
                    tabs.DarkMode = dark;
                    break;

                case TabPage page:
                    if (dark)
                    {
                        page.UseVisualStyleBackColor = false;
                        page.BackColor = DarkSurface;
                        page.ForeColor = DarkText;
                    }
                    else
                    {
                        page.ResetBackColor();
                        page.ResetForeColor();
                        page.UseVisualStyleBackColor = true;
                    }
                    break;

                case BotController row:
                    // Transparent shows the list's color behind it, which is also what the hover handler resets to.
                    row.BackColor = Color.Transparent;
                    SetColors(row, dark, DarkWindow);
                    break;

                case Label label:
                    if (dark)
                        label.ForeColor = DarkText;
                    else
                        label.ResetForeColor();
                    break;

                case Button button:
                    StyleButton(button, dark);
                    break;

                case ComboBox combo:
                    combo.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                    SetColors(combo, dark, DarkWindow);
                    break;

                case TextBox box:
                    box.BorderStyle = dark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
                    SetColors(box, dark, DarkWindow);
                    break;

                case NumericUpDown number:
                    number.BorderStyle = dark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
                    SetColors(number, dark, DarkWindow);
                    recurse = false;
                    break;

                case RichTextBox log:
                    SetColors(log, dark, DarkWindow);
                    SetScrollbarTheme(log);
                    break;

                case FlowLayoutPanel list:
                    SetColors(list, dark, DarkWindow);
                    SetScrollbarTheme(list);
                    break;

                case PropertyGrid grid:
                    StyleGrid(grid, dark);
                    recurse = false;
                    break;

                default:
                    SetColors(c, dark, DarkSurface);
                    break;
            }

            if (!recurse)
                return;

            foreach (Control child in c.Controls)
                Style(child, dark);
        }

        private static void SetColors(Control c, bool dark, Color darkBack)
        {
            if (dark)
            {
                c.BackColor = darkBack;
                c.ForeColor = DarkText;
            }
            else
            {
                c.ResetBackColor();
                c.ResetForeColor();
            }
        }

        private static void StyleButton(Button button, bool dark)
        {
            if (dark)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = DarkBorder;
                button.UseVisualStyleBackColor = false;
                button.BackColor = DarkButton;
                button.ForeColor = DarkText;
            }
            else
            {
                button.FlatStyle = FlatStyle.Standard;
                button.FlatAppearance.BorderColor = Color.Empty;
                button.ResetBackColor();
                button.ResetForeColor();
                button.UseVisualStyleBackColor = true;
            }
        }

        private static void StyleGrid(PropertyGrid grid, bool dark)
        {
            grid.BackColor = dark ? DarkSurface : SystemColors.Control;
            grid.ForeColor = dark ? DarkText : SystemColors.ControlText;
            grid.LineColor = dark ? DarkBorder : SystemColors.InactiveBorder;
            grid.ViewBackColor = dark ? DarkWindow : SystemColors.Window;
            grid.ViewForeColor = dark ? DarkText : SystemColors.WindowText;
            grid.ViewBorderColor = dark ? DarkBorder : SystemColors.ControlDark;
            grid.CategoryForeColor = dark ? DarkText : SystemColors.ControlText;
            grid.HelpBackColor = dark ? DarkSurface : SystemColors.Control;
            grid.HelpForeColor = dark ? DarkText : SystemColors.ControlText;
            grid.HelpBorderColor = dark ? DarkBorder : SystemColors.ControlDark;
            grid.CommandsBackColor = dark ? DarkSurface : SystemColors.Control;
            grid.CommandsForeColor = dark ? DarkText : SystemColors.ControlText;
            grid.CommandsBorderColor = dark ? DarkBorder : SystemColors.ControlDark;
            grid.DisabledItemForeColor = dark ? DarkDisabledText : SystemColors.GrayText;
        }

        // Controls on tabs that haven't been opened yet have no handle, so the scrollbar theme is applied once they get one.
        private static void SetScrollbarTheme(Control c)
        {
            void Set()
            {
                try
                {
                    SetWindowTheme(c.Handle, IsDark ? "DarkMode_Explorer" : null, null);
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    // Not available on this system, the scrollbars just stay light.
                }
            }

            if (c.IsHandleCreated)
            {
                Set();
                return;
            }

            void OnHandleCreated(object? sender, EventArgs e)
            {
                c.HandleCreated -= OnHandleCreated;
                Set();
            }

            c.HandleCreated += OnHandleCreated;
        }

        /// <summary>Makes the window's title bar follow the theme. Does nothing on Windows versions that can't do it.</summary>
        public static void SetTitleBar(Form form, bool dark)
        {
            if (!form.IsHandleCreated)
                return;

            try
            {
                var value = dark ? 1 : 0;
                // 20 is the attribute on current Windows 10/11, 19 is the one older Windows 10 builds use.
                if (DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)) != 0)
                    DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                // Not available on this system, the title bar just stays light.
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string? subAppName, string? subIdList);

        private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkMenuColors())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? DarkText : DarkDisabledText;
                base.OnRenderItemText(e);
            }
        }

        private sealed class DarkMenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => DarkSurface;
            public override Color ImageMarginGradientBegin => DarkSurface;
            public override Color ImageMarginGradientMiddle => DarkSurface;
            public override Color ImageMarginGradientEnd => DarkSurface;
            public override Color MenuBorder => DarkBorder;
            public override Color MenuItemBorder => DarkBorder;
            public override Color MenuItemSelected => DarkHover;
            public override Color MenuItemSelectedGradientBegin => DarkHover;
            public override Color MenuItemSelectedGradientEnd => DarkHover;
            public override Color MenuItemPressedGradientBegin => DarkHover;
            public override Color MenuItemPressedGradientMiddle => DarkHover;
            public override Color MenuItemPressedGradientEnd => DarkHover;
            public override Color SeparatorDark => DarkBorder;
            public override Color SeparatorLight => DarkBorder;
        }
    }
}
