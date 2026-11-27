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
        private CheckBox _chkServices;
        private CheckBox _chkWSearch;
        private CheckBox _chkUi;
        private CheckBox _chkPrivacyTasks;
        private CheckBox _chkXbox;
        private CheckBox _chkSmartScreen;
        private CheckBox _chkTempDns;
        private CheckBox _chkDism;
        private CheckBox _chkRestartExplorer;
        private CheckBox _chkDryRun;

        private Button _btnRun;
        private Button _btnPresetAll;
        private Button _btnPresetSafe;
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
            Text = "Win11 Optimizer - Ottimizzazione Completa";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(920, 700);
            MinimumSize = new Size(820, 620);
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
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 56f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 44f));

            // 1. Hardware Header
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
            string deviceType = _hw.HasBattery ? "Portatile (Batteria rilevata)" : "Desktop";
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

            // 2. Options Grid
            var optsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(8),
                BackColor = Color.FromArgb(30, 31, 37)
            };

            _chkPowerCpu = AddOption(optsPanel, "Energia Prestazioni Eccellenti + CPU/PCIe + Kernel in RAM (DisablePagingExecutive se RAM >= 8GB)", true);
            _chkStorageNtfs = AddOption(optsPanel, "Storage NTFS (DisableLastAccess=1, Disable8dot3=1, MemoryUsage=2 se RAM >= 8GB, TRIM SSD, disabilita Dell HDD FFDP su SSD)", true);
            _chkServices = AddOption(optsPanel, "Snellimento Servizi (Disabilita Telemetria/Maps/Fax/WerSvc/RetailDemo; imposta Manuale e arresta SysMain/DPS/CDPSvc/PcaSvc/DoSvc)", true);
            _chkUi = AddOption(optsPanel, "UI & Reattività (MMCSS, MenuShowDelay=0, animazioni/trasparenze off, GameDVR off, SearchboxTaskbarMode=0)", true);
            _chkPrivacyTasks = AddOption(optsPanel, "Privacy, App Background, Edge Boost/Background off, Copilot off, Delivery Optimization P2P off e 19 task diagnostici", true);
            _chkXbox = AddOption(optsPanel, "Rimozione completa Xbox (Pacchetti Appx/Provisioned Xbox/GamingApp + servizi Xbox)", true);
            _chkTempDns = AddOption(optsPanel, "Pulizia file temporanei (%TEMP%, Windows\\Temp, SoftwareDistribution\\Download), Windows.old vuota e flush DNS", true);
            _chkSmartScreen = AddOption(optsPanel, "[Opzionale] Disabilita Windows SmartScreen (Sistema, Esplora File, Edge, AppHost)", false);
            _chkWSearch = AddOption(optsPanel, "[Opzionale] Disabilita Indicizzazione Ricerca Windows (servizio WSearch)", false);
            _chkDism = AddOption(optsPanel, "[Opzionale - Lento] Pulizia Component Store WinSxS tramite DISM (/StartComponentCleanup)", false);
            _chkRestorePoint = AddOption(optsPanel, "Crea Punto di Ripristino di sistema prima di applicare", true);
            _chkRestartExplorer = AddOption(optsPanel, "Riavvia explorer.exe al termine (applica subito taskbar senza casella di ricerca e modifiche UI)", true);
            _chkDryRun = AddOption(optsPanel, "Modalità Simulazione (Dry-Run: verifica cosa farebbe senza modificare nulla)", !_hw.IsAdmin);

            root.Controls.Add(optsPanel, 0, 1);

            // 3. Action Bar + Progress
            var actionPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 6,
                RowCount = 2,
                Padding = new Padding(0, 6, 0, 6)
            };
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            actionPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _btnRun = MakeButton("Applica Ottimizzazioni", Color.FromArgb(0, 120, 212));
            _btnRun.Click += async (s, e) => await RunOptimizationAsync();

            _btnPresetAll = MakeButton("Seleziona Tutto (Come Sessione)", Color.FromArgb(55, 58, 70));
            _btnPresetAll.Click += (s, e) => SetPreset(true);

            _btnPresetSafe = MakeButton("Solo Velocità Sicura", Color.FromArgb(55, 58, 70));
            _btnPresetSafe.Click += (s, e) => SetPreset(false);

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
            actionPanel.Controls.Add(_btnPresetAll, 1, 0);
            actionPanel.Controls.Add(_btnPresetSafe, 2, 0);
            actionPanel.Controls.Add(_btnExportLog, 3, 0);
            actionPanel.Controls.Add(_btnReboot, 5, 0);
            actionPanel.SetColumnSpan(_progressBar, 6);
            actionPanel.Controls.Add(_progressBar, 0, 1);
            root.Controls.Add(actionPanel, 0, 2);

            // 4. Log Box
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
            AppendLog("Pronto. Seleziona i moduli desiderati e premi 'Applica Ottimizzazioni'.");
        }

        private CheckBox AddOption(FlowLayoutPanel parent, string text, bool isChecked)
        {
            var chk = new CheckBox
            {
                AutoSize = true,
                Text = text,
                Checked = isChecked,
                ForeColor = Color.FromArgb(235, 238, 245),
                Margin = new Padding(4, 4, 4, 4)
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

        private void SetPreset(bool includeAll)
        {
            _chkPowerCpu.Checked = true;
            _chkStorageNtfs.Checked = true;
            _chkServices.Checked = true;
            _chkUi.Checked = true;
            _chkPrivacyTasks.Checked = true;
            _chkXbox.Checked = true;
            _chkTempDns.Checked = true;
            _chkRestorePoint.Checked = true;
            _chkRestartExplorer.Checked = true;
            _chkSmartScreen.Checked = includeAll;
            _chkWSearch.Checked = includeAll;
            _chkDism.Checked = includeAll;
            _chkDryRun.Checked = false;
        }

        private OptimizationOptions BuildOptions()
        {
            return new OptimizationOptions
            {
                CreateRestorePoint = _chkRestorePoint.Checked,
                PowerAndCpu = _chkPowerCpu.Checked,
                StorageAndNtfs = _chkStorageNtfs.Checked,
                ServicesStreamline = _chkServices.Checked,
                DisableWindowsSearch = _chkWSearch.Checked,
                UiAndResponsiveness = _chkUi.Checked,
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
                MessageBox.Show(
                    "L'applicazione non è stata avviata come Amministratore. Avviala come Amministratore oppure attiva la modalità Dry-Run.",
                    "Privilegi insufficienti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            }
            catch (Exception ex)
            {
                AppendLog("ERRORE FATALE: " + ex.Message);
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
            _btnPresetAll.Enabled = enabled;
            _btnPresetSafe.Enabled = enabled;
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
            var res = MessageBox.Show(
                "Vuoi riavviare il PC adesso per rendere effettive tutte le modifiche?",
                "Conferma Riavvio", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (res == DialogResult.Yes)
            {
                Process.Start("shutdown.exe", "/r /t 3");
            }
        }
    }
}
