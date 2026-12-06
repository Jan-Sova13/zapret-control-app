namespace ZapretControlApp;

public partial class MainForm
{
    const int CompactWidth = 380;

    bool compact, warnShown, newVersionShown;
    Size normalClient;
    TableLayoutPanel compactRoot, cHead, cTop, cGame, cWarn, cFooter;

    void BuildCompact()
    {
        compactRoot = Grid(1, 3);
        compactRoot.Visible = false;
        Cols(compactRoot, Fill());
        Rows(compactRoot, Fill(), Abs(0), Abs(48));

        cHead = Grid(1, 5);
        cHead.BackColor = Surface;
        cHead.Padding = Ui.Pad(Ui.Margin);
        Rows(cHead, Abs(36), Abs(26), Abs(112), Abs(44), Abs(34));

        cTop = Grid(2, 1);
        cTop.BackColor = Surface;
        Cols(cTop, Fill(), Abs(140));
        cTop.MouseMove += (s, e) => TrayHideTip(e.Location);
        cTop.MouseLeave += (s, e) => TrayHideTip(new Point(-1, -1));

        cGame = Grid(2, 1);
        cGame.BackColor = Surface;
        Cols(cGame, Fill(), Abs(34));

        cHead.Controls.Add(cTop, 0, 0);
        cHead.Controls.Add(cGame, 0, 4);

        cWarn = Grid(3, 2);
        cWarn.BackColor = WarnBg;
        cWarn.Visible = false;
        Cols(cWarn, Fill(), Abs(114), Abs(112));
        Rows(cWarn, Fill(), Abs(46));

        cFooter = Grid(3, 2);
        cFooter.BackColor = Surface;
        cFooter.Padding = Ui.Pad(Ui.Margin, 7, Ui.Margin, 7);
        Cols(cFooter, Abs(158), Fill(), Abs(0));
        Rows(cFooter, Abs(0), Abs(34));
        var btnFull = Btn("Полный режим", Line, 150, 34);
        btnFull.Anchor = AnchorStyles.Left;
        btnFull.Click += (s, e) => SetCompact(false);
        cFooter.Controls.Add(btnFull, 0, 1);

        compactRoot.Controls.Add(cHead, 0, 0);
        compactRoot.Controls.Add(cWarn, 0, 1);
        compactRoot.Controls.Add(cFooter, 0, 2);
        Controls.Add(compactRoot);
    }

    /// <summary>Общие элементы переезжают между обычной и компактной раскладкой, а не дублируются.</summary>
    void PlaceCompact()
    {
        cTop.Controls.Add(lblStatus, 0, 0);
        btnTrayHide.Anchor = AnchorStyles.Right;
        cTop.Controls.Add(btnTrayHide, 1, 0);
        cHead.Controls.Add(lblSub, 0, 1);

        btnPower.Margin = Ui.Pad(0, 0, 0, 12);
        cHead.Controls.Add(btnPower, 0, 2);

        cbStrategy.Dock = DockStyle.Fill;
        cbStrategy.Margin = Ui.Pad(0, 0, 0, 10);
        cHead.Controls.Add(cbStrategy, 0, 3);

        cbGame.Dock = DockStyle.Fill;
        cbGame.Margin = Ui.Pad(0, 0, 10, 0);
        cGame.Controls.Add(cbGame, 0, 0);
        btnGameHelp.Anchor = AnchorStyles.Left;
        cGame.Controls.Add(btnGameHelp, 1, 0);

        lblWarn.Padding = Ui.Pad(Ui.Margin, 8, Ui.Margin, 0);
        lblWarn.TextAlign = ContentAlignment.TopLeft;
        cWarn.Controls.Add(lblWarn, 0, 0);
        cWarn.SetColumnSpan(lblWarn, 3);
        cWarn.Controls.Add(btnWarnRefresh, 1, 1);
        cWarn.Controls.Add(btnWarnClose, 2, 1);

        lblNewVersion.Margin = Padding.Empty;
        cFooter.Controls.Add(lblNewVersion, 0, 0);
        cFooter.SetColumnSpan(lblNewVersion, 3);
        btnGitHub.ShowRight = false;
        cFooter.Controls.Add(btnGitHub, 2, 1);
    }

