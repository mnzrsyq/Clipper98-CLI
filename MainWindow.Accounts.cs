using System.Windows;
using System.Windows.Controls;
using WpfOpenFileDialog = Microsoft.Win32.OpenFileDialog;
using WpfMessageBox = System.Windows.MessageBox;

namespace Clipper98;

/// <summary>Multi-account profile switcher (pack v2 Phase 2): the Publisher tab selects the active account profile and can add a new one. Tokens stay in isolated per-alias folders (accounts/&lt;alias&gt;).</summary>
public partial class MainWindow
{
    private bool _updatingAccountBox;

    private void RefreshAccountBox()
    {
        if (AccountBox is null) return;
        _updatingAccountBox = true;
        try
        {
            var profiles = AccountProfileService.Load()
                .OrderBy(p => p.Alias, StringComparer.OrdinalIgnoreCase)
                .ToList();
            AccountBox.Items.Clear();
            if (profiles.Count == 0)
            {
                AccountBox.Items.Add(new ComboBoxItem { Content = "(no accounts)", Tag = string.Empty });
                AccountBox.SelectedIndex = 0;
                return;
            }

            foreach (var profile in profiles)
            {
                AccountBox.Items.Add(new ComboBoxItem
                {
                    Content = $"{profile.Alias} — {profile.ChannelTitle} [{profile.TargetMarket}]",
                    Tag = profile.Alias,
                    IsEnabled = profile.Enabled
                });
            }

            var selected = AccountBox.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), _settings.ActiveAccountAlias, StringComparison.OrdinalIgnoreCase))
                ?? AccountBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.IsEnabled)
                ?? AccountBox.Items.OfType<ComboBoxItem>().FirstOrDefault();
            AccountBox.SelectedItem = selected;
        }
        finally
        {
            _updatingAccountBox = false;
        }
    }

    private void AccountBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingAccountBox) return;
        var alias = (AccountBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(alias)) return;
        _settings.ActiveAccountAlias = alias;
        SettingsStore.Save(_settings);
        var profile = AccountProfileService.FindByAlias(alias);
        SetStatus($"STATUS: Active account: {alias} ({profile?.ChannelTitle}) [{profile?.TargetMarket}]");
        WriteLog($"Active YouTube account profile: {alias}");
    }

    private async void AddAccountButton_Click(object sender, RoutedEventArgs e)
    {
        if (_youtubeCts is not null) return;

        if (string.IsNullOrWhiteSpace(_settings.YouTubeClientSecretsJson))
        {
            var dialog = new WpfOpenFileDialog
            {
                Title = "Select a Google OAuth Desktop client JSON file",
                Filter = "JSON credentials (*.json)|*.json|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                var clientJson = File.ReadAllText(dialog.FileName);
                AccountProfileService.ValidateClientSecrets(clientJson);
                _settings.YouTubeClientSecretsJson = clientJson;
                SettingsStore.Save(_settings);
            }
            catch (Exception ex)
            {
                SetStatus("STATUS: The selected OAuth file is not a valid Desktop client file.", true);
                WpfMessageBox.Show(this, ex.Message, "YouTube setup", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        var browser = PromptSelectBrowser();
        if (browser is null)
        {
            SetStatus("STATUS: Add account canceled.");
            return;
        }

        var market = (NewAccountMarketBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "custom";
        _youtubeCts = new CancellationTokenSource();
        AddAccountButton.IsEnabled = false;
        AccountBox.IsEnabled = false;
        SetStatus("STATUS: Opening Google sign-in for the new account profile...");
        try
        {
            var progress = new Progress<JobProgress>(p =>
            {
                if (string.IsNullOrWhiteSpace(p.Message)) return;
                WriteLog(p.Message);
                SetStatus("STATUS: " + p.Message);
            });
            var profile = await AccountProfileService.AddAccountAsync(
                aliasArg: null,
                marketArg: market,
                skillArg: null,
                _settings.YouTubeClientSecretsJson,
                browser.ExecutablePath,
                progress,
                _youtubeCts.Token);

            _settings.ActiveAccountAlias = profile.Alias;
            SettingsStore.Save(_settings);
            RefreshAccountBox();
            WpfMessageBox.Show(this,
                $"Account saved.\n\nAlias: {profile.Alias}\nChannel: {profile.ChannelTitle}\nMarket: {profile.TargetMarket}\n\nHeadless uploads (--account {profile.Alias}) reuse this saved login.",
                "YouTube account", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            SetStatus("STATUS: Add account canceled.");
        }
        catch (Exception ex)
        {
            SetStatus("STATUS: Add account failed.", true);
            WriteLog("Add account failed: " + ex.Message);
            WpfMessageBox.Show(this, ex.Message, "YouTube account", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _youtubeCts?.Dispose();
            _youtubeCts = null;
            AddAccountButton.IsEnabled = true;
            AccountBox.IsEnabled = true;
        }
    }
}
