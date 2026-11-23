using System.Windows.Forms;

namespace sweepnet
{
    partial class TextInputForm
    {
        private TextBox textBox1;
        private Button button1;

        private void InitializeComponent()
        {
            textBox1 = new TextBox();
            button1 = new DialogButton();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
        }
    }
}
