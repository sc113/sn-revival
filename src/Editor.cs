using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class Editor : ResizableWindow
    {
        private readonly WikiPageEditor page;
        private readonly CoreOperations connection;
        private readonly Element article;
        private bool saving;
        internal bool Reviewed { get; private set; }

        public Editor(WikiPageEditor page, CoreOperations connection, Element article)
        {
            this.page = page;
            this.connection = connection;
            this.article = article;
            InitializeLayout();
        }

        private void GoToLine(object sender, EventArgs e)
        {
            if (!int.TryParse(textBox1.Text, out int line))
            {
                MessageBox.Show(this, "It must be a number!".T(), Text);
                return;
            }
            int position = lineNumbers.StartOfLine(line);
            if (position < 0)
            {
                MessageBox.Show(this, "Out of limits!".T(), Text);
                return;
            }
            text.Focus();
            text.Select(position, 0);
            text.ScrollToCaret();
            lineNumbers.Invalidate();
        }

        private async void Editor_Shown(object sender, EventArgs e)
        {
            try
            {
                await Task.Run(page.Load);
                if (IsDisposed || Disposing)
                    return;
                Text = $"{"Editor".T()} — {page.Revision.Title}";
                text.Text = page.Revision.Text;
                text.ReadOnly = false;
                DesktopTheme.StyleInput(text);
                text.BorderStyle = BorderStyle.None;
                text.Parent.BackColor = text.BackColor;
                savebutton.Enabled = true;
                text.Focus();
            }
            catch (Exception error)
            {
                if (IsDisposed || Disposing)
                    return;
                MessageBox.Show(this, "Error while loading!".T() + Environment.NewLine + error.Message, "Editor".T());
                Close();
            }
        }

        private async void SaveArticle(object sender, EventArgs e)
        {
            if (comm.TextLength > 100)
            {
                MessageBox.Show(this, "Summary is longer than it should be!".T(), Text);
                return;
            }
            if (text.TextLength == 0)
            {
                MessageBox.Show(this, "You are not supposed to clear the text!".T(), Text);
                return;
            }

            string summary = comm.Text;
            string content = text.Text;
            bool isMinor = minor.Checked;
            bool shouldReview = review.Checked;
            SetSaving(true);
            try
            {
                long revision = await Task.Run(() => page.Save(content, summary, isMinor));
                if (revision > 0)
                {
                    if (article != null)
                    {
                        article.curr_id = revision;
                        connection.UpdateDiff(article);
                    }
                    if (shouldReview)
                    {
                        connection.Review(revision);
                        Reviewed = true;
                    }
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "Error occured while applying the changes: ".T() + error.Message, Text);
                return;
            }
            finally { SetSaving(false); }
            Close();
        }

        private void SetSaving(bool value)
        {
            saving = value;
            UseWaitCursor = value;
            text.ReadOnly = comm.ReadOnly = value;
            savebutton.Enabled = closebutton.Enabled = minor.Enabled = review.Enabled = !value;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (saving && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = true;
        }

        private void text_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && !e.Alt && e.KeyCode == Keys.V && !text.ReadOnly)
            {
                text.Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
                e.SuppressKeyPress = true;
            }
        }

        private void text_LinkClicked(object sender, LinkClickedEventArgs e)
        {
            MainForm.OpenUrl(e.LinkText);
        }

    }
}
