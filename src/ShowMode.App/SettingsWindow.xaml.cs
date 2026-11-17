using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ShowMode.Core;
using ShowMode.Windows;

namespace ShowMode.App;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    public SettingsWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        QlcPath.Text = settings.QlcPath ?? "";
        QlcWorkspace.Text = settings.QlcWorkspace ?? "";
        QlcOperate.IsChecked = settings.QlcOperateMode;
        MultiplayPath.Text = settings.MultiplayPath ?? "";
        MultiplayShow.Text = settings.MultiplayShowFile ?? "";
    }

    private static void Browse(TextBox box, string filter)
    {
        var dlg = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        if (File.Exists(box.Text)) dlg.InitialDirectory = Path.GetDirectoryName(box.Text);
        if (dlg.ShowDialog() == true) box.Text = dlg.FileName;
    }

    private void BrowseQlc_Click(object s, RoutedEventArgs e) => Browse(QlcPath, "QLC+ (qlcplus.exe)|qlcplus.exe|Programs (*.exe)|*.exe");
    private void BrowseQlcWorkspace_Click(object s, RoutedEventArgs e) => Browse(QlcWorkspace, "QLC+ workspace (*.qxw)|*.qxw|All files|*.*");
    private void BrowseMultiplay_Click(object s, RoutedEventArgs e) => Browse(MultiplayPath, "Multiplay (MultiPlay.exe)|MultiPlay.exe|Programs (*.exe)|*.exe");
    private void BrowseMultiplayShow_Click(object s, RoutedEventArgs e) => Browse(MultiplayShow, "All files|*.*");

    private void Detect_Click(object s, RoutedEventArgs e)
    {
        var qlc = Launcher.FindQlc();
        var mp = Launcher.FindMultiplay();
        if (qlc is not null) QlcPath.Text = qlc;
        if (mp is not null) MultiplayPath.Text = mp;
        MessageBox.Show(this, $"QLC+: {qlc ?? "not found"}\nMultiplay: {mp ?? "not found"}", "Find automatically");
    }

    private void Save_Click(object s, RoutedEventArgs e)
    {
        string? Clean(string t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim().Trim('"');
        _settings.QlcPath = Clean(QlcPath.Text);
        _settings.QlcWorkspace = Clean(QlcWorkspace.Text);
        _settings.QlcOperateMode = QlcOperate.IsChecked == true;
        _settings.MultiplayPath = Clean(MultiplayPath.Text);
        _settings.MultiplayShowFile = Clean(MultiplayShow.Text);
        DialogResult = true;
    }
}
