using System;
using System.Drawing;
using System.Windows.Forms;

public static class UiHelpers
{
    public static DialogResult ShowMessageBoxCentered(
        Form owner,
        string text,
        string caption,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.Information,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
    {
        // Create a 1x1 transparent, top-most, ownered shim centered over 'owner'
        using var shim = new Form
        {
            StartPosition = FormStartPosition.Manual,
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.None,
            Opacity = 0,
            TopMost = true,
            Size = new Size(1, 1)
        };

        // Compute center of owner’s client area (screen coords)
        var ownerCenter = new Point(
            owner.Left + owner.Width / 2,
            owner.Top + owner.Height / 2);

        // Place shim at that center (MessageBox centers relative to its owner)
        shim.Location = ownerCenter;
        shim.Show(owner);  // important: make it an owned window

        // Now show the actual MessageBox with the shim as owner
        return MessageBox.Show(shim, text, caption, buttons, icon, defaultButton);
    }
}
