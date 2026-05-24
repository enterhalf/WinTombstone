namespace WinTombstone
{
    partial class OverlayForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (components != null) components.Dispose();
                if (_screenshot != null) _screenshot.Dispose();
                if (_cachedOverlay != null) _cachedOverlay.Dispose();
                if (_statusFont != null) _statusFont.Dispose();
                if (_iconFont != null) _iconFont.Dispose();
                if (_overlayBrush != null) _overlayBrush.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.SuspendLayout();
            // 
            // OverlayForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 17F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.BackColor = System.Drawing.Color.Black;
            this.ClientSize = new System.Drawing.Size(800, 450);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            this.Name = "OverlayForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            this.Text = "WinTombstone Overlay";
            this.TopMost = false;
            this.ResumeLayout(false);

        }

        #endregion
    }
}