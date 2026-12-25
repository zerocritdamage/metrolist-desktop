using System;
using System.Drawing;
using System.Windows.Forms;

// 1:1 port of ui/screens/settings/IntegrationsScreen.kt Last.fm configuration modal
class LastFmConfigDialog : M3DialogForm
{
    readonly M3CheckRow chkEnable;
    readonly M3TextField tbKey, tbSecret, tbSession;
    bool saved;

    LastFmConfigDialog() : base("Last.fm Scrobbling", Dimensions.Dp(420), Dimensions.Dp(376))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(18);

        chkEnable = AddCheckRow("Enable Last.fm scrobbling when listening", null,
            IntegrationsService.LastFmEnabled, pad, pad, dlgW - pad * 2, Dimensions.Dp(44));

        int y = chkEnable.Bottom + Dimensions.Dp(12);
        tbKey = AddLabeledTextField("API Key", IntegrationsService.LastFmApiKey, pad, ref y, dlgW, false);
        tbSecret = AddLabeledTextField("Shared Secret", IntegrationsService.LastFmSharedSecret, pad, ref y, dlgW, true);
        tbSession = AddLabeledTextField("Session Key", IntegrationsService.LastFmSessionKey, pad, ref y, dlgW, true);

        int botH = Dimensions.Dp(34);
        int botY = dlgH - botH - Dimensions.Dp(16);
        int toggleW = Dimensions.Dp(96);
        int actW = Math.Min(Dimensions.Dp(88), Math.Max(Dimensions.Dp(68), (dlgW - pad * 2 - toggleW - Dimensions.Dp(18)) / 2));

        FlatBtn btnToggle = AddActionButton("Show keys", M3ButtonStyle.Tonal, pad, botY, toggleW, botH);
        btnToggle.Click += delegate
        {
            bool mask = !tbSecret.UseSystemPasswordChar;
            tbSecret.UseSystemPasswordChar = mask;
            tbSession.UseSystemPasswordChar = mask;
            btnToggle.Text = mask ? "Show keys" : "Hide keys";
        };

        FlatBtn btnCancel = AddActionButton("Cancel", M3ButtonStyle.Outlined, dlgW - pad - actW * 2 - Dimensions.Dp(10), botY, actW, botH);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

        FlatBtn btnSave = AddActionButton("Save", M3ButtonStyle.Filled, dlgW - pad - actW, botY, actW, botH);
        btnSave.Click += delegate
        {
            IntegrationsService.LastFmEnabled = chkEnable.Checked;
            IntegrationsService.LastFmApiKey = (tbKey.Text ?? "").Trim();
            IntegrationsService.LastFmSharedSecret = (tbSecret.Text ?? "").Trim();
            IntegrationsService.LastFmSessionKey = (tbSession.Text ?? "").Trim();
            saved = true;
            DialogResult = DialogResult.OK;
            Close();
        };
    }

    public static new bool Show(IWin32Window owner)
    {
        using (LastFmConfigDialog dlg = new LastFmConfigDialog())
            return dlg.ShowDialog(owner) == DialogResult.OK && dlg.saved;
    }
}
