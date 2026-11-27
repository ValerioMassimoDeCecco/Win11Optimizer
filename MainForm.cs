using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Win11Optimizer
{
    public sealed class MainForm : Form
    {
        private readonly HardwareProfile _hw;
        private readonly List<CheckBox> _moduleChecks = new List<CheckBox>();

        private CheckBox _chkRestorePoint;
        private CheckBox _chkPowerCpu;
        private CheckBox _chkStorageNtfs;
        private CheckBox _chkDisable8Dot3;
        private CheckBox _chkServices;
        private CheckBox _chkConnectedDiagSvcs;
        private CheckBox _chkWSearch;
        private CheckBox _chkUi;
        private CheckBox _chkHideSearchBox;
        private CheckBox _chkPrivacyTasks;
        private CheckBox _chkXbox;
        private CheckBox _chkSmartScreen;
        private CheckBox _chkTempDns;
        private CheckBox _chkDism;
        private CheckBox _chkRestartExplorer;
        private CheckBox _chkDryRun;

        private Button _btnRun;
        private Button _btnRestore;
        private Button _btnPresetSafe;
        private Button _btnPresetAggressive;
        private Button _btnExportLog;
        private Button _btnReboot;
        private ProgressBar _progressBar;
        private TextBox _txtLog;

        public MainForm(HardwareProfile hw)
        {
            _hw = hw;
            InitializeUi();
        }

        private void InitializeUi()
        {
            Text = "Win11 Optimizer v1.1.0";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(960, 740);
            MinimumSize = new Size(840, 640);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(24, 24, 28);
            ForeColor = Color.FromArgb(240, 240, 245);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                RowCount = 4,
                ColumnCount = 1
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));

            var hwPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(12, 10, 12, 10),
                BackColor = Color.FromArgb(34, 35, 42)
            };
            string diskType = _hw.IsSystemDriveSsd ? "SSD" : "HDD";
            string deviceType = _hw.HasBattery ? "Portatile" : "Desktop";
            string adminText = _hw.IsAdmin ? "Admin: SI" : "Admin: NO (sola simulazione)";
            var lblTitle = new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 12f),
                ForeColor = Color.FromArgb(110, 185, 255),
                Margin = new Padding(0, 0, 0, 4),
                Text = "Win11 Optimizer"
            };
            var lblHw = new Label
            {
                AutoSize = true,
                ForeColor = Color.FromArgb(205, 210, 220),
                Text = string.Format(
                    "{0} (Build {1})  |  {2}\r\nCPU: {3} ({4}C/{5}T)  |  RAM: {6:0.##} GB  |  {7} ({8})  |  {9}  |  {10}",
                    _hw.OsCaption, _hw.OsBuild, _hw.Model, _hw.CpuName, _hw.Cores, _hw.LogicalProcessors,
                    _hw.RamGb, _hw.SystemDrive, diskType, deviceType, adminText)
            };
            hwPanel.Controls.Add(lblTitle, 0, 0);
            hwPanel.Controls.Add(lblHw, 0, 1);
            root.Controls.Add(hwPanel, 0, 0);

            var optsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(8),
                BackColor = Color.FromArgb(30, 31, 37)
            };

            _chkPowerCpu = AddOption(optsPanel, "[Sicuro] Energia Prestazioni Eccellenti (AC min 5%/EPP 0) + PowerThrottlingOff + Kernel RAM (se RAM >= 8 GB)", true);
            _chkStorageNtfs = AddOption(optsPanel, "[Sicuro] Storage NTFS (DisableLastAccess=1, MemoryUsage=2 se RAM >= 8 GB, TRIM SSD e rimozione protezione HDD su SSD)", true);
            _chkServices = AddOption(optsPanel, "[Sicuro] Snellimento Servizi Telemetria/Bloat (DiagTrack, WerSvc, MapsBroker, RetailDemo; SysMain Manuale su SSD)", true);
            _chkUi = AddOption(optsPanel, "[Sicuro] UI, MMCSS & GameDVR (MenuShowDelay=0, trasparenze/animazioni off, LaunchTo=Questo PC, GameDVR off)", true);
            _chkPrivacyTasks = AddOption(optsPanel, "[Sicuro] Privacy, Background Apps off, Edge Boost off, Copilot off, Delivery Optimization P2P off e 19 task diagnostici", true);
            _chkTempDns = AddOption(optsPanel, "[Sicuro] Pulizia Temp (%TEMP%, Windows\\Temp, SoftwareDistribution\\Download), Windows.old vuota e flush DNS", true);
            _chkRestorePoint = AddOption(optsPanel, "[Sicuro] Crea Punto di Ripristino + backup JSON locale per Rollback", true);
            _chkRestartExplorer = AddOption(optsPanel, "[Sicuro] Riavvia explorer.exe al termine per applicare subito le modifiche UI", true);

            _chkDisable8Dot3 = AddOption(optsPanel, "[Opt-in] Disabilita nomi brevi NTFS 8.3 (può impattare vecchi installer legacy)", false);
            _chkConnectedDiagSvcs = AddOption(optsPanel, "[Opt-in] Imposta su Manuale DPS e CDPSvc (riduce Troubleshooter, Condivisione nelle vicinanze e Phone Link)", false);
            _chkHideSearchBox = AddOption(optsPanel, "[Preferenza UI] Nascondi casella di ricerca dalla Taskbar (SearchboxTaskbarMode=0)", false);
            _chkXbox = AddOption(optsPanel, "[Aggressivo] Rimuovi pacchetti Xbox / GamingApp e servizi Xbox (rompe Game Pass / Game Bar)", false);
            _chkWSearch = AddOption(optsPanel, "[Aggressivo] Disabilita Indicizzazione Ricerca Windows (WSearch)", false);
            _chkDism = AddOption(optsPanel, "[Lento] Pulizia Component Store WinSxS tramite DISM (/StartComponentCleanup, senza /ResetBase)", false);
            _chkSmartScreen = AddOption(optsPanel, "[Rischio Sicurezza] Disabilita Windows SmartScreen (Sistema, Explorer, Edge, AppHost)", false);
            _chkDryRun = AddOption(optsPanel, "Modalità Simulazione (Dry-Run: verifica senza modificare nulla)", !_hw.IsAdmin);

            root.Controls.Add(optsPanel, 0, 1);

            var actionPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 7,
                RowCount = 2,
                Padding = new Padding(0, 6, 0, 6)
            };
            for (int c = 0; c < 5; c++) actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _btnRun = MakeButton("Applica", Color.FromArgb(0, 120, 212));
            _btnRun.Click += async (s, e) => await RunOptimizationAsync();

            _btnRestore = MakeButton("Ripristina Backup", Color.FromArgb(165, 105, 30));
            _btnRestore.Enabled = File.Exists(OptimizerEngine.DefaultBackupPath);
            _btnRestore.Click += async (s, e) => await RunRestoreAsync();

            _btnPresetSafe = MakeButton("Profilo Sicuro", Color.FromArgb(55, 58, 70));
            _btnPresetSafe.Click += (s, e) => SetPreset(false);

            _btnPresetAggressive = MakeButton("Profilo Aggressivo", Color.FromArgb(55, 58, 70));
            _btnPresetAggressive.Click += (s, e) => SetPreset(true);

            _btnExportLog = MakeButton("Salva Log...", Color.FromArgb(55, 58, 70));
            _btnExportLog.Click += ExportLog;

            _btnReboot = MakeButton("Riavvia PC", Color.FromArgb(145, 55, 55));
            _btnReboot.Click += RebootPrompt;

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 14,
                Margin = new Padding(0, 8, 0, 2),
                Minimum = 0,
                Maximum = 100
            };

            actionPanel.Controls.Add(_btnRun, 0, 0);
            actionPanel.Controls.Add(_btnRestore, 1, 0);
            actionPanel.Controls.Add(_btnPresetSafe, 2, 0);
            actionPanel.Controls.Add(_btnPresetAggressive, 3, 0);
            actionPanel.Controls.Add(_btnExportLog, 4, 0);
            actionPanel.Controls.Add(_btnReboot, 6, 0);
            actionPanel.SetColumnSpan(_progressBar, 7);
            actionPanel.Controls.Add(_progressBar, 0, 1);
            root.Controls.Add(actionPanel, 0, 2);

            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9.5f),
                BackColor = Color.FromArgb(16, 17, 20),
                ForeColor = Color.FromArgb(215, 230, 215),
                BorderStyle = BorderStyle.FixedSingle
            };
            root.Controls.Add(_txtLog, 0, 3);

            Controls.Add(root);
            AppendLog("Pronto. Profilo predefinito: Sicuro (backup rollback automatico prima delle modifiche).");
        }

        private CheckBox AddOption(FlowLayoutPanel parent, string text, bool isChecked)
        {
            var chk = new CheckBox
            {
                AutoSize = true,
                Text = text,
                Checked = isChecked,
                ForeColor = Color.FromArgb(235, 238, 245),
                Margin = new Padding(4, 3, 4, 3)
            };
            parent.Controls.Add(chk);
            _moduleChecks.Add(chk);
            return chk;
        }

        private static Button MakeButton(string text, Color back)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Padding = new Padding(10, 5, 10, 5),
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand
            };
        }

        private void SetPreset(bool aggressive)
        {
            _chkPowerCpu.Checked = true;
            _chkStorageNtfs.Checked = true;
            _chkServices.Checked = true;
            _chkUi.Checked = true;
            _chkPrivacyTasks.Checked = true;
            _chkTempDns.Checked = true;
            _chkRestorePoint.Checked = true;
            _chkRestartExplorer.Checked = true;

            _chkDisable8Dot3.Checked = aggressive;
            _chkConnectedDiagSvcs.Checked = aggressive;
            _chkHideSearchBox.Checked = aggressive;
            _chkXbox.Checked = aggressive;
            _chkWSearch.Checked = aggressive;
            _chkDism.Checked = false;
            _chkSmartScreen.Checked = false; // Always require explicit opt-in for security setting
            _chkDryRun.Checked = !_hw.IsAdmin;
        }

        private OptimizationOptions BuildOptions()
        {
            return new OptimizationOptions
            {
                CreateRestorePoint = _chkRestorePoint.Checked,
                PowerAndCpu = _chkPowerCpu.Checked,
                StorageAndNtfs = _chkStorageNtfs.Checked,
                Disable8Dot3 = _chkDisable8Dot3.Checked,
                ServicesStreamline = _chkServices.Checked,
                DisableConnectedAndDiagServices = _chkConnectedDiagSvcs.Checked,
                DisableWindowsSearch = _chkWSearch.Checked,
                UiAndResponsiveness = _chkUi.Checked,
                HideTaskbarSearchBox = _chkHideSearchBox.Checked,
                PrivacyBackgroundAndTasks = _chkPrivacyTasks.Checked,
                RemoveXbox = _chkXbox.Checked,
                DisableSmartScreen = _chkSmartScreen.Checked,
                CleanTempAndDns = _chkTempDns.Checked,
                RunDismCleanup = _chkDism.Checked,
                RestartExplorer = _chkRestartExplorer.Checked,
                DryRun = _chkDryRun.Checked
            };
        }

        private async Task RunOptimizationAsync()
        {
            var opt = BuildOptions();
            if (!_hw.IsAdmin && !opt.DryRun)
            {
                MessageBox.Show("Avvia come Amministratore o attiva la modalità Dry-Run.", "Privilegi insufficienti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetUiEnabled(false);
            _progressBar.Value = 0;

            try
            {
                var engine = new OptimizerEngine(
                    _hw,
                    msg => Invoke((Action)(() => AppendLog(msg))),
                    pct => Invoke((Action)(() => _progressBar.Value = Math.Max(0, Math.Min(100, pct))))
                );
                await Task.Run(() => engine.Run(opt));
                _btnRestore.Enabled = File.Exists(OptimizerEngine.DefaultBackupPath);
            }
            catch (Exception ex)
            {
                AppendLog("ERRORE: " + ex.Message);
                MessageBox.Show(ex.Message, "Errore", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetUiEnabled(true);
            }
        }

        private async Task RunRestoreAsync()
        {
            bool dryRun = _chkDryRun.Checked;
            if (!dryRun && MessageBox.Show(
                "Ripristinare registro, servizi, piano energetico, fsutil e task dallo stato precedente?",
                "Conferma Ripristino", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            SetUiEnabled(false);
            _progressBar.Value = 0;
            try
            {
                var engine = new OptimizerEngine(
                    _hw,
                    msg => Invoke((Action)(() => AppendLog(msg))),
                    pct => Invoke((Action)(() => _progressBar.Value = Math.Max(0, Math.Min(100, pct))))
                );
                bool restartExp = _chkRestartExplorer.Checked;
                await Task.Run(() => engine.Restore(OptimizerEngine.DefaultBackupPath, restartExp, dryRun));
            }
            catch (Exception ex)
            {
                AppendLog("ERRORE RIPRISTINO: " + ex.Message);
                MessageBox.Show(ex.Message, "Errore", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetUiEnabled(true);
            }
        }

        private void SetUiEnabled(bool enabled)
        {
            _btnRun.Enabled = enabled;
            _btnRestore.Enabled = enabled && File.Exists(OptimizerEngine.DefaultBackupPath);
            _btnPresetSafe.Enabled = enabled;
            _btnPresetAggressive.Enabled = enabled;
            foreach (var chk in _moduleChecks) chk.Enabled = enabled;
        }

        private void AppendLog(string line)
        {
            _txtLog.AppendText(line + Environment.NewLine);
        }

        private void ExportLog(object sender, EventArgs e)
        {
            using (var sfd = new SaveFileDialog
            {
                Filter = "File di testo (*.txt)|*.txt",
                FileName = "Win11Optimizer_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, _txtLog.Text);
                    AppendLog("Log salvato in: " + sfd.FileName);
                }
            }
        }

        private void RebootPrompt(object sender, EventArgs e)
        {
            if (MessageBox.Show("Vuoi riavviare il PC adesso?", "Conferma Riavvio", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Process.Start("shutdown.exe", "/r /t 3");
            }
        }
    }
}
