using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal static class Program
{
    private const string Prefix = "InternetRestrictions - ";

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }

    private sealed class AppRow
    {
        public string Name { get; set; }
        public int PID { get; set; }
        public string Path { get; set; }
        public bool Blocked { get; set; }
    }

    private sealed class MainForm : Form
    {
        private readonly DataGridView grid = new DataGridView();
        private readonly Label status = new Label();

        public MainForm()
        {
            Text = "Ограничения интернета";
            Width = 1000;
            Height = 620;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(760, 420);

            var title = new Label { Text = "Запущенные приложения", Font = new Font("Segoe UI", 16, FontStyle.Bold), AutoSize = true, Left = 14, Top = 14 };
            var refresh = Button("Обновить", 110);
            refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refresh.Left = ClientSize.Width - 124;
            refresh.Top = 12;
            refresh.Click += (s, e) => RefreshApps();

            grid.Left = 14;
            grid.Top = 54;
            grid.Width = ClientSize.Width - 28;
            grid.Height = ClientSize.Height - 118;
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoGenerateColumns = false;
            grid.RowHeadersVisible = false;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Приложение", DataPropertyName = "Name", Width = 180 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PID", DataPropertyName = "PID", Width = 75 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Путь", DataPropertyName = "Path", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Интернет заблокирован", DataPropertyName = "Blocked", Width = 175 });

            var block = Button("Запретить интернет", 170);
            block.Left = 14;
            block.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            block.Top = ClientSize.Height - 52;
            block.Click += (s, e) => ChangeSelected(true);

            var unblock = Button("Разрешить интернет", 170);
            unblock.Left = 194;
            unblock.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            unblock.Top = ClientSize.Height - 52;
            unblock.Click += (s, e) => ChangeSelected(false);

            status.AutoSize = true;
            status.Left = 380;
            status.Top = ClientSize.Height - 44;
            status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            status.ForeColor = Color.DimGray;

            Controls.AddRange(new Control[] { title, refresh, grid, block, unblock, status });
            Shown += (s, e) => RefreshApps();
        }

        private static Button Button(string text, int width)
        {
            return new Button { Text = text, Width = width, Height = 34, Font = new Font("Segoe UI", 9) };
        }

        private void RefreshApps()
        {
            try
            {
                status.Text = "Загрузка…";
                Cursor = Cursors.WaitCursor;
                var blocked = GetBlockedPaths();
                var rows = new List<AppRow>();
                foreach (var process in Process.GetProcesses().OrderBy(p => p.ProcessName))
                {
                    try
                    {
                        var path = process.MainModule.FileName;
                        rows.Add(new AppRow { Name = process.ProcessName, PID = process.Id, Path = path, Blocked = blocked.Contains(path) });
                    }
                    catch { }
                    finally { process.Dispose(); }
                }
                grid.DataSource = rows.GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList();
                status.Text = "Найдено приложений: " + grid.Rows.Count;
            }
            catch (Exception ex) { ShowError(ex); }
            finally { Cursor = Cursors.Default; }
        }

        private void ChangeSelected(bool block)
        {
            if (grid.CurrentRow == null) return;
            var row = grid.CurrentRow.DataBoundItem as AppRow;
            if (row == null) return;
            try
            {
                SetBlocked(row.Path, block);
                RefreshApps();
                status.Text = block ? "Доступ запрещён" : "Доступ разрешён";
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private static HashSet<string> GetBlockedPaths()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            foreach (dynamic rule in policy.Rules)
            {
                string name = rule.Name as string;
                string path = rule.ApplicationName as string;
                if (name != null && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !String.IsNullOrWhiteSpace(path) && (int)rule.Action == 0)
                    result.Add(path);
            }
            return result;
        }

        private static void SetBlocked(string path, bool block)
        {
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            string baseName = RuleName(path);
            TryRemove(policy, baseName);
            TryRemove(policy, baseName + " (Inbound)");
            // Remove rules made by the first PowerShell version too.
            string legacy = Prefix + Path.GetFileNameWithoutExtension(path);
            TryRemove(policy, legacy);
            TryRemove(policy, legacy + " (Inbound)");
            if (!block) return;
            AddRule(policy, baseName, path, 2);
            AddRule(policy, baseName + " (Inbound)", path, 1);
        }

        private static void AddRule(dynamic policy, string name, string path, int direction)
        {
            dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule"));
            rule.Name = name;
            rule.Description = "Создано программой Internet Restrictions";
            rule.ApplicationName = path;
            rule.Protocol = 256;
            rule.Direction = direction;
            rule.Enabled = true;
            rule.Profiles = 0x7FFFFFFF;
            rule.Action = 0;
            policy.Rules.Add(rule);
        }

        private static void TryRemove(dynamic policy, string name)
        {
            try { policy.Rules.Remove(name); } catch { }
        }

        private static string RuleName(string path)
        {
            using (var sha = SHA256.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant()))).Replace("-", "").Substring(0, 12);
                return Prefix + Path.GetFileNameWithoutExtension(path) + " - " + hash;
            }
        }

        private static void ShowError(Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