    void PlaceNormal()
    {
        btnPower.Margin = Ui.Pad(0, 0, 16, 0);
        headerGrid.Controls.Add(btnPower, 0, 0);

        headerInfo.Controls.Add(lblStatus, 0, 0);
        btnTrayHide.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        headerInfo.Controls.Add(btnTrayHide, 2, 0);
        headerInfo.Controls.Add(lblSub, 0, 1);

        cbStrategy.Dock = DockStyle.None;
        cbStrategy.Width = Ui.S(280);
        cbStrategy.Margin = Ui.Pad(0, 0, 14, 0);
        cbGame.Dock = DockStyle.None;
        cbGame.Width = Ui.S(250);
        cbGame.Margin = Ui.Pad(0, 0, 10, 0);
        btnGameHelp.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        strategyRow.Controls.Add(cbStrategy);
        strategyRow.Controls.Add(cbGame);
        strategyRow.Controls.Add(cbIpset);
        strategyRow.Controls.Add(btnGameHelp);

        lblWarn.Padding = Ui.Pad(Ui.Margin, 0, 8, 0);
        lblWarn.TextAlign = ContentAlignment.MiddleLeft;
        pnlWarn.Controls.Add(lblWarn, 0, 0);
        pnlWarn.SetColumnSpan(lblWarn, 1);
        pnlWarn.Controls.Add(btnWarnRefresh, 1, 0);
        pnlWarn.Controls.Add(btnWarnClose, 2, 0);

        lblNewVersion.Margin = Ui.Pad(0, 0, 14, 0);
        footerGrid.Controls.Add(lblNewVersion, 2, 0);
        footerGrid.SetColumnSpan(lblNewVersion, 1);
        btnGitHub.ShowRight = true;
        footerGrid.Controls.Add(btnGitHub, 3, 0);
    }

    void SetCompact(bool on)
    {
        if (on == compact) return;
        if (on && compactRoot == null) BuildCompact();

        SuspendLayout();
        try
        {
            compact = on;
            if (on)
            {
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                normalClient = ClientSize;
                PlaceCompact();
                root.Visible = false;
                compactRoot.Visible = true;
                MaximizeBox = false;
            }
            else
            {
                PlaceNormal();
                compactRoot.Visible = false;
                root.Visible = true;
                MaximizeBox = true;
                MaximumSize = Size.Empty;
                MinimumSize = Ui.Sz(1180, 790);
                ClientSize = normalClient;
            }
            FitVersionButton();
            ApplyLayoutState();
        }
        finally { ResumeLayout(true); }

        if (Visible) FitToScreen();
        if (cfg.CompactMode != on)
        {
            cfg.CompactMode = on;
            cfg.Save();
        }
    }

    void SetWarnShown(bool show)
    {
        warnShown = show;
        ApplyLayoutState();
    }

    void ApplyLayoutState()
    {
        bool showNormalWarn = warnShown && !compact;
        pnlWarn.Visible = showNormalWarn;
        root.RowStyles[1].Height = showNormalWarn ? Ui.S(52) : 0;
        footerGrid.ColumnStyles[2].Width = newVersionShown && !compact ? Ui.S(300) : 0;
        if (compactRoot == null) return;
        cWarn.Visible = warnShown && compact;
        if (compact) SizeCompact();
    }

    void FitVersionButton()
    {
        float w = btnGitHub.NaturalWidth();
        if (compact) cFooter.ColumnStyles[2].Width = w;
        else footerGrid.ColumnStyles[3].Width = w;
    }

    int WarnHeightCompact()
    {
        int w = Ui.S(CompactWidth) - Ui.S(Ui.Margin) * 2;
        int text = TextRenderer.MeasureText(lblWarn.Text, lblWarn.Font, new Size(w, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left).Height;
        return text + Ui.S(8) + Ui.S(10) + Ui.S(46);
    }

    /// <summary>Ширина компактного окна фиксирована, высота следует за плашкой предупреждения и надписью о новой версии.</summary>
    void SizeCompact()
    {
        int head = Ui.S(Ui.Margin) * 2 + Ui.S(36) + Ui.S(26) + Ui.S(112) + Ui.S(44) + Ui.S(34);
        int warn = warnShown ? WarnHeightCompact() : 0;
        int label = newVersionShown ? Ui.S(34) : 0;
        int foot = Ui.S(14) + Ui.S(34) + label;
        compactRoot.RowStyles[1].Height = warn;
        compactRoot.RowStyles[2].Height = foot;
        cFooter.RowStyles[0].Height = label;

        var target = new Size(Ui.S(CompactWidth), head + warn + foot);
        if (ClientSize == target && MinimumSize == MaximumSize && !MaximumSize.IsEmpty) return;
        MinimumSize = Size.Empty;
        MaximumSize = Size.Empty;
        ClientSize = target;
        var locked = Size;
        MinimumSize = locked;
        MaximumSize = locked;
    }

    void FitToScreen()
    {
        var area = Screen.FromControl(this).WorkingArea;
        var b = Bounds;
        int x = Math.Max(area.Left, Math.Min(b.X, area.Right - b.Width));
        int y = Math.Max(area.Top, Math.Min(b.Y, area.Bottom - b.Height));
        if (x != b.X || y != b.Y) Location = new Point(x, y);
    }
}
