using System.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

public sealed partial class MainForm
{
    #region Dialogs, Logging & Visual Showcase Capture

    private string? PromptTextDialog(string title, string prompt, string defaultValue)
    {
        using var dlg = new Form
        {
            Text = title, AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(460), S(178))
        };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 1, RowCount = 3 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var txt = new AtelierTextBox { Dock = DockStyle.Top, Text = defaultValue, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(0, S(8), 0, S(8)) };
        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var ok = new AtelierButton { Text = "Save", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(96), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var cancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(92), S(34)), CornerRadius = 17 };
        ok.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        panel.Controls.Add(new Label { Text = prompt, AutoSize = true, ForeColor = AtelierPalette.Mist }, 0, 0);
        panel.Controls.Add(txt, 0, 1);
        panel.Controls.Add(btns, 0, 2);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : null;
    }

    private async Task ConfigureLanModeDialogAsync()
    {
        var ips = UniversalEmulatorService.GetLocalLanIpv4Addresses();
        int port = (int)_numServerPort.Value;
        var suggestedIp = !string.IsNullOrWhiteSpace(_settings.LanServerIp) ? _settings.LanServerIp : (ips.FirstOrDefault() ?? "192.168.1.10");

        var prevLanBind = _settings.EnableLanBind;
        using var dlg = new Form
        {
            Text = "LAN / Real Android Phone Mode", AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(560), S(364))
        };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 1, RowCount = 5 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = $"Detected PC LAN IP(s): {(ips.Count > 0 ? string.Join(", ", ips) : "(unknown)")}\nDefault ADB Reverse mode binds 127.0.0.1 (no Windows Firewall prompt).\nEnable 0.0.0.0 bind below only when playing over Wi-Fi / LAN.", AutoSize = true, MaximumSize = new Size(S(520), 0), ForeColor = AtelierPalette.Mist }, 0, 0);
        var txtUrl = new AtelierTextBox { Dock = DockStyle.Top, Text = $"http://{suggestedIp}:{port}", Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(0, S(10), 0, S(8)) };
        panel.Controls.Add(txtUrl, 0, 1);
        var chkLanBind = new AtelierCheckBox { Text = $"Bind server on 0.0.0.0 (Allow LAN / Phone; TCP {port})", Checked = _settings.EnableLanBind, Height = S(28), Dock = DockStyle.Top, ForeColor = AtelierPalette.Parchment, Margin = new Padding(0, 0, 0, S(8)) };
        panel.Controls.Add(chkLanBind, 0, 2);
        panel.Controls.Add(new Label { Text = "Or place 'ao_server_url.txt' manually inside:\n/sdcard/Android/data/jp.nhnpa.SJAO/files/ao_server_url.txt\nWi-Fi: unplug USB/ADB, click '▶ Server' (not PLAY) on PC, then launch the game directly on your phone.", AutoSize = true, MaximumSize = new Size(S(520), 0), ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.UiFamily, 8.8f), Margin = new Padding(0, 0, 0, S(10)) }, 0, 3);
        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        var btnPush = new AtelierButton { Text = "Push URL to Device", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(154), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var btnReset = new AtelierButton { Text = "Reset ADB Reverse", Style = AtelierButtonStyle.Amber, Size = new Size(S(142), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var btnApply = new AtelierButton { Text = "Save Bind", Style = AtelierButtonStyle.Blue, Size = new Size(S(96), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var btnClose = new AtelierButton { Text = "Close", Style = AtelierButtonStyle.Glass, Size = new Size(S(84), S(34)), CornerRadius = 17, Margin = Padding.Empty };
        btnPush.Click += (_, _) => { dlg.Tag = "PUSH:" + txtUrl.Text.Trim(); dlg.DialogResult = DialogResult.OK; };
        btnReset.Click += (_, _) => { dlg.Tag = "RESET"; dlg.DialogResult = DialogResult.OK; };
        btnApply.Click += (_, _) => { dlg.Tag = "APPLY"; dlg.DialogResult = DialogResult.OK; };
        btnClose.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([btnPush, btnReset, btnApply, btnClose]);
        panel.Controls.Add(btns, 0, 4);
        dlg.Controls.Add(panel);
        dlg.CancelButton = btnClose;
        var dlgResult = dlg.ShowDialog(this);

        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        var action = dlg.Tag as string ?? string.Empty;
        if (dlgResult != DialogResult.OK)
            return;

        if (action == "APPLY")
        {
            _settings.EnableLanBind = chkLanBind.Checked;
            _settings.Save(_appRoot);
            AppendLauncherLog($"[LAN] Server bind set to {(_settings.EnableLanBind ? "0.0.0.0 (LAN)" : "127.0.0.1 (Local)")}.", Color.LightSkyBlue);
            if (_serverProcess?.IsRunning == true && chkLanBind.Checked != prevLanBind)
            {
                await StopServerCoreAsync();
                await StartServerCoreAsync(port);
            }
            return;
        }
        if (action == "RESET")
        {
            _settings.EnableLanBind = false;
            _settings.Save(_appRoot);
            if (!string.IsNullOrWhiteSpace(serial) && File.Exists(adb))
            {
                var r = await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, null);
                if (r.Ok)
                    AppendLauncherLog("[LAN] Reset to ADB Reverse (127.0.0.1 bind, no Firewall prompt).", AtelierPalette.EmeraldBright);
                else
                    AppendLauncherLog($"[LAN WARN] Server bind reset to 127.0.0.1 locally, but failed to remove {UniversalEmulatorService.ServerUrlFileName} on '{serial}': {r.Message}", Color.Gold);
            }
            else
            {
                AppendLauncherLog($"[LAN WARN] Server bind reset to 127.0.0.1 locally, but no ADB device was connected to remove {UniversalEmulatorService.ServerUrlFileName}.", Color.Gold);
            }
            if (_serverProcess?.IsRunning == true && prevLanBind)
            {
                await StopServerCoreAsync();
                await StartServerCoreAsync(port);
            }
        }
        else if (action.StartsWith("PUSH:"))
        {
            var url = action["PUSH:".Length..].Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
            {
                AppendLauncherLog($"[LAN ERR] Invalid URL: '{url}'. Must start with http:// or https://.", AtelierPalette.CrimsonBright);
                MessageBox.Show(this, $"Invalid server URL:\n{url}\n\nPlease enter a valid http:// or https:// URL (for example: http://192.168.1.10:{port}).", "Invalid LAN URL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _settings.EnableLanBind = true;
            _settings.LanServerIp = u.Host;
            _settings.Save(_appRoot);
            if (string.IsNullOrWhiteSpace(serial) || !File.Exists(adb))
            {
                var warnMsg = $"Server bind has been enabled on 0.0.0.0 (port {port}), but no ADB device is connected to push {UniversalEmulatorService.ServerUrlFileName}.\n\nConnect your device via ADB or create '/sdcard/Android/data/{_settings.PackageName}/files/{UniversalEmulatorService.ServerUrlFileName}' manually containing:\n{url}";
                AppendLauncherLog($"[LAN WARN] {warnMsg.Replace('\n', ' ')}", Color.Gold);
                MessageBox.Show(this, warnMsg, "LAN Bind Enabled (No ADB Device)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                var r = await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, url);
                AppendLauncherLog($"[LAN] {r.Message}", r.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
            }
            if (_serverProcess?.IsRunning == true && !prevLanBind)
            {
                await StopServerCoreAsync();
                await StartServerCoreAsync(port);
            }
        }
    }

    private void ShowPathsDialog()
    {
        using var dlg = new Form
        {
            Text = "ADB Paths & Update Feed URL", AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.4f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(660), S(300))
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 2, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 3; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var txtAdb = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.AdbExePath, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)), PlaceholderText = "(Auto-uses tools/adb/adb.exe)" };
        var txtMuMu = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.MuMuManagerPath, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)) };
        var txtPkg = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.PackageName, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)) };
        var txtFeed = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.UpdateFeedUrl, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)), PlaceholderText = PatchService.DefaultUpdateFeedUrl };

        grid.Controls.Add(MakeInlineLabel("adb.exe (optional):"), 0, 0); grid.Controls.Add(txtAdb, 1, 0);
        grid.Controls.Add(MakeInlineLabel("MuMuManager.exe:"), 0, 1); grid.Controls.Add(txtMuMu, 1, 1);
        grid.Controls.Add(MakeInlineLabel("Package Name:"), 0, 2); grid.Controls.Add(txtPkg, 1, 2);
        grid.Controls.Add(MakeInlineLabel("Update Feed URL:"), 0, 3); grid.Controls.Add(txtFeed, 1, 3);

        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var ok = new AtelierButton { Text = "Save", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(98), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var cancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(90), S(34)), CornerRadius = 17 };
        ok.Click += (_, _) =>
        {
            _settings.AdbExePath = txtAdb.Text.Trim();
            _settings.MuMuManagerPath = txtMuMu.Text.Trim();
            _settings.PackageName = txtPkg.Text.Trim();
            _settings.UpdateFeedUrl = txtFeed.Text.Trim();
            _settings.Save(_appRoot);
            RefreshVersionBadge();
            dlg.DialogResult = DialogResult.OK;
        };
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        grid.Controls.Add(btns, 0, 4);
        grid.SetColumnSpan(btns, 2);
        dlg.Controls.Add(grid);
        dlg.ShowDialog(this);
    }

    private async Task RunCaptureUiShowcaseAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        void SaveShot(string name)
        {
            Invalidate(true);
            Update();
            using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize);
            }
            bmp.Save(Path.Combine(outDir, name), System.Drawing.Imaging.ImageFormat.Png);
        }

        // Bring to front cleanly before screen capture
        TopMost = true;
        Activate();
        BringToFront();

        // 1. Main clean hero view (collect ~20 live frames of PaintHeroScene perf!)
        _hero.State.ForceActive = true;
        _hero.State.BundlesReady = true;
        _hero.State.StatusText = "Ready  •  MuMu Player 12 (127.0.0.1:16416)  •  Game: EN";
        _hero.State.StatusDotColor = AtelierPalette.EmeraldBright;
        _hero.Invalidate();
        await Task.Delay(750);
        SaveShot("ui_new_01_main.png");
        string heroPerf = _hero.GetHeroFramePerfSummary();

        // 2. Account popover open (wait for 135ms fade-in snapshot animation)
        ToggleAccountPopover();
        await Task.Delay(280);
        SaveShot("ui_new_02_popover.png");

        // Close popover cleanly to measure close perf too
        CloseOverlays();
        await Task.Delay(250);

        // 3. Slide-out Drawer: Game & Data (wait for 170ms slide-in snapshot animation)
        OpenDrawerTab("game");
        await Task.Delay(320);
        SaveShot("ui_new_03_drawer_game.png");

        // 4. Slide-out Drawer: Settings
        OpenDrawerTab("settings");
        await Task.Delay(180);
        SaveShot("ui_new_04_drawer_settings.png");

        // 5. Rounded AtelierDropdown popup open on Settings tab
        _cmbLanguage.OpenDropDown();
        await Task.Delay(160);
        SaveShot("ui_new_05_drawer_settings_dropdown.png");
        _cmbLanguage.CloseDropDown();
        await Task.Delay(120);

        // 6. Dev Tools tab (Dev Mode only)
        if (!_isReleaseMode)
        {
            OpenDrawerTab("dev");
            await Task.Delay(180);
            SaveShot("ui_new_06_drawer_dev.png");
        }

        // Measure drawer close animation perf
        CloseOverlays();
        await Task.Delay(260);

        _hero.State.ForceActive = false;
        File.WriteAllText(Path.Combine(outDir, "_anim_perf.txt"), heroPerf + Environment.NewLine + _hero.GetLastAnimPerfSummary());
        TopMost = false;
    }

    private GmToolForm EnsureGmToolForm(int? portOverride = null)
    {
        if (_gmToolForm is null || _gmToolForm.IsDisposed)
        {
            var ctx = new GmHostContext(
                _appRoot,
                () => portOverride ?? (_runningServerPort > 0 ? _runningServerPort : (int)_numServerPort.Value),
                () => _serverProcess?.IsRunning == true,
                () => StartServerCoreAsync(portOverride ?? (int)_numServerPort.Value),
                async () =>
                {
                    await StopServerCoreAsync();
                    return await StartServerCoreAsync(portOverride ?? (int)_numServerPort.Value);
                },
                () => _mumuAdb.ReloadServerConfigAsync(portOverride ?? (int)_numServerPort.Value),
                BackupDatabase,
                () => SafeUi(() => RefreshAccountsUi(silent: false)),
                () => Loc.GameLanguage);
            _gmToolForm = new GmToolForm(ctx, _theme.PuniMascot);
            _gmToolForm.FormClosed += (_, _) => _gmToolForm = null;
        }
        return _gmToolForm;
    }

    private void OpenGmToolForm()
    {
        var form = EnsureGmToolForm(_gmPortOverride);
        if (!form.Visible)
        {
            form.Show(this);
        }
        else if (form.WindowState == FormWindowState.Minimized)
        {
            form.WindowState = FormWindowState.Normal;
        }
        form.BringToFront();
        form.Activate();
        form.NotifyHostStateChanged();
    }

    private async Task RunCaptureGmUiShowcaseAsync(string outDir, int? gmPortOverride)
    {
        Directory.CreateDirectory(outDir);
        TopMost = true;
        Activate();
        BringToFront();
        _hero.State.ForceActive = true;
        _hero.State.BundlesReady = true;
        _hero.State.StatusText = "Ready  •  GM Console Capture  •  Game: EN";
        _hero.State.StatusDotColor = AtelierPalette.EmeraldBright;
        _hero.Invalidate();
        await Task.Delay(450);

        Invalidate(true);
        Update();
        using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height))
        {
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize);
            bmp.Save(Path.Combine(outDir, "launcher_with_gm_link.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        _hero.State.ForceActive = false;
        TopMost = false;

        var gm = EnsureGmToolForm(gmPortOverride);
        gm.Show(this);
        gm.BringToFront();
        gm.Activate();
        await Task.Delay(600);
        await gm.CaptureAllViewsAsync(outDir);
        gm.Close();
        gm.Dispose();
        _gmToolForm = null;
    }

    private void OpenPathInShell(string path, bool createDir = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (createDir && !Directory.Exists(path)) Directory.CreateDirectory(path);
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex) { AppendLauncherLog($"[Open ERR] {ex.Message}", AtelierPalette.CrimsonBright); }
    }

    private void AppendServerLog(string line, bool isErr)
    {
        var color = isErr || line.Contains("[CATCH-ALL]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[ASSET MISS]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Exception", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.CrimsonBright
            : line.StartsWith("[API]", StringComparison.OrdinalIgnoreCase) ? Color.LightSkyBlue
            : line.Contains("[RESP]", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.EmeraldBright
            : AtelierPalette.Parchment;
        AppendLogLine(_rtbServerLog, line, color);
    }

    private void AppendFridaLog(string line, bool isErr)
    {
        var color = isErr || line.Contains("err", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.CrimsonBright
            : line.Contains("[PY]", StringComparison.OrdinalIgnoreCase) ? Color.LightSkyBlue
            : AtelierPalette.EmeraldBright;
        AppendLogLine(_rtbFridaLog, line, color);
    }

    private void AppendLauncherLog(string line, Color color) =>
        AppendLogLine(_rtbLauncherLog, $"[{DateTime.Now:HH:mm:ss}] {line}", color);

    private void AppendLogLine(RichTextBox box, string line, Color color)
    {
        SafeUi(() =>
        {
            if (box.IsDisposed) return;
            if (box.Lines.Length > MaxLogLines)
            {
                var lines = box.Lines;
                box.Text = string.Join(Environment.NewLine, lines.Skip(lines.Length - TrimToLogLines)) + Environment.NewLine;
            }
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionColor = color;
            box.AppendText(line + Environment.NewLine);
            box.SelectionColor = box.ForeColor;
            if (_chkAutoScroll.Checked)
            {
                box.SelectionStart = box.TextLength;
                box.ScrollToCaret();
            }
        });
    }

    private void SafeUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { if (InvokeRequired) BeginInvoke(action); else action(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm] " + ex.Message); }
    }
    #endregion
}
