using System.Diagnostics;

namespace ZapretControlApp;

public partial class MainForm
{
    ReleaseInfo availableUpdate;
    System.Windows.Forms.Timer updateTimer;
    bool updateDialogOpen;

    void InitUpdates()
    {
        _ = Task.Run(AppUpdate.CleanupTemp);
        updateTimer = new System.Windows.Forms.Timer { Interval = 24 * 60 * 60 * 1000 };
        updateTimer.Tick += (s, e) => _ = BackgroundUpdateCheckAsync();
        updateTimer.Start();
        _ = BackgroundUpdateCheckAsync();
    }

    /// <summary>Тихая проверка: без релизов, без сети и при ошибках ничего не показывает.</summary>
    async Task BackgroundUpdateCheckAsync()
    {
        if (shuttingDown) return;
        if (cfg.AutoCheckZapret) _ = CheckZapretVersionAsync();
        if (!cfg.AutoCheckUpdates) return;
        var r = await AppUpdate.CheckAsync(CancellationToken.None);
        if (shuttingDown || IsDisposed || r.Status != UpdateStatus.Available) return;
        availableUpdate = r.Info;
        if (r.Info.Tag == cfg.SkippedVersion) return;
        ShowNewVersion();
        if (cfg.NotifiedVersion != r.Info.Tag)
        {
            cfg.NotifiedVersion = r.Info.Tag;
            cfg.Save();
            Notify("app-update", false, "Вышла новая версия программы", r.Info.Tag + " — нажмите, чтобы посмотреть.", ToolTipIcon.Info, () => { ShowMain(); ShowUpdateWindow(r.Info); });
        }
    }

    void ShowNewVersion()
    {
        if (shuttingDown || IsDisposed) return;
        newVersionShown = true;
        lblNewVersion.Visible = true;
        btnGitHub.LeftHighlight = true;
        ApplyLayoutState();
    }

    void HideNewVersion()
    {
        newVersionShown = false;
        lblNewVersion.Visible = false;
        btnGitHub.LeftHighlight = false;
        ApplyLayoutState();
    }

    async Task ManualUpdateCheckAsync()
    {
        Cursor = Cursors.AppStarting;
        UpdateCheck r;
        try { r = await AppUpdate.CheckAsync(CancellationToken.None); }
        finally { Cursor = Cursors.Default; }

        switch (r.Status)
        {
            case UpdateStatus.Failed:
                MessageBox.Show("Не удалось связаться с GitHub.", AppSettings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                break;
            case UpdateStatus.UpToDate:
                MessageBox.Show("У вас последняя версия (" + AppUpdate.Format(AppUpdate.Current) + ").", AppSettings.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                break;
            default:
                availableUpdate = r.Info;
                ShowNewVersion();
                ShowUpdateWindow(r.Info);
                break;
        }
    }

    void ShowVersionMenu()
    {
        var items = new[] { "GitHub: Zapret Control App", "Что нового", "Проверить обновления", "Сообщить о проблеме", "Открыть папку настроек и журналов" };
        PopupMenu.Show(btnGitHub, items, i =>
        {
            switch (i)
            {
                case 0: OpenUrl(AppUpdate.RepoUrl); break;
                case 1: ShowWhatsNew(); break;
                case 2: _ = ManualUpdateCheckAsync(); break;
                case 3: OpenUrl(AppUpdate.RepoUrl + "/issues"); break;
                default:
                    try
                    {
                        Directory.CreateDirectory(AppSettings.Dir);
                        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppSettings.Dir + "\"") { UseShellExecute = true });
                    }
                    catch (Exception ex) { AddLog("Не удалось открыть папку: " + ex.Message); }
                    break;
            }
        }, btnGitHub.LeftBounds.X, true, Ui.S(340));
    }

