using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NodePulse.Views;

public partial class AboutView : UserControl
{

    private const string HelpUrl = "https://www.mcnodepulse.dpdns.org/help.html";

    private const string SponsorUrl = "https://afdian.com/a/Jacky2012";

    private const string GithubUrl = "https://github.com/jacky201208/NodePulse";

    private const string QQGroupUrl = "https://qm.qq.com/q/CGpWgHmSTm";

    public AboutView()
    {
        InitializeComponent();
    }

    private void OnOpenHelpClick(object? sender, RoutedEventArgs e)
        => OpenUrl(HelpUrl);

    private void OnOpenSponsorClick(object? sender, RoutedEventArgs e)
        => OpenUrl(SponsorUrl);

    private void OnOpenGithubClick(object? sender, RoutedEventArgs e)
        => OpenUrl(GithubUrl);

    private void OnJoinQQGroupClick(object? sender, RoutedEventArgs e)
        => OpenUrl(QQGroupUrl);

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", url);
            else if (OperatingSystem.IsLinux())
                Process.Start("xdg-open", url);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AboutView] 打开链接失败：{ex.Message}");
        }
    }
}