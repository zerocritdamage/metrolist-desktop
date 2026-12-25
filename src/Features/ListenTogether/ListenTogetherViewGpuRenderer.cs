using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

// ===============================================================
//  Direct2D GPU Document Pan & Slide Presenter for ListenTogetherView
// ===============================================================
partial class ListenTogetherView
{
    const int MaxGpuDocHeight = 2800;

    readonly GpuDocPresenter gpuDoc = new GpuDocPresenter();
    int gpuDocHitOriginScrollY = 0;

    bool HasVisibleInlineBox()
    {
        return (txtUsername != null && txtUsername.Visible) ||
               (txtRoomCode != null && txtRoomCode.Visible) ||
               (txtServerUrl != null && txtServerUrl.Visible);
    }

    bool CanUseGpuListenTogether()
    {
        return GpuDocPresenter.CanUse(this) && !HasVisibleInlineBox();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && CanUseGpuListenTogether())
        {
            if (TryPaintGpu())
            {
                Direct2DPresenter.ValidateWindow(Handle);
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    string BuildListenTogetherDocSig()
    {
        StringBuilder sb = new StringBuilder(256);
        sb.Append(Width).Append('|').Append(Dimensions.ScaleVersion).Append('|');
        sb.Append(Theme.Bg.ToArgb()).Append('|').Append(Theme.Accent.ToArgb()).Append('|');
        sb.Append(Theme.PrimaryContainer.ToArgb()).Append('|').Append(Theme.SecondaryContainer.ToArgb()).Append('|');
        sb.Append(Theme.LightMode ? '1' : '0').Append('|');
        sb.Append(settingsMode ? 'S' : 'M').Append(tabMode).Append('|');
        sb.Append(ListenTogetherService.IsConnected ? '1' : '0');
        sb.Append(ListenTogetherService.IsConnecting ? '1' : '0');
        sb.Append(ListenTogetherService.IsActive ? '1' : '0');
        sb.Append(ListenTogetherService.IsHost ? '1' : '0');
        sb.Append(ListenTogetherService.WaitingForApproval ? '1' : '0').Append('|');
        sb.Append(ListenTogetherService.RoomCode ?? "").Append('|');
        sb.Append(ListenTogetherService.Username ?? "").Append('|');
        sb.Append(ListenTogetherService.ServerUrl ?? "").Append('|');
        sb.Append(ListenTogetherService.StatusText ?? "").Append('|');
        sb.Append(roomCodeInput ?? "").Append('|');
        sb.Append(ListenTogetherService.MaxRoomSize).Append('|');
        sb.Append(ListenTogetherService.AutoApproveJoinRequests ? '1' : '0');
        sb.Append(ListenTogetherService.BringToFrontOnJoin ? '1' : '0');
        sb.Append(ListenTogetherService.SongVotingEnabled ? '1' : '0');
        sb.Append(ListenTogetherService.VotesRequired).Append('|');
        sb.Append(hoverBtn).Append('|').Append(hoverDynamicIdx).Append('|');
        sb.Append((DateTime.Now < copiedUntil) ? '1' : '0').Append('|');
        sb.Append((int)Math.Round(copyPillAnim * 60f)).Append('|');
        List<ListenTogetherUser> users = ListenTogetherService.GetUsersSnapshot();
        sb.Append('U').Append(users.Count);
        for (int i = 0; i < users.Count; i++)
            sb.Append(':').Append(users[i].UserId).Append(',').Append(users[i].Username).Append(',').Append(users[i].IsHost ? 'H' : 'G');
        List<ListenTogetherJoinRequest> pending = ListenTogetherService.GetPendingJoinRequestsSnapshot();
        sb.Append("|P").Append(pending.Count);
        for (int i = 0; i < pending.Count; i++)
            sb.Append(':').Append(pending[i].UserId).Append(',').Append(pending[i].Username);
        List<string> blocked = ListenTogetherService.GetBlockedUsersSnapshot();
        sb.Append("|B").Append(blocked.Count);
        for (int i = 0; i < blocked.Count; i++)
            sb.Append(':').Append(blocked[i]);
        return sb.ToString();
    }

    bool TryPaintGpu()
    {
        if (settingsMode && ListenTogetherService.IsActive)
        {
            settingsMode = false;
            HideInlineBoxes();
        }
        float enterY = (enterAnim < 0.999f) ? ((1f - enterAnim) * 14f) : 0f;
        int fadeA = enterAnim < 0.999f ? Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 150))) : 0;
        return gpuDoc.PresentScrollableDoc(
            Handle, Width, Height, MaxGpuDocHeight, scrollY, contentH,
            BuildListenTogetherDocSig(), "lt|",
            PaintDocumentToGraphics,
            delegate
            {
                if (gpuDocHitOriginScrollY != scrollY)
                {
                    ShiftListenTogetherHitsY(gpuDocHitOriginScrollY - scrollY);
                    gpuDocHitOriginScrollY = scrollY;
                }
            },
            enterY, fadeA);
    }

    void DisposeGpuResources()
    {
        gpuDoc.Dispose();
    }
}
