namespace AppFreezer
{
    partial class OverlayForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            // 释放截图资源，防止内存泄漏
            if (disposing)
            {
                if (components != null) components.Dispose();
                if (_screenshot != null) _screenshot.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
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
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None; // 核心：无边框
            this.Name = "OverlayForm";
            //this.ShowInTaskbar = false; // 核心：不显示在任务栏
            this.StartPosition = System.Windows.Forms.FormStartPosition.Manual; // 核心：代码控制绝对位置
            this.Text = "OverlayForm";
            this.TopMost = false; // 你的需求是不置顶，类似贴图
            this.ResumeLayout(false);

        }

        #endregion
    }
}