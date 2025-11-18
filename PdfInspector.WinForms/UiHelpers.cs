namespace PdfInspector.WinForms
{
    public static class UiHelpers
    {
        public static DialogResult ShowMessageBoxCentered(
            Form owner,
            string text,
            string caption,
            MessageBoxButtons buttons = MessageBoxButtons.OK,
            MessageBoxIcon icon = MessageBoxIcon.None,
            MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
        {
            //using Form dlg = BuildMessageDialog(owner, text, caption, buttons, icon, defaultButton);
            using Form dlg = BuildMessageDialog(text, caption, buttons, icon, defaultButton);

            // Size to content first (so we can center precisely)
            dlg.AutoSize = true;
            dlg.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            dlg.StartPosition = FormStartPosition.Manual;

            // Calculate centered location over owner, then clamp to the owner’s screen
            Rectangle ownerBounds = owner?.Bounds ?? Screen.PrimaryScreen!.WorkingArea;
            Rectangle wrk = Screen.FromRectangle(ownerBounds).WorkingArea;

            // Force layout to get correct Size
            dlg.ShowInTaskbar = false;
            dlg.TopMost = owner?.TopMost ?? false;
            dlg.CreateControl();
            dlg.PerformLayout();
            Size sz = dlg.Size;

            int x = ownerBounds.Left + (ownerBounds.Width - sz.Width) / 2;
            int y = ownerBounds.Top + (ownerBounds.Height - sz.Height) / 2;

            // Clamp into working area
            x = Math.Max(wrk.Left, Math.Min(x, wrk.Right - sz.Width));
            y = Math.Max(wrk.Top, Math.Min(y, wrk.Bottom - sz.Height));

            dlg.Location = new Point(x, y);

            // Modal over owner, returns DialogResult like MessageBox.Show
            return owner != null ? dlg.ShowDialog(owner) : dlg.ShowDialog();
        }

        // ---------- Internals ----------

        private static Form BuildMessageDialog(
            //Form owner,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            Form dlg = new()
            {
                Text = caption ?? string.Empty,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowIcon = false,
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                AutoScaleMode = AutoScaleMode.Dpi,
                Padding = new Padding(12),
                StartPosition = FormStartPosition.Manual
            };

            // --- Layout root
            TableLayoutPanel root = new()
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));        // icon
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));    // text & buttons

            // --- Icon
            PictureBox pb = new()
            {
                SizeMode = PictureBoxSizeMode.CenterImage,
                Margin = new Padding(0, 0, 12, 0),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Image = IconToImage(icon)
            };
            if (pb.Image == null)
                pb.Width = 0; // collapse column if no icon

            // --- Text
            Label lbl = new()
            {
                AutoSize = true,
                MaximumSize = new Size(600, 0), // wrap long text
                Text = text ?? string.Empty
            };

            // --- Buttons panel
            FlowLayoutPanel buttonsPanel = new()
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(0, 12, 0, 0)
            };

            // Build buttons (right-to-left so default button ends up on the right if desired)
            Button[] btns = CreateButtons(buttons);
            foreach (Button b in btns)
                buttonsPanel.Controls.Add(b);

            // Default / Accept / Cancel mapping
            ApplyDefaultButton(dlg, btns, defaultButton);
            ApplyCancelButton(dlg, btns);

            // Add controls to grid
            root.Controls.Add(pb, 0, 0);
            root.SetRowSpan(pb, 2); // icon spans text + buttons
            root.Controls.Add(lbl, 1, 0);
            root.Controls.Add(buttonsPanel, 1, 1);

            dlg.Controls.Add(root);

            // Reasonable minimum
            dlg.MinimumSize = new Size(340, dlg.MinimumSize.Height);

            return dlg;
        }

        private static Bitmap? IconToImage(MessageBoxIcon icon)
        {
            Icon? sys = icon switch
            {
                MessageBoxIcon.Information => SystemIcons.Information,
                MessageBoxIcon.Warning => SystemIcons.Warning,
                MessageBoxIcon.Error => SystemIcons.Error,
                MessageBoxIcon.Question => SystemIcons.Question,
                _ => null
            };
            return sys?.ToBitmap();
        }

        private static Button[] CreateButtons(MessageBoxButtons buttons)
        {
            // Create buttons with DialogResult semantics identical to MessageBox
            return buttons switch
            {
                MessageBoxButtons.OK =>
                [
                MakeButton("&OK", DialogResult.OK)
            ],
                MessageBoxButtons.OKCancel =>
                [
                MakeButton("&Cancel", DialogResult.Cancel),
                MakeButton("&OK",     DialogResult.OK)
            ],
                MessageBoxButtons.YesNo =>
                [
                MakeButton("&No",  DialogResult.No),
                MakeButton("&Yes", DialogResult.Yes)
            ],
                MessageBoxButtons.YesNoCancel =>
                [
                MakeButton("&Cancel", DialogResult.Cancel),
                MakeButton("&No",     DialogResult.No),
                MakeButton("&Yes",    DialogResult.Yes)
            ],
                MessageBoxButtons.RetryCancel =>
                [
                MakeButton("&Cancel", DialogResult.Cancel),
                MakeButton("&Retry",  DialogResult.Retry)
            ],
                MessageBoxButtons.AbortRetryIgnore =>
                [
                MakeButton("&Ignore", DialogResult.Ignore),
                MakeButton("&Retry",  DialogResult.Retry),
                MakeButton("&Abort",  DialogResult.Abort)
            ],
                _ => [MakeButton("&OK", DialogResult.OK)]
            };
        }

        private static Button MakeButton(string text, DialogResult result)
        {
            return new Button
            {
                Text = text,
                DialogResult = result,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(6, 0, 0, 0),
                Padding = new Padding(12, 6, 12, 6)
            };
        }

        private static void ApplyDefaultButton(Form dlg, Button[] btns, MessageBoxDefaultButton def)
        {
            int index = def switch
            {
                MessageBoxDefaultButton.Button1 => 0,
                MessageBoxDefaultButton.Button2 => 1,
                MessageBoxDefaultButton.Button3 => 2,
                _ => 0
            };
            if (index >= 0 && index < btns.Length)
                dlg.AcceptButton = btns[btns.Length - 1 - index]; // right-to-left flow
        }

        private static void ApplyCancelButton(Form dlg, Button[] btns)
        {
            // If there is a Cancel, map it so ESC works; otherwise map a “safe” option.
            Button? cancel = btns.FirstOrDefault(b => b.DialogResult == DialogResult.Cancel)
                         ?? btns.FirstOrDefault(b => b.DialogResult == DialogResult.No)
                         ?? btns.FirstOrDefault(b => b.DialogResult == DialogResult.OK);
            dlg.CancelButton = cancel;
        }
    }
}