using System;
using System.Drawing;
using System.Windows.Forms;

// 1:1 port of ui/settings/AiTranslationSettings.kt & AiLyricsConnectionTestSetting.kt
class AiTranslationDialog : M3DialogForm
{
    readonly M3CheckRow chkEnable;
    readonly M3TextField tbUrl, tbModel, tbKey;
    readonly Label lblTest;
    bool saved;

    AiTranslationDialog() : base("AI Lyrics Translation", Dimensions.Dp(450), Dimensions.Dp(424))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(18);

        chkEnable = AddCheckRow("Use AI provider for lyrics translation", "Falls back to free translator if unavailable",
            IntegrationsService.AiTranslateEnabled, pad, pad, dlgW - pad * 2, Dimensions.Dp(48));

        int y = chkEnable.Bottom + Dimensions.Dp(12);
        tbUrl = AddLabeledTextField("Endpoint URL (OpenAI / OpenRouter compatible)", IntegrationsService.AiApiUrl, pad, ref y, dlgW, false);
        tbModel = AddLabeledTextField("Model", IntegrationsService.OpenRouterModel, pad, ref y, dlgW, false);

        string[] presets = { "google/gemini-2.5-flash", "openai/gpt-4o-mini", "deepseek/deepseek-chat" };
        int chipGap = Dimensions.Dp(6);
        int chipW = (dlgW - pad * 2 - chipGap * 2) / 3;
        int chipH = Dimensions.Dp(26);
        for (int i = 0; i < presets.Length; i++)
        {
            string mod = presets[i];
            FlatBtn chip = AddActionButton(mod, Theme.SurfaceContainerHigh, Theme.Text, pad + i * (chipW + chipGap), y, chipW, chipH);
            chip.Click += delegate { tbModel.Text = mod; };
        }
        y += chipH + Dimensions.Dp(10);

        AddSectionLabel("API Key", pad, y, dlgW - pad * 2, Dimensions.Dp(18), false);
        y += Dimensions.Dp(20);

        int eyeW = Dimensions.Dp(66);
        tbKey = AddTextField(pad, y, dlgW - pad * 2 - eyeW - Dimensions.Dp(8), Dimensions.Dp(32));
        tbKey.UseSystemPasswordChar = true;
        tbKey.Text = IntegrationsService.OpenRouterApiKey ?? "";

        FlatBtn btnEye = AddActionButton("Show", M3ButtonStyle.Outlined, tbKey.Right + Dimensions.Dp(8), y, eyeW, Dimensions.Dp(32));
        btnEye.Click += delegate
        {
            tbKey.UseSystemPasswordChar = !tbKey.UseSystemPasswordChar;
            btnEye.Text = tbKey.UseSystemPasswordChar ? "Show" : "Hide";
        };
        y += Dimensions.Dp(40);

        int testW = Dimensions.Dp(132);
        FlatBtn btnTest = AddActionButton("Test Connection", M3ButtonStyle.Tonal, pad, y, testW, Dimensions.Dp(32));

        lblTest = new Label();
        lblTest.Text = "";
        lblTest.ForeColor = Theme.Muted;
        lblTest.Font = Theme.Small;
        lblTest.TextAlign = ContentAlignment.MiddleLeft;
        lblTest.SetBounds(btnTest.Right + Dimensions.Dp(10), y, dlgW - pad - btnTest.Right - Dimensions.Dp(10), Dimensions.Dp(32));
        Controls.Add(lblTest);

        btnTest.Click += delegate
        {
            btnTest.Enabled = false;
            lblTest.ForeColor = Theme.Muted;
            lblTest.Text = "Testing connection...";
            IntegrationsService.TestAiConnectionAsync(tbUrl.Text, tbKey.Text, tbModel.Text, delegate(bool ok, string msg)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        btnTest.Enabled = true;
                        lblTest.ForeColor = ok ? Theme.Accent : Theme.Error;
                        lblTest.Text = msg ?? "";
                    }));
                }
                catch { }
            });
        };

        int botH = Dimensions.Dp(34);
        int botY = dlgH - botH - Dimensions.Dp(16);
        int actW = Dimensions.Dp(92);

        FlatBtn btnCancel = AddActionButton("Cancel", M3ButtonStyle.Outlined, dlgW - pad - actW * 2 - Dimensions.Dp(10), botY, actW, botH);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

        FlatBtn btnSave = AddActionButton("Save", M3ButtonStyle.Filled, dlgW - pad - actW, botY, actW, botH);
        btnSave.Click += delegate
        {
            IntegrationsService.AiTranslateEnabled = chkEnable.Checked;
            string ep = (tbUrl.Text ?? "").Trim();
            IntegrationsService.AiApiUrl = ep.Length > 0 ? ep : "https://openrouter.ai/api/v1/chat/completions";
            string mod = (tbModel.Text ?? "").Trim();
            IntegrationsService.OpenRouterModel = mod.Length > 0 ? mod : "google/gemini-2.5-flash";
            IntegrationsService.OpenRouterApiKey = (tbKey.Text ?? "").Trim();
            saved = true;
            DialogResult = DialogResult.OK;
            Close();
        };
    }

    public static new bool Show(IWin32Window owner)
    {
        using (AiTranslationDialog dlg = new AiTranslationDialog())
            return dlg.ShowDialog(owner) == DialogResult.OK && dlg.saved;
    }
}
