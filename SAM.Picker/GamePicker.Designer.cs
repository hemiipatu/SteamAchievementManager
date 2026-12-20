namespace SAM.Picker
{
    partial class GamePicker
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
            if (disposing && (components != null))
            {
                components.Dispose();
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
            this.components = new System.ComponentModel.Container();
            this._LogoImageList = new System.Windows.Forms.ImageList(this.components);
            this._CallbackTimer = new System.Windows.Forms.Timer(this.components);
            this._GameGrid = new SAM.Picker.GameGrid();
            this._ListWorker = new System.ComponentModel.BackgroundWorker();
            this.SuspendLayout();
            //
            // _LogoImageList
            //
            this._LogoImageList.ColorDepth = System.Windows.Forms.ColorDepth.Depth24Bit;
            this._LogoImageList.ImageSize = new System.Drawing.Size(184, 69);
            this._LogoImageList.TransparentColor = System.Drawing.Color.Transparent;
            //
            // _CallbackTimer
            //
            this._CallbackTimer.Enabled = true;
            this._CallbackTimer.Tick += new System.EventHandler(this.OnTimer);
            //
            // _GameGrid
            //
            this._GameGrid.Dock = System.Windows.Forms.DockStyle.Fill;
            this._GameGrid.Name = "_GameGrid";
            this._GameGrid.TabIndex = 0;
            this._GameGrid.ItemActivate += new System.EventHandler(this.OnActivateGame);
            //
            // _ListWorker
            //
            this._ListWorker.WorkerSupportsCancellation = true;
            this._ListWorker.DoWork += new System.ComponentModel.DoWorkEventHandler(this.DoDownloadList);
            this._ListWorker.RunWorkerCompleted += new System.ComponentModel.RunWorkerCompletedEventHandler(this.OnDownloadList);
            //
            // GamePicker
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(742, 292);
            this.Controls.Add(this._GameGrid);
            this.Icon = global::SAM.Picker.Resources.WindowIcon;
            this.Name = "GamePicker";
            this.Text = "Steam Achievement Manager 7.0 | Pick a game... Any game...";
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private GameGrid _GameGrid;
        private System.Windows.Forms.ImageList _LogoImageList;
        private System.Windows.Forms.Timer _CallbackTimer;
        private System.ComponentModel.BackgroundWorker _ListWorker;
    }
}