    Form Dlg(string title, int w, int h)
    {
        var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.None, ClientSize = Ui.Sz(w, h),
            BackColor = Bg, ForeColor = TextC, Font = Fonts.Body,
        };
        f.HandleCreated += (s, e) => Native.SetDarkTitleBar(f.Handle, P.Dark);
        return f;
    }

    FlowLayoutPanel ButtonRow()
        => new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, Padding = Ui.Pad(0, 10, 0, 0), WrapContents = false, Margin = Padding.Empty };

    /// <summary>Нижний ряд окна: «Закрыть» всегда у правого края, остальные кнопки слева.</summary>
    Control CloseRow(Form f, params RoundButton[] left)
    {
        var row = Grid(2, 1);
        row.Padding = Ui.Pad(0, 10, 0, 0);
        Cols(row, Fill(), Abs(120));

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Bg, WrapContents = false, Margin = Padding.Empty };
        foreach (var b in left)
        {
            b.Margin = Ui.Pad(0, 0, 10, 0);
            flow.Controls.Add(b);
        }

        var bClose = Btn("Закрыть", Accent, 120, 34);
        bClose.Anchor = AnchorStyles.Right;
        bClose.Click += (s, e) => f.Close();
        row.Controls.Add(flow, 0, 0);
        row.Controls.Add(bClose, 1, 0);
        return row;
    }

    /// <summary>Справка по значку «?»: текст на подложке, высота окна подбирается под текст.</summary>
    void ShowInfo(string title, string text, int width = 640)
    {
        using var f = Dlg(title, width, 100);
        int textW = Ui.S(width) - Ui.S(Ui.Margin) * 2 - Ui.S(24);
        int textH = TextRenderer.MeasureText(text, Fonts.Body, new Size(textW, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top).Height;
        f.ClientSize = new Size(Ui.S(width), textH + Ui.S(16) + Ui.S(Ui.Margin) * 2 + Ui.S(54));

        var root = Grid(1, 2);
        root.Padding = Ui.Pad(Ui.Margin);
        Rows(root, Fill(), Abs(54));
        root.Controls.Add(new Note { Dock = DockStyle.Fill, BackColor = Surface, ForeColor = TextC, Font = Fonts.Body, Margin = Padding.Empty, Text = text }, 0, 0);
        root.Controls.Add(CloseRow(f), 0, 1);
        f.Controls.Add(root);
        f.ShowDialog(this);
    }

    bool whatsNewOpen;

    void ShowWhatsNew()
    {
        if (whatsNewOpen) return;
        whatsNewOpen = true;
        try
        {
            using var f = Dlg("Что нового", 860, 600);
            var root = Grid(1, 2);
            root.Padding = Ui.Pad(Ui.Margin);
            Rows(root, Fill(), Abs(54));

            var host = new ScrollHost { Dock = DockStyle.Fill, BackColor = Bg, Margin = Padding.Empty };
            host.Content.BackColor = Bg;
            host.Content.Controls.Add(Caption("Загрузка…", Fonts.Body, Muted, 30));
            root.Controls.Add(host, 0, 0);
            root.Controls.Add(CloseRow(f), 0, 1);

            f.Controls.Add(root);
            f.Shown += async (s, e) =>
            {
                var list = await AppUpdate.GetReleasesAsync(CancellationToken.None);
                if (!host.IsDisposed) FillWhatsNew(host.Content, list);
            };
            f.ShowDialog(this);
        }
        finally { whatsNewOpen = false; }
    }

    /// <summary>Сверху новые версии, затем установленная и предыдущие.</summary>
    void FillWhatsNew(VStack c, List<ReleaseNote> list)
    {
        c.SuspendLayout();
        foreach (var x in c.Controls.Cast<Control>().ToList()) { c.Controls.Remove(x); x.Dispose(); }
        if (list == null || list.Count == 0)
            c.Controls.Add(Caption(list == null ? "Не удалось связаться с GitHub." : "Описаний релизов пока нет.", Fonts.Body, Muted, 30));
        else
        {
            var cur = AppUpdate.Current;
            foreach (var r in list)
            {
                string title = r.Tag;
                Color color = TextC;
                if (r.Version > cur) { title += " — новая версия"; color = DangerText; }
                else if (r.Version == cur) { title += " — установлена сейчас"; color = AccentLight; }

                var head = Caption(title, Fonts.Heading, color, 32);
                head.Margin = Ui.Pad(0, 0, 0, 4);
                c.Controls.Add(head);
                c.Controls.Add(new FitNote
                {
                    BackColor = Surface, ForeColor = TextC, Font = Fonts.Body, Height = Ui.S(60), Margin = Ui.Pad(0, 0, 0, 18),
                    Text = AppUpdate.PlainNotes(r.Notes),
                });
            }
        }
        c.ResumeLayout(true);
    }

    void ShowAbout()
    {
        using var f = Dlg("О программе", 760, 600);
        var root = Grid(1, 3);
        root.Padding = Ui.Pad(Ui.Margin);
        Rows(root, Abs(34), Fill(), Abs(54));

        root.Controls.Add(Caption(AppSettings.AppName + "  " + AppUpdate.Format(AppUpdate.Current), Fonts.Heading, TextC, 34), 0, 0);

        var box = new LinkText { Dock = DockStyle.Fill, BackColor = Surface, ForeColor = TextC, Margin = Padding.Empty };
        box.LinkClicked += OpenUrl;
        root.Controls.Add(box, 0, 1);

        var bRepo = Btn("GitHub: Zapret Control App", Line, 260, 34);
        var bZapret = Btn("GitHub: Zapret (Flowseal)", Line, 240, 34);
        bRepo.Click += (s, e) => OpenUrl(AppUpdate.RepoUrl);
        bZapret.Click += (s, e) => OpenUrl("https://github.com/Flowseal/zapret-discord-youtube");
        root.Controls.Add(CloseRow(f, bRepo, bZapret), 0, 2);

        f.Controls.Add(root);
        f.Shown += (s, e) => box.SetContent(new (string Text, string Url)[]
        {
            ("Лицензия: ", null),
            ("GNU GPL-3.0", "https://www.gnu.org/licenses/gpl-3.0.html"),
            (".\nОболочка для ", null),
            ("Zapret (Flowseal/zapret-discord-youtube)", "https://github.com/Flowseal/zapret-discord-youtube"),
            (": запускает winws, подбирает стратегии, следит за работой Zapret. " +
             "Сам Zapret — отдельный проект, устанавливается и обновляется кнопкой «Установить Zapret» / «Обновить Zapret» / «Переустановить Zapret».\n\n" +
             "Что программа делает в системе:\n" +
             "• Хранит настройки (в том числе тему и режим интерфейса), журнал сбоев crash.log, бэкапы списков и временные файлы обновления в %AppData%\\Zapret Control App. Всё это удаляется кнопкой «Удалить все настройки» (продвинутый режим).\n" +
             "• Пока Zapret включён: работает winws и загружен драйвер WinDivert. При выключении, закрытии или падении программы winws завершается, драйвер выгружается.\n" +
             "• TCP timestamps: если выключены, включаются на время работы и возвращаются обратно (если программа упадёт, вернутся при следующем запуске). Можно отключить в настройках (продвинутый режим).\n" +
             "• Автозапуск (только если стоит галочка): задача планировщика «Zapret Control App» — нужна, чтобы стартовать сразу с правами администратора. Снимете галочку — задача удалится.\n" +
             "• Сторожевой режим (включён по умолчанию): пока Zapret включён, раз в несколько минут открывает 2–4 сайта выбранных сервисов; после сна, смены сети или падения winws перезапускает Zapret. Настройки системы при этом не меняются.\n" +
             "• Значок в трее и уведомления Windows показывают состояние и важные события; значок можно убрать в настройках.\n" +
             "• Диагностика только читает состояние системы (процессы, службы, реестр, DNS, время) и ничего не меняет.\n" +
             "• Сеть: запросы к сайтам для проверок; к api.github.com и github.com — для проверки и загрузки обновлений программы и Zapret (при запуске и раз в сутки, можно отключить) и для окна «Что нового» (по открытию). Zapret скачивается только по кнопкам «Установить Zapret», «Обновить Zapret» и «Переустановить Zapret».\n" +
             "• Обновление программы: по кнопке «Установить и перезапустить» новый exe скачивается в %AppData%\\Zapret Control App\\update, проверяется контрольная сумма, после выхода из программы текущий exe заменяется.\n" +
             "• Hosts, настройки DNS, службы Windows и реестр не меняются (кроме временной службы драйвера WinDivert и задачи автозапуска).", null),
        }, AccentLight);
        f.ShowDialog(this);
    }

    void ShowLinkDialog(Form owner, string title, string text, string url)
    {
        using var f = Dlg(title, 620, 280);
        var root = Grid(1, 2);
        root.Padding = Ui.Pad(Ui.Margin);
        Rows(root, Fill(), Abs(54));

        var box = new LinkText { Dock = DockStyle.Fill, BackColor = Surface, ForeColor = TextC, Margin = Padding.Empty };
        box.LinkClicked += OpenUrl;
        root.Controls.Add(box, 0, 0);
        root.Controls.Add(CloseRow(f), 0, 1);

        f.Controls.Add(root);
        f.Shown += (s, e) => box.SetContent(new (string Text, string Url)[] { (text, null), (url, url) }, AccentLight);
        f.ShowDialog(owner);
    }

    void ShowUpdateWindow(ReleaseInfo info)
    {
        if (info == null || updateDialogOpen) return;
        updateDialogOpen = true;
        bool install = false;
        CancellationTokenSource dl = null;
        try
        {
            using var f = Dlg("Обновление программы", 860, 560);
            bool noSum = info.AssetUrl != null && info.Sha256 == null;
            var root = Grid(1, 5);
            root.Padding = Ui.Pad(Ui.Margin);
            Rows(root, Abs(36), Fill(), Abs(noSum || info.AssetUrl == null ? 64 : 0), Abs(30), Abs(54));

            root.Controls.Add(Caption("Доступна версия " + info.Tag + " (сейчас " + AppUpdate.Format(AppUpdate.Current) + ")", Fonts.Heading, TextC, 36), 0, 0);

            var host = new ScrollHost { Dock = DockStyle.Fill, BackColor = Bg, Margin = Padding.Empty };
            host.Content.BackColor = Bg;
            host.Content.Controls.Add(new FitNote { BackColor = Surface, ForeColor = TextC, Font = Fonts.Body, Height = Ui.S(60), Text = AppUpdate.PlainNotes(info.Notes) });
            root.Controls.Add(host, 0, 1);

            if (noSum || info.AssetUrl == null)
            {
                var warn = new FitNote
                {
                    BackColor = Bg, ForeColor = DangerText, Font = Fonts.Body, Dock = DockStyle.Fill, Margin = Ui.Pad(0, 8, 0, 0),
                    Text = info.AssetUrl == null
                        ? "В релизе нет файла, который можно установить автоматически. Скачайте программу вручную."
                        : "В релизе нет контрольной суммы: проверить целостность файла не получится. Устанавливайте, только если доверяете источнику.",
                };
                root.Controls.Add(warn, 0, 2);
            }

            var pg = Grid(2, 1);
            Cols(pg, Abs(420), Fill());
            var bar = new ThinProgress { Dock = DockStyle.Fill, Margin = Ui.Pad(0, 9, 12, 9), BackColor = Surface, ForeColor = AccentLight, Visible = false };
            var lbl = Caption("", Fonts.Body, Muted, 30);
            lbl.Dock = DockStyle.Fill;
            pg.Controls.Add(bar, 0, 0);
            pg.Controls.Add(lbl, 1, 0);
            root.Controls.Add(pg, 0, 3);

            var row = ButtonRow();
            var bInstall = Btn("Установить и перезапустить", Accent, 250, 34);
            var bManual = Btn("Скачать вручную", Line, 170, 34);
            var bSkip = Btn("Пропустить эту версию", Line, 210, 34);
            var bLater = Btn("Позже", Line, 100, 34);
            var bCancel = Btn("Отмена", Danger, 110, 34);
            bInstall.Margin = bManual.Margin = bSkip.Margin = bLater.Margin = bCancel.Margin = Ui.Pad(0, 0, 10, 0);
            bInstall.Enabled = info.AssetUrl != null;
            bCancel.Visible = false;
            row.Controls.AddRange(new Control[] { bInstall, bManual, bSkip, bLater, bCancel });
            root.Controls.Add(row, 0, 4);

            bManual.Click += (s, e) => OpenUrl(info.PageUrl);
            bLater.Click += (s, e) => f.Close();
            bSkip.Click += (s, e) =>
            {
                cfg.SkippedVersion = info.Tag;
                cfg.Save();
                HideNewVersion();
                f.Close();
            };
            bCancel.Click += (s, e) => dl?.Cancel();
            f.FormClosing += (s, e) => dl?.Cancel();

            bInstall.Click += async (s, e) =>
            {
                if (autoRunning || updating || restarting || diagRunning)
                {
                    MessageBox.Show("Сначала дождитесь окончания автоподбора, диагностики или обновления.", AppSettings.AppName);
                    return;
                }
                if (AnyListDirty &&
                    MessageBox.Show("В списках есть несохранённые правки, при установке они будут потеряны. Продолжить?", "Обновление", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;

                bInstall.Visible = bManual.Visible = bSkip.Visible = bLater.Visible = false;
                bCancel.Visible = true;
                bar.Visible = true;
                bar.Value = 0;
                lbl.ForeColor = Muted;
                lbl.Text = "Загрузка…";
                updating = true;
                dl = new CancellationTokenSource();
                string exe = null;
                bool active = true;
                try
                {
                    var progress = new Progress<(long Done, long Total)>(p =>
                    {
                        if (!active) return;
                        if (p.Total > 0) { bar.Maximum = (int)Math.Max(1, p.Total / 1024); bar.Value = (int)(p.Done / 1024); }
                        lbl.Text = "Загружено " + (p.Done / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " МБ";
                    });
                    exe = await AppUpdate.DownloadAsync(info, progress, dl.Token);
                }
                catch (OperationCanceledException) { active = false; lbl.Text = "Загрузка отменена."; }
                catch (Exception ex)
                {
                    active = false;
                    AddLog("Обновление программы: " + ex.Message);
                    lbl.ForeColor = DangerText;
                    lbl.Text = "Не удалось загрузить обновление.";
                    ShowLinkDialog(f, "Обновление", ex.Message + "\n\nСтарая версия осталась рабочей. Можно скачать обновление вручную:\n", info.PageUrl);
                }
                finally
                {
                    active = false;
                    updating = false;
                    dl.Dispose();
                    dl = null;
                }

                if (exe != null)
                {
                    string err = AppUpdate.LaunchInstaller(exe, runner.IsRunning);
                    if (err == null) { install = true; f.Close(); return; }
                    AddLog("Обновление программы: не удалось запустить установщик: " + err);
                    ShowLinkDialog(f, "Обновление", "Не удалось запустить установку: " + err + "\n\nСкачайте обновление вручную:\n", info.PageUrl);
                }
                bar.Visible = false;
                bCancel.Visible = false;
                bInstall.Visible = bManual.Visible = bSkip.Visible = bLater.Visible = true;
                bInstall.Enabled = info.AssetUrl != null;
            };

            f.Controls.Add(root);
            f.ShowDialog(this);
        }
        finally { updateDialogOpen = false; }

        if (install)
        {
            AddLog("Установка обновления: программа закрывается, Zapret будет включён после запуска новой версии.");
            forceClose = true;
            Close();
        }
    }
}
