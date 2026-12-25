using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

// ===============================================================
class DrawerHeader
{
    public string Title = "";
    public string Subtitle = "";
    public string ImgKey = "";
    public List<KeyValuePair<string, string>> Artists;
    public bool IsArtist;
    public IK FallbackIcon = IK.Note;
    public int ArtStyle = -1;
    public bool Explicit = false;
    public string Bio = "";
    public bool ShowLike;
    public bool IsLiked;
    public Action OnLike;
    public bool ShowPlay;
    public Action OnPlay;
    public Action<string, string> OnArtistLinkClicked;
}

class DrawerPrimaryAction
{
    public IK Icon;
    public string Label = "";
    public bool Enabled = true;
    public bool KeepOpen;
    public Action OnClick;
    public Action OnAltClick;
}

class DrawerActionItem
{
    public IK Icon;
    public string Title = "";
    public string Subtitle = "";
    public bool Enabled = true;
    public bool Danger;
    public bool IsChecked;
    public bool HasSwatch;
    public Color SwatchColor;
    public bool KeepOpen;
    public Action OnClick;
}

class DrawerActionGroup
{
    public List<DrawerActionItem> Items = new List<DrawerActionItem>();
}

class DrawerModel
{
    public DrawerHeader Header;
    public bool ShowVolume;
    public int Volume = 80;
    public bool Muted;
    public Action<int> OnVolumeChanged;
    public Action<int> OnVolumeCommitted;
    public Action OnToggleMute;
    public List<DrawerPrimaryAction> PrimaryActions = new List<DrawerPrimaryAction>();
    public List<DrawerActionGroup> Groups = new List<DrawerActionGroup>();
    public string FooterText = "";
    public Func<DrawerModel> RefreshBuilder;
}
